using UnityEngine;

namespace AshenPaw
{
    public sealed class Bat : TestEnemy
    {
        [SerializeField] private int attackDamage = 8;
        [SerializeField, Min(1)] private int lungeDamage = 12;

        protected override int AttackPower(bool heavy) => heavy ? lungeDamage : attackDamage;

        [SerializeField] private Sprite[] foldFrames = System.Array.Empty<Sprite>();
        [SerializeField] private Sprite[] dropFrames = System.Array.Empty<Sprite>();
        protected override string EnemyName => "Bat";
        protected override int EnemyHealth => 32;
        protected override float GravityScale => 0f;
        protected override float CorpseGravity => 3f;
        protected override Vector2 BodySize => new(.90f, .58f);
        private Vector2 ToPlayer => (Vector2)target.transform.position - body.position;
        protected override bool RevivesAutomatically => false;
        protected override float WallCheckHeight => 0.32f;
        protected override float SightHeight => 0.38f;
        protected override float DeathDuration => .85f;
        protected override float HealthBarHeight => 0.9f;

        private void Face(float horizontalDistance)
        {
            if (Mathf.Abs(horizontalDistance) > .06f) facing = horizontalDistance > 0f ? 1 : -1;
        }

        private void StartAttack(State windup)
        {
            attackLanded = false;
            ChangeState(windup);
        }

        private void Advance(State next, float duration)
        {
            if (stateTime >= duration) ChangeState(next);
        }

        private bool GroundBelow(float distance)
        {
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = terrainLayers };
            return physics.Raycast(body.position + Vector2.up * .14f, Vector2.down, distance + .14f, filter, rays) > 0
                && rays[0].normal.y > .55f;
        }

        private Vector2 diveTarget;
        private bool crossSweep;
        private bool pursuing;
        private Vector2 flightOffset;
        private float redirectAt;
        private bool dropped, dropping;
        private float nextDropAt, dropX;
        private float overheadUntil, nextOverheadChoice;
        private int overheadSide;
        private bool overheadDrop;
        private Vector2 dropDirection;
        private const float WindupPace = .82f;
        private const float PullbackTime = .16f;
        private const float BiteTime = .25f;
        private const float CrossTell = .53f;
        private const float CrossTime = .34f;
        private const float DropTell = .33f;
        public override Bounds AttackHitbox => state == State.ThirdAttack
            ? ForwardHitbox(0f, -.12f, .8f, .92f)
            : ForwardHitbox(.23f, .15f, lungeSelected ? 1.25f : 1.65f, .72f);
        protected override void ResetBehavior()
        {
            crossSweep = false;
            pursuing = false;
            dropping = dropped = false;
            redirectAt = 0f;
            nextDropAt = 0f;
            overheadUntil = nextOverheadChoice = 0f;
            overheadDrop = false;
        }

        protected override void TickCombat(float dt)
        {
            Vector2 distance = ToPlayer;
            float pursuitRange = followRange + (pursuing ? 4f : 0f);
            pursuing = distance.sqrMagnitude <= pursuitRange * pursuitRange;
            if (Time.time >= redirectAt)
            {
                flightOffset = new Vector2(Random.Range(-2.2f, 2.2f), Random.Range(.35f, 3.1f));
                redirectAt = Time.time + Random.Range(.34f, .73f);
            }
            Vector2 pursuitHover = pursuing ? Feet + distance + flightOffset : spawnPosition + flightOffset * .65f;
            float flightPhase = Time.time * 4f + spawnPosition.x;
            pursuitHover += new Vector2(Mathf.Sin(flightPhase) * .68f, Mathf.Cos(flightPhase) * .36f);
            switch (state)
            {
                case State.Windup:
                    TrackAttack(distance, .52f, 0f, 1.65f);
                    Advance(State.Attack, windupDuration * WindupPace);
                    break;
                case State.LungeWindup:
                    diveTarget = Feet + distance + Vector2.up * .22f;
                    if (stateTime < PullbackTime)
                        SteerFlight(new Vector2(-facing * 3.8f, .85f), dt);
                    else
                    {
                        float side = Mathf.Abs(distance.x) > .06f ? Mathf.Sign(distance.x) : facing;
                        var approach = distance + new Vector2(-side * .55f, .9f);
                        SteerFlight(Vector2.ClampMagnitude(approach * 7.4f, moveSpeed * 1.35f), dt);
                        Face(body.linearVelocity.x);
                    }
                    if (stateTime >= lungeWindupDuration * WindupPace)
                    {
                        Face(diveTarget.x - Feet.x);
                        ChangeState(State.LungeAttack);
                    }
                    break;
                case State.SecondWindup:
                    TrackAttack(distance, .55f, 1.1f, 2.25f);
                    Advance(State.SecondAttack, CrossTell);
                    break;
                case State.ThirdWindup:
                    body.linearVelocity = overheadDrop
                        ? Vector2.right * overheadSide * .55f
                        : Vector2.right * Mathf.Clamp((dropX - Feet.x) * 7f, -4.5f, 4.5f);
                    if (stateTime >= DropTell)
                    {
                        dropDirection = overheadDrop ? new Vector2(Mathf.Clamp(dropX - Feet.x, -1.65f, 1.65f), -2.35f).normalized
                            : Vector2.down;
                        if (overheadDrop) Face(dropDirection.x);
                        ChangeState(State.ThirdAttack);
                    }
                    break;
                case State.ThirdAttack:
                    body.linearVelocity = dropDirection * Mathf.Lerp(4f, 13f, stateTime / .19f);
                    if (stateTime >= .04f) TryHitPlayer();
                    if (state != State.ThirdAttack) break;
                    if (GroundBelow(.10f))
                    {
                        body.position = new Vector2(Feet.x, rays[0].point.y + .008f);
                        body.linearVelocity = Vector2.zero;
                        dropped = true;
                        if (!attackLanded) targetVisuals?.EmitLandingDust(Feet, Vector2.up * .8f, 8);
                        ChangeState(State.Recover);
                    }
                    else Advance(State.Recover, .62f);
                    break;
                case State.Attack:
                case State.LungeAttack:
                case State.SecondAttack:
                    State attack = state;
                    Vector2 dive = diveTarget - Feet;
                    float duration = lungeSelected ? lungeAttackDuration : crossSweep ? CrossTime : BiteTime;
                    float phase = stateTime / duration;
                    Vector2 attackVelocity = phase > .88f && Mathf.Abs(dive.x) < .35f
                        ? Vector2.right * facing * 2.6f
                        : Vector2.ClampMagnitude(dive * 12f, lungeSelected ? lungeSpeed : crossSweep ? 7.4f : 6.4f);
                    if (state == State.LungeAttack) SteerFlight(attackVelocity, dt);
                    else body.linearVelocity = attackVelocity;
                    if (phase >= .52f && phase <= .88f) TryHitPlayer();
                    if (state == attack) Advance(State.Recover, duration);
                    break;
                case State.Recover:
                    float recovery = dropped ? (attackLanded ? .24f : .51f)
                        : lungeSelected || crossSweep ? recoveryDuration * .68f : .33f;
                    body.linearVelocity = dropped ? Vector2.zero
                        : Vector2.right * facing * Mathf.Lerp(3.6f, 1.45f, stateTime / recovery);
                    if (stateTime >= recovery)
                    {
                        flightOffset = new Vector2(facing * 1.15f, dropped ? 1.5f : -distance.y);
                        redirectAt = Time.time + (dropped ? .45f : .68f);
                        dropped = dropping = false;
                        ChangeState(State.Idle);
                    }
                    break;
                default:
                    if (TryOverheadDrop(distance, dt)) break;
                    if (pursuing) Face(distance.x);
                    if (pursuing && Time.time >= nextDropAt && Mathf.Abs(distance.x) < 1.55f
                        && distance.y is > -3.75f and < -.92f && ClearSight())
                    {
                        BeginDrop(distance, false);
                        break;
                    }
                    if (pursuing && Mathf.Abs(distance.x) <= attackRange && distance.y is > -2.8f and < .75f && ClearSight())
                    {
                        dropping = dropped = false;
                        float horizontal = Mathf.Abs(distance.x);
                        float roll = Random.value;
                        crossSweep = horizontal > .65f && roll < .33f;
                        lungeSelected = !crossSweep && (horizontal > 2.3f || roll > .66f);
                        StartAttack(crossSweep ? State.SecondWindup : lungeSelected ? State.LungeWindup : State.Windup);
                    }
                    else
                    {
                        SteerFlight(Vector2.ClampMagnitude((pursuitHover - Feet) * 5.6f, moveSpeed), dt);
                        Face(body.linearVelocity.x);
                        ChangeState(pursuing ? State.Chase : State.Idle);
                    }
                    break;
            }
        }

        private bool TryOverheadDrop(Vector2 distance, float dt)
        {
            float now = Time.time;
            if (now < overheadUntil && pursuing)
            {
                if (-distance.x * overheadSide > .55f && distance.y is > -3.85f and < -1.7f && ClearSight())
                {
                    BeginDrop(distance, true);
                    return true;
                }

                Vector2 approach = distance + new Vector2(overheadSide * 1.05f, 2.45f);
                SteerFlight(Vector2.ClampMagnitude(approach * 6f, moveSpeed * 1.14f), dt);
                Face(body.linearVelocity.x);
                ChangeState(State.Chase);
                return true;
            }

            if (!pursuing || now < nextDropAt || now < nextOverheadChoice
                || Mathf.Abs(distance.x) is < 1.75f or > 5.3f || Mathf.Abs(distance.y) > 3.25f || !ClearSight())
                return false;

            nextOverheadChoice = now + 1.65f;
            if (Random.value >= .42f) return false;
            overheadSide = distance.x > 0f ? 1 : -1;
            overheadUntil = now + 1.1f;
            ChangeState(State.Chase);
            return true;
        }

        private void BeginDrop(Vector2 distance, bool afterOverflight)
        {
            dropping = true;
            overheadDrop = afterOverflight;
            overheadUntil = 0f;
            dropX = Feet.x + distance.x;
            nextDropAt = Time.time + 2.1f;
            StartAttack(State.ThirdWindup);
        }

        private void SteerFlight(Vector2 desired, float dt)
        {
            Vector2 speed = body.linearVelocity;
            float acceleration = Vector2.Dot(speed, desired) < 0f ? 38f : 62f;
            body.linearVelocity = Vector2.MoveTowards(speed, desired, acceleration * dt);
        }

        private void TrackAttack(Vector2 distance, float aimHeight, float passThrough, float speed)
        {
            Face(distance.x);
            diveTarget = Feet + distance + new Vector2(facing * passThrough, aimHeight);
            Vector2 approach = distance + new Vector2(-facing * .55f, .90f);
            body.linearVelocity = Vector2.ClampMagnitude(approach * 7.4f, speed);
        }

        protected override (Sprite[] frames, float duration, bool loop, int start, int count) AnimationForState()
            => state switch
            {
                State.Windup => (skeletonWindup, windupDuration * WindupPace, false, 0, 3),
                State.LungeWindup => (skeletonWindup, lungeWindupDuration * WindupPace, false, 0, 7),
                State.SecondWindup => (skeletonWalk, CrossTell, false, 7, 4),
                State.SecondAttack => (skeletonAttack, CrossTime, false, 0, 0),
                State.ThirdWindup => (foldFrames, DropTell, false, 0, 0),
                State.ThirdAttack => (dropFrames, .30f, false, 0, 0),
                State.Recover when dropped => (dropFrames, .40f, false, 4, 1),
                State.Recover when !dropping && stateTime >= .20f => (skeletonWalk, .10f, false, 8, 3),
                State.Attack => (skeletonAttack, BiteTime, false, 0, 0),
                State.LungeAttack => (skeletonAttack, lungeAttackDuration, false, 0, 0),
                State.Recover => (skeletonRecover, AttackRecoveryDuration, false, 0, 0),
                State.Hurt or State.Parried => (skeletonHit, Mathf.Max(.28f, hurtDuration), false, 0, 0),
                State.Dead => (skeletonDeath, DeathDuration, false, 0, 0),
                State.Chase => (skeletonWalk, .48f, true, 0, 0),
                _ => (skeletonIdle, .75f, true, 0, 0),
            };
    }
}
