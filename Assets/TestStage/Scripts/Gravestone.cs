using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace AshenPaw.TestStage
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class Gravestone : MonoBehaviour
    {
        [SerializeField] private PlayerMovement player;
        [SerializeField] private Sprite seatedPose;
        [SerializeField] private AnimationClip standingClip;
        [SerializeField] private AudioClip ashWhoosh;
        [SerializeField] private AudioClip levelUpFire;
        [SerializeField] private string checkpointId;
        [SerializeField] private string locationName = "Plateau of Ash";
        [SerializeField] private float restOffsetX = 1.45f;
        [SerializeField] private bool startingPoint;

        private static readonly Color32 Ember = new(255, 126, 35, 255);
        private static readonly Color32 HotEmber = new(255, 183, 85, 255);
        private static readonly Color32 Ash = new(174, 154, 145, 195);
        private static readonly Color32 MutedMenuText = new(135, 127, 132, 255);
        private static readonly (LevelUpCard Upgrade, string Title, string Detail)[] Cards =
        {
            (LevelUpCard.Health, "Health", "+20 Max Health"),
            (LevelUpCard.Stamina, "Stamina", "+10 Max Stamina"),
            (LevelUpCard.TwilightPrince, "Twilight Prince", "Special Ability")
        };
        private static Gravestone owner;
        private static int resumeFrame = -1;
        internal static bool BlocksGameplayInput => owner != null || Time.frameCount == resumeFrame;
        internal static PlayerMovement RestingPlayer => owner != null ? owner.player : null;
        internal static Sprite RestPose => owner != null && owner.restApplied ? owner.seatedPose : null;

        internal static bool TryGetCameraFocus(PlayerMovement target, out Vector2 focus)
        {
            focus = default;
            if (owner == null || owner.player != target || !owner.restApplied) return false;
            Vector2 seat = owner.RestPoint;
            focus = new Vector2((owner.transform.position.x + seat.x) * 0.5f + 0.9f, seat.y);
            return true;
        }

        private PlayerHealth health;
        private PlayerVisuals visuals;
        private Camera view;
        private AudioSource restAudio;
        private string checkpointKey;
        private GUIStyle labelStyle;
        private float nextEmber, restStartedAt;
        private bool nearby, canRest, restApplied, stickHeld;
        private const float AshCoverTime = 0.68f;
        private const float AshRevealTime = 1.02f;
        private const float AshFadeTime = 1.42f;
        private const float MenuReadyTime = 1.54f;
        private bool pathsOpen, travelArrived;
        private Gravestone[] paths = Array.Empty<Gravestone>();
        private Gravestone travelDestination;
        private float travelStartedAt = -1f;
        private const float TravelCoveredAt = 2.95f;
        private const float TravelRevealAt = 3.10f;
        private const float TravelDuration = 5.85f;

        internal static float TravelDissolve
        {
            get
            {
                if (owner == null || owner.travelStartedAt < 0f) return 0f;
                float age = Time.unscaledTime - owner.travelStartedAt;
                return Mathf.SmoothStep(0f, 1f, age / 1.75f)
                    * (1f - Mathf.SmoothStep(0f, 1f, (age - (TravelRevealAt + 0.98f)) / 1.40f));
            }
        }

        private const float StandDuration = 0.28f;
        private const float BurnDuration = 3.5f;
        private const float CardBurnTime = 1.95f;
        private const float CardEntryFade = 0.32f;
        private float burnStartedAt = -1f;
        private Vector2 RestPoint => (Vector2)transform.position + Vector2.right * restOffsetX;
        private const float ConfirmDuration = 0.18f;
        private const float DisperseDuration = 0.64f;
        private readonly GUIContent optionContent = new();
        private float confirmedAt = -1f;
        private float standStartedAt = -1f;
        private float cardsOpenedAt = -1f;
        private float deniedAt = -1f;
        private int selection;
        private bool CardsOpen => cardsOpenedAt >= 0f;
        private bool CardsReady => Time.unscaledTime - cardsOpenedAt >= CardEntryFade;
        private readonly float[] cardScales = new float[Cards.Length];

        private void Start()
        {
            if (player == null) return;
            player.TryGetComponent(out health);
            player.TryGetComponent(out visuals);
            view = Camera.main;
            if (ashWhoosh != null || levelUpFire != null)
            {
                restAudio = gameObject.AddComponent<AudioSource>();
                restAudio.playOnAwake = false;
                restAudio.outputAudioMixerGroup = GameAudioSettings.GetGroup(AudioCategory.Sfx);
            }
            checkpointKey = "AshenPaw.Checkpoint." + gameObject.scene.name;
            string saved = PlayerPrefs.GetString(checkpointKey);
            if (saved.Length == 0 ? startingPoint : saved == checkpointId)
                player.SetCheckpoint(RestPoint, placePlayer: true);
        }

        private void Update()
        {
            if (owner == this)
            {
                UpdateRestMenu();
                UpdateEmbers();
                return;
            }

            if (player == null || health == null || health.BlocksActions || PauseMenu.BlocksGameplayInput || BlocksGameplayInput)
            {
                nearby = canRest = false;
                return;
            }

            nearby = ((Vector2)(player.transform.position - transform.position)).sqrMagnitude <= 5.76f;
            canRest = nearby && player.IsGrounded && !player.IsDodging && !player.IsHitStunned;
            UpdateEmbers();

            bool interact = Keyboard.current?.fKey.wasPressedThisFrame == true
                || Gamepad.current?.buttonWest.wasPressedThisFrame == true;
            if (canRest && interact)
                Rest();
        }

        private void Rest()
        {
            PrepareRest();
            if (restAudio != null && ashWhoosh != null) restAudio.PlayOneShot(ashWhoosh, 0.36f);
            player.StopForRest(-1);
            for (int i = 0; i < 18; i++) EmitAsh(true);
        }

        private void PrepareRest()
        {
            owner = this;
            restApplied = pathsOpen = travelArrived = false;
            travelDestination = null;
            travelStartedAt = -1f;
            selection = 0;
            restStartedAt = Time.unscaledTime;
            confirmedAt = standStartedAt = cardsOpenedAt = deniedAt = burnStartedAt = -1f;
            stickHeld = Mathf.Abs(Gamepad.current?.leftStick.y.ReadValue() ?? 0f) >= 0.5f;
        }

        private void OpenPaths()
        {
            paths = Array.FindAll(FindObjectsByType<Gravestone>(), stone =>
                stone != this && stone.isActiveAndEnabled && stone.gameObject.scene == gameObject.scene
                && stone.player == player && !string.IsNullOrEmpty(stone.checkpointId));
            Array.Sort(paths, (a, b) => string.CompareOrdinal(a.locationName, b.locationName));
            selection = 0;
            pathsOpen = true;
        }

        private void ApplyRest()
        {
            player.SetCheckpoint(RestPoint, placePlayer: true);
            if (!string.IsNullOrEmpty(checkpointId))
            {
                PlayerPrefs.SetString(checkpointKey, checkpointId);
                PlayerPrefs.Save();
            }
            health.RefillHealth();
            health.RefillStamina();
            health.ResetStageEnemies();
            restApplied = true;
            for (int i = 0; i < 44; i++) EmitAsh(true);
        }

        private void UpdateRestMenu()
        {
            if (standStartedAt >= 0f)
            {
                if (Time.unscaledTime - standStartedAt >= StandDuration) Close();
                return;
            }
            float age = Time.unscaledTime - restStartedAt;
            if (!restApplied && age >= AshCoverTime) ApplyRest();
            if (age < MenuReadyTime) return;
            if (travelStartedAt >= 0f)
            {
                float travelAge = Time.unscaledTime - travelStartedAt;
                if (!travelArrived && travelAge >= TravelCoveredAt)
                {
                    var destination = travelDestination;
                    float started = travelStartedAt;
                    travelStartedAt = -1f;
                    destination.PrepareRest();
                    destination.restStartedAt = restStartedAt;
                    destination.travelStartedAt = started;
                    destination.travelArrived = true;
                    destination.ApplyRest();
                    return;
                }
                if (travelAge >= TravelDuration)
                {
                    travelStartedAt = -1f;
                    selection = 2;
                    stickHeld = true;
                }
                return;
            }
            if (burnStartedAt >= 0f)
            {
                float burnAge = Time.unscaledTime - burnStartedAt;
                if (burnAge >= BurnDuration)
                {
                    burnStartedAt = cardsOpenedAt = -1f;
                    selection = 0;
                    stickHeld = true;
                }
                else if (burnAge >= 1.65f && burnAge - Time.unscaledDeltaTime < 1.65f)
                {
                    if (Cards[selection].Upgrade == LevelUpCard.TwilightPrince)
                        visuals?.PlayLevelUpInfusion(2f);
                    else
                        visuals?.PlayAshInfusion();
                }
                return;
            }
            if (confirmedAt >= 0f)
            {
                if (Time.unscaledTime - confirmedAt >= ConfirmDuration)
                {
                    confirmedAt = -1f;
                    Select();
                }
                return;
            }

            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            bool back = keyboard?.escapeKey.wasPressedThisFrame == true
                || pad?.buttonEast.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true;
            if (back)
            {
                if (pathsOpen)
                {
                    pathsOpen = false;
                    selection = 2;
                }
                else if (!CardsOpen) BeginStand();
                return;
            }

            Vector2 stick = pad?.leftStick.ReadValue() ?? Vector2.zero;
            float axis = CardsOpen ? stick.x : -stick.y;
            bool stickStep = Mathf.Abs(axis) >= 0.5f && !stickHeld;
            stickHeld = Mathf.Abs(axis) >= 0.5f;
            bool previous = CardsOpen
                ? keyboard?.leftArrowKey.wasPressedThisFrame == true || keyboard?.aKey.wasPressedThisFrame == true
                    || pad?.dpad.left.wasPressedThisFrame == true
                : keyboard?.upArrowKey.wasPressedThisFrame == true || keyboard?.wKey.wasPressedThisFrame == true
                    || pad?.dpad.up.wasPressedThisFrame == true;
            bool next = CardsOpen
                ? keyboard?.rightArrowKey.wasPressedThisFrame == true || keyboard?.dKey.wasPressedThisFrame == true
                    || pad?.dpad.right.wasPressedThisFrame == true
                : keyboard?.downArrowKey.wasPressedThisFrame == true || keyboard?.sKey.wasPressedThisFrame == true
                    || pad?.dpad.down.wasPressedThisFrame == true;
            previous |= stickStep && axis < 0f;
            next |= stickStep && axis > 0f;
            if (pathsOpen && previous != next)
            {
                int count = paths.Length + 1;
                selection = (selection + (previous ? -1 : 1) + count) % count;
            }
            else if ((!CardsOpen || CardsReady) && previous != next)
            {
                int count = CardsOpen ? Cards.Length : 3;
                int step = previous ? -1 : 1;
                selection = (selection + (CardsOpen ? step : -step) + count) % count;
            }
            if (keyboard?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
                Confirm();
        }

        private void Confirm()
        {
            if (CardsOpen && !CardsReady) return;
            if (!CardsOpen && !pathsOpen && selection == 0 && !health.CanLevelUp)
            {
                ShowInsufficientAsh();
                return;
            }
            confirmedAt = Time.unscaledTime;
        }

        private void Select()
        {
            if (CardsOpen)
            {
                bool bought = health.TryLevelUp(Cards[selection].Upgrade);
                if (bought)
                {
                    burnStartedAt = Time.unscaledTime;
                    if (Cards[selection].Upgrade != LevelUpCard.TwilightPrince)
                        health.VitalsHud?.AnimateUpgrade(Cards[selection].Upgrade);
                    if (levelUpFire != null) restAudio.PlayOneShot(levelUpFire, 0.58f);
                }
                else
                {
                    cardsOpenedAt = -1f;
                    selection = 0;
                    stickHeld = true;
                    ShowInsufficientAsh();
                }
            }
            else if (pathsOpen)
            {
                pathsOpen = false;
                if (selection == paths.Length)
                {
                    selection = 2;
                    return;
                }
                travelDestination = paths[selection];
                travelArrived = false;
                travelStartedAt = Time.unscaledTime;
                if (restAudio != null && ashWhoosh != null) restAudio.PlayOneShot(ashWhoosh, 0.42f);
            }
            else if (selection == 2) OpenPaths();
            else if (selection == 1) BeginStand();
            else if (health.CanLevelUp)
            {
                cardsOpenedAt = Time.unscaledTime;
                for (int i = 0; i < cardScales.Length; i++) cardScales[i] = 1f;
                deniedAt = -1f;
                stickHeld = true;
            }
            else ShowInsufficientAsh();
        }

        private void ShowInsufficientAsh()
        {
            deniedAt = Time.unscaledTime;
        }

        private void BeginStand()
        {
            if (standStartedAt >= 0f) return;
            standStartedAt = Time.unscaledTime;
            selection = 1;
            for (int i = 0; i < 9; i++) EmitAsh(false);
        }

        internal static void SampleStandPose(GameObject rig)
        {
            if (owner == null || owner.standStartedAt < 0f || owner.standingClip == null) return;
            float age = Time.unscaledTime - owner.standStartedAt;
            if (age < 0.06f) return;
            float progress = Mathf.Clamp01((age - 0.06f) / (StandDuration - 0.06f));
            owner.standingClip.SampleAnimation(rig, owner.standingClip.length * (1f - progress));
        }

        private void Close()
        {
            if (owner != this) return;
            owner = null;
            resumeFrame = Time.frameCount;
        }

        private void OnDisable()
        {
            Close();
            standStartedAt = -1f;
        }

        private void UpdateEmbers()
        {
            if (Time.time < nextEmber) return;
            nextEmber = Time.time + (nearby ? 0.105f : 0.27f);
            EmitAsh(false);
        }

        private void EmitAsh(bool burst)
        {
            float candle = Random.value < 0.5f ? -0.49f : 0.49f;
            Vector2 origin = (Vector2)transform.position + new Vector2(candle + Random.Range(-0.15f, 0.15f), Random.Range(0.39f, 0.72f));
            Vector2 delta = new Vector2(Random.Range(-0.30f, 0.30f), Random.Range(0.43f, 0.77f));
            if (burst) delta *= Random.Range(2f, 4f);
            Color color = Random.value < (burst ? 0.34f : 0.16f) ? (Color)Ash : Random.ColorHSV(0.064f, 0.105f, 0.5f, 0.77f, 0.95f, 1f);
            if (!burst && Random.value < 0.25f) color = HotEmber;
            visuals?.EmitCurrencyAsh(origin, delta, color, Random.Range(0.056f, burst ? 0.145f : 0.100f),
                Random.Range(0.73f, burst ? 2.1f : 1.5f));
        }

        private void OnGUI()
        {
            bool dispersing = owner == null && standStartedAt >= 0f
                && Time.unscaledTime - standStartedAt < DisperseDuration && !PauseMenu.IsPaused;
            if (owner == this || dispersing)
            {
                DrawRestMenu();
                return;
            }
            if (Event.current.type != EventType.Repaint || !canRest || view == null || BlocksGameplayInput || PauseMenu.BlocksGameplayInput)
                return;

            Vector3 point = view.WorldToScreenPoint(transform.position + Vector3.up * 3f);
            if (point.z <= 0f || point.x < 0f || point.x > Screen.width) return;
            float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 3f);
            float width = 86f * scale;
            float height = 32f * scale;
            float x = Mathf.Clamp(point.x - width * 0.5f, 0f, Mathf.Max(0f, Screen.width - width));
            float y = Mathf.Clamp(Screen.height - point.y - height, 0f, Mathf.Max(0f, Screen.height - height));
            var rect = new Rect(x, y, width, height);
            Fill(rect, new Color(0.09f, 0.07f, 0.08f, 0.86f));
            Label(rect, "Rest", Mathf.RoundToInt(21f * scale), UiTheme.Gold, UiTheme.MenuFont);

        }

        private void DrawRestMenu()
        {
            float age = Time.unscaledTime - restStartedAt;
            float formAge = age - (MenuReadyTime - 0.09f);
            float exitAge = standStartedAt < 0f ? -1f : Time.unscaledTime - standStartedAt;
            int depth = GUI.depth;
            GUI.depth = -90;
            if (exitAge < 0f) DrawRestEmbers(age);
            if (travelStartedAt >= 0f)
                DrawAshenTravel(Time.unscaledTime - travelStartedAt);
            else if (CardsOpen)
                DrawLevelUpCards();
            else if (formAge >= 0f)
            {
                float denial = deniedAt < 0f ? 0f : 1f - Mathf.Clamp01((Time.unscaledTime - deniedAt) / 0.55f);
                if (denial > 0f)
                    Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.06f, 0.035f, 0.035f, denial * 0.40f));

                var oldMatrix = GUI.matrix;
                float scale = Mathf.Min(Screen.width / 650f, Screen.height / 690f);
                Vector2 origin = new Vector2(Screen.width * 0.15f, Screen.height * 0.58f);
                GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
                bool acceptsInput = age >= MenuReadyTime && exitAge < 0f && confirmedAt < 0f;
                if (pathsOpen)
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        if (Option(62f * i, paths[i].locationName, i, formAge, exitAge, acceptsInput && confirmedAt < 0f))
                            Confirm();
                    }
                    if (Option(62f * paths.Length, "Cancel", paths.Length, formAge, exitAge, acceptsInput && confirmedAt < 0f))
                        Confirm();
                }
                else
                {
                    if (Option(0f, "Kindle Strength", 0, formAge, exitAge, acceptsInput,
                        cost: $"{health.LevelUpCost:N0} Ash", costGlow: denial))
                    {
                        selection = 0;
                        Confirm();
                    }
                    if (Option(62f, "Ashen Paths", 2, formAge, exitAge, acceptsInput && confirmedAt < 0f))
                    {
                        selection = 2;
                        Confirm();
                    }
                    if (Option(124f, "Leave", 1, formAge, exitAge, acceptsInput && confirmedAt < 0f))
                    {
                        selection = 1;
                        Confirm();
                    }
                }
                GUI.matrix = oldMatrix;
            }
            GUI.depth = depth;
        }

        private void DrawAshenTravel(float age)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = -120;
            float cover = Mathf.SmoothStep(0f, 1f, (age - (TravelCoveredAt - 0.48f)) / 0.48f)
                * (1f - Mathf.SmoothStep(0f, 1f, (age - TravelRevealAt) / 0.66f));
            if (view != null && cover < 1f)
            {
                bool arriving = age >= TravelCoveredAt;
                Vector3 world = view.WorldToScreenPoint((Vector3)RestPoint + Vector3.up * 0.6f);
                Vector2 wolf = new Vector2(world.x, Screen.height - world.y);
                float unit = Screen.height / 720f;
                float streamAge = arriving ? age - TravelRevealAt : age;
                float flightTime = arriving ? 1.35f : 1.48f;
                float emissionTime = arriving ? 1.10f : 1.37f;
                for (int i = 0; i < 145; i++)
                {
                    float seed = i * 19f + (arriving ? 97f : 0f);
                    float spacing = i / 144f;
                    float pulse = Mathf.Sin(spacing * Mathf.PI * 4f) * 0.022f;
                    float launchAt = (spacing + pulse + AshVariation(seed + 1f) * 0.004f) * emissionTime;
                    float duration = flightTime * Mathf.Lerp(0.975f, 1.025f, AshVariation(seed + 2f));
                    float progress = (streamAge - launchAt) / duration;
                    if (progress <= 0f || progress >= 1f) continue;
                    float path = arriving ? 1f - progress : progress;
                    float rise = wolf.y + 104f * unit;
                    float arc = Mathf.Sin(path * Mathf.PI);
                    float gust = Mathf.Sin(path * 8f - streamAge * 0.85f) * 58f;
                    gust += Mathf.Sin(path * 15f - streamAge * 2.1f) * 9f;
                    float scatter = Mathf.Lerp(-18f, 18f, AshVariation(seed + 4f));
                    Vector2 point = wolf + new Vector2((gust + scatter) * arc * unit, -rise * path * path);
                    float angle = AshVariation(seed + 6f) * 2f * Mathf.PI + path * 1.1f;
                    float nearWolf = 1f - Mathf.SmoothStep(0f, 1f, (path - 0.22f) / 0.38f);
                    float fan = Mathf.Lerp(0.23f, 1f, Mathf.SmoothStep(0f, 1f, path / 0.20f)) * nearWolf;
                    float radius = Mathf.Lerp(32f, 71f, AshVariation(seed + 7f));
                    point += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.56f) * (radius * fan * unit);
                    Color color = i % 10 == 0 ? (Color)HotEmber : Ash;
                    color.a *= 0.68f * Mathf.SmoothStep(0f, 1f, progress / 0.10f) * (1f - Mathf.SmoothStep(0f, 1f, (progress - 0.88f) / 0.12f));
                    float size = 2.8f * unit;
                    Fill(new Rect(point.x - size * 0.5f, point.y - size * 0.5f, size, size), color);
                }
            }
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, cover));
        }

        private void DrawLevelUpCards()
        {
            const float width = 212f;
            const float height = 242f;
            const float gap = 24f;
            float age = Time.unscaledTime - cardsOpenedAt;
            float appear = Mathf.SmoothStep(0f, 1f, age / 0.25f);
            float burn = burnStartedAt < 0f ? -1f : Time.unscaledTime - burnStartedAt;
            float shade = 1f - Mathf.SmoothStep(0f, 1f, (burn - 1f) / 1.8f);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.04f, 0.025f, 0.023f, 0.54f * appear * shade));

            var oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            float scale = Mathf.Min(Screen.width / 750f, Screen.height / 540f);
            float settle = Mathf.SmoothStep(0f, 1f, burn / 0.28f);
            float totalWidth = (Cards.Length - 1) * gap;
            for (int i = 0; i < Cards.Length; i++)
            {
                if (burn < 0f && Event.current.type == EventType.Repaint)
                    cardScales[i] = Mathf.MoveTowards(cardScales[i], selection == i ? 1.07f : 0.97f, Time.unscaledDeltaTime * 1.4f);
                totalWidth += width * Mathf.Lerp(cardScales[i], 1f, settle);
            }
            float left = 0f;
            Vector2 origin = new Vector2((Screen.width - totalWidth * scale) * 0.5f,
                Screen.height * 0.5f - (height * 0.5f - 10f * (1f - appear)) * scale);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
            var cardsMatrix = GUI.matrix;
            if (burn < 0f && Event.current.type == EventType.Repaint)
            {
                for (int i = 0; i < Cards.Length; i++)
                {
                    float opacity = Mathf.SmoothStep(0f, 1f, age / CardEntryFade);
                    float zoom = cardScales[i];
                    float displayedWidth = width * zoom;
                    var rect = new Rect(left + (displayedWidth - width) * 0.5f, 0, width, height);
                    left += displayedWidth + gap;
                    if (age < 0f) continue;
                    GUI.matrix = cardsMatrix * Matrix4x4.TRS(rect.center, Quaternion.identity, new Vector3(zoom, zoom, 1f))
                        * Matrix4x4.Translate(-rect.center + Vector2.up * (15f * (1f - opacity)));
                    DrawCardRimAsh(rect, age, opacity, i, selection == i);
                }
                GUI.matrix = cardsMatrix;
                left = 0f;
            }
            GUI.color *= new Color(1f, 1f, 1f, appear);
            bool acceptsInput = confirmedAt < 0f && burn < 0f && CardsReady;
            for (int i = 0; i < Cards.Length; i++)
            {
                GUI.matrix = cardsMatrix;
                var card = Cards[i];
                float cardOpacity = Mathf.SmoothStep(0f, 1f, age / CardEntryFade);
                float zoom = Mathf.Lerp(cardScales[i], 1f, settle);
                float displayedWidth = width * zoom;
                var rect = new Rect(left + (displayedWidth - width) * 0.5f, 0, width, height);
                if (acceptsInput)
                    SelectOnHover(new Rect(left, (height - height * zoom) * 0.5f, displayedWidth, height * zoom), i);
                left += displayedWidth + gap;
                bool selected = selection == i;
                GUI.matrix = cardsMatrix * Matrix4x4.TRS(rect.center, Quaternion.identity, new Vector3(zoom, zoom, 1f))
                    * Matrix4x4.Translate(-rect.center + Vector2.up * (15f * (1f - cardOpacity)));
                float flash = selected && confirmedAt >= 0f
                    ? 1f - Mathf.Clamp01((Time.unscaledTime - confirmedAt) / ConfirmDuration)
                    : 0f;
                Color rim = Color.Lerp(selected ? UiTheme.Gold : UiTheme.Muted, Color.white, flash);
                bool broken = !selected && burn >= 0.28f;
                if (broken)
                {
                    GUI.color = oldColor;
                    if (Event.current.type == EventType.Repaint) DrawBrokenCard(rect, burn - 0.28f, card.Title, card.Detail);
                    continue;
                }
                else
                {
                    float consumed = selected ? CardBurnProgress(burn) : 0f;
                    if (consumed >= 1f) continue;
                    if (burn >= 0f && !selected)
                        rect.x += Mathf.Sin(burn * 94f) * 4f * Mathf.Clamp01(burn / 0.16f);
                    var face = new Rect(rect.position + rect.size * (consumed * 0.5f), rect.size * (1f - consumed));
                    GUI.color = oldColor * new Color(1f, 1f, 1f, cardOpacity * (1f - consumed));
                    Fill(face, rim);
                    Fill(new Rect(face.x + 2f, face.y + 2f, Mathf.Max(0f, face.width - 4f), Mathf.Max(0f, face.height - 4f)),
                        selected ? (Color)new Color32(43, 30, 30, 255) : UiTheme.Surface);
    
                    if (burn >= 0f && selected)
                    {
                        if (Event.current.type == EventType.Repaint)
                        {
                            float inkRemaining = 1f - Mathf.SmoothStep(0f, 1f, (consumed - 0.12f) / 0.32f);
                            if (inkRemaining <= 0f) continue;
                            GUI.color *= new Color(1f, 1f, 1f, inkRemaining);
                            Vector2 a = face.min;
                            Vector2 b = new Vector2(face.xMax, face.yMin);
                            Vector2 d = new Vector2(face.xMin, face.yMax);
                            Vector2 e = face.max;
                            DrawBurningLetters(rect, card.Title, card.Detail, a, b, e);
                            DrawBurningLetters(rect, card.Title, card.Detail, a, e, d);
                        }
                        continue;
                    }

                    var cardMatrix = GUI.matrix;
                    GUI.matrix = cardMatrix * Matrix4x4.TRS(rect.center,
                        Quaternion.Euler(0f, 0f, -45f), Vector3.one);
                    Label(new Rect(-155f, -25f, 310f, 50f), "PLACEHOLDER", 36,
                        new Color(0.90f, 0.72f, 0.64f, 0.16f), UiTheme.HudFont);
                    GUI.matrix = cardMatrix;
                }

                Label(new Rect(rect.x + 6f, 37f, width - 12f, 58f), card.Title, 33,
                    selected ? (Color)HotEmber : UiTheme.Ivory, UiTheme.RestMenuFont);
                Label(new Rect(rect.x + 8f, 183f, width - 16f, 29f), card.Detail, 17,
                    UiTheme.Ivory, UiTheme.MenuFont);
                if (burn >= 0f && !selected && !broken && Event.current.type == EventType.Repaint) DrawCardCrack(rect, burn);
                if (burn < 0f && age >= 0f && Event.current.type == EventType.Repaint)
                {
                    GUI.color = oldColor;
                    DrawCardRimTrace(rect, age, selected);
                }
                if (acceptsInput && confirmedAt < 0f && GUI.Button(rect, GUIContent.none, GUIStyle.none))
                {
                    selection = i;
                    Confirm();
                }
            }
            GUI.matrix = cardsMatrix;
            GUI.color = oldColor;
            if (burn >= 0f && Event.current.type == EventType.Repaint && view != null)
            {
                Vector3 wolf = view.WorldToScreenPoint((Vector3)RestPoint + Vector3.up * 0.65f);
                Vector2 destination = (new Vector2(wolf.x, Screen.height - wolf.y) - origin) / scale;
                bool ability = Cards[selection].Upgrade == LevelUpCard.TwilightPrince;
                if (!ability && health.VitalsHud != null && health.VitalsHud.TryGetUpgradeBar(out Rect bar))
                {
                    destination = (new Vector2(bar.xMax, bar.center.y) - origin) / scale;
                    float catchGlow = Mathf.SmoothStep(0f, 1f, (burn - 1.1f) / 0.45f)
                        * (1f - Mathf.SmoothStep(0f, 1f, (burn - 2.7f) / 0.78f));
                    if (bar.width > 0f)
                    {
                        Vector2 start = (bar.position - origin) / scale;
                        Fill(new Rect(start, bar.size / scale), new Color(1f, 0.55f, 0.17f, catchGlow * 0.30f));
                    }
                }
                left = 0f;
                for (int i = 0; i < Cards.Length; i++)
                {
                    float displayedWidth = width * Mathf.Lerp(cardScales[i], 1f, settle);
                    DrawCardBurn(left + (displayedWidth - width) * 0.5f, width, height, destination, burn, selection == i, ability);
                    left += displayedWidth + gap;
                }
            }
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private static void DrawCardCrack(Rect rect, float age)
        {
            var matrix = GUI.matrix;
            Vector2 fracture = rect.center + new Vector2(-21f, 28f);
            float reach = Mathf.Clamp01(age / 0.19f);
            for (int corner = 0; corner < ShardEdges.Length; corner++)
            {
                Vector2 end = rect.position + Vector2.Scale(rect.size, ShardEdges[corner]);
                Vector2 axis = end - fracture;
                Vector2 normal = Vector2.Perpendicular(axis.normalized);
                Vector2 point = fracture;
                for (int step = 1; step <= 5; step++)
                {
                    float t = Mathf.Min(reach, step / 5f);
                    Vector2 next = fracture + axis * t
                        + normal * (AshVariation(corner * 23f + step) - 0.5f) * 29f * Mathf.Sin(t * Mathf.PI);
                    Vector2 segment = next - point;
                    float angle = Mathf.Atan2(segment.y, segment.x) * Mathf.Rad2Deg;
                    GUI.matrix = matrix * Matrix4x4.TRS(point, Quaternion.Euler(0f, 0f, angle), Vector3.one);
                    Fill(new Rect(0f, -1.5f, segment.magnitude, 3f), new Color(0.06f, 0.04f, 0.05f, 0.95f));
                    point = next;
                    if (t >= reach) break;
                }
            }
            GUI.matrix = matrix;
        }

        private static readonly Vector2[] ShardEdges =
        {
            new(0f, 0f), new(0.19f, 0f), new(0.64f, 0f),
            new(1f, 0f), new(1f, 0.39f), new(1f, 1f),
            new(0.26f, 1f), new(0f, 1f), new(0f, 0.67f)
        };

        private readonly Texture2D[] shardMasks = new Texture2D[ShardEdges.Length];

        private Texture2D GetShardMask(int index, Rect rect, Vector2 a, Vector2 b, Vector2 fracture)
        {
            if (shardMasks[index] != null) return shardMasks[index];
            const int width = 128;
            const int height = 146;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 point = rect.position + Vector2.Scale(rect.size,
                        new Vector2((x + 0.5f) / width, 1f - (y + 0.5f) / height));
                    pixels[y * width + x] = new Color32(255, 255, 255, InsideShard(point, a, b, fracture) ? (byte)255 : (byte)0);
                }
            }

            var mask = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Card shard mask",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            mask.SetPixels32(pixels);
            mask.Apply(false, true);
            return shardMasks[index] = mask;
        }

        private void OnDestroy()
        {
            foreach (var mask in shardMasks)
                if (mask != null) Destroy(mask);
        }

        private static bool InsideShard(Vector2 point, Vector2 a, Vector2 b, Vector2 fracture)
            => Vector2.Dot(Vector2.Perpendicular(b - a), point - a) >= 0f
                && Vector2.Dot(Vector2.Perpendicular(fracture - b), point - b) >= 0f
                && Vector2.Dot(Vector2.Perpendicular(a - fracture), point - fracture) >= 0f;

        private void DrawBrokenCard(Rect rect, float age, string title, string detail)
        {
            Vector2 fracture = rect.center + new Vector2(-21f, 28f);
            var matrix = GUI.matrix;
            for (int i = 0; i < ShardEdges.Length; i++)
            {
                float seed = i * 31f;
                float time = Mathf.Max(0f, age - AshVariation(seed + 11f) * 0.17f);
                float fade = 1f - Mathf.SmoothStep(0f, 1f,
                    (time - 0.12f) / Mathf.Lerp(0.63f, 0.98f, AshVariation(seed + 12f)));
                if (fade <= 0f) continue;

                Vector2 a = rect.position + Vector2.Scale(rect.size, ShardEdges[i]);
                Vector2 b = rect.position + Vector2.Scale(rect.size, ShardEdges[(i + 1) % ShardEdges.Length]);
                Vector2 center = (a + b) * 0.5f;
                Vector2 outward = (center - fracture).normalized;
                Vector2 offset = outward * Mathf.Lerp(24f, 92f, AshVariation(seed + 13f)) * time
                    + new Vector2(0f, Mathf.Lerp(105f, 230f, AshVariation(seed + 14f)) * time * time);
                float spin = Mathf.Lerp(-115f, 105f, AshVariation(seed + 15f)) * time;
                float shrink = Mathf.SmoothStep(0.88f, 0.50f, time / 0.20f);
                Vector2 pivot = (a + b + fracture) / 3f;
                var shardMatrix = matrix * Matrix4x4.TRS(pivot + offset, Quaternion.Euler(0f, 0f, spin),
                    new Vector3(shrink, shrink, 1f)) * Matrix4x4.Translate(-pivot);
                GUI.matrix = shardMatrix;
                Color previous = GUI.color;
                Color surface = Color.Lerp(UiTheme.Surface, new Color32(52, 44, 49, 255), AshVariation(seed + 16f) * 0.45f);
                surface.a = fade;
                GUI.color = previous * surface;
                GUI.DrawTexture(rect, GetShardMask(i, rect, a, b, fracture));
                GUI.color = previous;
                Color ink = UiTheme.Ivory;
                ink.a = fade;
                DrawShardText(title, new Vector2(rect.center.x, rect.y + 66f), 33, UiTheme.RestMenuFont, ink, a, b, fracture);
                DrawShardText(detail, new Vector2(rect.center.x, rect.y + 197.5f), 17, UiTheme.MenuFont, ink, a, b, fracture);
                DrawShardText("PLACEHOLDER", rect.center, 36, UiTheme.HudFont,
                    new Color(0.90f, 0.72f, 0.64f, fade * 0.16f), a, b, fracture, -45f);
            }
            GUI.matrix = matrix;
        }

        private void DrawBurningLetters(Rect rect, string title, string detail, Vector2 a, Vector2 b, Vector2 c)
        {
            DrawShardText(title, new Vector2(rect.center.x, rect.y + 66f), 33, UiTheme.RestMenuFont, HotEmber, a, b, c);
            DrawShardText(detail, new Vector2(rect.center.x, rect.y + 197.5f), 17, UiTheme.MenuFont, UiTheme.Ivory, a, b, c);
            DrawShardText("PLACEHOLDER", rect.center, 36, UiTheme.HudFont,
                new Color(0.9f, 0.72f, 0.64f, 0.16f), a, b, c, -45f);
        }

        private void DrawShardText(string text, Vector2 center, int size, Font font, Color ink,
            Vector2 a, Vector2 b, Vector2 fracture, float angle = 0f)
        {
            if (font == null) return;
            font.RequestCharactersInTexture(text, size);
            float width = 0f;
            foreach (char character in text)
                if (font.GetCharacterInfo(character, out CharacterInfo glyph, size)) width += glyph.advance;

            Quaternion rotation = Quaternion.Euler(0f, 0f, angle);
            float x = -width * 0.5f;
            var matrix = GUI.matrix;
            SetLabel(size, ink, font, TextAnchor.MiddleCenter);
            for (int i = 0; i < text.Length; i++)
            {
                if (!font.GetCharacterInfo(text[i], out CharacterInfo glyph, size)) continue;
                float advance = glyph.advance;
                Vector2 point = center + (Vector2)(rotation * new Vector2(x + advance * 0.5f, 0f));
                x += advance;
                if (text[i] == ' ' || !InsideShard(point, a, b, fracture)) continue;

                GUI.matrix = matrix * Matrix4x4.TRS(point, rotation, Vector3.one);
                optionContent.text = text.Substring(i, 1);
                GUI.Label(new Rect(-advance * 0.5f, -size, advance, size * 2f), optionContent, labelStyle);
            }
            GUI.matrix = matrix;
        }

        private static void DrawCardRimAsh(Rect rect, float age, float reveal, int card, bool selected)
        {
            float entry = 1f - reveal;
            for (int i = 0; i < 64; i++)
            {
                float seed = i * 19f + card * 293f;
                int side = i % 4;
                float phase = Mathf.Repeat(age * Mathf.Lerp(0.65f, 1.15f, AshVariation(seed)) + AshVariation(seed + 1f), 1f);
                float across = (i / 4 + AshVariation(seed + 2f)) / 16f;
                Vector2 edge = CardEdge(rect.x, rect.width, rect.height, side, across, 0f) + Vector2.up * rect.y;
                Vector2 normal = (edge - rect.center).normalized;
                float drift = Mathf.Lerp(15f, 43f, AshVariation(seed + 3f)) * entry + 4f * phase;
                Vector2 point = edge + normal * drift + new Vector2((AshVariation(seed + 4f) - 0.5f) * 5f, -9f) * phase * reveal;
                bool ember = selected && i % 3 == 0;
                Color ink = ember ? (Color)HotEmber : Ash;
                ink.a *= Mathf.Sin(phase * Mathf.PI) * Mathf.Lerp(0.82f, ember ? 0.69f : 0.38f, reveal)
                    * Mathf.SmoothStep(0f, 1f, age / 0.07f);
                float size = ember ? 2.8f : 1.5f + AshVariation(seed + 5f) * 0.9f;
                if (ember)
                    Fill(new Rect(point.x - 2f, point.y - 2f, size + 4f, size + 4f), new Color(1f, 0.32f, 0.09f, ink.a * 0.25f));
                Fill(new Rect(point.x, point.y, size, size), ink);
            }

        }

        private static void DrawCardRimTrace(Rect rect, float age, bool selected)
        {
            float trace = Mathf.Clamp01(age / CardEntryFade);
            if (trace >= 1f) return;
            Color rim = selected ? (Color)HotEmber : UiTheme.Ivory;
            rim.a = Mathf.Sin(trace * Mathf.PI) * (selected ? 0.85f : 0.52f);
            Fill(new Rect(rect.x, rect.y, rect.width * trace, 2f), rim);
            Fill(new Rect(rect.xMax - 2f, rect.y, 2f, rect.height * trace), rim);
            Fill(new Rect(rect.xMax - rect.width * trace, rect.yMax - 2f, rect.width * trace, 2f), rim);
            Fill(new Rect(rect.x, rect.yMax - rect.height * trace, 2f, rect.height * trace), rim);
        }

        private static Vector2 CardEdge(float x, float width, float height, int side, float across, float inset)
        {
            Vector2 point = side switch
            {
                0 => new Vector2(width * across, 0f),
                1 => new Vector2(width, height * across),
                2 => new Vector2(width * across, height),
                _ => new Vector2(0f, height * across)
            };
            return Vector2.Lerp(point, new Vector2(width, height) * 0.5f, inset) + Vector2.right * x;
        }

        private static float CardBurnProgress(float age)
        {
            float t = Mathf.Clamp01(age / CardBurnTime);
            return t * t;
        }

        private static void DrawCardBurn(float x, float width, float height, Vector2 target, float age, bool chosen, bool ability)
        {
            float duration = chosen ? CardBurnTime : 1.15f;
            if (chosen && age < duration)
            {
                float inset = CardBurnProgress(age);
                float flare = Mathf.SmoothStep(0f, 1f, age / 0.18f) * (1f - inset);
                for (int i = 0; i < 48; i++)
                {
                    float seed = i * 19f;
                    float flicker = 0.5f + 0.5f * Mathf.Sin(age * (15f + AshVariation(seed) * 15f) + i * 3f);
                    Vector2 tip = CardEdge(x, width, height, i % 4, AshVariation(seed + 1f), inset);
                    float length = (7f + 21f * flicker) * flare;
                    float size = 4f + 6f * AshVariation(seed + 2f);
                    for (int band = 0; band < 4; band++)
                    {
                        float taper = 1f - band * 0.21f;
                        Color flame = ability ? Color.Lerp(new Color32(177, 115, 224, 255), new Color32(36, 20, 52, 255), band / 3f)
                            : Color.Lerp(HotEmber, Ember, band / 3f);
                        flame.a = flare * (0.68f - band * 0.11f);
                        Fill(new Rect(tip.x - size * taper * 0.5f + band * flicker, tip.y - length * (band + 1) / 4f,
                            size * taper, length / 4f + 1f), flame);
                    }
                }
            }

            int count = chosen ? 94 : 36;
            for (int i = 0; i < count; i++)
            {
                float seed = i * 19f + x;
                float start = AshVariation(seed) * duration;
                float t = (age - start) / (chosen ? Mathf.Lerp(0.74f, 1.49f, AshVariation(seed + 5f)) : 0.9f);
                if (t <= 0f || t >= 1f) continue;
                float side = AshVariation(seed + 1f) * 2f - 1f;
                Vector2 point = chosen
                    ? CardEdge(x, width, height, i % 4, AshVariation(seed + 2f), CardBurnProgress(start))
                    : new Vector2(x + width * AshVariation(seed + 2f), height * 0.5f);
                if (chosen && ability)
                    point = Vector2.Lerp(point, target, t * t) + Vector2.right * side * 24f * Mathf.Sin(t * Mathf.PI);
                else if (chosen)
                {
                    float lift = 42f + 55f * AshVariation(seed + 3f);
                    Vector2 apex = new Vector2(Mathf.Lerp(point.x, target.x, 0.7f) + side * 115f, Mathf.Min(point.y, target.y) - lift);
                    float up = Mathf.Clamp01(t / 0.43f);
                    float down = Mathf.Clamp01((t - 0.43f) / 0.57f);
                    point = t < 0.43f
                        ? Vector2.Lerp(point, apex, 1f - (1f - up) * (1f - up))
                        : Vector2.Lerp(apex, target, down * down);
                }
                else
                    point += new Vector2(side * 100f * t, 122f * t * t - 20f * t);
                Color ink = chosen ? (Color)(i % 3 == 0 ? HotEmber : Ember) : Ash;
                if (chosen && ability) ink = i % 3 == 0 ? new Color32(157, 90, 211, 255) : new Color32(45, 28, 62, 255);
                ink.a *= Mathf.Sin(t * Mathf.PI) * (chosen ? 0.83f : 1f);
                float size = chosen ? 2f + AshVariation(seed + 4f) * 3f : 2f;
                if (chosen && i % 3 == 0)
                    Fill(new Rect(point.x - 2f, point.y - 2f, size + 4f, size + 4f),
                        ability ? new Color(0.55f, 0.29f, 0.73f, ink.a * 0.28f) : new Color(1f, 0.27f, 0.04f, ink.a * 0.28f));
                Fill(new Rect(point.x, point.y, size, size), ink);
            }
        }

        private void DrawRestEmbers(float age)
        {
            if (Event.current.type != EventType.Repaint || age >= AshRevealTime + AshFadeTime) return;
            float cover = Mathf.SmoothStep(0f, 1f, age / (AshCoverTime - 0.09f))
                * (1f - Mathf.SmoothStep(0f, 1f, (age - AshRevealTime) / AshFadeTime));
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.10f, 0.068f, 0.064f, cover));

            float pixelScale = Mathf.Max(0.75f, Screen.height / 850f);
            for (int i = 0; i < 104; i++)
            {
                bool glowing = i % 3 == 0;
                float lifetime = 1.51f + (i * 17 % 31) * 0.013f;
                float life = (age - (i * 41 % 73) * 0.0075f) / lifetime;
                if (life <= 0f || life >= 1f) continue;

                float x = ((i * 53 % 107) / 107f + life * 0.12f
                    + Mathf.Sin(i * 2.8f + life * 4f) * 0.035f) * Screen.width;
                float y = ((i * 37 % 103) / 103f + 0.13f - life * (glowing ? 0.40f : 0.23f)) * Screen.height;
                float size = (glowing ? 2f + i % 4 : 1.5f + i % 3) * pixelScale;
                float alpha = Mathf.Sin(life * Mathf.PI) * (glowing ? 0.96f : 0.58f);
                Color color = glowing ? (Color)(i % 5 == 0 ? HotEmber : Ember) : Ash;
                if (glowing)
                    Fill(new Rect(x - size, y - size, 3f * size, 3f * size), new Color(1f, 0.35f, 0.10f, alpha * 0.13f));
                color.a = alpha;
                Fill(new Rect(x, y, size, size * (glowing ? 1.4f : 0.72f)), color);
            }
        }

        private void SelectOnHover(Rect rect, int index)
        {
            if (Event.current.type == EventType.Repaint &&
                Mouse.current?.delta.ReadValue().sqrMagnitude > 0f && rect.Contains(Event.current.mousePosition))
                selection = index;
        }

        private bool Option(float y, string text, int index, float formAge, float exitAge, bool clickable,
            bool locked = false, string cost = null, float costGlow = 0f)
        {
            float time = Time.unscaledTime;
            var row = new Rect(Mathf.Sin(time * 1.3f + y) * 1.4f, y + Mathf.Sin(time * 1.7f + y) * 1.8f, 256, 54);
            if (clickable) SelectOnHover(row, index);
            bool selected = selection == index;
            float forming = Mathf.SmoothStep(0f, 1f, formAge / 0.48f);
            float dispersing = Mathf.Clamp01(exitAge / DisperseDuration);
            float opacity = forming * (1f - Mathf.SmoothStep(0f, 1f, dispersing * 2.4f));
            float flashAge = confirmedAt >= 0f ? time - confirmedAt : exitAge < 0f ? -1f : ConfirmDuration + exitAge;
            float flash = selected && flashAge >= 0f ? 1f - Mathf.Clamp01(flashAge / 0.28f) : 0f;
            float flicker = 0.5f + 0.5f * Mathf.Sin(time * 4f + y);
            Color ink = locked ? (Color)MutedMenuText : UiTheme.Ivory;
            const int size = 44;
            optionContent.text = text;

            Color oldColor = GUI.color;
            GUI.color *= new Color(1f, 1f, 1f, opacity);
            RestShadow(row, text, size, UiTheme.RestMenuFont);
            if (selected)
            {
                Color halo = Ember;
                halo.a = 0.23f + 0.10f * flicker + 0.36f * flash;
                var edge = row;
                edge.position += new Vector2(-1f, -1.5f);
                Label(edge, text, size, halo, UiTheme.RestMenuFont, TextAnchor.MiddleLeft);
                edge.position += new Vector2(2.5f, 3f);
                Label(edge, text, size, halo, UiTheme.RestMenuFont, TextAnchor.MiddleLeft);
                ink = Color.Lerp(Color.Lerp(Ember, HotEmber, 0.58f + 0.20f * flicker),
                    new Color32(255, 246, 221, 255), flash);
            }
            SetLabel(size, ink, UiTheme.RestMenuFont, TextAnchor.MiddleLeft);
            bool pressed = false;
            if (clickable) pressed = GUI.Button(row, optionContent, labelStyle);
            else GUI.Label(row, optionContent, labelStyle);
            float labelWidth = labelStyle.CalcSize(optionContent).x;
            if (cost != null)
            {
                var price = new Rect(row.x + labelWidth + 18f, row.y, 160f, row.height);
                const int priceSize = 18;
                bool affordable = health.CanLevelUp;
                Color priceColor = affordable ? new Color32(230, 101, 68, 255) : MutedMenuText;
                RestShadow(price, cost, priceSize, UiTheme.MenuFont);
                if (costGlow > 0f)
                {
                    Color halo = priceColor;
                    halo.a = costGlow * 0.55f;
                    var edge = price;
                    edge.position += new Vector2(-1.5f, -1f);
                    Label(edge, cost, priceSize, halo, UiTheme.MenuFont, TextAnchor.MiddleLeft);
                    edge.position += new Vector2(3f, 2f);
                    Label(edge, cost, priceSize, halo, UiTheme.MenuFont, TextAnchor.MiddleLeft);
                }
                Label(price, cost, priceSize, Color.Lerp(priceColor, UiTheme.Ivory, costGlow),
                    UiTheme.MenuFont, TextAnchor.MiddleLeft);
            }
            GUI.color = oldColor;
            if (!locked && Event.current.type == EventType.Repaint)
            {
                bool highlighted = selected || (clickable && row.Contains(Event.current.mousePosition));
                DrawMenuAsh(row, labelWidth, formAge, forming, dispersing, highlighted, flash);
            }
            return pressed;
        }

        private static void DrawMenuAsh(Rect row, float width, float age, float forming, float dispersing,
            bool highlighted, float flash)
        {
            for (int i = 0; i < 20; i++)
            {
                float seed = i * 19f + Mathf.Round(row.center.y / 62f) * 331f + Mathf.Round(row.x / 100f) * 97f;
                float clock = (age - dispersing * DisperseDuration) * Mathf.Lerp(0.52f, 1.16f, AshVariation(seed))
                    + AshVariation(seed + 1f);
                float life = Mathf.Repeat(clock, 1f);
                seed += Mathf.Floor(clock) * 83f;
                float phase = AshVariation(seed + 2f);
                float drift = Mathf.Lerp(-27f, 27f, AshVariation(seed + 3f));
                float height = AshVariation(seed + 4f);
                float x = row.x + width * phase;
                float y = row.center.y + Mathf.Lerp(-8f, 8f, AshVariation(seed + 5f));
                bool ember = highlighted && i % 4 == 0;
                float alpha;
                if (dispersing > 0f)
                {
                    float delay = AshVariation(seed + 6f) * 0.16f;
                    float progress = Mathf.Clamp01((dispersing - delay) / Mathf.Lerp(0.65f, 0.84f, height));
                    float spread = Mathf.SmoothStep(0f, 1f, progress);
                    x += (drift * 2.2f - 10f) * spread;
                    y -= Mathf.Lerp(13f, 52f, height) * spread;
                    alpha = (1f - progress) * (1f - progress);
                }
                else
                {
                    float sway = Mathf.Sin(life * Mathf.PI) * Mathf.Lerp(-8f, 8f, AshVariation(seed + 6f));
                    x += drift * (1f - forming) + (drift * (life + flash) + sway) * forming;
                    float rise = ember ? Mathf.Lerp(14f, 44f, height) : Mathf.Lerp(8f, 22f, height);
                    y += Mathf.Lerp(-24f, 24f, AshVariation(seed + 7f)) * (1f - forming)
                        - (life * rise + flash * 8f) * forming;
                    float intensity = ember ? 0.95f : i % 3 == 0 ? 0.28f : 0f;
                    float lingering = Mathf.Sin(life * Mathf.PI) * intensity;
                    alpha = Mathf.Lerp(Mathf.SmoothStep(0f, 0.88f, age / 0.16f), lingering, forming) + flash * 0.5f;
                }

                Color mote = ember ? HotEmber : Ash;
                mote.a *= Mathf.Clamp01(alpha);
                float size = ember ? 3.2f : 1f + phase * 0.8f;
                if (mote.a <= 0.01f) continue;
                if (ember)
                    Fill(new Rect(x - 1.6f, y - 1.6f, size + 3.2f, size + 3.2f), new Color(1f, 0.31f, 0.07f, mote.a * 0.22f));
                Fill(new Rect(x, y, size, size), mote);
            }
        }

        private static float AshVariation(float seed) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f) * 43758.5453f, 1f);

        private void RestShadow(Rect rect, string text, int size, Font font)
        {
            rect.position += new Vector2(1f, 2f);
            Label(rect, text, size, new Color(0.04f, 0.03f, 0.03f, 0.96f), font, TextAnchor.MiddleLeft);
        }

        private void Label(Rect rect, string text, int size, Color color, Font font,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            SetLabel(size, color, font, alignment);
            GUI.Label(rect, text, labelStyle);
        }

        private void SetLabel(int size, Color color, Font font, TextAnchor alignment)
        {
            labelStyle ??= new GUIStyle(GUIStyle.none);
            labelStyle.alignment = alignment;
            labelStyle.font = font;
            labelStyle.fontSize = size;
            labelStyle.normal.textColor = labelStyle.hover.textColor = labelStyle.active.textColor = color;
        }
        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color *= color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
