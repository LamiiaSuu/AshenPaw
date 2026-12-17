using UnityEngine;

namespace AshenPaw
{
    public sealed class EvilWizard : TestEnemy
    {
        private enum Move { None, Reap, RisingWraith, Bolt, Hex }

        public enum WizardState
        {
            Idle, Chase, Reposition, Hurt, Parried, Dead,
            ReapWindup, ReapStrike, ReapRecovery,
            FollowUpWindup, FollowUpStrike, FollowUpRecovery,
            WraithWindup, WraithStrike, WraithRecovery,
            BoltWindup, BoltRelease, BoltRecovery,
            HexWindup, HexRelease, HexRecovery
        }

        [System.Serializable]
        private struct AttackSounds
        {
            public AudioClip[] windup;
            public AudioClip[] release;
            public AudioClip[] recovery;
        }

        [SerializeField, Min(1)] private int maxHealth = 145;
        [SerializeField, Min(1)] private int reapDamage = 15;
        [SerializeField, Min(1)] private int risingDamage = 21;
        [SerializeField, Min(1)] private int boltDamage = 16;
        [SerializeField, Min(1)] private int hexDamage = 26;
        [SerializeField] private BoxCollider2D arenaFloor;
        [SerializeField] private SpriteRenderer spellEffect;
        [Header("Spell Sprites")]
        [SerializeField] private Sprite[] boltChargeFrames = {}, boltFlightFrames = {}, boltFadeFrames = {};
        [SerializeField] private Sprite[] hexTellFrames = {}, hexBurstFrames = {}, hexFadeFrames = {};

        [Header("Wizard SFX")]
        [SerializeField] private TestEnemyAudio audioPlayer;
        [SerializeField] private AttackSounds reapSounds, followUpSounds, wraithSounds, boltSounds, hexSounds;
        [SerializeField] private AudioClip[] repositionSounds, parriedSounds;

        private const float DeathFadeStart = 1.55f;
        private const float DeathFadeTime = .88f;
        private const float RepositionTime = .34f;
        private const float ReapWindup = .42f;
        private const float ReapTime = .27f;
        private const float FollowUpWindup = .52f;
        private const float RisingWindup = .54f;
        private const float RisingTime = .32f;
        private const float BoltWindup = .55f;
        private const float BoltSpeed = 18f;
        private const float BoltRange = 10.8f;
        private const float HexWindup = .74f;
        private const float HexBurstTime = .24f;
        private const float BoltFadeTime = .14f;
        private const float HexFadeTime = .16f;
        private static readonly int[] HexFrameHeights = { 26, 45, 67, 59, 51, 43 };
        private static readonly Vector2 BoltSize = new(1.48f, .52f);
        private static readonly Vector2 HexSize = new(2.55f, 2.25f);

        private Move move;
        private bool doubleReap;
        private int attackFacing, repositionDirection;

        public WizardState CurrentState => (state, move) switch
        {
            (State.Windup, _) => WizardState.ReapWindup,
            (State.Attack, _) => WizardState.ReapStrike,
            (State.SecondWindup, _) => WizardState.FollowUpWindup,
            (State.SecondAttack, _) => WizardState.FollowUpStrike,
            (State.LungeWindup, Move.RisingWraith) => WizardState.WraithWindup,
            (State.LungeAttack, Move.RisingWraith) => WizardState.WraithStrike,
            (State.LungeWindup, Move.Bolt) => WizardState.BoltWindup,
            (State.LungeAttack, Move.Bolt) => WizardState.BoltRelease,
            (State.LungeWindup, Move.Hex) => WizardState.HexWindup,
            (State.LungeAttack, Move.Hex) => WizardState.HexRelease,
            (State.Recover, Move.Reap) => doubleReap ? WizardState.FollowUpRecovery : WizardState.ReapRecovery,
            (State.Recover, Move.RisingWraith) => WizardState.WraithRecovery,
            (State.Recover, Move.Bolt) => WizardState.BoltRecovery,
            (State.Recover, Move.Hex) => WizardState.HexRecovery,
            (State.Chase, _) => repositionDirection != 0 ? WizardState.Reposition : WizardState.Chase,
            (State.Hurt, _) => WizardState.Hurt,
            (State.Parried, _) => WizardState.Parried,
            (State.Dead, _) => WizardState.Dead,
            _ => WizardState.Idle
        };
        private Vector2 hexGround, boltPosition;

        protected override string EnemyName => "Evil Wizard";
        protected override int EnemyHealth => maxHealth;
        protected override Vector2 BodySize => new(.95f, 1.76f);
        protected override float SightHeight => 1.04f;
        protected override float HealthBarHeight => 2.90f;
        protected override float DeathDuration => 1.16f;
        protected override float PracticeRespawnTime(float delay) => Mathf.Max(delay, 3.45f);
        protected override bool UsesSharedAttackCues => false;
        protected override bool RevivesAutomatically => false;
        protected override bool CanParryAttack => move is Move.Reap or Move.RisingWraith;

        protected override int AttackPower(bool heavy) => move switch
        {
            Move.Reap => reapDamage,
            Move.RisingWraith => risingDamage,
            Move.Bolt => boltDamage,
            _ => hexDamage
        };

        public override Bounds AttackHitbox => move switch
        {
            Move.Hex => HexHitbox,
            Move.Bolt => new Bounds(IsSwinging ? boltPosition : BoltOrigin, BoltSize),
            // The spirit rises with the sprite. Its lower trail has already passed.
            Move.RisingWraith when IsSwinging && stateTime >= .14f => ForwardHitbox(2.22f, 2.53f, 2.10f, 2.36f),
            Move.RisingWraith => ForwardHitbox(1.60f, 1.20f, 2.75f, 1.96f),
            Move.Reap when IsSwinging && stateTime < ReapTime / 3f => ForwardHitbox(1.94f, 1.77f, 1.9f, 1.68f),
            _ => ForwardHitbox(1.30f, .77f, 2.86f, 1.5f)
        };

        private BoxCollider2D ArenaFloor => arenaFloor != null ? arenaFloor : TrainingGround;
        private Vector2 Position => body != null ? Feet : (Vector2)transform.position;
        private Vector2 BoltOrigin => Position + new Vector2(.88f * facing, .99f);
        private Bounds HexHitbox
        {
            get
            {
                float height = IsSwinging
                    ? HexFrameHeights[FrameIndex(HexFrameHeights.Length, HexBurstTime)] / 32f
                    : HexSize.y;
                return new Bounds(hexGround + Vector2.up * (height * .5f), new Vector2(HexSize.x, height));
            }
        }
        private ContactFilter2D Terrain => new() { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };

        private float Windup => state == State.SecondWindup ? FollowUpWindup : move switch
        {
            Move.Reap => ReapWindup,
            Move.RisingWraith => RisingWindup,
            Move.Bolt => BoltWindup,
            _ => HexWindup
        };

        private float Recovery => move switch
        {
            Move.Reap => doubleReap ? .62f : .45f,
            Move.RisingWraith => .62f,
            Move.Bolt => .43f,
            _ => .66f
        } + (attackLanded ? 0f : .09f);

        protected override void ResetBehavior()
        {
            move = Move.None;
            facing = 1;
            doubleReap = false;
            repositionDirection = 0;
            if (spellEffect != null) spellEffect.enabled = false;
        }

        protected override void TickCombat(float dt)
        {
            Vector2 difference = (Vector2)target.transform.position - Feet;
            if (state is State.Idle or State.Chase)
            {
                if (state == State.Chase && repositionDirection != 0 && stateTime < RepositionTime
                    && InArena(Feet + difference) && CanStep(repositionDirection))
                {
                    float pace = Mathf.Sin(Mathf.PI * Mathf.Clamp01((stateTime + .05f) / (RepositionTime + .08f)));
                    MoveAlongFloor(Mathf.Lerp(2.4f, 5.4f, pace));
                    return;
                }

                repositionDirection = 0;
                SeekAttack(difference);
                return;
            }

            // Leaving the room during a cast is safe, including when falling to another floor.
            if (!InArena(Feet + difference))
            {
                Stop();
                ChangeState(State.Idle);
                return;
            }

            if (IsWindingUp) TickWindup(difference.x);
            else if (IsSwinging) TickAttack(dt, difference);
            else if (state == State.Recover && stateTime >= Recovery)
            {
                float distance = Mathf.Abs(difference.x);
                int toward = difference.x >= 0f ? 1 : -1;
                int step = distance < 3.15f ? -toward : toward;
                if ((distance < 3.15f || distance > 4.7f) && distance < followRange &&
                    ClearSight() && CanStep(step) && Random.value < .55f)
                {
                    facing = repositionDirection = step;
                    MoveAlongFloor(2.4f);
                    ChangeState(State.Chase);
                }
                else ChangeState(State.Idle);
            }
        }

        private void SeekAttack(Vector2 difference)
        {
            bool canFight = InArena(Feet + difference) && difference.sqrMagnitude <= followRange * followRange;
            bool canSee = canFight && ClearSight();
            float distance = Mathf.Abs(difference.x);
            if (canSee)
            {
                FaceTarget(difference.x);
                Move next = PickMove(distance, difference.y);
                if (next != Move.None && (next != Move.Hex || FindHexGround(Feet.x + difference.x)))
                {
                    move = next;
                    attackFacing = facing;
                    doubleReap = move == Move.Reap && Random.value < .34f;
                    attackLanded = false;
                    Stop();
                    ChangeState(move == Move.Reap ? State.Windup : State.LungeWindup);
                    return;
                }
            }

            // Walk back toward the middle if the player backs out of the room.
            float direction = canFight ? difference.x : spawnPosition.x - Feet.x;
            if (Mathf.Abs(direction) <= .55f)
            {
                Stop();
                ChangeState(State.Idle);
                return;
            }

            FaceTarget(direction);
            MoveAlongFloor(moveSpeed);
            ChangeState(Mathf.Abs(body.linearVelocity.x) > .05f ? State.Chase : State.Idle);
        }

        private Move PickMove(float distance, float height)
        {
            System.Span<Move> moves = stackalloc Move[4];
            int count = 0;
            if (distance <= 2.40f && height < 1.3f) moves[count++] = Move.Reap;
            if (distance <= 3.40f && height <= 3.20f) moves[count++] = Move.RisingWraith;
            if (distance is >= 2.65f and <= 10.65f && height < 1.30f) moves[count++] = Move.Bolt;
            if (distance is >= 2.10f and <= 10.40f) moves[count++] = Move.Hex;
            if (count == 0) return Move.None;
            if (count == 1) return moves[0];

            for (int i = 0; i < count; i++)
            {
                if (moves[i] != move) continue;
                moves[i] = moves[--count];
                break;
            }
            return moves[Random.Range(0, count)];
        }

        private bool FindHexGround(float x)
        {
            if (ArenaFloor != null)
            {
                Bounds floor = ArenaFloor.bounds;
                x = Mathf.Clamp(x, floor.min.x + HexSize.x * .5f, floor.max.x - HexSize.x * .5f);
                hexGround = new Vector2(x, floor.max.y);
                return true;
            }

            Vector2 probe = new(x, Feet.y + .75f);
            if (physics.Raycast(probe, Vector2.down, 1.5f, Terrain, rays) == 0) return false;
            hexGround = rays[0].point;
            return true;
        }

        private void TickWindup(float targetX)
        {
            // Short initial aim, then commit facing and position until the move is over.
            if (move != Move.Hex && stateTime < Windup * .30f)
            {
                FaceTarget(targetX);
                attackFacing = facing;
            }
            if (stateTime < Windup) return;

            facing = attackFacing;
            if (move == Move.Bolt) boltPosition = BoltOrigin;
            if (move == Move.Hex) BurstSparks(hexGround, 13);
            ChangeState(state == State.SecondWindup ? State.SecondAttack
                : move == Move.Reap ? State.Attack : State.LungeAttack);
        }

        private void TickAttack(float dt, Vector2 difference)
        {
            State attack = state;
            switch (move)
            {
                case Move.Reap:
                    MoveAlongFloor(Mathf.Lerp(2.7f, 0f, stateTime / ReapTime));
                    TryHitPlayer();
                    if (state != attack || stateTime < ReapTime) return;

                    Stop();
                    if (state == State.Attack && doubleReap && Mathf.Abs(difference.x) < 3.25f && difference.y < 1.7f)
                    {
                        ChangeState(State.SecondWindup);
                        return;
                    }
                    if (state == State.Attack) doubleReap = false;
                    break;
                case Move.RisingWraith:
                    MoveAlongFloor(Mathf.Lerp(2.4f, 0f, stateTime / RisingTime));
                    TryHitPlayer();
                    if (state != attack || stateTime < RisingTime) return;
                    break;
                case Move.Bolt:
                    if (TickBolt(dt)) return;
                    break;
                case Move.Hex:
                    TryHitPlayer();
                    if (stateTime < HexBurstTime) return;
                    break;
            }

            Stop();
            ChangeState(State.Recover);
        }

        private bool TickBolt(float dt)
        {
            float step = BoltSpeed * dt;
            Vector2 direction = Vector2.right * attackFacing;
            Vector2 nextPosition = boltPosition + direction * step;
            if (stateTime * BoltSpeed > BoltRange || !InArena(nextPosition + direction * (BoltSize.x * .5f))) return false;
            if (physics.BoxCast(boltPosition, BoltSize, 0f, direction, step, Terrain, rays) != 0)
            {
                BurstSparks(boltPosition + direction * (BoltSize.x * .5f), 5);
                return false;
            }

            boltPosition = nextPosition;
            TryHitPlayer();
            if (attackLanded) BurstSparks(boltPosition, 6);
            return !attackLanded;
        }

        private void MoveAlongFloor(float speed)
        {
            if (CanStep(facing)) MoveForSwing(speed);
            else Stop();
        }

        private bool CanStep(int direction) => InArena(Feet + Vector2.right * (.60f * direction)) && SafeStep(direction);

        private bool InArena(Vector2 position)
        {
            if (ArenaFloor == null) return true;
            Bounds floor = ArenaFloor.bounds;
            return position.x >= floor.min.x && position.x <= floor.max.x
                && position.y >= floor.max.y - .60f && position.y < floor.max.y + 4.10f;
        }

        private void FaceTarget(float x)
        {
            if (Mathf.Abs(x) > .06f) facing = x > 0f ? 1 : -1;
        }

        private void BurstSparks(Vector2 origin, int count)
        {
            if (targetVisuals == null) return;
            for (int i = 0; i < count; i++)
            {
                var velocity = new Vector2(Random.Range(-3.1f, 3.1f), Random.Range(1.1f, 4.8f));
                var color = i % 4 == 0 ? new Color32(246, 165, 104, 215) : new Color32(168, 102, 194, 215);
                targetVisuals.EmitCurrencyAsh(origin, velocity, color, Random.Range(.03f, .06f), Random.Range(.22f, .40f));
            }
        }

        protected override void TurnForAttack(State next)
        {
            if (next is State.Hurt or State.Parried or State.Dead) repositionDirection = 0;
            if (audioPlayer == null || !audioPlayer.isActiveAndEnabled) return;

            AudioClip[] clips = CurrentState switch
            {
                WizardState.ReapWindup => reapSounds.windup,
                WizardState.ReapStrike => reapSounds.release,
                WizardState.ReapRecovery => reapSounds.recovery,
                WizardState.FollowUpWindup => followUpSounds.windup,
                WizardState.FollowUpStrike => followUpSounds.release,
                WizardState.FollowUpRecovery => followUpSounds.recovery,
                WizardState.WraithWindup => wraithSounds.windup,
                WizardState.WraithStrike => wraithSounds.release,
                WizardState.WraithRecovery => wraithSounds.recovery,
                WizardState.BoltWindup => boltSounds.windup,
                WizardState.BoltRelease => boltSounds.release,
                WizardState.BoltRecovery => boltSounds.recovery,
                WizardState.HexWindup => hexSounds.windup,
                WizardState.HexRelease => hexSounds.release,
                WizardState.HexRecovery => hexSounds.recovery,
                WizardState.Reposition => repositionSounds,
                WizardState.Parried => parriedSounds,
                _ => null
            };
            audioPlayer.PlayAttack(clips, IsWindingUp);
        }

        protected override (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState()
        {
            return CurrentState switch
            {
                WizardState.Chase or WizardState.Reposition => (skeletonWalk, .60f, true, 0, 0),
                WizardState.ReapWindup or WizardState.FollowUpWindup => (skeletonAttack, Windup * .76f, false, 0, 4),
                WizardState.ReapStrike or WizardState.FollowUpStrike => (skeletonAttack, ReapTime, false, 4, 3),
                WizardState.HexWindup => (skeletonAttack, HexWindup * .82f, false, 0, 4),
                WizardState.WraithWindup or WizardState.BoltWindup => (skeletonLungeWindup, Windup * .86f, false, 0, 3),
                WizardState.WraithStrike => (skeletonLungeWindup, RisingTime, false, 3, 4),
                WizardState.BoltRelease when stateTime < .15f => (skeletonLungeWindup, .15f, false, 7, 1),
                WizardState.HexRelease => (skeletonAttack, HexBurstTime, false, 7, 1),
                WizardState.WraithRecovery when stateTime < .13f => (skeletonLungeWindup, .13f, false, 7, 1),
                WizardState.FollowUpRecovery or WizardState.ReapRecovery when stateTime < .13f =>
                    (skeletonAttack, .13f, false, 7, 1),
                WizardState.Hurt or WizardState.Parried =>
                    (skeletonHit, state == State.Parried ? .42f : hurtDuration, false, 0, 0),
                WizardState.Dead => (skeletonDeath, DeathDuration, false, 0, 0),
                _ => (skeletonIdle, 1.04f, true, 0, 0)
            };
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (spriteRenderer != null)
            {
                float opacity = IsDead ? 1f - Mathf.SmoothStep(0f, 1f, (stateTime - DeathFadeStart) / DeathFadeTime) : 1f;
                spriteRenderer.enabled = opacity > 0f;
                var color = spriteRenderer.color;
                color.a = opacity;
                spriteRenderer.color = color;
            }
            if (spellEffect == null) return;
            if (target == null || target.BlocksActions)
            {
                spellEffect.enabled = false;
                return;
            }

            switch (CurrentState)
            {
                case WizardState.BoltWindup:
                    ShowSpell(boltChargeFrames, FrameIndex(boltChargeFrames.Length, BoltWindup), BoltOrigin, facing < 0);
                    break;
                case WizardState.BoltRelease:
                    int flightFrame = Mathf.FloorToInt(stateTime / .04f) % Mathf.Max(1, boltFlightFrames.Length);
                    ShowSpell(boltFlightFrames, flightFrame, boltPosition, attackFacing < 0);
                    break;
                case WizardState.BoltRecovery when stateTime < BoltFadeTime:
                    ShowSpell(boltFadeFrames, FrameIndex(boltFadeFrames.Length, BoltFadeTime), boltPosition, attackFacing < 0);
                    break;
                case WizardState.HexWindup:
                    ShowSpell(hexTellFrames, FrameIndex(hexTellFrames.Length, HexWindup), hexGround, false);
                    break;
                case WizardState.HexRelease:
                    ShowSpell(hexBurstFrames, FrameIndex(hexBurstFrames.Length, HexBurstTime), hexGround, false);
                    break;
                case WizardState.HexRecovery when stateTime < HexFadeTime:
                    ShowSpell(hexFadeFrames, FrameIndex(hexFadeFrames.Length, HexFadeTime), hexGround, false);
                    break;
                default:
                    spellEffect.enabled = false;
                    break;
            }
        }

        private int FrameIndex(int count, float duration) => Mathf.Min(count - 1, (int)(stateTime * count / duration));

        private void ShowSpell(Sprite[] frames, int index, Vector2 position, bool flip)
        {
            spellEffect.enabled = frames.Length > 0;
            if (!spellEffect.enabled) return;

            spellEffect.sprite = frames[index];
            spellEffect.transform.position = position;
            spellEffect.flipX = flip;
        }
    }
}
