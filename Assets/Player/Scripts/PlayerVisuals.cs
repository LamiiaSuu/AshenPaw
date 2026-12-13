using System.Collections.Generic;
using UnityEngine;

namespace AshenPaw
{
    [RequireComponent(typeof(PlayerMovement))]
    public sealed class PlayerVisuals : MonoBehaviour
    {
        [SerializeField] private Transform visuals;
        [SerializeField] private Animator animator;
        [SerializeField] private bool placeholderMotion = true;
        [SerializeField] private bool feetPivot;
        [SerializeField] private Sprite airSpinLanding;
        [SerializeField] private Material contactMaterial;
        private PlayerMovement movement;
        private Rigidbody2D body;
        private PlayerCombat combat;
        private PlayerHealth health;
        private Vector3 originalScale;
        private float landingSquash;
        [SerializeField] private AnimationClip[] upwardAttacks;
        [SerializeField] private AnimationClip[] downwardAttacks;
        private bool spinning;
        private Vector3 spinPivot;
        private SpriteRenderer spinSweep;
        private SpriteRenderer bodySprite;
        private Color originalColor;
        private const int TrailSamples = 6;
        private const int DodgeEchoIndex = TrailSamples;
        private static readonly int FlashColor = Shader.PropertyToID("_FlashColor");
        private static readonly Color TrailColor = new Color(0.65f, 0.85f, 1f, 0.6f);
        private static readonly Color DodgeEchoColor = new Color(1f, 1f, 1f, 0.8f);
        private static readonly Color DustColor = new Color32(166, 137, 117, 195);
        private readonly SpriteRenderer[] trail = new SpriteRenderer[TrailSamples + 1];
        private readonly float[] trailAge = new float[TrailSamples + 1];
        private int trailIndex;
        private float nextTrail;
        private ParticleSystem contactParticles, deathAsh, respawnAsh, currencyAsh, currencyFlights;
        private MaterialPropertyBlock bodyProperties;
        private int ashEmitted, respawnAshEmitted;
        private static readonly int AshDissolve = Shader.PropertyToID("_AshDissolve");
        private static readonly int AshInfusion = Shader.PropertyToID("_AshInfusion");
        private const float AshInfusionDuration = 0.78f;
        private float ashInfusionStarted = float.NegativeInfinity;
        private bool ashInfusionVisible;
        private float ashInfusionLength = AshInfusionDuration;
        [SerializeField] private AnimationClip parryStance;
        [SerializeField] private AnimationClip criticalBite;
        [SerializeField] private AnimationClip deathAnimation;
        internal float DeathAnimationLength => deathAnimation != null ? deathAnimation.length : 0f;
        private SpriteRenderer biteTorso, biteHead, biteJaw;
        private Sprite biteSource;
        private RuntimeAnimatorController cachedController;
        private readonly Dictionary<int, AnimatorControllerParameterType> parameters = new Dictionary<int, AnimatorControllerParameterType>();

        private void Awake()
        {
            movement = GetComponent<PlayerMovement>();
            body = GetComponent<Rigidbody2D>();
            combat = GetComponent<PlayerCombat>();
            health = GetComponent<PlayerHealth>();
            if (visuals == null) visuals = transform.Find("Visuals");
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null)
                foreach (var candidate in GetComponentsInChildren<Animator>())
                    if (candidate.runtimeAnimatorController != null) { animator = candidate; break; }
            if (visuals != null) originalScale = visuals.localScale;
            if (visuals != null) bodySprite = visuals.GetComponentInChildren<SpriteRenderer>();
            if (bodySprite != null)
            {
                originalColor = bodySprite.color;
                for (int i = 0; i < trail.Length; i++) EnsureTrail(i);
            }
        }

        private void OnEnable()
        {
            movement = GetComponent<PlayerMovement>();
            body = GetComponent<Rigidbody2D>();
            combat = GetComponent<PlayerCombat>();
            health = GetComponent<PlayerHealth>();
            cachedController = null;
            parameters.Clear();
            if (animator != null) animator.speed = 1f;
            if (originalScale == Vector3.zero) originalScale = Vector3.one;
        }

        private void UpdateBiteHead()
        {
            Sprite sprite = bodySprite.sprite;
            bool useHead = combat != null && combat.IsCritical && sprite != null && sprite.name == "Bite_2";
            if (!useHead)
            {
                ShowBiteParts(false);
                return;
            }

            if (biteSource != sprite)
            {
                ClearBiteParts();
                biteSource = sprite;
                // Sprite rectangles use pixels from the bottom left. Split at the neck and under the muzzle.
                biteTorso = CreateBitePart("Bite torso", sprite, 0, new Vector2[]
                {
                    new(0, 0), new(64, 0), new(64, 35), new(0, 35),
                    new(0, 35), new(51, 35), new(44, 51), new(0, 51),
                    new(0, 51), new(44, 51), new(44, 64), new(0, 64),
                });
                biteHead = CreateBitePart("Bite head", sprite, 1, new Vector2[]
                {
                    new(49, 35), new(54, 35), new(54, 44), new(45, 44),
                    new(45, 44), new(64, 44), new(64, 51), new(42, 51),
                    new(42, 51), new(64, 51), new(64, 64), new(42, 64),
                });
                biteJaw = CreateBitePart("Bite jaw", sprite, 2, new Vector2[]
                {
                    new(54, 35), new(64, 35), new(64, 44), new(54, 44),
                });
            }

            ShowBiteParts(true);
            float progress = combat.AttackProgress;
            float pull = Mathf.SmoothStep(0f, 1f, (progress - 0.30f) / 0.40f);
            float clench = Mathf.SmoothStep(0f, 1f, (progress - 0.24f) / 0.11f);
            float release = Mathf.SmoothStep(0f, 1f, (progress - 0.62f) / 0.08f);
            Quaternion headRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-5f, 8f, pull));
            Vector3 neck = (new Vector2(48f, 43f) - sprite.pivot) / sprite.pixelsPerUnit;
            Vector3 jaw = (new Vector2(54f, 43f) - sprite.pivot) / sprite.pixelsPerUnit;
            Vector3 headOffset = neck - headRotation * neck;
            Quaternion jawRotation = Quaternion.Euler(0f, 0f, -11f * (1f - clench + release));
            biteHead.transform.SetLocalPositionAndRotation(headOffset, headRotation);
            biteJaw.transform.SetLocalPositionAndRotation(headOffset + headRotation * (jaw - jawRotation * jaw),
                headRotation * jawRotation);
            biteTorso.color = biteHead.color = biteJaw.color = bodySprite.color;
            if (bodyProperties != null)
            {
                biteTorso.SetPropertyBlock(bodyProperties);
                biteHead.SetPropertyBlock(bodyProperties);
                biteJaw.SetPropertyBlock(bodyProperties);
            }
        }

        private SpriteRenderer CreateBitePart(string name, Sprite source, int order, Vector2[] vertices)
        {
            var part = new GameObject(name).AddComponent<SpriteRenderer>();
            part.transform.SetParent(bodySprite.transform, false);
            part.sharedMaterial = bodySprite.sharedMaterial;
            part.sortingLayerID = bodySprite.sortingLayerID;
            part.sortingOrder = bodySprite.sortingOrder + order;
            part.sprite = Sprite.Create(source.texture, source.textureRect, source.pivot / source.rect.size,
                source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            var triangles = new ushort[vertices.Length / 4 * 6];
            for (int vertex = 0, index = 0; vertex < vertices.Length; vertex += 4, index += 6)
            {
                triangles[index] = (ushort)vertex;
                triangles[index + 1] = (ushort)(vertex + 2);
                triangles[index + 2] = (ushort)(vertex + 1);
                triangles[index + 3] = (ushort)vertex;
                triangles[index + 4] = (ushort)(vertex + 3);
                triangles[index + 5] = (ushort)(vertex + 2);
            }
            part.sprite.OverrideGeometry(vertices, triangles);
            return part;
        }

        private void ShowBiteParts(bool visible)
        {
            if (biteTorso == null) return;
            if (bodySprite != null) bodySprite.forceRenderingOff = visible;
            biteTorso.enabled = biteHead.enabled = biteJaw.enabled = visible;
        }

        private void ClearBiteParts()
        {
            ShowBiteParts(false);
            foreach (var part in new[] { biteTorso, biteHead, biteJaw })
            {
                if (part == null) continue;
                Destroy(part.sprite);
                Destroy(part.gameObject);
            }
        }

        private void EnsureTrail(int index)
        {
            if (trail[index] != null || bodySprite == null) return;
            bool echo = index == DodgeEchoIndex;
            var obj = new GameObject(echo ? "Dodge echo" : "Dodge trail", typeof(SpriteRenderer));
            obj.hideFlags = HideFlags.DontSave;
            var renderer = obj.GetComponent<SpriteRenderer>();
            renderer.sharedMaterial = bodySprite.sharedMaterial;
            renderer.sortingLayerID = bodySprite.sortingLayerID;
            renderer.sortingOrder = bodySprite.sortingOrder - 1;
            if (echo)
            {
                var properties = new MaterialPropertyBlock();
                properties.SetColor(FlashColor, new Color(1f, 0.91f, 0.82f, 0.68f));
                renderer.SetPropertyBlock(properties);
            }
            renderer.enabled = false;
            trail[index] = renderer;
            trailAge[index] = 1f;
        }

        public void PlayDodgeSuccess()
        {
            if (!isActiveAndEnabled || bodySprite == null || bodySprite.sprite == null) return;
            StampTrail(DodgeEchoIndex, DodgeEchoColor);
            trail[DodgeEchoIndex].transform.position += (Vector3)(body.position - (Vector2)transform.position);
        }

        public void PlayLanding(Vector2 point, float speed)
        {
            if (!isActiveAndEnabled || speed < 4f) return;
            float force = Mathf.InverseLerp(4f, 24f, speed);
            landingSquash = Mathf.Lerp(0.07f, 0.2f, force);
            Vector2 origin = point + Vector2.up * 0.07f;
            float spreadSpeed = Mathf.Lerp(1.45f, 3.45f, force);
            int count = force > 0.65f ? 5 : 3;
            Vector2 pawOffset = Vector2.right * 0.22f;
            EmitLandingDust(origin - pawOffset, new Vector2(-spreadSpeed, 0.95f), count);
            EmitLandingDust(origin + pawOffset, new Vector2(spreadSpeed, 0.95f), count);
        }

        internal void EmitLandingDust(Vector2 origin, Vector2 velocity, int count, float opacity = 1f)
        {
            Color color = DustColor;
            color.a *= opacity;
            EmitContact(origin, velocity, color, count, 22f);
        }

        internal void EmitCurrencyAsh(Vector2 origin, Vector2 velocity, Color color, float size, float lifetime)
        {
            if (!isActiveAndEnabled || contactMaterial == null || bodySprite == null) return;
            if (currencyAsh == null) currencyAsh = CreateParticles("Currency ash", 0f, 256, 2);
            if (!currencyAsh.isPlaying) currencyAsh.Play();
            currencyAsh.Emit(new ParticleSystem.EmitParams
            {
                position = origin,
                velocity = velocity,
                startColor = color,
                startSize = size,
                startLifetime = lifetime,
                rotation = Random.Range(0f, 90f)
            }, 1);
        }

        internal void SetCurrencyFlights(ParticleSystem.Particle[] points, int count)
        {
            if (!isActiveAndEnabled || contactMaterial == null || bodySprite == null) return;
            if (currencyFlights == null)
            {
                if (count == 0) return;
                currencyFlights = CreateParticles("Homing ash", 0f, points.Length, 2);
            }
            if (!currencyFlights.isPlaying) currencyFlights.Play();
            currencyFlights.SetParticles(points, count);
        }

        public void PlayWallJump(Vector2 point, int wallSide)
        {
            Vector2 origin = point + new Vector2(-wallSide * 0.08f, 0.04f);
            EmitContact(origin, new Vector2(-wallSide * 2.6f, 0.8f), DustColor, 6, 42f);
        }

        public void PlayParry(Vector2 feet, int facing)
        {
            Vector2 origin = feet + new Vector2(facing * 0.9f, 1.0f);
            EmitContact(origin, new Vector2(facing * 4.5f, 1.15f), new Color32(255, 212, 152, 250), 6, 56f);
        }

        private void EmitContact(Vector2 origin, Vector2 velocity, Color color, int count, float spread)
        {
            if (!isActiveAndEnabled || contactMaterial == null || bodySprite == null) return;
            if (contactParticles == null) contactParticles = CreateParticles("Contact particles", 0.65f, 48, -1);
            if (!contactParticles.isPlaying) contactParticles.Play();
            var particle = new ParticleSystem.EmitParams { position = origin, startColor = color };
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(-spread, spread);
                particle.velocity = Quaternion.Euler(0f, 0f, angle) * velocity * Random.Range(0.65f, 1.25f);
                particle.rotation = Random.Range(0f, 90f);
                particle.startSize = Random.Range(0.06f, 0.12f);
                particle.startLifetime = Random.Range(0.13f, 0.25f);
                contactParticles.Emit(particle, 1);
            }
        }

        private ParticleSystem CreateParticles(string name, float gravity, int limit, int sortingOffset)
        {
            var effect = new GameObject(name, typeof(ParticleSystem));
            effect.hideFlags = HideFlags.DontSave;
            effect.transform.SetParent(transform, false);
            var particles = effect.GetComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = limit;
            main.gravityModifier = gravity;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = effect.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = contactMaterial;
            renderer.sortingLayerID = bodySprite.sortingLayerID;
            renderer.sortingOrder = bodySprite.sortingOrder + sortingOffset;
            return particles;
        }

        internal void PlayAshInfusion()
        {
            if (Time.time - ashInfusionStarted > (ashInfusionLength > AshInfusionDuration ? ashInfusionLength : AshInfusionDuration * 0.65f))
                StartAshInfusion(AshInfusionDuration);
        }

        internal void PlayLevelUpInfusion() => StartAshInfusion(AshInfusionDuration * 2f);

        private void StartAshInfusion(float duration)
        {
            ashInfusionStarted = Time.time;
            ashInfusionLength = duration;
        }

        private void UpdateAshInfusion()
        {
            float elapsed = Time.time - ashInfusionStarted;
            bool active = elapsed < ashInfusionLength && (health == null || !health.IsDead);
            if (!active && !ashInfusionVisible) return;

            bodyProperties ??= new MaterialPropertyBlock();
            bodySprite.GetPropertyBlock(bodyProperties);
            float phase = elapsed / ashInfusionLength;
            float effectTime = phase * AshInfusionDuration;
            float heat = active ? Mathf.SmoothStep(0f, 1f, effectTime / 0.12f) *
                (1f - Mathf.SmoothStep(0f, 1f, (effectTime - 0.17f) / (AshInfusionDuration - 0.17f))) : 0f;
            bool levelUp = ashInfusionLength > AshInfusionDuration;
            if (levelUp) heat *= 4f;
            bodyProperties.SetVector(AshInfusion, new Vector4(heat, active ? phase : 0f, 0f, 0f));
            bodySprite.SetPropertyBlock(bodyProperties);
            ashInfusionVisible = active;
        }

        private void SetAshDissolve(float progress)
        {
            bodyProperties ??= new MaterialPropertyBlock();
            bodySprite.GetPropertyBlock(bodyProperties);
            bodyProperties.SetFloat(AshDissolve, progress);
            bodySprite.SetPropertyBlock(bodyProperties);
        }

        private struct DeathMote
        {
            public Vector3 Origin, Kick, TurnPoint, TurnTangent;
            public Color32 Tint;
            public float SpawnTime, Size, Rotation, Lifetime, ReturnDelay;
            public bool Returns, Turning;
        }

        private readonly DeathMote[] deathMotes = new DeathMote[76];
        private readonly ParticleSystem.Particle[] deathFrame = new ParticleSystem.Particle[76];
        private Vector3 deathAshOrigin;

        private const float DeathAshDrag = 1.65f;
        private const float DeathAshReturnTime = .77f;
        private static readonly Vector3 DeathAshFallVelocity = Vector3.down * 1.45f;

        private static Vector3 OutwardPosition(DeathMote mote, float age)
        {
            float drift = (1f - Mathf.Exp(-DeathAshDrag * age)) / DeathAshDrag;
            return mote.Origin + (mote.Kick - DeathAshFallVelocity) * drift + DeathAshFallVelocity * age;
        }

        private static Vector3 ReturningPosition(DeathMote mote, Vector3 goal, float progress)
        {
            Vector3 first = mote.TurnPoint + mote.TurnTangent * (DeathAshReturnTime / 3f);
            Vector3 second = Vector3.Lerp(goal, mote.TurnPoint, .16f) + Vector3.up * .2f;
            float t = progress;
            float u = 1f - t;
            return u * u * u * mote.TurnPoint + 3f * u * u * t * first
                + 3f * u * t * t * second + t * t * t * goal;
        }

        private void UpdateDeathAsh(float progress)
        {
            if (progress <= 0f || bodySprite == null) return;
            SetAshDissolve(progress);
            if (contactMaterial == null) return;

            float burst = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .46f, progress));
            int count = Mathf.RoundToInt(deathMotes.Length * Mathf.Lerp(progress, burst, .38f));
            if (count <= ashEmitted && (deathAsh == null || !deathAsh.isPlaying)) return;
            if (deathAsh == null)
            {
                deathAsh = CreateParticles("Death ash", 0f, deathMotes.Length, 1);
                var fade = deathAsh.colorOverLifetime;
                fade.enabled = false;
            }
            if (!deathAsh.isPlaying) deathAsh.Play();

            Bounds bounds = bodySprite.bounds;
            if (ashEmitted == 0) deathAshOrigin = bounds.center;
            float elapsed = health.DeathElapsed;
            while (ashEmitted < count)
            {
                int index = ashEmitted++;
                Vector2 offset = Random.insideUnitCircle;
                bool ember = index % 8 == 0;
                int dustIndex = index - index / 8 - 1;
                deathMotes[index] = new DeathMote
                {
                    Origin = bounds.center + new Vector3(offset.x * bounds.extents.x, offset.y * bounds.extents.y * .7f, 0f),
                    Kick = new Vector3(offset.x * Random.Range(3.2f, 5.2f), Random.Range(1.3f, 4.1f), 0f),
                    Tint = ember ? new Color32(148, 86, 47, 188)
                        : Color32.Lerp(new Color32(53, 48, 56, 144), new Color32(113, 100, 91, 174), Random.value),
                    SpawnTime = elapsed,
                    Size = Random.Range(.035f, .085f),
                    Rotation = Random.Range(0f, 90f),
                    Lifetime = Random.Range(.5f, .94f),
                    ReturnDelay = Random.Range(.03f, .30f),
                    Returns = ember || dustIndex % 4 != 3
                };
            }

            Vector2 goal = default;
            float formationTime = 0f;
            bool hasRemains = health.AshWallet != null && health.AshWallet.TryGetFormation(out goal, out formationTime);
            int visible = 0;
            for (int i = 0; i < ashEmitted; i++)
            {
                ref DeathMote mote = ref deathMotes[i];
                float age = elapsed - mote.SpawnTime;
                bool returns = hasRemains && mote.Returns;
                float inward = returns ? Mathf.Clamp01((formationTime - mote.ReturnDelay) / DeathAshReturnTime) : 0f;
                if (inward >= 1f || (!returns && age >= mote.Lifetime)) continue;

                Vector3 position;
                float fadeAmount;
                if (inward > 0f)
                {
                    if (!mote.Turning)
                    {
                        float turnAge = Mathf.Max(0f, age - inward * DeathAshReturnTime);
                        mote.TurnPoint = OutwardPosition(mote, turnAge);
                        mote.TurnTangent = DeathAshFallVelocity
                            + (mote.Kick - DeathAshFallVelocity) * Mathf.Exp(-DeathAshDrag * turnAge);
                        mote.Turning = true;
                    }
                    position = ReturningPosition(mote, goal, inward);
                    fadeAmount = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.76f, 1f, inward));
                }
                else
                {
                    position = OutwardPosition(mote, age);
                    fadeAmount = returns ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, mote.Lifetime, age));
                }

                float distanceFade = Mathf.Lerp(.96f, .25f,
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, 2.45f, Vector3.Distance(deathAshOrigin, position))));
                Color32 tint = mote.Tint;
                tint.a = (byte)Mathf.RoundToInt(tint.a * fadeAmount * distanceFade);
                deathFrame[visible++] = new ParticleSystem.Particle
                {
                    position = position,
                    startColor = tint,
                    startSize = mote.Size,
                    rotation = mote.Rotation + age * 45f,
                    startLifetime = 1f,
                    remainingLifetime = 1f
                };
            }

            if (visible == 0 && ashEmitted == deathMotes.Length)
                deathAsh.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            else
                deathAsh.SetParticles(deathFrame, visible);
        }

        private void LateUpdate()
        {
            if (visuals == null) return;
            if (spinSweep != null) spinSweep.enabled = false;
            bool animated = animator != null && animator.runtimeAnimatorController != null;
            if (movement.IsResting && TestStage.Gravestone.RestPose is Sprite pose && bodySprite != null)
            {
                visuals.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                visuals.localScale = new Vector3(originalScale.x * movement.Facing, originalScale.y, originalScale.z);
                bodySprite.sprite = pose;
                float travelDissolve = TestStage.Gravestone.TravelDissolve;
                if (travelDissolve > 0f || bodyProperties != null && bodyProperties.GetFloat(AshDissolve) > 0f)
                    SetAshDissolve(travelDissolve);
                UpdateAshInfusion();
                TestStage.Gravestone.SampleStandPose(animator != null ? animator.gameObject : visuals.gameObject);
                return;
            }
            if (health != null && health.IsDead && deathAnimation != null)
            {
                float height = feetPivot ? 0f : movement.CurrentHeight * 0.5f;
                visuals.SetLocalPositionAndRotation(Vector3.up * height, Quaternion.identity);
                visuals.localScale = new Vector3(originalScale.x * movement.Facing, originalScale.y, originalScale.z);
                landingSquash = 0f;
                spinning = false;
                if (animated) UpdateAnimator();
                deathAnimation.SampleAnimation(animator != null ? animator.gameObject : visuals.gameObject,
                    Mathf.Min(health.DeathElapsed, deathAnimation.length));
                UpdateDodgeTrail();
                UpdateDeathAsh(health.DeathDissolve);
                return;
            }
            int visualFacing = combat != null && combat.IsCrossBite ? combat.CrossVisualDirection : combat != null && (combat.IsDirectionalAttack || combat.IsParrying || combat.IsCritical || combat.IsCharging) ? combat.AttackFacing : movement.Facing;
            if (animated && combat != null && combat.IsDirectionalAttack && Mathf.Abs(combat.AttackDirection.y) > 0.25f)
            {
                var clips = combat.AttackDirection.y > 0f ? upwardAttacks : downwardAttacks;
                int index = combat.IsHeavyAttack ? 3 : combat.ComboStep;
                if (clips != null && index < clips.Length && clips[index] != null)
                    clips[index].SampleAnimation(animator.gameObject, combat.AttackProgress * clips[index].length);
            }
            bool wallSlidePose = movement.IsWallSliding && (combat == null || !combat.IsAttacking && !combat.IsCharging);
            if (wallSlidePose)
                visualFacing = movement.WallSlideFacing;
            Vector2 stretch = Vector2.one;
            float rotation = 0f;
            landingSquash = Mathf.MoveTowards(landingSquash, 0f, Time.deltaTime * 1.5f);
            if (!animated)
            {
                stretch.y = movement.IsCrouching ? movement.CrouchScale : 1f;
                if (placeholderMotion)
                {
                    if (movement.IsDodging) rotation = -visualFacing * 360f * movement.DodgeProgress;
                    else if (!movement.IsCrouching)
                    {
                        float run = movement.IsGrounded ? Mathf.Sin(Time.time * 25f) * Mathf.Min(Mathf.Abs(body.linearVelocity.x) * 0.006f, 0.04f) : 0f;
                        float jump = !movement.IsGrounded ? Mathf.Clamp(body.linearVelocity.y * 0.006f, -0.04f, 0.09f) : 0f;
                        stretch.x = 1f + landingSquash - jump - run;
                        stretch.y *= 1f - landingSquash + jump + run;
                    }
                }
            }
            visuals.localScale = new Vector3(originalScale.x * stretch.x * visualFacing, originalScale.y * stretch.y, originalScale.z);
            bool dashVisual = movement.IsDodging || combat != null && (combat.IsCrossDashing || combat.IsLunging);
            if (animated && feetPivot)
            {
                if (dashVisual)
                {
                    stretch.x = 1.12f;
                    stretch.y = 0.94f;
                    rotation = movement.IsGrounded ? 0f : visualFacing * -8f;
                }
                else if (combat != null && combat.IsCharging)
                {
                    float brace = Mathf.SmoothStep(0f, 1f, combat.ChargeAmount);
                    stretch.x = 1f + 0.035f * brace;
                    stretch.y = 1f - 0.045f * brace;
                }
                else if (combat != null && combat.IsSnapBite)
                {
                    stretch.x = 1.15f;
                    stretch.y = 0.94f;
                    rotation = -visualFacing * 8f;
                }
                else if (combat != null && combat.IsAttacking && !combat.IsGroundHeavy)
                {
                    stretch.x = combat.IsHeavyAttack ? 1.12f : combat.ComboStep == 0 ? 1.08f : combat.ComboStep == 1 ? 0.98f : 1.12f;
                    stretch.y = combat.IsHeavyAttack ? 0.94f : combat.ComboStep == 0 ? 0.96f : combat.ComboStep == 1 ? 1.04f : 0.94f;
                }
                if (movement.IsCrouching && !dashVisual && (combat == null || !combat.IsAttacking && !combat.IsCharging))
                    stretch.y *= 0.9f;
                if (movement.IsGrounded && landingSquash > 0f)
                {
                    stretch.x *= 1f + landingSquash;
                    stretch.y *= 1f - landingSquash;
                }
                if (combat != null && combat.IsAirDive && movement.IsGrounded)
                {
                    stretch.x = 1f + landingSquash;
                    stretch.y = 1f - landingSquash;
                }
                visuals.localScale = new Vector3(originalScale.x * stretch.x * visualFacing, originalScale.y * stretch.y, originalScale.z);
            }
            float dashProgress = movement.IsDodging ? movement.DodgeProgress : combat != null ? combat.CrossVisualProgress : 0f;
            float hop = animated && feetPivot && dashVisual ? Mathf.Sin(dashProgress * Mathf.PI) * 0.3f : 0f;
            float attackHop = combat != null && combat.IsAttacking && !combat.IsHeavyAttack && combat.ComboStep == 1 ? Mathf.Sin(combat.AttackProgress * Mathf.PI) * 0.10f : 0f;
            float finisherHop = 0f;
            if (combat != null && combat.IsAttacking && !combat.IsHeavyAttack && combat.ComboStep == 2)
            {
                finisherHop = Mathf.Sin(combat.AttackProgress * Mathf.PI) * 0.18f;
                rotation += visualFacing * Mathf.Max(0f, Mathf.Sin(combat.AttackProgress * Mathf.PI * 2f)) * 25f;
            }
            if (combat != null && combat.IsAirDive) rotation = -visualFacing * combat.DiveNoseAngle;
            bool airSpin = combat != null && combat.IsAirSpin;
            if (airSpin)
            {
                visualFacing = combat.AttackFacing;
                if (!spinning && bodySprite != null && bodySprite.sprite != null)
                    spinPivot = animated && feetPivot ? Vector3.up * 0.76f
                        : visuals.InverseTransformPoint(bodySprite.transform.TransformPoint(bodySprite.sprite.bounds.center));
                float progress = combat.AttackProgress;
                float anticipation = Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress / 0.18f));
                float turn = Mathf.SmoothStep(0f, 1f, (progress - 0.12f) / 0.67f);
                rotation = visualFacing * (7f * anticipation - 360f * turn);
                visuals.localScale = new Vector3(originalScale.x * visualFacing, originalScale.y, originalScale.z);
                if (animated) DrawAirSpinSweep(progress, rotation, visualFacing);
            }
            bool aimedAttack = combat != null && combat.IsDirectionalAttack;
            if (aimedAttack)
            {
                rotation = Mathf.Clamp(combat.AttackPoseAngle * 0.35f, -25f, 25f) * combat.AttackPoseWeight;
                float snap = Mathf.Sin(combat.AttackProgress * Mathf.PI);
                visuals.localScale = new Vector3(originalScale.x * visualFacing * (1f + snap * 0.06f), originalScale.y * (1f - snap * 0.04f), originalScale.z);
            }
            spinning = airSpin;
            float wallOffset = animated && wallSlidePose ? -visualFacing * 0.55f : 0f;
            visuals.localPosition = new Vector3(wallOffset, (feetPivot ? 0f : movement.CurrentHeight * 0.5f) + hop + attackHop + finisherHop + (combat != null ? combat.HeavySnapLift : 0f), 0f);
            if (aimedAttack)
            {
                float directionalHop = attackHop + finisherHop + combat.HeavySnapLift;
                visuals.localPosition -= Vector3.up * directionalHop;
                visuals.localPosition += (Vector3)combat.AttackDirection * directionalHop;
            }
            if (combat != null && (combat.IsParrying || combat.IsCritical || combat.ParryFlashing && !combat.IsAttacking))
            {
                bool critical = combat.IsCritical;
                float progress = critical ? combat.AttackProgress : combat.ParryFlashing ? 0.32f : combat.ParryProgress;
                AnimationClip clip = critical ? criticalBite : parryStance;
                if (animated && clip != null)
                    clip.SampleAnimation(animator.gameObject, progress * clip.length);

                float brace = Mathf.SmoothStep(0f, 1f, progress / 0.12f)
                    * (1f - Mathf.SmoothStep(0f, 1f, (progress - 0.55f) / 0.45f));
                if (critical)
                {
                    float approach = Mathf.Clamp01((progress - 0.07f) / 0.21f);
                    float retreat = Mathf.Clamp01((progress - 0.705f) / 0.255f);
                    float jumpIn = Mathf.Sin(approach * Mathf.PI);
                    float jumpOut = Mathf.Sin(retreat * Mathf.PI);
                    float contact = Mathf.SmoothStep(0f, 1f, approach)
                        * (1f - Mathf.SmoothStep(0f, 1f, retreat));
                    float x = contact * combat.CriticalLungeDistance;
                    float y = jumpIn * 0.27f + jumpOut * 0.63f;
                    visuals.localPosition += new Vector3(visualFacing * x, y, 0f);
                    visuals.localScale = new Vector3(originalScale.x * visualFacing, originalScale.y, originalScale.z);
                    rotation = 0f;
                }
                else
                {
                    visuals.localPosition += Vector3.right * (visualFacing * brace * 0.13f);
                    visuals.localScale = new Vector3(originalScale.x * visualFacing * (1f + brace * 0.09f),
                        originalScale.y * (1f - brace * 0.13f), originalScale.z);
                    rotation = -visualFacing * brace * 5f;
                }
            }
            visuals.localRotation = Quaternion.Euler(0f, combat != null ? combat.CrossTurnYaw : 0f, rotation);
            if (aimedAttack && bodySprite != null && bodySprite.sprite != null)
            {
                Vector3 aimPivot = visuals.InverseTransformPoint(bodySprite.transform.TransformPoint(bodySprite.sprite.bounds.center));
                Vector3 pivot = Vector3.Scale(aimPivot, visuals.localScale);
                visuals.localPosition += pivot - visuals.localRotation * pivot;
            }
            if (airSpin)
            {
                Vector3 pivot = Vector3.Scale(spinPivot, visuals.localScale);
                Vector3 center = Vector3.Scale(spinPivot, new Vector3(originalScale.x * visualFacing, originalScale.y, originalScale.z));
                visuals.localPosition += center - visuals.localRotation * pivot;
            }
            if (animated)
            {
                UpdateAnimator();
                if (airSpin && movement.IsGrounded && combat.AttackProgress >= 0.79f && airSpinLanding != null && bodySprite != null)
                    bodySprite.sprite = airSpinLanding;
            }
            UpdateDodgeTrail();
            ashEmitted = 0;
            if (health != null && health.RespawnProgress < 1f)
                UpdateRespawnAsh(health.RespawnProgress);
            else
            {
                if (bodyProperties != null && bodyProperties.GetFloat(AshDissolve) > 0f) SetAshDissolve(0f);
                respawnAshEmitted = 0;
            }
        }

        private void UpdateRespawnAsh(float progress)
        {
            if (bodySprite == null) return;
            float formed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .87f, progress));
            SetAshDissolve(1f - formed);
            if (contactMaterial == null) return;

            int count = Mathf.RoundToInt(54f * Mathf.SmoothStep(0f, 1f, progress / .55f));
            if (count <= respawnAshEmitted) return;
            if (respawnAsh == null) respawnAsh = CreateParticles("Respawn ash", 0f, 64, 1);
            if (!respawnAsh.isPlaying) respawnAsh.Play();

            Bounds bounds = bodySprite.bounds;
            while (respawnAshEmitted < count)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                Vector3 offset = new Vector3(direction.x * 1.8f, direction.y * .80f, 0f) * Random.Range(.45f, 1.18f);
                Vector3 target = bounds.center + new Vector3(Random.Range(-.65f, .65f) * bounds.extents.x,
                    Random.Range(-.48f, .48f) * bounds.extents.y, 0f);
                float life = Random.Range(.31f, .53f);
                respawnAsh.Emit(new ParticleSystem.EmitParams
                {
                    position = target + offset,
                    velocity = -offset / life,
                    startColor = respawnAshEmitted % 8 == 0 ? new Color32(145, 83, 54, 210)
                        : Color32.Lerp(new Color32(68, 60, 67, 205), new Color32(158, 135, 121, 225), Random.value),
                    startSize = Random.Range(.033f, .087f),
                    startLifetime = life,
                    rotation = Random.Range(0f, 90f)
                }, 1);
                respawnAshEmitted++;
            }
        }

        private void DrawAirSpinSweep(float progress, float rotation, int direction)
        {
            if (bodySprite == null || progress <= 0.14f || progress >= 0.78f) return;
            if (spinSweep == null)
            {
                spinSweep = new GameObject("Air spin sweep").AddComponent<SpriteRenderer>();
                spinSweep.gameObject.hideFlags = HideFlags.DontSave;
                spinSweep.transform.SetParent(transform, false);
                spinSweep.sortingLayerID = bodySprite.sortingLayerID;
                spinSweep.sortingOrder = -1;
                spinSweep.sharedMaterial = bodySprite.sharedMaterial;
                spinSweep.sprite = CreateAirSpinSweep();
            }

            // The stroke comes in with the active hit and breaks up before the wolf uncurls.
            float strength = Mathf.SmoothStep(0f, 1f, (progress - 0.14f) / 0.12f)
                * (1f - Mathf.SmoothStep(0f, 1f, (progress - 0.51f) / 0.27f));
            spinSweep.color = new Color(1f, 1f, 1f, strength);
            spinSweep.transform.SetLocalPositionAndRotation(Vector3.up * 0.76f,
                Quaternion.Euler(0f, 0f, rotation - 11f * direction));
            spinSweep.transform.localScale = new Vector3(direction, 1f, 1f);
            spinSweep.enabled = true;
        }

        private static Sprite CreateAirSpinSweep()
        {
            const int size = 114;
            const float edge = 55f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 offset = new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * (size * 0.5f);
                    float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
                    if (angle < -38f || angle > 115f) continue;
                    float trail = (angle + 38f) / 153f;
                    float thickness = 10f * Mathf.Sin(Mathf.PI * Mathf.Pow(trail, 0.52f));
                    float radius = offset.magnitude;
                    float outer = edge - 5f * trail * trail;
                    if (radius > outer || radius < outer - thickness) continue;
                    byte alpha = (byte)Mathf.Lerp(220f, 50f, trail);
                    pixels[y * size + x] = radius > outer - 2f
                        ? new Color32(199, 171, 183, alpha)
                        : new Color32(126, 91, 126, alpha);
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Air spin sweep",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, 38f);
        }

        private void UpdateDodgeTrail()
        {
            if (bodySprite == null) return;
            bodySprite.color = (movement.IsDodging || combat != null && combat.IsCrossDashing) ? originalColor * new Color(1.15f, 1.25f, 1.4f, 1f) : originalColor;
            if (combat != null && (combat.ParryFlashing || combat.CriticalFlashing)) bodySprite.color = new Color(1.8f, 1.8f, 1.8f, originalColor.a);
            if (health != null && health.IsHitFlashing)
                bodySprite.color = Color.Lerp(originalColor, new Color(2f, 0.3f, 0.3f, originalColor.a), health.HitFlashRemaining / 0.14f);
            UpdateAshInfusion();
            UpdateBiteHead();
            for (int i = 0; i < trail.Length; i++)
            {
                EnsureTrail(i);
                trailAge[i] += Time.deltaTime;
                bool echo = i == DodgeEchoIndex;
                float life = echo ? 0.23f : 0.2f;
                trail[i].enabled = trailAge[i] < life;
                if (!trail[i].enabled) continue;
                Color color = echo ? DodgeEchoColor : TrailColor;
                color.a *= 1f - trailAge[i] / life;
                trail[i].color = color;
            }
            if (!(movement.IsDodging || combat != null && combat.IsCrossDashing) || Time.time < nextTrail) return;
            nextTrail = Time.time + 0.035f;
            StampTrail(trailIndex, TrailColor);
            trailIndex = (trailIndex + 1) % TrailSamples;
        }

        private void StampTrail(int index, Color color)
        {
            EnsureTrail(index);
            var ghost = trail[index];
            ghost.sprite = bodySprite.sprite;
            ghost.flipX = bodySprite.flipX;
            ghost.flipY = bodySprite.flipY;
            ghost.transform.SetPositionAndRotation(bodySprite.transform.position, bodySprite.transform.rotation);
            ghost.transform.localScale = bodySprite.transform.lossyScale;
            ghost.color = color;
            ghost.enabled = true;
            trailAge[index] = 0f;
        }

        private void OnDisable()
        {
            if (spinSweep != null) spinSweep.enabled = false;
            ShowBiteParts(false);
            if (bodySprite != null) bodySprite.color = originalColor;
            for (int i = 0; i < trail.Length; i++)
            {
                if (trail[i] != null) trail[i].enabled = false;
                trailAge[i] = 1f;
            }
            landingSquash = 0f;
            if (contactParticles != null) contactParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (deathAsh != null) deathAsh.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (respawnAsh != null) respawnAsh.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ashInfusionStarted = float.NegativeInfinity;
            if (bodySprite != null)
            {
                UpdateAshInfusion();
                if (bodyProperties != null) SetAshDissolve(0f);
            }
            ashEmitted = respawnAshEmitted = 0;
        }

        private void OnDestroy()
        {
            if (spinSweep != null)
            {
                Destroy(spinSweep.sprite.texture);
                Destroy(spinSweep.sprite);
            }
            ClearBiteParts();
            foreach (var ghost in trail) if (ghost != null) Destroy(ghost.gameObject);
        }

        private void UpdateAnimator()
        {
            if (cachedController != animator.runtimeAnimatorController)
            {
                cachedController = animator.runtimeAnimatorController;
                parameters.Clear();
                foreach (var parameter in animator.parameters) parameters[parameter.nameHash] = parameter.type;
                animator.applyRootMotion = false;
            }
            SetFloat("Speed", Mathf.Abs(body.linearVelocity.x));
            SetBool("RunReady", movement.UseRunAnimation);
            SetFloat("VerticalSpeed", body.linearVelocity.y);
            SetBool("Grounded", movement.IsGrounded);
            SetBool("Hurt", health != null && health.IsHitFlashing);
            SetBool("AirSpin", combat != null && combat.IsAirSpin);
            SetBool("Crouching", movement.IsCrouching);
            SetBool("Rolling", movement.IsDodging && (combat == null || !combat.IsDashAttack));
            SetBool("WallSliding", movement.IsWallSliding);
            bool wallJumpPose = animator.GetCurrentAnimatorStateInfo(0).IsName("WallJump")
                && !movement.IsGrounded && !movement.IsWallSliding && body.linearVelocity.y >= -2f;
            SetBool("WallJumping", movement.IsWallJumping || wallJumpPose);
            SetBool("Invulnerable", movement.IsInvulnerable);
            if (combat != null)
            {
                SetBool("Attacking", combat.IsAttacking);
                SetBool("Charging", combat.IsCharging);
                SetBool("HeavyAttack", combat.IsHeavyAttack);
                SetBool("DashAttack", combat.IsDashAttack);
                SetBool("CrossBite", combat.IsCrossBite);
                SetInt("AttackStep", combat.ComboStep);
                SetFloat("ChargeAmount", combat.ChargeAmount);
                animator.speed = combat.HasHitPause ? 0f : 1f;
            }
        }

        private void SetFloat(string name, float value)
        {
            int id = Animator.StringToHash(name);
            if (parameters.TryGetValue(id, out var type) && type == AnimatorControllerParameterType.Float) animator.SetFloat(id, value);
        }

        private void SetBool(string name, bool value)
        {
            int id = Animator.StringToHash(name);
            if (parameters.TryGetValue(id, out var type) && type == AnimatorControllerParameterType.Bool) animator.SetBool(id, value);
        }

        private void SetInt(string name, int value)
        {
            int id = Animator.StringToHash(name);
            if (parameters.TryGetValue(id, out var type) && type == AnimatorControllerParameterType.Int) animator.SetInteger(id, value);
        }
    }
}
