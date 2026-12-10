using UnityEngine;

namespace AshenPaw
{
    public sealed class NightBorne : TestEnemy
    {
        private enum Move { Cut, CrossCut, Pursuit, RisingCut, FallingBlade, LowSweep }

        private static readonly Move[] Close = { Move.Cut, Move.CrossCut, Move.RisingCut };
        private static readonly Move[] CloseEnraged = { Move.CrossCut, Move.Cut, Move.LowSweep, Move.RisingCut };
        private static readonly Move[] Mid = { Move.Pursuit, Move.CrossCut, Move.FallingBlade };
        private static readonly Move[] MidEnraged = { Move.Pursuit, Move.FallingBlade };
        private static readonly Move[] Far = { Move.Pursuit, Move.FallingBlade };

        [SerializeField, Min(1)] private int maxHealth = 440;
        [SerializeField] private BoxCollider2D arenaFloor;
        [SerializeField] private SpriteRenderer dangerTell;

        private Move move;
        private Move? previousMove;
        private bool enraged, phaseChange;
        private float attackX;
        private int attackFacing;
        private float Tempo => enraged ? 0.84f : 1f;

        protected override string EnemyName => "NightBorne";
        protected override int EnemyHealth => maxHealth;
        protected override bool ShowName => true;
        protected override bool RevivesAutomatically => false;
        protected override bool CanParryAttack => move is not (Move.FallingBlade or Move.LowSweep);
        protected override Vector2 BodySize => new(0.67f, 1.15f);
        protected override float SightHeight => 0.7f;
        protected override float HealthBarHeight => 1.83f;
        protected override float DeathDuration => 1.35f;
        protected override float VerticalPoseScale => state switch
        {
            State.LungeWindup when move is Move.FallingBlade or Move.LowSweep => 0.77f,
            State.LungeWindup when move == Move.Pursuit => 0.88f,
            State.Windup when move == Move.RisingCut => 1.15f,
            State.Windup when move == Move.Cut => 0.90f,
            State.Recover when phaseChange => 1.1f,
            _ => 1f
        };

        protected override bool CanFlinch(bool heavy)
            => heavy && (state is State.Idle or State.Chase
                || move == Move.LowSweep && state == State.LungeWindup && stateTime < WindupTime * 0.65f);

        protected override int AttackPower(bool heavy) => move switch
        {
            Move.Cut => 18,
            Move.CrossCut => state == State.SecondAttack ? 26 : 20,
            Move.Pursuit => 30,
            Move.RisingCut => 23,
            Move.FallingBlade => 36,
            Move.LowSweep => 29,
            _ => 18
        };

        public override Bounds AttackHitbox => move switch
        {
            Move.RisingCut => ForwardHitbox(.53f, 1.16f, 1.60f, 1.8f),
            Move.FallingBlade => ForwardHitbox(0f, .29f, 3.2f, .58f),
            Move.LowSweep => ForwardHitbox(.51f, .22f, 1.40f, .44f),
            Move.Pursuit => ForwardHitbox(.83f, .57f, 1.6f, 1.1f),
            _ => ForwardHitbox(.67f, .60f, 1.64f, 1.16f)
        };

        private float WindupTime => (move switch
        {
            Move.Cut => .39f, Move.CrossCut => .47f, Move.Pursuit => .63f,
            Move.RisingCut => .43f, Move.FallingBlade => .56f, _ => .86f
        }) * Tempo;

        private float RecoveryTime => phaseChange ? .98f : (move switch
        {
            Move.Cut => .48f, Move.CrossCut => .69f, Move.Pursuit => .80f,
            Move.RisingCut => .58f, Move.FallingBlade => .98f, _ => .82f
        }) * Tempo + (attackLanded ? 0f : .10f);

        protected override void ResetBehavior()
        {
            move = Move.Cut;
            previousMove = null;
            enraged = phaseChange = false;
            if (dangerTell != null) dangerTell.enabled = false;
        }

        protected override void TickCombat(float dt)
        {
            Vector2 distance = (Vector2)target.transform.position - Feet;
            switch (state)
            {
                case State.Windup:
                case State.LungeWindup:
                    if (move == Move.Pursuit && stateTime < WindupTime * .35f) MoveForSwing(-2.6f);
                    else if (move == Move.Cut && stateTime < WindupTime * .38f) MoveForSwing(-2.2f);
                    else if (move == Move.CrossCut && stateTime < WindupTime * .55f) MoveForSwing(5f);
                    else if (move == Move.LowSweep && stateTime < WindupTime * .30f) MoveForSwing(4.5f);
                    else Stop();
                    if (stateTime >= WindupTime) ReleaseAttack();
                    return;
                case State.LungeStep:
                    AdvanceAttack();
                    return;
                case State.Attack:
                    Swing(move == Move.RisingCut ? 1f : 4.7f, .20f,
                        move == Move.CrossCut ? State.SecondWindup : State.Recover);
                    return;
                case State.SecondWindup:
                    Stop();
                    if (stateTime <= dt * 1.01f) Face(distance.x);
                    if (stateTime >= .37f * Tempo) ChangeState(State.SecondAttack);
                    return;
                case State.SecondAttack:
                    Swing(5.8f, .20f, State.Recover);
                    return;
                case State.LungeAttack:
                    Swing(move == Move.Pursuit ? 7f : 0f, move == Move.LowSweep ? .25f : .20f, State.Recover);
                    return;
                case State.Recover:
                    Stop();
                    if (stateTime >= RecoveryTime)
                    {
                        phaseChange = false;
                        ChangeState(State.Idle);
                    }
                    return;
            }

            if (OutsideArena(Feet.x + distance.x) || distance.y < -1f || distance.y > 4f
                || Mathf.Abs(distance.x) > followRange)
            {
                Stop();
                ChangeState(State.Idle);
                return;
            }
            if (!enraged && Health * 2 <= MaxHealth)
            {
                enraged = phaseChange = true;
                Stop();
                ChangeState(State.Recover);
                ImpactDust(Feet, 7);
                return;
            }

            float x = Mathf.Abs(distance.x);
            Face(distance.x);
            if (x < 7f && ClearSight() && (distance.y < 2.6f || x < 2.3f))
            {
                Move[] options = x < 2.65f ? (enraged ? CloseEnraged : Close)
                    : x < 4.7f ? (enraged ? MidEnraged : Mid) : Far;
                Move chosen = x < 2.3f && distance.y > 1.05f && previousMove != Move.RisingCut
                    ? Move.RisingCut : PickMove(options);
                BeginAttack(chosen, distance.x);
                return;
            }

            ChangeState(State.Chase);
            MoveForSwing(moveSpeed / Tempo);
        }

        private Move PickMove(Move[] options)
        {
            int previous = System.Array.IndexOf(options, previousMove.GetValueOrDefault());
            if (options.Length < 3 || !previousMove.HasValue || previous < 0) return options[Random.Range(0, options.Length)];
            int index = Random.Range(0, options.Length - 1);
            return options[index < previous ? index : index + 1];
        }

        private void BeginAttack(Move chosen, float distance)
        {
            move = chosen;
            previousMove = chosen;
            attackLanded = false;
            attackFacing = facing;
            attackX = ClampToArena(Feet.x + Mathf.Clamp(distance, -5.8f, 5.8f));
            ChangeState(chosen is Move.Pursuit or Move.FallingBlade or Move.LowSweep ? State.LungeWindup : State.Windup);
        }

        private void ReleaseAttack()
        {
            if (move == Move.FallingBlade)
            {
                body.linearVelocity = Vector2.up * 13.2f;
                ChangeState(State.LungeStep);
            }
            else if (move == Move.Pursuit)
                ChangeState(State.LungeStep);
            else
                ChangeState(move == Move.LowSweep ? State.LungeAttack : State.Attack);
        }

        private void AdvanceAttack()
        {
            float remaining = attackX - Feet.x;
            if (move == Move.Pursuit)
            {
                if (stateTime >= .28f * Tempo || remaining * attackFacing < 1.2f)
                {
                    ChangeState(State.LungeAttack);
                    return;
                }
                MoveForSwing(17f / Tempo);
                return;
            }

            float speed = Mathf.Clamp(remaining * 7f, -10.5f, 10.5f);
            body.linearVelocity = new Vector2(speed, body.linearVelocity.y);
            if (stateTime > .25f && body.linearVelocity.y <= 0f && Feet.y <= FloorY + .15f)
            {
                Stop();
                ChangeState(State.LungeAttack);
                ImpactDust(Feet, 9);
            }
            else if (stateTime >= .95f)
            {
                Stop();
                ChangeState(State.Recover);
            }
        }

        private float FloorY => arenaFloor != null ? arenaFloor.bounds.max.y : spawnPosition.y;
        private bool OutsideArena(float x) => arenaFloor != null
            && (x < arenaFloor.bounds.min.x || x > arenaFloor.bounds.max.x + .3f);

        private float ClampToArena(float x) => arenaFloor == null ? x
            : Mathf.Clamp(x, arenaFloor.bounds.min.x + .85f, arenaFloor.bounds.max.x - .85f);

        private void Face(float x)
        {
            if (Mathf.Abs(x) > .06f) facing = x > 0f ? 1 : -1;
        }

        private void ImpactDust(Vector2 position, int count)
        {
            targetVisuals?.EmitLandingDust(position, new Vector2(-4f, 1.6f), count);
            targetVisuals?.EmitLandingDust(position, new Vector2(4f, 1.6f), count);
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (dangerTell == null) return;
            bool impact = state == State.LungeAttack && stateTime < .10f;
            bool falling = move == Move.FallingBlade && (IsWindingUp || impact);
            bool sweeping = move == Move.LowSweep && state == State.LungeWindup;
            dangerTell.enabled = falling || sweeping;
            if (!dangerTell.enabled) return;

            Bounds hit = AttackHitbox;
            float progress = state == State.LungeStep || impact ? 1f : Mathf.Clamp01(stateTime / WindupTime);
            float centerX = falling && !impact ? attackX : hit.center.x;
            dangerTell.transform.position = new Vector3(centerX, FloorY + .045f, 0f);
            dangerTell.transform.localScale = new Vector3(hit.size.x, Mathf.Lerp(.04f, .10f, progress), 1f);
            dangerTell.color = new Color(1f, .44f, .18f, impact ? 0.75f * (1f - stateTime / .10f) : Mathf.Lerp(.18f, .70f, progress));
        }

        protected override (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState()
        {
            return state switch
            {
                State.Chase => (skeletonWalk, .45f * Tempo, true, 0, 0),
                State.Windup when move == Move.Cut => (skeletonAttack, WindupTime, false, 0, 4),
                State.Windup when move == Move.RisingCut => (skeletonAttack, WindupTime * .72f, false, 2, 3),
                State.Windup => (skeletonAttack, WindupTime * .8f, false, 0, 8),
                State.LungeWindup when move == Move.Pursuit => (skeletonAttack, WindupTime, false, 0, 2),
                State.LungeWindup when move == Move.FallingBlade => (skeletonAttack, WindupTime, false, 1, 1),
                State.LungeWindup => (skeletonAttack, WindupTime * .74f, false, 0, 6),
                State.SecondWindup => (skeletonAttack, .37f * Tempo, false, 4, 5),
                State.LungeStep when move == Move.FallingBlade => (skeletonAttack, .68f, false, 3, 5),
                State.LungeStep => (skeletonWalk, .24f, true, 0, 0),
                State.LungeAttack when move is Move.LowSweep or Move.FallingBlade => (skeletonAttack, .27f, false, 10, 2),
                State.Attack or State.SecondAttack or State.LungeAttack => (skeletonAttack, .23f, false, 9, 3),
                State.Recover when phaseChange => (skeletonAttack, .98f, false, 3, 5),
                State.Recover => (skeletonAttack, .15f, false, 11, 1),
                State.Hurt or State.Parried => (skeletonHit, state == State.Parried ? 1.25f : hurtDuration, false, 0, 0),
                State.Dead => (skeletonDeath, DeathDuration, false, 0, 0),
                _ => (skeletonIdle, .84f, true, 0, 0)
            };
        }
    }
}
