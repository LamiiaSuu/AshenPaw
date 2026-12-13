using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AshenPaw
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(PlayerMovement))]
    public sealed class PlayerCombat : MonoBehaviour
    {
        [SerializeField, InspectorName("Hitbox anzeigen")] private bool showHitbox = true;
        [SerializeField] private LayerMask enemyLayers = 1 << 8;
        [SerializeField] private LayerMask terrainLayers = ~((1 << 8) | (1 << 9));
        [SerializeField, Min(0.1f)] private float lightReach = 1.65f;
        [SerializeField, Min(0.1f), InspectorName("Heavy Reichweite")] private float heavyReach = 2.6f;
        [SerializeField, Min(0.1f), InspectorName("Dash-Strike Reichweite vorne")] private float dashForwardReach = 1.2f;
        [SerializeField] private int lightDamage = 6;
        [SerializeField] private int heavyDamage = 12;
        [SerializeField] private int fullyChargedDamage = 28;
        [SerializeField] private float fullChargeTime = 1.1f;
        [SerializeField, Min(0f), InspectorName("Pause nach Combo (Sekunden)")] private float comboCooldown = 0.12f;
        private float attackCooldownRemaining;
        private const float PounceChargeThreshold = 0.15f;
        private const float PounceRecovery = 0.24f;
        private const float PounceSpeedLoss = 0.3f;
        private bool pounceStoppedOnContact;
        private bool groundHeavyPending;
        private bool isHeavyPounce;
        private float pounceElapsed;
        private float pounceDistance;
        private CapsuleCollider2D pounceBody;
        private readonly RaycastHit2D[] pounceHits = new RaycastHit2D[32];
        private bool IsPouncing { get; set; }

        [Header("Stamina Costs")]
        [SerializeField, Min(0f)] private float lightStaminaCost = 10f;
        [SerializeField, Min(0f)] private float heavyStaminaCost = 25f;
        [SerializeField, Min(0f)] private float dashStrikeStaminaCost = 10f;
        [SerializeField, Min(0f)] private float snapBiteStaminaCost = 14f;
        [SerializeField, Min(0f)] private float crossBiteStaminaCost = 8f;
        [SerializeField, Min(0f)] private float airSpinStaminaCost = 12f;
        [SerializeField, Min(0f)] private float airHeavyStaminaCost = 18f;
        [SerializeField, Min(0f)] private float parryStaminaCost = 12f;

        public float LastAttackStaminaCost { get; private set; }
        public float ComboStaminaCost { get; private set; }
        private float lastAttackStaminaAt = float.NegativeInfinity;
        
        public event System.Action StrikeCharged;
        public event System.Action HeavyReleased;
        public event System.Action StrikeStarted;
        public event System.Action CrossBiteHit;
        public event System.Action<float> CriticalBiteStarted;
        public event System.Action CriticalBiteHit;
        public event System.Action CriticalBiteEnded;
        public event System.Action ParryStarted;
        public event System.Action ParrySucceeded;
        public event System.Action ParryMissed;

        public bool DebugAttackActive => isHeavyPounce ? IsPouncing : dashStrikeActive || IsLunging && IsAirDive || IsAttacking && elapsed >= windup && elapsed < windup + activeTime;
        private Vector2 attackAim = Vector2.right;
        public Vector2 AttackDirection => attackAim;
        public bool DirectionalBurstActive => IsStandardAttack && !IsRecovering && (!IsHeavyAttack && ComboStep == 2 && elapsed >= windup || IsHeavySnap);
        public Vector2 DirectionalBurstVelocity => attackAim * (IsSnapBite ? Mathf.Lerp(12f, 3f, Mathf.Clamp01(elapsed / 0.14f)) : IsHeavySnap ? HeavySnapSpeed : 6f * Mathf.Sin(Mathf.Clamp01((elapsed - windup) / activeTime) * Mathf.PI));
        public float AttackPoseWeight => !IsAttacking ? 0f : Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(0.01f, windup)) * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - windup - activeTime) / Mathf.Max(0.01f, recovery)));

        private bool IsStandardAttack => IsAttacking && !IsDashAttack && !IsCrossBite && !IsAirSpin && !IsAirLunge && !IsAirDive;
        internal bool IsGroundHeavy => IsHeavyAttack && IsStandardAttack;
        // public bool IsDirectionalAttack => IsStandardAttack;
        public bool IsDirectionalAttack => false;
        public float AttackHitboxAngle => IsDirectionalAttack ? Mathf.Atan2(attackAim.y, attackAim.x) * Mathf.Rad2Deg : 0f;
        public float AttackPoseAngle => IsDirectionalAttack ? Mathf.Atan2(attackAim.y, Mathf.Abs(attackAim.x)) * Mathf.Rad2Deg * AttackFacing : 0f;
        /*
        private Vector2 ReadAimInput()
        {
            Vector2 input = Vector2.zero;
            var keys = Keyboard.current;
            if (keys != null) input = new Vector2(
                (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f),
                (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f));
            var pad = Gamepad.current;
            if (input.sqrMagnitude < 0.1f && pad != null)
            {
                input = pad.leftStick.ReadValue();
                if (input.magnitude < 0.35f) input = pad.dpad.ReadValue();
                if (input.magnitude < 0.35f) input = Vector2.zero;
            }
            if (input.sqrMagnitude < 0.1f) return Vector2.zero;
            float angle = Mathf.Round(Mathf.Atan2(input.y, input.x) / (Mathf.PI / 4f)) * Mathf.PI / 4f;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        */
        public float DebugStartup => windup;
        public float DebugActive => activeTime;
        public float DebugRecovery => recovery;
        public float DebugRemainingAttackTime => Mathf.Max(0f, windup + activeTime + recovery - elapsed) + (!IsHeavyAttack && ComboStep == 2 ? comboCooldown : 0f);
        public string DebugAttackName => IsCritical ? "Critical bite" : IsAirDive ? "Dive attack" : IsAirLunge ? "Air bite" : isHeavyPounce ? "Heavy pounce" : IsCrossBite ? "Cross bite" : IsDashAttack ? "Dash strike" : IsSnapBite ? "Snap bite" : IsAirSpin ? "Air spin" : IsHeavyAttack ? "Heavy bite" : "Light " + (ComboStep + 1);
        public string DebugTimingInfo => $"Startup {windup * 1000f:0} ms ({windup * 60f:0.#}f)\nActive {activeTime * 1000f:0} ms ({activeTime * 60f:0.#}f)\nRecovery {recovery * 1000f:0} ms ({recovery * 60f:0.#}f)\nAttack lock {attackCooldownRemaining * 1000f:0} ms\nFrames use a 60 FPS timing reference.";
        public string DebugAttackPhase => IsCharging ? "Charging" : !IsAttacking ? (attackCooldownRemaining > 0f ? "Cooldown" : "Ready") : IsLunging ? "Approach" : isHeavyPounce && IsRecovering ? "Recovery" : elapsed < windup ? "Startup" : elapsed < windup + activeTime ? "Active" : "Recovery";
        public bool IsAttacking { get; private set; }
        public bool IsCharging { get; private set; }
        public bool IsHeavyAttack { get; private set; }
        public bool IsDashAttack { get; private set; }
        public bool IsCrossBite { get; private set; }
        [SerializeField, Min(1f)] private float airBiteRange = 6f;
        public bool IsAirSpin { get; private set; }
        public bool IsAirLunge { get; private set; }
        public bool IsLunging { get; private set; }
        public bool IsAirDive { get; private set; }
        private bool airActionUsed, airFreeDash, airSpinUsed;
        private readonly List<Collider2D> ignoredPlatforms = new List<Collider2D>();
        public void ResetAirAction() { if (!IsLunging) { airActionUsed = false; airSpinUsed = false; } }
        public Vector2 AirLungeVelocity
        {
            get
            {
                if (IsAirDive) return Vector2.down * 34f;
                if (airFreeDash) return Vector2.right * AttackFacing * Mathf.Lerp(21f, 12f, Mathf.Clamp01(lungeTime / 0.16f));
                if (airTarget == null) return Vector2.zero;
                Vector2 travel = AirBiteTravelDelta;
                return airBiteLandingPlatform != null
                    ? Vector2.ClampMagnitude(travel / Time.fixedDeltaTime, 24f)
                    : travel.normalized * 24f;
            }
        }
        private Collider2D airTarget;
        private Collider2D airBiteLandingPlatform;
        private Vector2 AirBiteTravelDelta => airBiteLandingPlatform != null
            ? new Vector2(airTarget.bounds.center.x, airBiteLandingPlatform.bounds.max.y + 0.24f) - body.position
            : (Vector2)airTarget.bounds.center - (body.position + Vector2.up * 0.75f);
        private float lungeTime;
        public bool IsSnapBite { get; private set; }
        public bool IsLightComboBite => IsSnapBite && snapBiteFromLightCombo;
        public float SnapVelocityX => AttackFacing * Mathf.Lerp(12f, 3f, Mathf.Clamp01(elapsed / 0.14f));
        public float CrossBiteVelocityX => !IsCrossBite || elapsed >= 0.4f ? 0f : Mathf.Clamp((CrossPosition((elapsed + Time.fixedDeltaTime) / 0.4f) - body.position.x) / Time.fixedDeltaTime, -28f, 28f);
        public bool IsCrossDashing => IsCrossBite && elapsed < 0.4f;
        public float CrossDashProgress => Mathf.Clamp01(elapsed / 0.4f);
        public int CrossVisualDirection => crossDirection;
        public float CrossTurnYaw => IsCrossBite ? Mathf.SmoothStep(0f, 1f, (elapsed - 0.06f) / 0.18f) * 180f : 0f;
        public int ComboStep { get; private set; }
        public int AttackFacing { get; private set; } = 1;
        public float ChargeAmount => Mathf.Clamp01(chargeTime / fullChargeTime);
        public bool LocksFacing => IsParrying || IsAttacking && !IsRecovering || IsCharging;
        public bool CanDodge => !IsParrying && !IsCritical && (!IsAttacking || IsRecovering);
        public bool IsRecovering => attackCooldownRemaining > 0f || IsAttacking && (!IsDashAttack || !dashStrikeActive) && (isHeavyPounce ? strikeStarted && !IsPouncing : elapsed >= windup + activeTime);
        public bool CanJump => !IsParrying && !IsCritical && (!IsAttacking || IsRecovering) && !IsCharging;
        public bool HasHitPause => hitPause > 0f;
        public float MovementMultiplier => IsParrying || IsCritical || IsCharging ? 0f : IsRecovering || IsAirSpin ? 1f : HasHitPause ? 0f : IsAttacking ? 0.3f : 1f;
        public float AttackProgress => Mathf.Clamp01(elapsed / Mathf.Max(0.01f, windup + activeTime + recovery));
        public bool IsHeavySnap => IsAttacking && IsHeavyAttack && !isHeavyPounce && !IsDashAttack && !IsCrossBite && !IsSnapBite && !IsAirLunge && releasedCharge > 0.15f && elapsed >= windup && elapsed < windup + activeTime;
        public float HeavySnapPulse => IsHeavySnap ? Mathf.Sin(Mathf.Clamp01((elapsed - windup) / activeTime) * Mathf.PI) : 0f;
        public float HeavySnapSpeed => Mathf.Lerp(2.5f, 5f, releasedCharge) * HeavySnapPulse;
        public float HeavySnapLift => Mathf.Lerp(0.04f, 0.12f, releasedCharge) * HeavySnapPulse;
        public bool CanInterruptEnemy => IsHeavyAttack && releasedCharge >= 0.8f;

        [Header("Parry")]
        [SerializeField, Min(0f)] private float parryStartup = 0.055f;
        [SerializeField, Min(0.01f)] private float parryWindow = 0.115f;
        [SerializeField, Min(0f)] private float parryRecovery = 0.24f;
        [SerializeField, Min(0.1f)] private float criticalRange = 1.55f;
        [SerializeField, Min(1)] private int criticalDamage = 50;
        private float parryTime;
        private float parryFlashUntil;
        private TestEnemy criticalTarget;
        private bool criticalHit;
        private float criticalFlashUntil;
        [SerializeField, Min(0f)] private float criticalPlayerRecoil = 1.8f;
        private float criticalRecoilElapsed;
        private bool criticalRecoilActive;

        public float StepCriticalRecoil(float dt)
        {
            if (!criticalRecoilActive) return 0f;
            const float duration = 0.24f;
            float from = criticalRecoilElapsed / duration;
            criticalRecoilElapsed = Mathf.Min(duration, criticalRecoilElapsed + dt);
            float to = criticalRecoilElapsed / duration;
            if (criticalRecoilElapsed >= duration) criticalRecoilActive = false;
            float distance = criticalPlayerRecoil * (Mathf.SmoothStep(0f, 1f, to) - Mathf.SmoothStep(0f, 1f, from));
            return -AttackFacing * distance / dt;
        }
        public bool CriticalFlashing => IsCritical && Time.unscaledTime < criticalFlashUntil;
        public float CriticalLungeDistance { get; private set; }

        public bool TryGetCriticalFocus(out Vector2 point)
        {
            point = default;
            if (!IsCritical || criticalHit || criticalTarget == null || !criticalTarget.IsParried) return false;
            point = criticalTarget.Feet + Vector2.up * 1.12f;
            return true;
        }
        public bool IsParrying => parryTime > 0f;
        public bool IsParryWindowActive => parryTime > parryRecovery && parryTime <= parryRecovery + parryWindow
            && movement != null && movement.IsGrounded && !movement.IsHitStunned;
        public bool IsCritical { get; private set; }
        public bool ParryFlashing => Time.time < parryFlashUntil;
        public float ParryProgress => 1f - parryTime / Mathf.Max(0.01f, parryStartup + parryWindow + parryRecovery);

        private PlayerMovement movement;
        private Rigidbody2D body;
        private PhysicsScene2D physics;
        private readonly Collider2D[] targets = new Collider2D[16];
        private readonly RaycastHit2D[] walls = new RaycastHit2D[8];
        private readonly HashSet<TestEnemy> hitTargets = new HashSet<TestEnemy>();
        private const float HeavyBraceTime = 0.1f;
        private float chargeTime, heavyReleaseDelay, elapsed, windup, activeTime, recovery, queuedLight, hitPause;
        private bool heavyHeld, heavyNeedsRelease, strikeStarted, heavyQueued;
        private int damage;
        private int AttackDamage => playerHealth != null ? playerHealth.ScaleAttackDamage(damage) : damage;
        [SerializeField, Min(1)] private int crossBiteDamage = 18;
        [SerializeField, Min(0.05f), InspectorName("Haltezeit Combo-Variation")] private float crossHoldThreshold = 0.18f;
        private float crossHoldTime;
        private bool crossBiteQueued;
        private bool crossFromDodge;
        private bool crossBiteConnected;
        private bool snapBiteFromLightCombo;
        private Vector2 dashHeavyOrigin;
        private float crossHopStart;
        public float CrossVisualProgress => Mathf.Lerp(crossHopStart, 1f, CrossDashProgress);
        private float crossStartX;
        private float crossEntryVelocity;
        private int crossDirection;
        private float crossDestinationX;
        private Collider2D crossTarget;
        private Vector2 crossApproachStart;
        private float releasedCharge;
        private bool dashStrikeActive;
        private Vector2 lastDashPosition;
        private PlayerHealth playerHealth;
        private bool PlayerActionsBlocked => playerHealth != null && playerHealth.BlocksActions;

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            pounceBody = GetComponent<CapsuleCollider2D>();
            movement = GetComponent<PlayerMovement>();
            body = GetComponent<Rigidbody2D>();
            physics = gameObject.scene.GetPhysicsScene2D();
            AttackFacing = movement.InputFacing();
        }

        private void OnEnable()
        {
            movement = GetComponent<PlayerMovement>();
            body = GetComponent<Rigidbody2D>();
            physics = gameObject.scene.GetPhysicsScene2D();
            CancelAttack();
            heavyHeld = heavyNeedsRelease = false;
        }

        private void OnDisable() { CancelAttack(); RestorePlatforms(true); }

        private bool SpendAttackStamina(float amount)
        {
            TryGetComponent(out PlayerHealth health);
            float before = health != null ? health.Stamina : 0f;
            if (health != null && !health.TrySpendStamina(amount)) return false;

            RecordAttackStamina(health != null ? before - health.Stamina : 0f);
            return true;
        }

        private void RecordAttackStamina(float paid)
        {
            if (Time.time - lastAttackStaminaAt >= 1f) ComboStaminaCost = 0f;
            LastAttackStaminaCost = paid;
            ComboStaminaCost += paid;
            lastAttackStaminaAt = Time.time;
        }

        internal void ResetStaminaReadout()
        {
            LastAttackStaminaCost = ComboStaminaCost = 0f;
            lastAttackStaminaAt = float.NegativeInfinity;
        }

        private void Update()
        {
            if (PauseMenu.BlocksGameplayInput || PlayerActionsBlocked) return;
            if (GetComponent<PlayerDebug>() is PlayerDebug debug && debug.PointerOverMenu) { CancelAttack(); heavyHeld = false; Tick(Time.deltaTime); return; }
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame || pad != null && pad.leftShoulder.wasPressedThisFrame)
                TryStartParry();
            if (mouse != null && mouse.leftButton.wasPressedThisFrame || pad != null && pad.rightShoulder.wasPressedThisFrame)
                QueueLightAttack();
            SetHeavyHeld(mouse != null && mouse.rightButton.isPressed || pad != null && pad.rightTrigger.isPressed);
            Tick(Time.deltaTime);
        }

        public void QueueLightAttack()
        {
            if (PlayerActionsBlocked || movement == null || movement.HasBufferedDodge || movement.IsHitStunned || IsCharging || attackCooldownRemaining > 0f) return;
            heavyQueued = false;
            if (movement.IsDodging)
            {
                heavyQueued = false;
                if (!IsDashAttack && SpendAttackStamina(dashStrikeStaminaCost))
                {
                    StartDashAttack();
                    dashStrikeActive = true;
                    strikeStarted = true;
                    StrikeStarted?.Invoke();
                    lastDashPosition = body.position;
                    FindDashHits();
                }
                return;
            }
            if (IsParrying || IsCritical) return;
            if (!IsAttacking)
            {
                if (!TryStartCritical()) StartLight(0);
            }
            else queuedLight = 0.28f;
        }

        public void SetHeavyHeld(bool held)
        {
            if (PlayerActionsBlocked) return;
            if (IsParrying || IsCritical || movement.HasBufferedDodge) { heavyHeld = held; return; }
            if (movement.IsHitStunned) { heavyHeld = held; return; }
            if (held && !heavyHeld && !movement.IsGrounded && !movement.IsDodging && !IsAttacking && attackCooldownRemaining <= 0f)
            {
                if (airActionUsed) { heavyHeld = true; return; }
                StartAirBite();
                heavyHeld = true;
                return;
            }
            if (held && !heavyHeld && (movement.IsDodging || IsAttacking && !IsHeavyAttack))
            {
                crossApproachStart = body.position;
                crossTarget = SelectCrossTarget();
                crossBiteQueued = true;
                crossFromDodge = movement.IsDodging;
                if (crossFromDodge) dashHeavyOrigin = body.position;
                crossHoldTime = 0f;
                queuedLight = 0f;
                heavyQueued = false;
            }
            if (!held && heavyHeld && crossFromDodge && crossBiteQueued && crossHoldTime < crossHoldThreshold)
            {
                heavyHeld = heavyQueued = false;
                TryStartSnapBite(fromDodge: true);
                return;
            }
            if (crossBiteQueued || IsCrossBite)
            {
                heavyHeld = held;
                return;
            }
            if (!held) { heavyNeedsRelease = false; heavyQueued = false; }
            if (held && attackCooldownRemaining > 0f) heavyQueued = true;
            if (held && !heavyNeedsRelease && (IsAttacking || movement.IsDodging) && !IsCharging)
            {
                heavyQueued = true;
                queuedLight = 0f;
            }
            if (held && attackCooldownRemaining <= 0f && !heavyHeld && !heavyNeedsRelease && !IsAttacking && !IsCharging && movement.IsGrounded && !movement.IsDodging)
                StartHeavyCharge();
            if (!held && heavyHeld && IsCharging && heavyReleaseDelay <= 0f)
            {
                heavyReleaseDelay = Mathf.Max(0f, HeavyBraceTime - chargeTime);
                if (heavyReleaseDelay == 0f) StartHeavy();
            }
            heavyHeld = held;
        }

        private void Tick(float dt)
        {
            if (movement.IsHitStunned) { CancelAttack(); return; }
            attackCooldownRemaining = Mathf.Max(0f, attackCooldownRemaining - dt);
            if (IsParrying)
            {
                bool canStillParry = parryTime > parryRecovery;
                parryTime = Mathf.Max(0f, parryTime - dt);
                if (canStillParry && parryTime <= parryRecovery) ParryMissed?.Invoke();
                return;
            }
            if (IsCritical)
            {
                elapsed += dt;
                if (!criticalHit && elapsed >= windup)
                {
                    criticalHit = true;
                    if (criticalTarget != null && criticalTarget.TakeCritical(this, AttackDamage, AttackFacing))
                    {
                        elapsed = windup;
                        criticalRecoilElapsed = 0f;
                        criticalRecoilActive = true;
                        criticalFlashUntil = Time.unscaledTime + 0.065f;
                        CriticalBiteHit?.Invoke();
                        CameraFeel.CriticalHit(criticalTarget.Feet + Vector2.up * 0.8f, AttackFacing);
                    }
                }
                if (elapsed >= windup + activeTime + recovery) CancelAttack();
                return;
            }
            if (crossBiteQueued && heavyHeld) crossHoldTime += dt;
            if (movement.IsDodging && crossFromDodge && crossBiteQueued && heavyHeld && crossHoldTime >= crossHoldThreshold)
            {
                StartCrossBite(fromDodge: true);
                return;
            }
            if (movement.IsDodging) return;
            if (movement.HasBufferedDodge && CanDodge) { CancelAttack(); return; }
            if (crossFromDodge && crossBiteQueued && (!heavyHeld || crossHoldTime >= crossHoldThreshold))
            {
                if (heavyHeld ? StartCrossBite() : TryStartSnapBite()) return;
            }
            if (dashStrikeActive)
            {
                FindDashHits();
                dashStrikeActive = false;
                elapsed = windup + activeTime;
            }
            if (attackCooldownRemaining <= 0f && heavyQueued && heavyHeld && movement.IsGrounded && !IsAttacking && !IsCharging)
            {
                heavyQueued = false;
                heavyNeedsRelease = false;
                StartHeavyCharge();
            }

            if (IsCharging)
            {
                AttackFacing = movement.InputFacing();
                if (heavyReleaseDelay > 0f)
                {
                    heavyReleaseDelay -= dt;
                    if (heavyReleaseDelay <= 0f) StartHeavy();
                }
                else
                {
                    chargeTime = Mathf.Min(chargeTime + dt, fullChargeTime);
                    if (chargeTime >= fullChargeTime) StartHeavy();
                }
                return;
            }
            if (IsLunging)
            {
                if (!IsAirDive && movement.DownHeld)
                {
                    IsAirDive = true;
                    IsSnapBite = airFreeDash = false;
                    airTarget = null;
                    damage = 16;
                    lungeTime = 0f;
                    windup = 0.65f;
                }
                lungeTime += dt;
                Vector2 origin = body.position + Vector2.up * 0.75f;
                Vector2 delta = airTarget == null ? Vector2.zero : (Vector2)airTarget.ClosestPoint(origin) - origin;
                bool blocked = delta.sqrMagnitude > 0.01f && TerrainBlocks(origin, delta);
                if (IsAirDive)
                {
                    FindHits();
                    if (!movement.IsGrounded && lungeTime < 0.65f) return;
                    FindHits();
                }
                else if (airFreeDash)
                {
                    if (lungeTime < 0.16f) return;
                    CancelAttack();
                    return;
                }
                else if (airTarget != null && !blocked)
                {
                    if (airBiteLandingPlatform != null)
                    {
                        Vector2 travel = AirBiteTravelDelta;
                        if ((travel.y > 0.1f || Mathf.Abs(travel.x) > 0.65f) && lungeTime < 0.4f
                            && !TerrainBlocks(body.position, travel)) return;
                    }
                    else if (delta.magnitude > 0.85f && lungeTime < 0.3f) return;
                }
                IsLunging = false;
                airBiteLandingPlatform = null;
                elapsed = windup;
                body.linearVelocity *= 0.2f;
            }
            queuedLight = Mathf.Max(0f, queuedLight - dt);
            if (hitPause > 0f) { hitPause -= dt; return; }
            if (!IsAttacking || IsPouncing) return;
            float previous = elapsed;
            elapsed += dt;
            if (!movement.HasBufferedDodge && crossBiteQueued && elapsed >= windup + activeTime && (!heavyHeld || crossHoldTime >= crossHoldThreshold))
            {
                if (heavyHeld ? StartCrossBite() : TryStartSnapBite(fromLightCombo: true)) return;
            }
            if (IsCrossBite && elapsed >= 0.24f) AttackFacing = -crossDirection;
            float strikeSoundTime = windup + (IsStandardAttack && !IsHeavyAttack ? 0.035f : 0f);
            if (!strikeStarted && elapsed >= strikeSoundTime)
            {
                if (groundHeavyPending)
                {
                    if (!SpendAttackStamina(heavyStaminaCost))
                    {
                        CancelAttack();
                        return;
                    }
                    groundHeavyPending = false;
                    PlayerDebug.ReportAttack();
                }
                strikeStarted = true;
                StrikeStarted?.Invoke();
                if (isHeavyPounce)
                {
                    IsPouncing = true;
                    elapsed = windup;
                    return;
                }
            }
            if (!isHeavyPounce && elapsed >= windup && previous < windup + activeTime) FindHits();
            if (!movement.HasBufferedDodge && !IsHeavyAttack && !IsAirSpin && queuedLight > 0f && ComboStep < 2 && elapsed >= windup + activeTime + 0.1f)
            {
                queuedLight = 0f;
                if (StartLight(ComboStep + 1)) return;
            }
            if (elapsed >= windup + activeTime + recovery)
            {
                if (crossBiteQueued && !movement.HasBufferedDodge) return;
                FinishAttack();
            }
        }

        private void FinishAttack()
        {
            if (!IsHeavyAttack && ComboStep == 2) attackCooldownRemaining = comboCooldown;
            bool nextHeavy = !movement.HasBufferedDodge && heavyQueued && heavyHeld && !heavyNeedsRelease;
            bool nextLight = !movement.HasBufferedDodge && queuedLight > 0f;
            CancelAttack();
            if (nextHeavy) heavyQueued = true;
            else if (nextLight && attackCooldownRemaining <= 0f) StartLight(0);
        }

        public bool TryStartParry()
        {
            if (PlayerActionsBlocked || movement == null || !movement.IsGrounded || movement.IsDodging || movement.HasBufferedDodge
                || movement.IsHitStunned || IsParrying || IsCharging || IsAttacking) return false;
            if (TryGetComponent(out PlayerHealth health) && !health.TrySpendStamina(parryStaminaCost)) return false;
            AttackFacing = movement.InputFacing();
            parryTime = parryStartup + parryWindow + parryRecovery;
            ParryStarted?.Invoke();
            return true;
        }

        public bool TryParry(TestEnemy enemy, Vector2 strikeDirection)
        {
            if (!IsParryWindowActive || strikeDirection.x * AttackFacing >= 0f)
                return false;
            if (!enemy.TryStaggerFromParry(-strikeDirection.x)) return false;
            parryTime = 0f;
            parryFlashUntil = Time.time + 0.16f;
            ParrySucceeded?.Invoke();
            GetComponent<PlayerVisuals>()?.PlayParry(body.position, AttackFacing);
            PlayerDebug.Report(0, true, body.position + Vector2.up * 1.6f, "PARRY");
            return true;
        }

        private bool TryStartCritical()
        {
            if (!movement.IsGrounded) return false;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = enemyLayers };
            int count = physics.OverlapBox(body.position + Vector2.up, new Vector2(criticalRange * 2f, 2f), 0f, filter, targets);
            TestEnemy closest = null;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var enemy = targets[i].GetComponentInParent<TestEnemy>();
                if (!CanReachCritical(enemy)) continue;
                float next = Mathf.Abs(enemy.Feet.x - body.position.x);
                if (next >= distance) continue;
                closest = enemy;
                distance = next;
            }
            if (closest == null) return false;

            const float criticalWindup = 0.86f;
            if (!closest.LockForCritical(this)) return false;
            RecordAttackStamina(0f);
            body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
            IsHeavyAttack = true;
            ComboStep = 0;
            releasedCharge = 0f;
            damage = criticalDamage;
            windup = criticalWindup;
            activeTime = 0.10f;
            recovery = 0.26f;
            BeginAttack();
            AttackFacing = closest.Feet.x < body.position.x ? -1 : 1;
            IsCritical = true;
            criticalTarget = closest;
            criticalHit = false;
            criticalFlashUntil = 0f;
            CriticalLungeDistance = Mathf.Clamp(distance - 0.38f, 0.18f, 1.17f);
            CriticalBiteStarted?.Invoke(windup);
            return true;
        }

        private bool CanReachCritical(TestEnemy enemy)
        {
            if (enemy == null || !enemy.IsParried) return false;
            Vector2 delta = enemy.Feet - body.position;
            return Mathf.Abs(delta.x) <= criticalRange && Mathf.Abs(delta.y) <= 0.65f
                && !TerrainBlocks(body.position + Vector2.up * 0.75f, delta);
        }

        private bool StartLight(int step)
        {
            // if (!movement.IsGrounded && ReadAimInput().sqrMagnitude < 0.1f)
            if (!movement.IsGrounded)
            {
                if (airSpinUsed || !SpendAttackStamina(airSpinStaminaCost)) return false;
                airSpinUsed = true;
                IsCharging = IsDashAttack = IsHeavyAttack = false;
                ComboStep = 0;
                damage = 10;
                releasedCharge = 0f;
                windup = 0.06f;
                activeTime = 0.24f;
                recovery = 0.13f;
                BeginAttack();
                IsAirSpin = true;
                return true;
            }
            if (!SpendAttackStamina(lightStaminaCost)) return false;
            ComboStep = step;
            IsHeavyAttack = false;
            IsDashAttack = false;
            releasedCharge = 0f;
            IsCharging = false;
            damage = lightDamage + (step == 2 ? 4 : step);
            windup = step == 2 ? 0.17f : 0.1f;
            activeTime = 0.1f;
            recovery = step == 2 ? 0.12f : 0.1f;
            BeginAttack();
            return true;
        }

        private void StartHeavyCharge()
        {
            if (playerHealth != null && !playerHealth.CanSpendStamina(heavyStaminaCost))
            {
                heavyNeedsRelease = true;
                return;
            }

            IsCharging = true;
            StrikeCharged?.Invoke();
            chargeTime = heavyReleaseDelay = 0f;
            AttackFacing = movement.InputFacing();
        }

        private void StartHeavy()
        {
            heavyNeedsRelease = heavyHeld;
            IsDashAttack = false;
            float amount = ChargeAmount;
            releasedCharge = amount;
            IsCharging = false;
            IsHeavyAttack = true;
            ComboStep = 0;
            damage = Mathf.RoundToInt(Mathf.Lerp(heavyDamage, fullyChargedDamage, amount));
            bool pounce = amount >= PounceChargeThreshold;
            windup = pounce ? 0.07f : 0.13f;
            activeTime = pounce ? Mathf.Lerp(0.16f, 0.31f, amount) : 0.14f;
            recovery = pounce ? PounceRecovery : 0.18f;
            BeginAttack(report: false);
            groundHeavyPending = true;
            isHeavyPounce = pounce;
            pounceElapsed = 0f;
            pounceStoppedOnContact = false;
            pounceDistance = Mathf.Lerp(0.9f, movement.MaxDodgeDistance, amount);
            HeavyReleased?.Invoke();
        }

        internal bool StepHeavyPounce(float dt)
        {
            if (!IsPouncing) return false;
            if (pounceElapsed >= activeTime)
            {
                IsPouncing = false;
                elapsed = windup + activeTime;
                float exitSpeed = pounceStoppedOnContact ? 0f
                    : movement.LimitPounceExitSpeed(pounceDistance / activeTime * (1f - PounceSpeedLoss), AttackFacing);
                body.linearVelocity = new Vector2(AttackFacing * exitSpeed, Mathf.Min(0f, body.linearVelocity.y));
                if (!pounceStoppedOnContact)
                {
                    recovery = 0f;
                    FinishAttack();
                }
                return false;
            }

            float from = pounceElapsed / activeTime;
            pounceElapsed = Mathf.Min(activeTime, pounceElapsed + dt);
            float to = pounceElapsed / activeTime;
            float height = Mathf.Lerp(0.23f, 0.52f, releasedCharge);
            float travel = pounceDistance * (to - from) * (1f + PounceSpeedLoss * (1f - to - from));
            float lift = 4f * height * (to * (1f - to) - from * (1f - from));
            Vector2 delta = new Vector2(AttackFacing * travel, lift);
            Vector2 direction = delta.normalized;
            float distance = delta.magnitude;

            var terrainFilter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            int terrainCount = pounceBody.Cast(direction, terrainFilter, walls, distance);
            for (int i = 0; i < terrainCount; i++)
            {
                var wall = walls[i];
                if (IsOneWay(wall.collider) || wall.normal.y > 0.6f ||
                    wall.collider.bounds.max.y <= pounceBody.bounds.min.y + 0.03f ||
                    Vector2.Dot(wall.normal, direction) >= -0.01f) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, wall.distance - 0.02f));
                pounceStoppedOnContact = true;
                pounceElapsed = activeTime;
            }

            Bounds box = PounceHitbox(body.position);
            var enemyFilter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = enemyLayers };
            int count = physics.BoxCast(box.center, box.size, 0f, direction, distance, enemyFilter, pounceHits);
            TestEnemy firstEnemy = null;
            float firstDistance = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = pounceHits[i];
                var enemy = hit.collider.GetComponentInParent<TestEnemy>();
                if (enemy == null || enemy.IsDead || enemy.Health <= 0 || hit.distance > firstDistance ||
                    (hit.collider.bounds.center.x - body.position.x) * AttackFacing < 0f) continue;
                Vector2 origin = body.position + Vector2.up * 0.78f;
                if (TerrainBlocks(origin, (Vector2)hit.collider.ClosestPoint(origin) - origin)) continue;
                firstEnemy = enemy;
                firstDistance = hit.distance;
            }

            if (firstEnemy != null && firstEnemy.TakeDamage(AttackDamage, Vector2.right * AttackFacing, CanInterruptEnemy, true))
            {
                distance = firstDistance;
                pounceStoppedOnContact = true;
                pounceElapsed = activeTime;
                CameraFeel.Hit(false, true);
            }

            body.linearVelocity = direction * (distance / dt);
            return true;
        }

        private Bounds PounceHitbox(Vector2 feet)
            => new Bounds(feet + new Vector2(AttackFacing * 0.81f, 0.78f), new Vector3(0.74f, 0.68f, 0f));

        private void StartDashAttack()
        {
            IsCharging = false;
            IsHeavyAttack = true;
            IsDashAttack = true;
            ComboStep = 0;
            releasedCharge = 0f;
            damage = heavyDamage;
            windup = 0.06f;
            activeTime = 0.14f;
            recovery = 0.15f;
            BeginAttack();
        }

        private void StartAirBite()
        {
            if (!SpendAttackStamina(airHeavyStaminaCost)) return;
            airActionUsed = true;
            if (movement.DownHeld)
            {
                StartAirTravel(true);
                return;
            }
            Vector2 origin = body.position + Vector2.up * 0.75f;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = enemyLayers };
            int count = physics.OverlapCircle(origin, airBiteRange, filter, targets);
            Collider2D nearest = null;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var enemy = targets[i].GetComponentInParent<TestEnemy>();
                if (enemy == null || enemy.IsDead) continue;
                Vector2 delta = (Vector2)targets[i].bounds.center - origin;
                if (delta.sqrMagnitude >= best) continue;
                var terrain = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
                if (TerrainBlocks(origin, delta)) continue;
                best = delta.sqrMagnitude;
                nearest = targets[i];
            }
            if (nearest == null) { StartAirTravel(false); return; }
            StartSnapBite();
            IsAirLunge = true;
            airTarget = nearest;
            airBiteLandingPlatform = FindAirBiteLandingPlatform(nearest);
            IgnorePlatforms();
            AttackFacing = nearest.bounds.center.x >= origin.x ? 1 : -1;
            windup = 0.3f;
            IsLunging = true;
            lungeTime = 0f;
        }

        public float DiveNoseAngle
        {
            get
            {
                if (!IsAirDive || movement.IsGrounded || !IsLunging) return 0f;
                Vector2 origin = body.position + Vector2.up * 0.1f;
                int count = physics.Raycast(origin, Vector2.down, 2.5f,
                    new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers }, walls);
                float clearance = 2.4f;
                for (int i = 0; i < count; i++)
                {
                    if (walls[i].normal.y < 0.5f) continue;
                    clearance = Mathf.Min(clearance, Mathf.Max(0f, walls[i].distance - 0.1f));
                }
                return 70f * Mathf.SmoothStep(0f, 1f, clearance / 2.4f);
            }
        }

        private void StartAirTravel(bool dive)
        {
            StartSnapBite();
            IsSnapBite = false;
            IsAirLunge = IsLunging = true;
            IsAirDive = dive;
            airFreeDash = !dive;
            damage = dive ? 16 : 0;
            windup = 0.65f;
            activeTime = 0.12f;
            recovery = 0.08f;
            lungeTime = 0f;
        }

        private static bool IsOneWay(Collider2D collider)
        {
            return collider != null && collider.usedByEffector && collider.GetComponent<PlatformEffector2D>() != null;
        }

        private Collider2D FindAirBiteLandingPlatform(Collider2D target)
        {
            Bounds bounds = target.bounds;
            var origin = new Vector2(bounds.center.x, bounds.min.y + 0.12f);
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            int count = physics.Raycast(origin, Vector2.down, 0.36f, filter, walls);
            for (int i = 0; i < count; i++)
            {
                var platform = walls[i].collider;
                if (walls[i].normal.y > 0.5f && IsOneWay(platform)
                    && body.position.y < platform.bounds.max.y - 0.04f)
                    return platform;
            }
            return null;
        }

        private bool TerrainBlocks(Vector2 origin, Vector2 delta)
        {
            int count = physics.Raycast(origin, delta.normalized, delta.magnitude,
                new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers }, walls);
            for (int i = 0; i < count; i++) if (!IsOneWay(walls[i].collider)) return true;
            return false;
        }

        private void IgnorePlatforms()
        {
            var own = GetComponent<Collider2D>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var platform in root.GetComponentsInChildren<PlatformEffector2D>())
            {
                if (platform.gameObject.scene != gameObject.scene) continue;
                foreach (var collider in platform.GetComponents<Collider2D>())
                {
                    if (!collider.usedByEffector || Physics2D.GetIgnoreCollision(own, collider)) continue;
                    Physics2D.IgnoreCollision(own, collider, true);
                    ignoredPlatforms.Add(collider);
                }
            }
        }

        private void RestorePlatforms(bool force)
        {
            var own = GetComponent<Collider2D>();
            for (int i = ignoredPlatforms.Count - 1; i >= 0; i--)
            {
                var platform = ignoredPlatforms[i];
                if (!force && (IsLunging || platform != null && own.bounds.Intersects(platform.bounds))) continue;
                if (platform != null) Physics2D.IgnoreCollision(own, platform, false);
                ignoredPlatforms.RemoveAt(i);
            }
        }

        private bool TryStartSnapBite(bool fromLightCombo = false, bool fromDodge = false)
        {
            crossBiteQueued = crossFromDodge = false;
            if (!SpendAttackStamina(snapBiteStaminaCost)) return false;

            if (fromDodge) movement.ContinueDodgeIntoAttack();
            StartSnapBite(fromLightCombo);
            return true;
        }

        private void StartSnapBite(bool fromLightCombo = false)
        {
            crossBiteQueued = crossFromDodge = dashStrikeActive = false;
            IsCharging = IsDashAttack = IsCrossBite = false;
            IsHeavyAttack = true;
            heavyNeedsRelease = true;
            releasedCharge = 0f;
            damage = 15;
            windup = 0.04f;
            activeTime = 0.1f;
            recovery = 0.1f;
            BeginAttack();
            IsSnapBite = true;
            snapBiteFromLightCombo = fromLightCombo;
        }

        private float CrossPosition(float progress)
        {
            float time = Mathf.Clamp01(progress) * 0.4f;
            if (time >= 0.24f)
            {
                float u = (time - 0.24f) / 0.16f;
                return crossDestinationX + crossDirection * 3f * 0.16f * (u - u * u * 0.5f);
            }
            float t = time / 0.24f;
            float t2 = t * t;
            float t3 = t2 * t;
            float distance = crossDestinationX - crossStartX;
            float entry = Mathf.Max(6f, crossEntryVelocity * crossDirection);
            float tangent = Mathf.Sign(distance) * Mathf.Min(entry * 0.24f, Mathf.Abs(distance) * 3f);
            return (2f * t3 - 3f * t2 + 1f) * crossStartX + (t3 - 2f * t2 + t) * tangent
                + (-2f * t3 + 3f * t2) * crossDestinationX + (t3 - t2) * crossDirection * 3f * 0.24f;
        }
        private bool StartCrossBite(bool fromDodge = false)
        {
            crossBiteQueued = crossFromDodge = false;
            if (!SpendAttackStamina(crossBiteStaminaCost)) return false;

            crossHopStart = fromDodge ? movement.DodgeProgress : 0f;
            if (fromDodge) movement.ContinueDodgeIntoAttack();
            dashStrikeActive = false;
            crossBiteConnected = false;
            heavyQueued = false;
            IsCharging = IsDashAttack = false;
            IsHeavyAttack = IsCrossBite = true;
            heavyNeedsRelease = true;
            ComboStep = 0;
            damage = crossBiteDamage;
            releasedCharge = 0f;
            windup = 0.24f;
            activeTime = 0.16f;
            recovery = 0.2f;
            BeginAttack();
            crossEntryVelocity = body.linearVelocity.x;
            crossStartX = body.position.x;
            crossDirection = AttackFacing;
            if (crossTarget == null || crossTarget.GetComponentInParent<TestEnemy>().IsDead) crossTarget = SelectCrossTarget();
            crossDestinationX = body.position.x + crossDirection * 2.5f;
            if (crossTarget != null)
            {
                float edge = crossDirection > 0 ? crossTarget.bounds.max.x : crossTarget.bounds.min.x;
                crossDestinationX = edge + crossDirection * 0.65f;
            }
            return true;
        }

        private Collider2D SelectCrossTarget()
        {
            Vector2 origin = body.position + Vector2.up * 0.8f;
            Vector2 aim = Vector2.right * movement.InputFacing();
            var pad = Gamepad.current;
            if (pad != null && pad.leftStick.ReadValue().sqrMagnitude > 0.2f) aim = pad.leftStick.ReadValue().normalized;
            var keys = Keyboard.current;
            if (keys != null)
            {
                float y = (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f);
                if (y != 0f) aim = new Vector2(aim.x, y).normalized;
            }
            int count = physics.OverlapCircle(origin, 5.5f, new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = enemyLayers }, targets);
            Collider2D best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var enemy = targets[i].GetComponentInParent<TestEnemy>();
                if (enemy == null || enemy.IsDead) continue;
                Vector2 delta = (Vector2)targets[i].bounds.center - origin;
                if (delta.x * movement.InputFacing() < -0.3f || Mathf.Abs(delta.y) > 1.6f || TerrainBlocks(origin, delta)) continue;
                float score = Vector2.Dot(aim, delta.normalized) * 2f - delta.magnitude;
                if (score > bestScore) { bestScore = score; best = targets[i]; }
            }
            if (best == null)
            {
                float nearest = 2.6f;
                for (int i = 0; i < count; i++)
                {
                    var enemy = targets[i].GetComponentInParent<TestEnemy>();
                    if (enemy == null || enemy.IsDead) continue;
                    Vector2 delta = (Vector2)targets[i].ClosestPoint(origin) - origin;
                    if (Mathf.Abs(delta.y) > 1.6f || delta.magnitude >= nearest || TerrainBlocks(origin, delta)) continue;
                    nearest = delta.magnitude;
                    best = targets[i];
                }
            }
            return best;
        }

        public float LimitDodgeSpeed(float speed, int direction)
        {
            if (!crossBiteQueued || !crossFromDodge || !heavyHeld || crossTarget == null) return speed;
            if (TryGetComponent(out PlayerHealth health) && !health.CanSpendStamina(crossBiteStaminaCost)) return speed;
            float edge = direction > 0 ? crossTarget.bounds.max.x : crossTarget.bounds.min.x;
            float remaining = Mathf.Max(0f, (edge + direction * 0.65f - body.position.x) * direction);
            return Mathf.Min(speed, Mathf.Sqrt(2f * 90f * remaining), remaining / Time.fixedDeltaTime);
        }

        private void BeginAttack(bool report = true)
        {
            IsAirSpin = IsAirLunge = IsLunging = IsAirDive = airFreeDash = false;
            airTarget = null;
            IsSnapBite = false;
            IsAttacking = true;
            elapsed = queuedLight = hitPause = 0f;
            strikeStarted = false;
            // attackAim = ReadAimInput();
            AttackFacing = movement.InputFacing();
            attackAim = Vector2.right * AttackFacing;
            hitTargets.Clear();
            if (report) PlayerDebug.ReportAttack();
        }

        private void FindHits()
        {
            Bounds box = AttackHitbox;
            Vector2 origin = body.position + Vector2.up * 0.75f;
            FindHitsAt(box, origin, AttackHitboxAngle);
        }

        private void FixedUpdate()
        {
            RestorePlatforms(false);
            if (dashStrikeActive) FindDashHits();
        }

        private void FindDashHits()
        {
            Vector2 end = body.position;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(lastDashPosition, end) / 0.3f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 origin = Vector2.Lerp(lastDashPosition, end, (float)i / steps) + Vector2.up * 0.75f;
                FindHitsAt(DashHitbox(origin - Vector2.up * 0.75f), origin);
            }
            lastDashPosition = end;
        }

        private void FindHitsAt(Bounds box, Vector2 origin, float angle = 0f)
        {
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = enemyLayers };
            int count = IsAirSpin ? physics.OverlapCircle(box.center, 1.6f, filter, targets) : physics.OverlapBox(box.center, box.size, angle, filter, targets);
            for (int i = 0; i < count; i++)
            {
                var enemy = targets[i].GetComponentInParent<TestEnemy>();
                if (enemy == null || hitTargets.Contains(enemy)) continue;
                Vector2 contact = targets[i].ClosestPoint(origin);
                Vector2 direction = contact - origin;
                var terrain = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
                if (direction.sqrMagnitude > 0.001f && (IsAirLunge ? TerrainBlocks(origin, direction) : physics.Raycast(origin, direction.normalized, direction.magnitude, terrain, walls) > 0)) continue;
                hitTargets.Add(enemy);
                if (!enemy.TakeDamage(AttackDamage, IsDirectionalAttack ? attackAim : Vector2.right * AttackFacing,
                    CanInterruptEnemy, IsHeavyAttack && !IsDashAttack)) continue;
                if (IsCrossBite && !crossBiteConnected)
                {
                    crossBiteConnected = true;
                    CrossBiteHit?.Invoke();
                }
                CameraFeel.Hit(false, IsHeavyAttack);
            }
        }

        public void CancelAttack()
        {
            if (IsParrying && parryTime > parryRecovery) ParryMissed?.Invoke();
            parryTime = 0f;
            if (IsCritical) CriticalBiteEnded?.Invoke();
            IsCritical = false;
            criticalRecoilActive = false;
            if (criticalTarget != null) criticalTarget.ReleaseCritical(this);
            criticalTarget = null;
            if (IsCharging) heavyNeedsRelease = true;
            IsAirSpin = IsAirLunge = IsLunging = IsAirDive = airFreeDash = false;
            airTarget = null;
            IsAttacking = IsCharging = IsDashAttack = IsCrossBite = IsSnapBite = false;
            groundHeavyPending = isHeavyPounce = IsPouncing = false;
            crossBiteQueued = false;
            dashStrikeActive = false;
            heavyQueued = false;
            elapsed = queuedLight = hitPause = 0f;
            hitTargets.Clear();
        }

        private Bounds DashHitbox(Vector2 feet)
        {
            const float rearReach = 0.6f;
            Vector2 center = feet + new Vector2(AttackFacing * (dashForwardReach - rearReach) * 0.5f, 0.75f);
            return new Bounds(center, new Vector3(dashForwardReach + rearReach, 1.25f, 0f));
        }
        public Bounds AttackHitbox
        {
            get
            {
                bool heavy = IsCharging || IsAttacking && IsHeavyAttack;
                float reach = heavy ? heavyReach : lightReach;
                int direction = IsAttacking ? AttackFacing : GetComponent<PlayerMovement>().Facing;
                Vector2 feet = Application.isPlaying ? GetComponent<Rigidbody2D>().position : (Vector2)transform.position;
                if (isHeavyPounce) return PounceHitbox(feet);
                if (IsDashAttack) return DashHitbox(feet);
                if (IsAirDive) return new Bounds(feet + Vector2.up * 0.35f, new Vector3(2.4f, 1.6f, 0f));
                if (IsAirSpin) return new Bounds(feet + Vector2.up * 0.75f, new Vector3(3.2f, 3.2f, 0f));
                if (IsCrossBite) return new Bounds(feet + new Vector2(direction * 0.95f, 0.75f), new Vector3(1.9f, 1.25f, 0f));
                if (IsSnapBite && !IsDirectionalAttack) return new Bounds(feet + new Vector2(direction * 1f, 0.75f), new Vector3(1.9f, 1.1f, 0f));
                if (IsDirectionalAttack) return new Bounds(feet + Vector2.up * 0.75f + attackAim * ((IsSnapBite ? 1.9f : reach) * 0.5f + 0.25f), new Vector3(IsSnapBite ? 1.9f : reach, IsSnapBite ? 1.1f : 1.25f, 0f));
                return new Bounds(feet + new Vector2(direction * (reach * 0.5f + 0.25f), 0.75f), new Vector3(reach, 1.25f, 0f));
            }
        }

        private void OnDrawGizmos()
        {
            if (!showHitbox) return;
            Bounds box = AttackHitbox;
            bool active = DebugAttackActive;
            Gizmos.color = active ? Color.red : IsCharging || IsHeavyAttack && IsAttacking ? new Color(1f, 0.55f, 0.15f) : Color.cyan;
            if (IsAirSpin) Gizmos.DrawWireSphere(box.center, 1.6f);
            else
            {
                var previous = Gizmos.matrix;
                Gizmos.matrix = Matrix4x4.TRS(box.center, Quaternion.Euler(0f, 0f, AttackHitboxAngle), Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, box.size);
                Gizmos.matrix = previous;
            }
        }
        private void OnApplicationFocus(bool focused) { if (!focused) { CancelAttack(); heavyHeld = false; } }
    }
}
