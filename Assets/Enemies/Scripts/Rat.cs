using System.Collections.Generic;
using UnityEngine;

namespace AshenPaw
{
    public sealed class Rat : TestEnemy
    {
        [SerializeField] private int attackDamage = 3;
        [SerializeField, Min(1)] private int lungeDamage = 5;

        protected override int AttackPower(bool heavy) => heavy ? lungeDamage : attackDamage;

        private static readonly List<Rat> activeRats = new List<Rat>();
        private CapsuleCollider2D ratCollider;
        private float nextTacticAt, flankUntil;
        private int flankSide;
        private const float ChargeTell = .27f;

        protected override int EnemyHealth => 45;
        protected override string EnemyName => "Rat";
        protected override float DeathDuration => 0.50f;
        protected override bool RevivesAutomatically => false;
        protected override Vector2 BodySize => new Vector2(0.80f, 0.50f);
        protected override float WallCheckHeight => 0.27f;
        protected override float SightHeight => 0.32f;
        protected override float HealthBarHeight => 0.67f;
        protected override float VerticalPoseScale => state == State.LungeWindup
            ? Mathf.SmoothStep(1f, 0.69f, stateTime / lungeWindupDuration)
            : state == State.ThirdWindup ? Mathf.SmoothStep(1f, .74f, stateTime / ChargeTell)
            : 1f;
        protected override float FirstSwingWindup => followUpSelected ? 0.43f : windupDuration;
        protected override bool OutsideSpawnRange(Vector2 position) => Mathf.Abs(position.x - spawnPosition.x) > followRange;
        public override Bounds AttackHitbox => ForwardHitbox(0.67f, 0.34f, 1.05f, 0.52f);

        private void OnEnable()
        {
            ratCollider = GetComponent<CapsuleCollider2D>();
            activeRats.Add(this);
        }

        private void OnDisable() => activeRats.Remove(this);

        protected override void ResetBehavior()
        {
            flankUntil = 0f;
            nextTacticAt = Time.time + .55f;
        }

        protected override void ApplySpacing()
        {
            if (!ratCollider.enabled) return;
            const float spacing = 0.68f;
            float push = 0f;
            int index = activeRats.IndexOf(this);
            for (int i = 0; i < activeRats.Count; i++)
            {
                var other = activeRats[i];
                if (other == this || other.gameObject.scene != gameObject.scene || !other.ratCollider.enabled) continue;

                if (!Physics2D.GetIgnoreCollision(ratCollider, other.ratCollider))
                    Physics2D.IgnoreCollision(ratCollider, other.ratCollider);

                Vector2 difference = Feet - other.Feet;
                float distance = Mathf.Abs(difference.x);
                if (distance >= spacing || Mathf.Abs(difference.y) >= BodySize.y) continue;
                float direction = distance > 0.01f ? Mathf.Sign(difference.x) : index < i ? -1f : 1f;
                push += direction * (spacing - distance) * 5f;
            }

            if (Mathf.Abs(push) > 0.01f && SafeStep(push > 0f ? 1 : -1))
                body.linearVelocity += Vector2.right * Mathf.Clamp(push, -1.6f, 1.6f);
        }

        protected override void TickCombat(float dt)
        {
            switch (state)
            {
                case State.Windup:
                    Stop();
                    if (stateTime >= FirstSwingWindup) ChangeState(State.Attack);
                    break;
                case State.Attack:
                    Swing(3.5f, attackDuration, followUpSelected ? State.SecondWindup : State.Recover);
                    break;
                case State.SecondWindup:
                    Stop();
                    if (stateTime >= 0.24f) ChangeState(State.SecondAttack);
                    break;
                case State.SecondAttack:
                    Swing(4.1f, secondAttackDuration, State.Recover);
                    break;
                case State.LungeWindup:
                    Stop();
                    if (stateTime >= lungeWindupDuration)
                    {
                        if (SafeStep(facing)) body.linearVelocity = new Vector2(facing * lungeSpeed, 5.2f);
                        ChangeState(State.LungeAttack);
                    }
                    break;
                case State.LungeAttack:
                    if (attackLanded || (lungeEndX - body.position.x) * facing <= 0f) Stop();
                    TryHitPlayer();
                    if (state == State.LungeAttack && stateTime >= lungeAttackDuration) ChangeState(State.Recover);
                    break;
                case State.ThirdWindup:
                    Stop();
                    if (stateTime >= ChargeTell) ChangeState(State.LungeStep);
                    break;
                case State.LungeStep:
                    var terrain = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
                    if (physics.Raycast(Feet + Vector2.up * .26f, Vector2.right * facing, .57f, terrain, rays) > 0)
                    {
                        Stop();
                        hurtDuration = .48f;
                        ChangeState(State.Hurt);
                        break;
                    }
                    float ahead = ((Vector2)target.transform.position - Feet).x * facing;
                    if (stateTime >= .43f || stateTime >= .075f && ahead <= .82f || !SafeStep(facing))
                        ChangeState(State.ThirdAttack);
                    else MoveForSwing(Mathf.Lerp(10f, 14f, stateTime / .14f));
                    break;
                case State.ThirdAttack:
                    Swing(3f, .18f, State.Recover);
                    break;
                case State.Recover:
                    Stop();
                    if (stateTime >= AttackRecoveryDuration + (attackLanded ? 0f : missRecoveryExtra)) ChangeState(State.Idle);
                    break;
                default:
                    if (!TryTactic()) Pursue(lungeRange, 0.48f, 0.55f, 1f);
                    break;
            }
        }

        private bool TryTactic()
        {
            Vector2 player = target.transform.position;
            Vector2 distance = player - Feet;
            if (Mathf.Abs(distance.y) > 1f || Mathf.Abs(distance.x) > followRange || OutsideSpawnRange(player) || !ClearSight())
            {
                flankUntil = 0f;
                return false;
            }

            if (Time.time < flankUntil)
            {
                float toFlank = distance.x + flankSide * 1.08f;
                if (Mathf.Abs(toFlank) > .25f && SafeStep(toFlank > 0f ? 1 : -1))
                {
                    facing = toFlank > 0f ? 1 : -1;
                    MoveForSwing(moveSpeed * 1.28f);
                    ChangeState(State.Chase);
                    return true;
                }
                flankUntil = 0f;
                if (Mathf.Abs(toFlank) <= .25f)
                {
                    facing = -flankSide;
                    followUpSelected = lungeSelected = attackLanded = false;
                    ChangeState(State.Windup);
                    return true;
                }
            }
            if (Time.time < nextTacticAt) return false;
            nextTacticAt = Time.time + Random.Range(.48f, .84f);

            foreach (var other in activeRats)
            {
                if (other == this || other.IsDead || other.target != target || other.gameObject.scene != gameObject.scene) continue;
                if (Time.time < other.flankUntil) break;
                Vector2 peer = player - other.Feet;
                if (Mathf.Abs(peer.y) > 1f || Mathf.Abs(peer.x) > 4f || distance.x * peer.x <= 0f
                    || Mathf.Abs(distance.x) <= Mathf.Abs(peer.x) + .25f || Mathf.Abs(distance.x) > 5.5f) continue;
                int direction = distance.x > 0f ? 1 : -1;
                if (!SafeStep(direction)) continue;
                flankSide = direction;
                flankUntil = Time.time + 1.4f;
                nextTacticAt = Time.time + 2.5f;
                facing = direction;
                MoveForSwing(moveSpeed * 1.28f);
                ChangeState(State.Chase);
                return true;
            }

            if (Mathf.Abs(distance.x) is < 1.5f or > 6f || Random.value >= .72f) return false;
            facing = distance.x > 0f ? 1 : -1;
            if (!SafeStep(facing)) return false;
            followUpSelected = lungeSelected = attackLanded = false;
            targetVisuals?.EmitLandingDust(Feet, new Vector2(-facing, .35f), 5, .76f);
            ChangeState(State.ThirdWindup);
            return true;
        }

        protected override (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState()
        {
            Sprite[] frames;
            float duration;
            bool loop = false;
            int frameStart = 0, frameCount = 0;
            switch (state)
            {
                case State.Chase: frames = skeletonWalk; duration = 0.38f; loop = true; break;
                case State.Windup: frames = skeletonWindup; duration = FirstSwingWindup; break;
                case State.Attack: frames = skeletonAttack; duration = attackDuration; frameCount = 2; break;
                case State.SecondWindup: frames = skeletonWindup; duration = 0.24f; frameStart = 2; frameCount = 2; break;
                case State.SecondAttack: frames = skeletonAttack; duration = secondAttackDuration; frameStart = 0; frameCount = 2; break;
                case State.LungeWindup: frames = skeletonLungeWindup; duration = lungeWindupDuration; break;
                case State.LungeAttack: frames = skeletonAttack; duration = lungeAttackDuration; frameStart = 0; frameCount = 3; break;
                case State.ThirdWindup: frames = skeletonLungeWindup; duration = ChargeTell; break;
                case State.LungeStep: frames = skeletonWalk; duration = .25f; loop = true; break;
                case State.ThirdAttack: frames = skeletonAttack; duration = .18f; break;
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
