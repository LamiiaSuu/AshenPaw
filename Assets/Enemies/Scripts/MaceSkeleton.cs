using UnityEngine;

namespace AshenPaw
{
    public sealed class MaceSkeleton : TestEnemy
    {
        protected override int EnemyHealth => LevelsUp ? base.EnemyHealth : 115;
        [SerializeField] private int attackDamage = 15;
        [SerializeField, Min(1)] private int lungeDamage = 22;
        [SerializeField, Min(0)] private int normalDamageBonus = 3;
        protected override int AttackPower(bool heavy) => (heavy ? lungeDamage : attackDamage) + (LevelsUp ? 0 : normalDamageBonus);

        private const float LungeReach = 0.65f;
        private const float LungeStartBonus = 0.90f;
        private const float LungeSpeedMultiplier = 1.55f;
        private const float LungeMinimumTravel = 1f;
        private const float WhirlwindChargeTime = 1.15f;
        private const float WhirlwindTurn = 0.24f;
        private const float WhirlwindFinisherTurn = 0.29f;
        private const float WhirlwindEntrySpeed = 7.2f;
        private const float WhirlwindReverseSpeed = 7.9f;
        private const float WhirlwindFinisherSpeed = 8.7f;
        private const float WhirlwindTravelFraction = 0.38f;
        private const float WhirlwindReach = 0.47f;
        private const float WhirlwindFinisherDuration = 0.22f;
        private const float WhirlwindRecoveryDuration = 2f;
        private const float LungeRecoveryExtra = 0.20f;

        protected override bool IsWhirlwind => followUpSelected;
        protected override float FirstSwingWindup => IsWhirlwind ? WhirlwindChargeTime : windupDuration;
        protected override float AttackRecoveryDuration => lungeSelected
            ? lungeRecoveryDuration + LungeRecoveryExtra
            : IsWhirlwind ? WhirlwindRecoveryDuration : recoveryDuration;
        protected override float SwingPace(float progress) => IsWhirlwind
            ? Mathf.Lerp(WhirlwindTravelFraction, 1f, Mathf.Sin(Mathf.PI * progress))
            : base.SwingPace(progress);

        protected override void TurnForAttack(State next)
        {
            if (next is State.SecondWindup or State.ThirdWindup) facing = -facing;
        }

        protected override void TickCombat(float dt)
        {
            if (state == State.Windup)
            {
                if (IsWhirlwind)
                    MoveForSwing(WhirlwindEntrySpeed * WhirlwindTravelFraction
                        * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FirstSwingWindup * 0.80f, FirstSwingWindup, stateTime)));
                else Stop();
                if (stateTime >= FirstSwingWindup) ChangeState(State.Attack);
                return;
            }
            if (state == State.Attack)
            {
                Swing(IsWhirlwind ? WhirlwindEntrySpeed : 3.5f, attackDuration,
                    followUpSelected ? State.SecondWindup : State.Recover);
                return;
            }
            if (state == State.SecondWindup)
            {
                TurnForWhirlwind(WhirlwindEntrySpeed, WhirlwindReverseSpeed, WhirlwindTurn);
                if (stateTime >= WhirlwindTurn) ChangeState(State.SecondAttack);
                return;
            }
            if (state == State.SecondAttack)
            {
                Swing(WhirlwindReverseSpeed, secondAttackDuration, State.ThirdWindup);
                return;
            }
            if (state == State.ThirdWindup)
            {
                TurnForWhirlwind(WhirlwindReverseSpeed, WhirlwindFinisherSpeed, WhirlwindFinisherTurn);
                if (stateTime >= WhirlwindFinisherTurn) ChangeState(State.ThirdAttack);
                return;
            }
            if (state == State.ThirdAttack)
            {
                Swing(WhirlwindFinisherSpeed, WhirlwindFinisherDuration, State.Recover);
                return;
            }
            if (state == State.LungeWindup)
            {
                Stop();
                if (stateTime >= lungeWindupDuration) ChangeState(State.LungeStep);
                return;
            }
            if (state == State.LungeStep)
            {
                float remaining = (lungeEndX - body.position.x) * facing;
                bool reachedEnd = remaining <= 0.03f;
                float stepSpeed = Mathf.Min(lungeSpeed * LungeSpeedMultiplier, Mathf.Max(0f, remaining) / dt);

                if (!reachedEnd && SafeStep(facing))
                    body.linearVelocity = new Vector2(facing * stepSpeed, body.linearVelocity.y);
                else Stop();

                if (reachedEnd || stateTime >= lungeStepDuration) ChangeState(State.LungeAttack);
                return;
            }
            if (state == State.LungeAttack)
            {
                Stop();
                TryHitPlayer();
                if (state == State.LungeAttack && stateTime >= lungeAttackDuration) ChangeState(State.Recover);
                return;
            }
            if (state == State.Recover)
            {
                if (IsWhirlwind)
                    MoveForSwing(WhirlwindFinisherSpeed * WhirlwindTravelFraction
                        * Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(stateTime / 0.10f)));
                else Stop();
                float duration = AttackRecoveryDuration + (attackLanded ? 0f : missRecoveryExtra);
                if (stateTime >= duration) ChangeState(State.Idle);
                return;
            }

            Pursue(lungeRange + LungeReach + LungeStartBonus, 0.7f, Size, LungeMinimumTravel);
        }

        public override Bounds AttackHitbox
        {
            get
            {
                float extra = state is State.LungeWindup or State.LungeStep or State.LungeAttack
                    ? LungeReach : IsWhirlwind && (IsWindingUp || IsSwinging) ? WhirlwindReach : 0f;
                return ForwardHitbox(0.74f + extra * 0.5f, 0.8f, 1.18f + extra, 1.1f);
            }
        }

        protected override void UpdateAttackDust(float dt)
        {
            bool lungeTrail = state == State.LungeStep && body.linearVelocity.x * facing > 0.3f;
            if ((!IsWhirlwind && !lungeTrail) || targetVisuals == null || target == null || target.BlocksActions)
            {
                dustBudget = 0f;
                return;
            }

            float intensity = lungeTrail ? 0.8f : state switch
            {
                State.Windup => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stateTime / FirstSwingWindup)),
                State.SecondWindup => Mathf.SmoothStep(0.45f, 1f, Mathf.Clamp01(stateTime / WhirlwindTurn)),
                State.ThirdWindup => Mathf.SmoothStep(0.45f, 1f, Mathf.Clamp01(stateTime / WhirlwindFinisherTurn)),
                State.Attack or State.SecondAttack or State.ThirdAttack => 1f,
                _ => 0f
            };
            if (intensity <= 0f)
            {
                dustBudget = 0f;
                return;
            }
            dustBudget += (lungeTrail ? 34f : Mathf.Lerp(5f, 54f, intensity * intensity)) * dt;
            int count = Mathf.FloorToInt(dustBudget);
            if (count == 0) return;
            dustBudget -= count;

            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            if (physics.Raycast(body.position + Vector2.up * 0.14f, Vector2.down, 0.30f, filter, rays) == 0 || rays[0].normal.y < 0.5f)
                return;

            Vector2 point = rays[0].point + Vector2.up * 0.07f;
            float side = lungeTrail || IsSwinging ? -facing : Random.value < 0.5f ? -1f : 1f;
            float lift = lungeTrail ? Mathf.Lerp(0.48f, 0.95f, intensity) : Mathf.Lerp(0.65f, 3.5f, intensity);
            var velocity = new Vector2(side * Mathf.Lerp(0.65f, 2.6f, intensity), lift);
            targetVisuals.EmitLandingDust(point + Vector2.right * side * (lungeTrail ? 0.48f : 0.17f), velocity, count,
                lungeTrail ? Mathf.Lerp(0.12f, 0.95f, intensity) : Mathf.Lerp(0.22f, 1.1f, intensity));
        }

        private void TurnForWhirlwind(float previousSpeed, float nextSpeed, float duration)
        {
            float speed = Mathf.SmoothStep(-previousSpeed, nextSpeed, Mathf.Clamp01(stateTime / duration));
            MoveForSwing(speed * WhirlwindTravelFraction);
        }

        protected override (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState()
        {
            Sprite[] frames;
            float duration;
            bool loop = false;
            int frameStart = 0, frameCount = 0;
            switch (state)
            {
                case State.Chase: frames = skeletonWalk; duration = 1.2f / MovementMultiplier; loop = true; break;
                case State.Windup: frames = skeletonWindup; duration = FirstSwingWindup; break;
                case State.Attack: frames = skeletonAttack; duration = attackDuration; frameCount = 2; break;
                case State.SecondWindup: frames = skeletonAttack; duration = WhirlwindTurn; frameStart = 2; frameCount = 2; break;
                case State.SecondAttack: frames = skeletonAttack; duration = secondAttackDuration; frameStart = 4; frameCount = 1; break;
                case State.ThirdWindup: frames = skeletonWindup; duration = WhirlwindFinisherTurn; break;
                case State.ThirdAttack: frames = skeletonAttack; duration = WhirlwindFinisherDuration; frameCount = 2; break;
                case State.LungeWindup: frames = skeletonLungeWindup; duration = lungeWindupDuration; break;
                case State.LungeStep: frames = skeletonLungeWindup; duration = lungeStepDuration; frameStart = Mathf.Max(0, (frames?.Length ?? 0) - 1); frameCount = 1; break;
                case State.LungeAttack: frames = skeletonAttack; duration = lungeAttackDuration; frameStart = 4; frameCount = 1; break;
                case State.Recover: frames = skeletonRecover; duration = AttackRecoveryDuration; break;
                case State.Parried: frames = skeletonHit; duration = 0.28f; break;
                case State.Hurt: frames = skeletonHit; duration = hurtDuration; break;
                case State.Dead:
                case State.Reviving: frames = skeletonDeath; duration = DeathDuration; break;
                default: frames = skeletonIdle; duration = 0.6f; loop = true; break;
            }
            return (frames, duration, loop, frameStart, frameCount);
        }
    }
}
