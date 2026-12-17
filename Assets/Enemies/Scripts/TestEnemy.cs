using System.Collections.Generic;
using System.Diagnostics;
using System.Resources;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AshenPaw
{
    public enum AttackCue
    {
        SimpleWindup, WhirlwindWindup, LungeWindup, Swing, WhirlwindTurn, FinisherSwing, LungeStep, LungeStrike
    }
    public enum DamageType
    {
        BluntForce, Slash, Magic
    }
    [RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
    public abstract class TestEnemy : MonoBehaviour
    {
        protected enum State
        {
            Idle, Chase, Windup, Attack, SecondWindup, SecondAttack, ThirdWindup, ThirdAttack,
            LungeWindup, LungeStep, LungeAttack, Recover, Hurt, Dead, Breaking, Reviving, Parried
        }



        [SerializeField, InspectorName("Hitbox anzeigen")] private bool showHitbox = true;
        [SerializeField] private bool dummyMode = true;
        [SerializeField] private bool allowModeSwitch = true;
        [SerializeField] private BoxCollider2D trainingGround;
        [SerializeField] private float dummyScale = 1.3f;
        [SerializeField] private float skeletonScale = 1.8f;
        protected float Size => dummyMode ? dummyScale : skeletonScale;
        [SerializeField, Min(0.2f)] private float parryStun = 1.55f;
        [SerializeField, Min(0f)] private float parryRecoil = 2.8f;
        [SerializeField] protected float moveSpeed = 1.5f;
        [SerializeField] protected float followRange = 12f;
        [SerializeField] protected float attackRange = 1.4f;
        [SerializeField] protected float windupDuration = 0.7f;
        [SerializeField] protected float attackDuration = 0.22f;
        [SerializeField] protected float recoveryDuration = 0.65f;
        [SerializeField] protected float secondAttackDuration = 0.18f;
        [SerializeField, Min(0f)] protected float lungeRange = 2.35f;
        [SerializeField, Min(0.02f)] protected float lungeWindupDuration = 0.76f;
        [SerializeField, Min(0.02f)] protected float lungeStepDuration = 0.36f;
        [SerializeField, Min(0f)] protected float lungeSpeed = 8.5f;
        [SerializeField, Min(0.02f)] protected float lungeAttackDuration = 0.20f;
        [SerializeField, Min(0f)] protected float lungeRecoveryDuration = 0.82f;
        [SerializeField, Min(0f)] protected float missRecoveryExtra = 0.30f;
        [SerializeField, Min(0f)] private float interruptRecoveryDuration = 0.44f;
        [SerializeField] protected LayerMask terrainLayers = ~((1 << 8) | (1 << 9));
        [SerializeField] private Transform visuals;
        [SerializeField] protected SpriteRenderer spriteRenderer;
        [SerializeField] protected Sprite[] skeletonIdle, skeletonWalk, skeletonWindup, skeletonAttack, skeletonRecover, skeletonHit, skeletonDeath;
        [SerializeField] protected Sprite[] skeletonLungeWindup;
        [SerializeField] private Sprite[] dummyIdle, dummyHit, dummyBreak;
        [SerializeField] private SpriteRenderer healthFill;
        [SerializeField] private Transform healthBar;
        [SerializeField] private TextMesh status;
        [SerializeField] private TextMesh enemyName;
        [SerializeField] private Sprite effectSprite;
        [SerializeField] private Material effectMaterial;

        public bool DummyMode => dummyMode;
        [SerializeField, Min(0)] private int ashReward = 40;
        [SerializeField] private DamageType damageType;
        public int Health { get; private set; }
        public int MaxHealth => dummyMode ? 500 : EnemyHealth + Defeats * (25 + 5 * (Defeats - 1));
        protected virtual int EnemyHealth => 100;
        protected BoxCollider2D TrainingGround => trainingGround;
        internal bool LevelsUp => trainingGround != null && !dummyMode;
        internal int TrainingLevel { get; private set; } = 1;
        private int Defeats => TrainingLevel - 1;
        private const float RespawnDelay = 3f;
        private const float SkeletonDeathDuration = 2.3f;
        protected virtual float DeathDuration => SkeletonDeathDuration;
        protected virtual float PracticeRespawnTime(float delay) => delay;
        protected virtual bool UsesSharedAttackCues => true;
        private const int WaveLevelStep = 2;
        [SerializeField] private TestEnemy[] wavePrefabs;
        private bool IsWaveHost => wavePrefabs != null && wavePrefabs.Length > 0;
        private const float CourtyardMoveMultiplier = 1.2f;
        private bool defeated;
        private TestEnemy waveLeader;
        private int waveSlot;
        private List<TestEnemy> waveMembers;
        public bool IsDead => state == State.Dead || state == State.Reviving;

        public event System.Action<bool> DamageTaken;
        public event System.Action<AttackCue> AttackCueStarted;
        public event System.Action Death;
        public event System.Action Revive;
        public event System.Action Footstep;
        [SerializeField] private int[] walkStepFrames = { 3, 9 };


        private int lastWalkFrame = -1;
        private TestStage.EnemyPractice practice;
        protected Rigidbody2D body;
        private CapsuleCollider2D capsule;
        protected PhysicsScene2D physics;
        protected PlayerHealth target;
        protected PlayerVisuals targetVisuals;
        protected float dustBudget;
        private Collider2D targetCollider;
        private Rigidbody2D targetBody;
        protected readonly RaycastHit2D[] rays = new RaycastHit2D[8];
        private readonly Collider2D[] hitResults = new Collider2D[8];
        protected Vector2 spawnPosition;
        protected State state;
        protected float stateTime;
        private float flashTime;
        protected int facing = -1;
        private bool hitAttempted;
        protected bool attackLanded;
        protected bool lungeSelected;
        protected float lungeEndX;
        private float? plannedAttackDistance;
        protected bool followUpSelected;
        protected float hurtDuration;
        [SerializeField, Min(0f)] private float criticalKnockback = 16f;
        private float parryStunRemaining;
        private PlayerCombat criticalOwner;
        private float criticalRecoilTime;
        public bool IsParried => !dummyMode && state == State.Parried;
        public Vector2 Feet => body.position;

        protected void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            capsule = GetComponent<CapsuleCollider2D>();
            physics = gameObject.scene.GetPhysicsScene2D();
            spawnPosition = body.position;
            practice = GetComponentInParent<TestStage.EnemyPractice>();
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            FindPlayer();
            SetDummyMode(dummyMode);
        }

        protected void Start()
        {
            if (!IsWaveHost) return;
            body.simulated = false;
            Health = 0;
            state = State.Dead;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            SpawnWave(revive: false);
        }

        private void FindPlayer()
        {
            var candidates = FindObjectsByType<PlayerHealth>();
            foreach (var candidate in candidates)
            {
                if (candidate.gameObject.scene != gameObject.scene) continue;
                target = candidate;
                targetVisuals = target.GetComponent<PlayerVisuals>();
                targetCollider = target.GetComponent<Collider2D>();
                targetBody = target.GetComponent<Rigidbody2D>();
                if (targetCollider != null) Physics2D.IgnoreCollision(capsule, targetCollider);
                break;
            }
        }

        protected void Update()
        {
            if (PauseMenu.BlocksGameplayInput) return;
            if (LevelsUp && waveLeader == null && Keyboard.current?.rKey.wasPressedThisFrame == true
                && target != null && !target.BlocksActions && targetBody != null)
            {
                var bounds = trainingGround.bounds;
                if (targetBody.position.x >= bounds.min.x && targetBody.position.x <= bounds.max.x)
                    targetBody.GetComponent<PlayerMovement>()?.Respawn();
            }
            if (allowModeSwitch && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                SetDummyMode(!dummyMode);
        }

        public void SetDummyMode(bool enabled)
        {
            criticalOwner = null;
            criticalRecoilTime = 0f;
            dummyMode = enabled;
            plannedAttackDistance = null;
            lungeSelected = followUpSelected = attackLanded = false;
            dustBudget = 0f;
            stateTime = parryStunRemaining = hurtDuration = 0f;
            Health = MaxHealth;
            capsule.enabled = true;
            if (targetCollider != null && gameObject.activeInHierarchy)
                Physics2D.IgnoreCollision(capsule, targetCollider);
            capsule.size = BodySize * Size;
            capsule.offset = Vector2.up * (capsule.size.y * 0.5f);
            body.bodyType = enabled ? RigidbodyType2D.Kinematic : RigidbodyType2D.Dynamic;
            body.gravityScale = enabled ? 0f : GravityScale;
            body.position = spawnPosition;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            facing = -1;
            flashTime = 0f;
            ResetBehavior();
            ChangeState(State.Idle);
            UpdatePresentation();
        }

        internal void ResetAfterPlayerDeath()
        {
            if (waveLeader != null) return;
            TrainingLevel = 1;
            defeated = false;
            if (IsWaveHost) SpawnWave(revive: false);
            else if (body != null) SetDummyMode(dummyMode);
        }

        protected void FixedUpdate()
        {
            if (TestStage.Gravestone.RestingPlayer != null)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }
            if (IsWaveHost)
            {
                if (WaveCleared())
                {
                    TrainingLevel++;
                    SpawnWave(revive: true);
                }
                return;
            }
            float dt = Time.fixedDeltaTime;
            Tick(dt);
            ApplySpacing();
            UpdateAttackDust(dt);
        }

        protected bool IsWindingUp => state is State.Windup or State.SecondWindup or State.ThirdWindup or State.LungeWindup or State.LungeStep;
        protected bool IsSwinging => state is State.Attack or State.SecondAttack or State.ThirdAttack or State.LungeAttack;
        protected float MovementMultiplier => LevelsUp ? CourtyardMoveMultiplier : 1f;
        protected virtual bool IsWhirlwind => false;
        protected virtual float FirstSwingWindup => windupDuration;
        protected virtual float AttackRecoveryDuration => lungeSelected ? lungeRecoveryDuration : recoveryDuration;
        protected virtual float SwingPace(float progress) => Mathf.Lerp(1f, 0.55f, progress);
        protected virtual string EnemyName => "Skeleton";
        protected virtual bool RevivesAutomatically => true;
        protected virtual bool CanParryAttack => true;
        protected virtual bool ShowName => false;
        protected virtual bool CanFlinch(bool heavy) => heavy || state is State.Idle or State.Chase or State.Hurt;
        protected abstract int AttackPower(bool heavy);
        protected virtual Vector2 BodySize => new Vector2(0.8f, 1.5f);
        protected virtual float WallCheckHeight => 0.7f;
        protected virtual float SightHeight => 0.75f;
        protected virtual float HealthBarHeight => 1.65f;
        protected virtual float VerticalPoseScale => 1f;
        protected virtual float GravityScale => 4f;
        protected virtual float CorpseGravity => 0f;
        protected virtual void ResetBehavior() { }
        protected virtual bool OutsideSpawnRange(Vector2 position) => false;
        protected virtual void TurnForAttack(State next) { }
        protected virtual void UpdateAttackDust(float dt) { }
        protected abstract void TickCombat(float dt);
        protected abstract (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState();

        public float DebugHitStunRemaining => state == State.Hurt ? Mathf.Max(0f, hurtDuration - stateTime) : 0f;
        public bool DebugIsAttacking => IsWindingUp || IsSwinging;
        public bool DebugAttackActive => IsSwinging;
        public string DebugInfo => (dummyMode ? "Dummy" : EnemyName) + "  " + Health + "/" + MaxHealth + " HP  |  " + state;

        private void Tick(float dt)
        {
            if (target != null && target.BlocksActions)
            {
                Stop();
                return;
            }
            stateTime += dt;
            flashTime = Mathf.Max(0f, flashTime - dt);
            if (practice != null && state is (State.Dead or State.Breaking))
            {
                if (stateTime >= PracticeRespawnTime(practice.RespawnDelay)) SetDummyMode(dummyMode);
                return;
            }
            if (dummyMode)
            {
                body.linearVelocity = Vector2.zero;
                if (state == State.Breaking && stateTime >= 0.9f) { Health = MaxHealth; ChangeState(State.Idle); }
                else if (state == State.Hurt && stateTime >= hurtDuration) ChangeState(State.Idle);
                return;
            }
            if (state == State.Dead)
            {
                if (LevelsUp && defeated || !RevivesAutomatically || stateTime < RespawnDelay) return;
                if (LevelsUp || body.position.y < -10f) body.position = spawnPosition;
                ChangeState(State.Reviving);
                Revive?.Invoke();
                return;
            }
            if (state == State.Reviving)
            {
                if (stateTime >= SkeletonDeathDuration)
                {
                    defeated = false;
                    Health = MaxHealth;
                    capsule.enabled = true;
                    if (LevelsUp)
                    {
                        if (targetCollider != null) Physics2D.IgnoreCollision(capsule, targetCollider);
                        IgnoreWaveCollisions();
                    }
                    body.bodyType = RigidbodyType2D.Dynamic;
                    body.gravityScale = GravityScale;
                    ChangeState(State.Idle);
                }
                return;
            }
            if (body.position.y < -10f) { Die(); return; }
            if (IsParried)
            {
                if (criticalOwner != null) { Stop(); return; }
                parryStunRemaining -= dt;
                body.linearVelocity = new Vector2(Mathf.MoveTowards(body.linearVelocity.x, 0f, 22f * dt), body.linearVelocity.y);
                if (parryStunRemaining <= 0f) ChangeState(State.Idle);
                return;
            }
            if (target == null) { FindPlayer(); Stop(); return; }
            if (target.GetComponent<PlayerDebug>() is PlayerDebug debug && debug.HiddenFromEnemies) { Stop(); ChangeState(State.Idle); return; }
            if (state == State.Hurt)
            {
                if (criticalRecoilTime > 0f)
                {
                    criticalRecoilTime = Mathf.Max(0f, criticalRecoilTime - dt);
                    body.linearVelocity = new Vector2(Mathf.MoveTowards(body.linearVelocity.x, 0f, 27f * dt), body.linearVelocity.y);
                }
                else Stop();
                if (stateTime >= hurtDuration && criticalRecoilTime <= 0f) ChangeState(State.Idle);
                return;
            }
            TickCombat(dt);
        }

        protected void Pursue(float longRange, float followUpChance, float lungeStopDistance, float minimumLungeTravel)
        {
            Vector2 targetPosition = targetBody != null ? targetBody.position : (Vector2)target.transform.position;
            Vector2 difference = targetPosition - body.position;
            bool outOfRange = LevelsUp ? !InsideCourtyard(targetPosition.x)
                : difference.sqrMagnitude > followRange * followRange;
            outOfRange |= OutsideSpawnRange(targetPosition);
            if (outOfRange)
            {
                plannedAttackDistance = null;
                Stop();
                ChangeState(State.Idle);
                return;
            }
            float horizontalDistance = Mathf.Abs(difference.x);
            if (horizontalDistance > 0.05f) facing = difference.x > 0f ? 1 : -1;
            if (horizontalDistance <= Mathf.Max(attackRange, longRange) * Size &&
                Mathf.Abs(difference.y) < 1.3f * Size && ClearSight())
            {
                if (!plannedAttackDistance.HasValue)
                {
                    float lungeChance = Mathf.Lerp(.24f, .52f, Mathf.InverseLerp(.85f, longRange, horizontalDistance / Size));
                    lungeSelected = horizontalDistance >= .85f * Size && Random.value < lungeChance;
                    plannedAttackDistance = (lungeSelected ? longRange : attackRange) * Size;
                }
                if (horizontalDistance <= plannedAttackDistance.Value)
                {
                    Stop();
                    attackLanded = false;
                    plannedAttackDistance = null;
                    lungeSelected &= horizontalDistance >= .85f * Size;
                    followUpSelected = !lungeSelected && Random.value < followUpChance;
                    if (lungeSelected)
                        lungeEndX = body.position.x + facing * Mathf.Max(minimumLungeTravel, horizontalDistance - lungeStopDistance);
                    ChangeState(lungeSelected ? State.LungeWindup : State.Windup);
                    return;
                }
            }
            if (horizontalDistance <= 0.65f || !SafeStep(facing))
            {
                Stop();
                ChangeState(State.Idle);
                return;
            }
            ChangeState(State.Chase);
            body.linearVelocity = new Vector2(facing * moveSpeed * MovementMultiplier, body.linearVelocity.y);
        }

        protected void Stop() => body.linearVelocity = new Vector2(0f, body.linearVelocity.y);

        protected void Swing(float stepSpeed, float duration, State next)
        {
            State attack = state;
            float progress = Mathf.Clamp01(stateTime / duration);
            MoveForSwing(stepSpeed * SwingPace(progress));

            TryHitPlayer();
            if (state == attack && stateTime >= duration) ChangeState(next);
        }

        protected void MoveForSwing(float speed)
        {
            float velocity = facing * speed;
            if (Mathf.Abs(velocity) < 0.01f || !SafeStep(velocity > 0f ? 1 : -1))
            {
                Stop();
                return;
            }
            body.linearVelocity = new Vector2(velocity, body.linearVelocity.y);
        }

        private bool InsideCourtyard(float x)
        {
            var bounds = trainingGround.bounds;
            return x >= bounds.min.x && x <= bounds.max.x;
        }

        protected bool SafeStep(int direction)
        {
            if (LevelsUp && !InsideCourtyard(body.position.x + direction * 0.6f * Size)) return false;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            Vector2 ahead = body.position + new Vector2(direction * 0.6f, 0.4f) * Size;
            if (physics.Raycast(ahead, Vector2.down, 0.85f * Size, filter, rays) == 0) return false;
            Vector2 chest = body.position + Vector2.up * (WallCheckHeight * Size);
            return physics.Raycast(chest, Vector2.right * direction, 0.65f * Size, filter, rays) == 0;
        }

        protected bool ClearSight()
        {
            if (targetCollider == null) return false;
            Vector2 origin = body.position + Vector2.up * (SightHeight * Size);
            Vector2 delta = (Vector2)targetCollider.bounds.center - origin;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            return physics.Raycast(origin, delta.normalized, delta.magnitude, filter, rays) == 0;
        }

        protected void TryHitPlayer()
        {
            if (hitAttempted || target == null || !ClearSight()) return;
            Bounds box = AttackHitbox;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = 1 << target.gameObject.layer };
            int count = physics.OverlapBox(box.center, box.size, 0f, filter, hitResults);
            for (int i = 0; i < count; i++)
            {
                if (hitResults[i].GetComponentInParent<PlayerHealth>() != target) continue;
                hitAttempted = true;
                Vector2 direction = Vector2.right * facing;
                var combat = target.GetComponent<PlayerCombat>();
                if (combat != null && combat.TryParry(this, direction)) break;
                bool heavy = state == State.LungeAttack;
                int damage = AttackPower(heavy) + Defeats * (Defeats + 7) / 2;
                if (target.TakeDamage(damage, direction, heavy, damageType)) attackLanded = true;
                break;
            }
        }

        public bool TryStaggerFromParry(float direction)
        {
            if (dummyMode || !IsSwinging || !CanParryAttack) return false;
            ChangeState(State.Parried);
            flashTime = 0.12f;
            parryStunRemaining = parryStun;
            body.linearVelocity = new Vector2(direction * parryRecoil, body.linearVelocity.y);
            return true;
        }

        public bool LockForCritical(PlayerCombat owner)
        {
            if (!IsParried || criticalOwner != null) return false;
            criticalOwner = owner;
            Stop();
            return true;
        }

        public void ReleaseCritical(PlayerCombat owner)
        {
            if (criticalOwner == owner) criticalOwner = null;
        }

        public bool TakeCritical(PlayerCombat owner, int damage, int direction)
        {
            if (!IsParried || criticalOwner != owner) return false;
            criticalOwner = null;
            if (!ApplyDamage(damage, true, "CRITICAL", false)) return false;
            if (!IsDead)
            {
                criticalRecoilTime = 0.56f;
                body.linearVelocity = new Vector2(direction * criticalKnockback, 3.6f);
            }
            return true;
        }

        public bool TakeDamage(int damage, Vector2 direction, bool heavy, bool heavyHit = false)
            => ApplyDamage(damage, heavy && !IsParried, "ENEMY HIT", heavyHit);

        private bool ApplyDamage(int damage, bool heavy, string outcome, bool heavyHit)
        {
            if (damage <= 0 || state == State.Dead || state == State.Reviving || state == State.Breaking) return false;
            int actualDamage = Mathf.Min(Health, damage);
            Health = Mathf.Max(0, Health - damage);
            flashTime = 0.12f;
            DamageTaken?.Invoke(heavyHit);
            if (Health == 0)
            {
                if (dummyMode) ChangeState(State.Breaking);
                else
                {
                    if (target == null) FindPlayer();
                    int reward = ashReward > 0 ? (int)System.Math.Min(int.MaxValue, (long)ashReward + 5L * Defeats) : 0;
                    target?.AshWallet?.GatherFrom(body.position + Vector2.up * (0.27f * Size), reward, DeathDuration);
                    Die();
                    Death?.Invoke();
                }
            }
            else if (dummyMode || CanFlinch(heavy))
            {
                bool interrupted = heavy && (IsWindingUp || IsSwinging);
                float duration = dummyMode ? 0.58f : interrupted ? interruptRecoveryDuration : 0.28f;
                hurtDuration = Mathf.Max(duration, DebugHitStunRemaining);
                if (interrupted) Stop();
                ChangeState(State.Hurt);
            }
            PlayerDebug.Report(actualDamage, false, capsule.bounds.center + Vector3.up * (capsule.bounds.extents.y + 0.3f), outcome, this);
            return true;
        }

        private void Die()
        {
            defeated = LevelsUp && Health == 0;
            Health = 0;
            criticalOwner = null;
            criticalRecoilTime = 0f;
            body.linearVelocity = Vector2.zero;
            if (CorpseGravity > 0f)
                body.gravityScale = CorpseGravity;
            else
            {
                body.bodyType = RigidbodyType2D.Kinematic;
                capsule.enabled = false;
            }
            ChangeState(State.Dead);
        }

        private bool WaveCleared()
        {
            if (waveMembers == null) return true;
            foreach (var member in waveMembers)
            {
                if (member != null && (member.state != State.Dead || !member.defeated || member.stateTime < RespawnDelay))
                    return false;
            }
            return true;
        }

        private void SpawnWave(bool revive)
        {
            waveMembers ??= new List<TestEnemy>();
            foreach (var member in waveMembers)
            {
                if (member == null) continue;
                member.gameObject.SetActive(false);
                Destroy(member.gameObject);
            }
            waveMembers.Clear();

            for (int level = TrainingLevel; level > 0; level -= WaveLevelStep)
            {
                int slot = waveMembers.Count;
                TestEnemy prefab = wavePrefabs[Random.Range(0, wavePrefabs.Length)];
                Vector2 spawn = slot == 0 ? spawnPosition : WaveSpawn(slot - 1);
                var member = Instantiate(prefab, spawn, transform.rotation, transform.parent);
                member.trainingGround = trainingGround;
                member.allowModeSwitch = false;
                member.waveLeader = this;
                member.waveSlot = slot;
                member.TrainingLevel = level;
                member.SetDummyMode(false);
                if (revive) member.BeginWaveRevive();
                waveMembers.Add(member);
            }

            foreach (var member in waveMembers) member.IgnoreWaveCollisions();
        }

        private Vector2 WaveSpawn(int slot)
        {
            Bounds arena = trainingGround.bounds;
            float fraction = Mathf.Repeat(0.25f + slot * 0.618034f, 1f);
            float x = Mathf.Lerp(arena.min.x + 2f, arena.max.x - 2f, fraction);
            return new Vector2(x, arena.max.y + 0.05f);
        }

        private void IgnoreWaveCollisions()
        {
            TestEnemy leader = waveLeader != null ? waveLeader : this;
            IgnoreWaveCollision(leader);
            if (leader.waveMembers == null) return;
            foreach (var member in leader.waveMembers) IgnoreWaveCollision(member);
        }

        private void IgnoreWaveCollision(TestEnemy other)
        {
            if (other != null && other != this && other.capsule.enabled && other.gameObject.activeInHierarchy)
                Physics2D.IgnoreCollision(capsule, other.capsule);
        }

        protected virtual void ApplySpacing()
        {
            if (!LevelsUp || IsDead || state is State.Parried or State.Hurt || target != null && target.BlocksActions)
                return;

            TestEnemy leader = waveLeader != null ? waveLeader : this;
            if (leader.waveMembers == null || leader.waveMembers.Count == 0) return;
            float push = PushFrom(leader);
            foreach (var member in leader.waveMembers) push += PushFrom(member);

            int direction = push > 0f ? 1 : -1;
            if (Mathf.Abs(push) < 0.01f || !SafeStep(direction)) return;
            float limit = IsSwinging || state == State.LungeStep ? 0.75f : 2.1f;
            body.linearVelocity += Vector2.right * Mathf.Clamp(push, -limit, limit);
        }

        private float PushFrom(TestEnemy other)
        {
            if (other == null || other == this || other.IsDead) return 0f;
            Vector2 offset = body.position - other.body.position;
            if (Mathf.Abs(offset.y) > 0.85f * Size) return 0f;

            float distance = Mathf.Abs(offset.x);
            float spacing = 0.82f * Size;
            if (distance >= spacing) return 0f;
            float direction = distance > 0.01f ? Mathf.Sign(offset.x) : waveSlot < other.waveSlot ? -1f : 1f;
            return direction * (spacing - distance) * 4.5f;
        }

        private void BeginWaveRevive()
        {
            defeated = false;
            Health = 0;
            capsule.enabled = false;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.linearVelocity = Vector2.zero;
            body.position = spawnPosition;
            ChangeState(State.Reviving);
        }

        protected void ChangeState(State next)
        {
            if (state == next && stateTime > 0f && (next == State.Idle || next == State.Chase)) return;
            if (next is State.Hurt or State.Dead or State.Windup or State.ThirdWindup) plannedAttackDistance = null;
            state = next;
            stateTime = 0f;
            hitAttempted = false;
            TurnForAttack(next);
            if (!UsesSharedAttackCues) return;

            switch (next)
            {
                case State.Windup:
                    AttackCueStarted?.Invoke(IsWhirlwind ? AttackCue.WhirlwindWindup : AttackCue.SimpleWindup);
                    break;
                case State.LungeWindup:
                    AttackCueStarted?.Invoke(AttackCue.LungeWindup);
                    break;
                case State.Attack:
                case State.SecondAttack:
                    AttackCueStarted?.Invoke(AttackCue.Swing);
                    break;
                case State.SecondWindup:
                case State.ThirdWindup:
                    AttackCueStarted?.Invoke(AttackCue.WhirlwindTurn);
                    break;
                case State.ThirdAttack:
                    AttackCueStarted?.Invoke(AttackCue.FinisherSwing);
                    break;
                case State.LungeStep:
                    AttackCueStarted?.Invoke(AttackCue.LungeStep);
                    break;
                case State.LungeAttack:
                    AttackCueStarted?.Invoke(AttackCue.LungeStrike);
                    break;
            }
        }

        public abstract Bounds AttackHitbox { get; }

        protected Bounds ForwardHitbox(float offsetX, float offsetY, float width, float height)
        {
            Vector2 feet = body != null ? body.position : (Vector2)transform.position;
            return new Bounds(feet + new Vector2(facing * offsetX, offsetY) * Size,
                new Vector3(width, height, 0f) * Size);
        }

        protected void OnDrawGizmos()
        {
            if (!showHitbox) return;
            if (dummyMode || Application.isPlaying && !DebugIsAttacking) return;
            Bounds box = AttackHitbox;
            Gizmos.color = IsSwinging ? Color.red : new Color(1f, 0.65f, 0.15f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
        protected virtual void LateUpdate()
        {
            if (!IsWaveHost) UpdatePresentation();
        }

        private void UpdatePresentation()
        {
            if (spriteRenderer != null)
            {
                Sprite[] frames;
                float duration;
                bool loop = false;
                int frameStart = 0, frameCount = 0;
                if (dummyMode)
                {
                    frames = state == State.Breaking ? dummyBreak : state == State.Hurt ? dummyHit : dummyIdle;
                    duration = state == State.Breaking ? 0.9f : state == State.Hurt ? hurtDuration : 0.58f;
                    loop = state == State.Idle;
                }
                else
                {
                    (frames, duration, loop, frameStart, frameCount) = AnimationForState();
                }
                if (frames != null && frames.Length > 0)
                {
                    frameStart = Mathf.Min(frameStart, frames.Length - 1);
                    int count = frameCount > 0 ? Mathf.Min(frameCount, frames.Length - frameStart) : frames.Length;
                    int index = Mathf.FloorToInt((stateTime / Mathf.Max(0.01f, duration)) * count);
                    index = frameStart + (loop ? index % count : Mathf.Min(index, count - 1));
                    if (state == State.Reviving) index = frames.Length - 1 - index;
                    spriteRenderer.sprite = frames[index];

                    int walkFrame = state == State.Chase ? index : -1;
                    if (walkFrame >= 0 && walkFrame != lastWalkFrame && System.Array.IndexOf(walkStepFrames, walkFrame) >= 0) Footstep?.Invoke();
                    lastWalkFrame = walkFrame;
                }
                Color color = Color.Lerp(Color.white, new Color(4f, 3.6f, 3.6f, 1f), Mathf.Clamp01(flashTime / 0.12f));
                if (IsParried && criticalOwner == null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(stateTime * 12f);
                    color *= Color.Lerp(Color.white, new Color(1.45f, 1.18f, 0.80f, 1f), 0.55f + 0.45f * pulse);
                }
                spriteRenderer.color = color;
            }
            if (visuals != null)
            {
                float crouch = VerticalPoseScale;
                visuals.localScale = new Vector3(Size * (1f + (1f - crouch) * 0.32f),
                    Size * (dummyMode && state == State.Idle ? 1f + Mathf.Sin(stateTime * 3f) * 0.015f : crouch), 1f);
                if (spriteRenderer != null) spriteRenderer.flipX = !dummyMode && facing < 0;
                visuals.localRotation = Quaternion.Euler(0f, 0f, dummyMode && state == State.Idle ? Mathf.Sin(stateTime * 2f) * 1.2f : 0f);
            }
            bool showHealthDetails = PlayerDebug.ShowEnemyHealth;
            if (status != null) status.gameObject.SetActive(showHealthDetails);
            if (enemyName != null) enemyName.gameObject.SetActive(showHealthDetails || LevelsUp || ShowName);
            if (healthBar != null)
            {
                healthBar.position = transform.position + Vector3.up * (HealthBarHeight * Size + 0.4f);
                if (!RevivesAutomatically && healthBar.gameObject.activeSelf == IsDead) healthBar.gameObject.SetActive(!IsDead);
            }
            if (healthFill != null)
            {
                float amount = (float)Health / MaxHealth;
                const float halfWidth = 1.035f;
                healthFill.transform.localScale = new Vector3(amount * halfWidth * 2f, 0.052f, 1f);
                healthFill.transform.localPosition = new Vector3((amount - 1f) * halfWidth, 0f, 0f);
                healthFill.color = dummyMode ? UiTheme.Gold : new Color32(190, 103, 99, 255);
            }
            if (status != null) status.text = Health + "/" + MaxHealth;
            if (enemyName != null)
            {
                bool open = IsParried && criticalOwner == null;
                enemyName.text = LevelsUp ? (open && showHealthDetails ? $"LEVEL {TrainingLevel} | OPEN" : $"LEVEL {TrainingLevel}")
                    : open ? "OPEN" : dummyMode ? "DUMMY" : EnemyName.ToUpperInvariant();
                enemyName.color = open ? new Color32(255, 197, 120, 255) : UiTheme.Muted;
            }
        }
    }
}
