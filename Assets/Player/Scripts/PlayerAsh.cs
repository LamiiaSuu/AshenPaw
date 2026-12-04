using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AshenPaw
{
    public sealed class PlayerAsh : MonoBehaviour
    {
        private struct Mote
        {
            public Vector2 Position, BurstVelocity;
            public float Departure, Speed, Phase, Size;
            public Color32 Color;
            public bool Arrived;
        }

        private sealed class Flight
        {
            public Mote[] Motes;
            public float Age, BurstDuration;
            public int Amount;
            public bool Credited;
        }

        private static readonly Color Ember = new Color32(228, 134, 75, 255);
        private static readonly Color WarmIvory = new Color32(252, 228, 197, 255);
        private static readonly Color32 DarkAsh = new(92, 85, 89, 220);
        private static readonly Color32 LightAsh = new(169, 156, 149, 245);
        private readonly List<Flight> flights = new();
        private readonly ParticleSystem.Particle[] flightParticles = new ParticleSystem.Particle[1024];
        private PlayerHealth health;
        private PlayerMovement movement;
        private PlayerVisuals visuals;
        private Rigidbody2D body;
        private SpriteRenderer remains;
        private Texture2D emblem, backing;
        private Sprite remainsSprite;
        private GUIStyle totalStyle, gainStyle;
        private GUIContent totalText = new("0"), gainText = new();
        private Vector2 lostPosition;
        private int lostAsh, shownAsh, countFrom;
        private const float RemainsStartDelay = 0.12f;
        private const float RemainsFormDuration = 1.15f;
        private float countTime, remainsDustTime, remainsFormTime;

        internal const float HudBottomOffset = 112f;
        internal static float HudScale => Mathf.Max(0.7f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));
        public int Balance { get; private set; }

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            movement = GetComponent<PlayerMovement>();
            visuals = GetComponent<PlayerVisuals>();
            body = GetComponent<Rigidbody2D>();
        }

        internal void GatherFrom(Vector2 origin, int amount, float delay, bool burst = false)
        {
            if (amount <= 0) return;
            if (health.IsDead)
            {
                lostAsh = AddAsh(lostAsh, amount);
                return;
            }

            QueueFlight(origin, amount, delay, burst);
        }

        private void QueueFlight(Vector2 origin, int amount, float delay, bool burst = false)
        {
            int count = Mathf.Clamp(22 + Mathf.RoundToInt(Mathf.Sqrt(amount) * 10f), 24, 240);
            float releaseTime = burst ? 0.065f : Mathf.Min(1.2f, 0.38f + count * 0.004f);
            var motes = new Mote[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle;
                bool ember = i % 59 == 58;
                motes[i] = new Mote
                {
                    Position = origin + Vector2.Scale(offset, burst ? new Vector2(0.16f, 0.10f) : new Vector2(0.43f, 0.19f)),
                    BurstVelocity = burst ? new Vector2(UnityEngine.Random.Range(-25.5f, 25.5f), UnityEngine.Random.Range(3.2f, 9.6f)) : Vector2.zero,
                    Departure = releaseTime * (i + UnityEngine.Random.value) / count,
                    Speed = UnityEngine.Random.Range(34f, 52f),
                    Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    Size = ember ? 0.045f : UnityEngine.Random.Range(0.026f, 0.067f),
                    Color = ember ? new Color32(154, 87, 48, 216) : Color32.Lerp(DarkAsh, LightAsh, UnityEngine.Random.value)
                };
            }
            flights.Add(new Flight
            {
                Age = -Mathf.Max(0f, delay),
                BurstDuration = burst ? 0.405f : 0f,
                Amount = amount,
                Motes = motes
            });
        }

        private void Update()
        {
            if (PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            if (!PauseMenu.BlocksGameplayInput)
            {
                UpdateRemains(dt);
                if (!health.BlocksActions)
                {
                    UpdateFlights(dt);
                    if (lostAsh > 0 && remainsFormTime >= RemainsStartDelay + RemainsFormDuration &&
                        ((Vector2)body.position - lostPosition).sqrMagnitude <= 0.9f * 0.9f)
                    {
                        Vector2 origin = remains != null ? (Vector2)remains.transform.position : lostPosition + Vector2.up * 0.54f;
                        QueueFlight(origin, lostAsh, 0f, burst: true);
                        lostAsh = 0;
                        if (remains != null) remains.enabled = false;
                    }
                }
            }

            if (shownAsh == Balance) return;
            countTime += dt;
            float t = Mathf.Clamp01((countTime - 0.28f) / 0.74f);
            double eased = 1d - Math.Pow(1d - t, 2d);
            shownAsh = countFrom + (int)Math.Round((Balance - countFrom) * eased);
        }

        private void UpdateFlights(float dt)
        {
            Vector2 destination = body.position + Vector2.up * 0.8f;
            int visibleCount = 0;
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var flight = flights[i];
                flight.Age += dt;
                if (flight.Age < 0f) continue;

                bool pending = false;
                for (int index = 0; index < flight.Motes.Length; index++)
                {
                    ref Mote mote = ref flight.Motes[index];
                    if (mote.Arrived) continue;
                    float age = flight.Age - mote.Departure;
                    if (age <= 0f)
                    {
                        pending = true;
                        continue;
                    }

                    float previousAge = Mathf.Max(0f, age - dt);
                    if (flight.BurstDuration > 0f && previousAge < flight.BurstDuration)
                    {
                        float from = previousAge / flight.BurstDuration;
                        float to = Mathf.Min(age / flight.BurstDuration, 1f);
                        float fromSpeed = 1f - from;
                        float toSpeed = 1f - to;
                        float horizontal = (fromSpeed * fromSpeed * fromSpeed - toSpeed * toSpeed * toSpeed) / 3f;
                        float vertical = (to - from) * (1f - (from + to) * 0.5f);
                        mote.Position += Vector2.Scale(mote.BurstVelocity, new Vector2(horizontal, vertical)) * flight.BurstDuration;
                    }

                    float travelAge = Mathf.Max(0f, age - flight.BurstDuration);
                    float travelBefore = Mathf.Max(0f, previousAge - flight.BurstDuration);
                    if (travelAge > 0f)
                    {
                        bool burst = flight.BurstDuration > 0f;
                        float acceleration = Mathf.Clamp01(travelAge / (burst ? 0.38f : 0.61f));
                        float speed = Mathf.Lerp(burst ? 0f : 0.7f, mote.Speed, acceleration * acceleration);
                        mote.Position = Vector2.MoveTowards(mote.Position, destination, speed * (travelAge - travelBefore));
                        if (!burst)
                            mote.Position += Vector2.up * (Mathf.Min(travelAge, 0.17f) - Mathf.Min(travelBefore, 0.17f)) * 1.2f;
                    }

                    Vector2 delta = destination - mote.Position;
                    if (travelAge > 0f && delta.sqrMagnitude < 0.13f * 0.13f)
                    {
                        mote.Arrived = true;
                        if (!flight.Credited)
                        {
                            flight.Credited = true;
                            Credit(flight.Amount);
                        }
                        continue;
                    }

                    pending = true;
                    if (visibleCount == flightParticles.Length) continue;
                    float wobble = Mathf.Sin(mote.Phase + age * 13f) * Mathf.Min(0.13f, delta.magnitude * 0.25f);
                    Vector2 sideways = Vector2.Perpendicular(delta.normalized);
                    flightParticles[visibleCount++] = new ParticleSystem.Particle
                    {
                        position = mote.Position + sideways * wobble,
                        startColor = mote.Color,
                        startSize = mote.Size,
                        rotation = mote.Phase * Mathf.Rad2Deg + age * 40f,
                        startLifetime = 1f,
                        remainingLifetime = 0.98f
                    };
                }
                if (!pending) flights.RemoveAt(i);
            }
            visuals?.SetCurrencyFlights(flightParticles, visibleCount);
        }

        internal bool TrySpend(int amount)
        {
            if (amount <= 0 || amount > Balance) return false;
            Balance -= amount;
            countFrom = shownAsh;
            countTime = 0.28f;
            return true;
        }

        private void Credit(int amount)
        {
            float hold = shownAsh < Balance && countTime >= 0.28f ? 0.28f : 0f;
            countFrom = shownAsh;
            int oldBalance = Balance;
            Balance = AddAsh(Balance, amount);
            countTime = hold;
            if (Balance > oldBalance) visuals?.PlayAshInfusion();
        }

        private static int AddAsh(int amount, int extra) => (int)Math.Min(int.MaxValue, (long)amount + extra);

        internal void DropAsh()
        {
            lostPosition = movement.LastSafeGroundPosition;
            lostAsh = Balance;
            foreach (var flight in flights)
                if (!flight.Credited) lostAsh = AddAsh(lostAsh, flight.Amount);
            flights.Clear();
            visuals?.SetCurrencyFlights(flightParticles, 0);
            Balance = shownAsh = countFrom = 0;
            remainsFormTime = remainsDustTime = 0f;
            if (remains != null) remains.enabled = false;
        }

        internal bool TryGetFormation(out Vector2 destination, out float age)
        {
            destination = lostPosition + Vector2.up * .42f;
            age = Mathf.Max(0f, remainsFormTime - RemainsStartDelay);
            return lostAsh > 0;
        }

        private void UpdateRemains(float dt)
        {
            if (lostAsh <= 0 || (health.IsDead && health.DeathDissolve < 1f)) return;

            remainsFormTime = Mathf.Min(remainsFormTime + dt, RemainsStartDelay + RemainsFormDuration);
            if (remainsFormTime <= RemainsStartDelay) return;

            EnsureRemains();
            float progress = Mathf.Clamp01((remainsFormTime - RemainsStartDelay) / RemainsFormDuration);
            float formed = Mathf.SmoothStep(0f, 1f, progress);
            float phase = Time.time * 3.2f;
            Vector2 center = lostPosition + Vector2.up * Mathf.Lerp(0.12f, 0.49f + Mathf.Sin(phase) * 0.055f, formed);
            remains.transform.position = center;
            remains.transform.localScale = Vector3.one * Mathf.Lerp(0.27f, 0.9f, formed);
            var color = Color.Lerp(LightAsh, Color.Lerp(Ember, WarmIvory, 0.24f + Mathf.Sin(phase) * 0.12f), formed);
            color.a = formed * 0.86f;
            remains.color = color;
            remains.enabled = true;

            if (progress < 1f) return;
            remainsDustTime -= dt;
            if (remainsDustTime > 0f) return;
            remainsDustTime = .14f;
            Vector2 orbit = new Vector2(Mathf.Cos(phase * 2f) * .21f, Mathf.Sin(phase * 2f) * .15f);
            visuals?.EmitCurrencyAsh(center + orbit, Vector2.up * .45f, new Color32(209, 123, 73, 185), .052f, .43f);
        }

        private void EnsureRemains()
        {
            if (remains != null) return;

            EnsureEmblem();
            remainsSprite = Sprite.Create(emblem, new Rect(0, 0, emblem.width, emblem.height), new Vector2(0.5f, 0.5f), 25f);
            var marker = new GameObject("Lost ash", typeof(SpriteRenderer));
            SceneManager.MoveGameObjectToScene(marker, gameObject.scene);
            remains = marker.GetComponent<SpriteRenderer>();
            remains.sprite = remainsSprite;
            var wolf = GetComponentInChildren<SpriteRenderer>();
            if (wolf != null)
            {
                remains.sortingLayerID = wolf.sortingLayerID;
                remains.sortingOrder = wolf.sortingOrder + 2;
            }
        }

        private void EnsureEmblem()
        {
            if (emblem != null) return;
            string[] rows =
            {
                ".......+.......",
                "......+#.......",
                "......##.......",
                ".....+##..+....",
                ".....####.+....",
                "..+..#####+....",
                ".....##+#++....",
                "....###.###+...",
                "...+###.+###...",
                "...####++###+..",
                "...+########...",
                "....+######....",
                ".....+++++.....",
                "......+.+......",
                "..............."
            };
            emblem = new Texture2D(15, 15, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    emblem.SetPixel(x, rows.Length - y - 1, rows[y][x] == '#' ? Color.white :
                        rows[y][x] == '+' ? new Color(1f, 0.76f, 0.48f, 0.72f) : Color.clear);
            emblem.Apply();
        }

        private void EnsureHud()
        {
            if (backing != null) return;
            EnsureEmblem();
            backing = new Texture2D(48, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < backing.height; y++)
            {
                float vertical = Mathf.Sin(Mathf.PI * y / (backing.height - 1));
                for (int x = 0; x < backing.width; x++)
                {
                    float horizontal = Mathf.SmoothStep(0f, 1f, x / 18f) *
                        Mathf.SmoothStep(0f, 1f, (backing.width - 1 - x) / 4f);
                    backing.SetPixel(x, y, new Color(0.09f, 0.065f, 0.065f, horizontal * vertical * 0.88f));
                }
            }
            backing.Apply();
            totalStyle = new GUIStyle(GUIStyle.none)
            {
                font = UiTheme.HudFont, fontSize = 36, alignment = TextAnchor.MiddleRight
            };
            gainStyle = new GUIStyle(totalStyle) { fontSize = 23 };
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || health.IsDead || health.RespawnProgress < 1f) return;
            EnsureHud();
            var matrix = GUI.matrix;
            var color = GUI.color;
            var depth = GUI.depth;
            GUI.depth = -110;
            float scale = HudScale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float right = Screen.width / scale - 33f;
            float y = Screen.height / scale - HudBottomOffset;
            totalText.text = shownAsh.ToString("N0");
            float width = Mathf.Max(124f, totalStyle.CalcSize(totalText).x + 18f);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(right - width - 65f, y - 7f, width + 82f, 66f), backing);
            GUI.color = Color.Lerp(UiTheme.Gold, WarmIvory, shownAsh < Balance ? 0.72f : 0.22f);
            GUI.DrawTexture(new Rect(right - width - 25f, y + 9f, 27f, 27f), emblem);
            DrawText(new Rect(right - width, y, width, 47f), totalText, totalStyle, GUI.color);
            if (shownAsh < Balance)
            {
                gainText.text = "+" + (Balance - shownAsh).ToString("N0");
                float t = Mathf.Clamp01((countTime - 0.28f) / 0.74f);
                var tint = Color.Lerp(WarmIvory, Ember, t);
                tint.a = 1f - t * 0.56f;
                DrawText(new Rect(right - width, y + 44f - t * 7f, width, 28f), gainText, gainStyle, tint);
            }
            GUI.depth = depth;
            GUI.color = color;
            GUI.matrix = matrix;
        }

        private static void DrawText(Rect rect, GUIContent text, GUIStyle style, Color color)
        {
            GUI.color = Color.white;
            style.normal.textColor = new Color(0.07f, 0.045f, 0.045f, color.a);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 2f, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        private void OnDestroy()
        {
            if (remains != null) Destroy(remains.gameObject);
            if (remainsSprite != null) Destroy(remainsSprite);
            if (emblem != null) Destroy(emblem);
            if (backing != null) Destroy(backing);
        }
    }
}
