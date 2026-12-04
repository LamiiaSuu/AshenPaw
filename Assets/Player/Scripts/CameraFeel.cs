using AshenPaw.TestStage;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AshenPaw
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFeel : MonoBehaviour
    {
        [SerializeField] private PlayerMovement target;
        [SerializeField, Min(0f)] private float followDelay = 0.16f;
        [SerializeField] private Vector2 framing = new Vector2(0f, 1.5f);
        [SerializeField, Min(0f)] private float crouchLookDown;
        [SerializeField, Min(0f)] private float lookUpDistance;
        [SerializeField, Min(0f)] private float stickPanDistance = 10f;
        [SerializeField, Min(0f)] private float crouchLookTime = 1.16f;
        [SerializeField, Range(3f, 12f)] private float zoom = 7f;
        [SerializeField] private bool limitView = true;
        [SerializeField] private Vector2 levelMin = new Vector2(-21f, -5f);
        [SerializeField] private Vector2 levelMax = new Vector2(25f, 19f);
        [SerializeField, Range(0f, 2f)] private float screenShake = 1f;
        [SerializeField, Range(0f, 1f)] private float movementFeedback = 0.3f;
        [SerializeField, Range(0f, 0.1f)] private float hitFreeze = 0.035f;
        [SerializeField, Range(0f, 0.12f)] private float criticalFreeze = 0.065f;
        [SerializeField, Range(0f, 0.1f)] private float hurtFreeze = 0.05f;
        [SerializeField, Range(0f, 0.2f)] private float hitFlash = 0f;
        private Camera view;
        private HitCameraShake shake;
        private Rigidbody2D targetBody;
        private PlayerCombat targetCombat;
        private PlayerHealth targetHealth;
        private float criticalFocusBlend;
        private Vector2 criticalFocusPoint;
        private float restFocusBlend;
        private Vector2 restFocusPoint;
        private Vector3 velocity;
        private float lookOffset;
        private float lookVelocity;
        private float stickLookX;
        private float stickLookVelocity;
        private float followCatchUp;
        private int steadyHeading;
        private float steadyHeadingTime;
        private float airFramingTime;
        private float airFramingOffset;
        private float airFramingVelocity;
        private float movementLookAhead;
        private float pendingLook;
        private float lookHeldFor;
        private bool tracking, wasGrounded, wasDodging, frozen;
        private float thawAt, oldTimeScale, flashUntil;
        private float frozenFixedDelta;
        private const float CriticalFrameDuration = 0.14f;
        private float criticalFrameStarted = float.NegativeInfinity;
        private Vector2 criticalFramePosition;
        private int criticalFrameDirection;

        private void OnEnable()
        {
            view = GetComponent<Camera>();
            shake = GetComponent<HitCameraShake>();
            if (shake == null) shake = gameObject.AddComponent<HitCameraShake>();
            tracking = false;
            airFramingTime = airFramingOffset = airFramingVelocity = 0f;
            steadyHeading = 0;
            steadyHeadingTime = followCatchUp = movementLookAhead = 0f;
            velocity = Vector3.zero;
            lookOffset = pendingLook = lookHeldFor = stickLookX = stickLookVelocity = 0f;
            lookVelocity = 0f;
            criticalFocusBlend = restFocusBlend = 0f;
        }

        public static void Hit(bool hurt, bool heavy = false)
        {
            var camera = Camera.main;
            if (camera == null) return;
            var feel = camera.GetComponent<CameraFeel>();
            if (feel != null) feel.Impact(hurt, heavy);
        }

        public static void CriticalHit(Vector2 position, int direction)
        {
            var camera = Camera.main;
            if (camera == null || !camera.TryGetComponent(out CameraFeel feel)) return;

            feel.criticalFrameStarted = Time.unscaledTime;
            feel.criticalFramePosition = position;
            feel.criticalFrameDirection = direction;
            if (camera.orthographic)
                camera.orthographicSize = Mathf.Min(camera.orthographicSize, feel.zoom * 0.92f);
            feel.ApplyImpact(1.25f, feel.criticalFreeze);
        }

        private void Impact(bool hurt, bool heavy)
        {
            if (hurt)
            {
                ApplyImpact(heavy ? 1.4f : 1f, hurtFreeze * (heavy ? 1.5f : 1f));
                return;
            }
            ApplyImpact(heavy ? 0.8f : 0.45f, hitFreeze * (heavy ? 1.3f : 1f));
        }

        private void ApplyImpact(float shakeAmount, float duration)
        {
            shake.Trigger(screenShake * shakeAmount);
            if (duration > 0f && (frozen || Mathf.Approximately(Time.timeScale, 1f)))
            {
                if (!frozen)
                {
                    oldTimeScale = Time.timeScale;
                    frozenFixedDelta = Time.fixedDeltaTime;
                    Time.timeScale = 0f;
                    frozen = true;
                }
                thawAt = Mathf.Max(thawAt, Time.unscaledTime + duration);
            }
            if (hitFlash > 0f) flashUntil = Time.unscaledTime + 0.06f;
        }

        private void Update()
        {
            if (frozen && Time.unscaledTime >= thawAt) Thaw();
        }

        internal void SnapAfterRespawn(PlayerMovement player)
        {
            if (target != null && target != player) return;
            tracking = false;
            airFramingTime = airFramingOffset = airFramingVelocity = 0f;
            steadyHeading = 0;
            steadyHeadingTime = followCatchUp = movementLookAhead = 0f;
            velocity = Vector3.zero;
            lookOffset = lookVelocity = pendingLook = lookHeldFor = stickLookX = stickLookVelocity = criticalFocusBlend = 0f;
        }

        private void LateUpdate()
        {
            if (frozen || PauseMenu.IsPaused) return;
            if (target == null)
            {
                target = FindAnyObjectByType<PlayerMovement>();
                if (target == null) return;
            }
            if (targetBody == null)
            {
                target.TryGetComponent(out targetBody);
                target.TryGetComponent(out targetCombat);
                target.TryGetComponent(out targetHealth);
            }

            bool resting = Gravestone.RestingPlayer == target;
            bool restCovered = Gravestone.TryGetCameraFocus(target, out Vector2 restPoint);
            bool frameRest = restCovered && restFocusBlend < 1f;
            float restZoom = zoom * 0.92f;
            if (restCovered) restFocusPoint = restPoint + Vector2.up * (restZoom * 0.38f + 0.5f);
            restFocusBlend = restCovered ? 1f : restFocusBlend * Mathf.Exp(-4.5f * Time.deltaTime);

            Vector3 targetPosition = !tracking && targetBody != null ? (Vector3)targetBody.position : target.transform.position;
            if (target.IsGrounded)
                airFramingTime = airFramingOffset = airFramingVelocity = 0f;
            else if (targetHealth == null || !targetHealth.BlocksActions)
            {
                airFramingTime += Time.deltaTime;
                float airOffset = airFramingTime > 0.08f ? 1f : 0f;
                airFramingOffset = Mathf.SmoothDamp(airFramingOffset, airOffset, ref airFramingVelocity, 0.28f);
            }

            Vector3 desired = targetPosition + (Vector3)framing;
            desired.y -= airFramingOffset;
            float focusTarget = 0f;
            if (targetCombat != null && targetCombat.TryGetCriticalFocus(out Vector2 point))
            {
                criticalFocusPoint = point;
                focusTarget = Mathf.SmoothStep(0f, 1f, (targetCombat.AttackProgress - 0.08f) / 0.48f);
            }
            float focusRate = focusTarget > criticalFocusBlend ? 11f : 5.5f;
            criticalFocusBlend = Mathf.Lerp(criticalFocusBlend, focusTarget, 1f - Mathf.Exp(-focusRate * Time.deltaTime));
            desired = Vector2.Lerp(desired, criticalFocusPoint, criticalFocusBlend);
            if (targetHealth != null && targetHealth.BlocksActions)
                lookVelocity = pendingLook = lookHeldFor = stickLookVelocity = 0f;
            else
            {
                Vector2 stick = resting ? Vector2.zero : Gamepad.current?.rightStick.ReadValue() ?? Vector2.zero;
                stick = stick.sqrMagnitude > 0.01f ? Vector2.ClampMagnitude(stick, 1f) : Vector2.zero;
                bool stickPanning = stick != Vector2.zero;
                float horizontalSpeed = targetBody != null ? targetBody.linearVelocity.x : 0f;
                int heading = stickPanning || Mathf.Abs(horizontalSpeed) <= 0.75f ? 0 : (int)Mathf.Sign(horizontalSpeed);
                if (heading != steadyHeading || heading == 0)
                    steadyHeadingTime = 0f;
                else
                    steadyHeadingTime = Mathf.Min(0.55f, steadyHeadingTime + Time.deltaTime);
                steadyHeading = heading;
                float leadBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.55f, steadyHeadingTime));
                float predictionTime = target.IsWallJumping ? 0.05f : 0.14f;
                float desiredLead = Mathf.Clamp(horizontalSpeed * predictionTime, -2f, 2f) * leadBlend;
                float leadResponse = stickPanning ? 10f : target.IsWallJumping ? 1.8f : 3.2f;
                movementLookAhead = Mathf.Lerp(movementLookAhead, desiredLead, 1f - Mathf.Exp(-leadResponse * Time.deltaTime));
                float requestedLook = resting || stickPanning ? 0f : GetLookOffset();
                if (requestedLook != pendingLook || requestedLook == 0f)
                {
                    pendingLook = requestedLook;
                    lookHeldFor = 0f;
                }
                else
                    lookHeldFor += Time.deltaTime;
                float desiredLook = lookHeldFor >= 0.15f ? pendingLook : 0f;
                if (stickPanning)
                    desiredLook = stick.y * (stick.y < 0f ? crouchLookDown : lookUpDistance);
                if (desiredLook == 0f && lookOffset * lookVelocity > 0f)
                    lookVelocity = 0f;
                float verticalTime = stickPanning ? 0.36f : crouchLookTime;
                lookOffset = Mathf.SmoothDamp(lookOffset, desiredLook, ref lookVelocity, desiredLook == 0f ? 0.24f : verticalTime);
                if (stick.x == 0f && stickLookX * stickLookVelocity > 0f)
                    stickLookVelocity = 0f;
                stickLookX = Mathf.SmoothDamp(stickLookX, stick.x * stickPanDistance, ref stickLookVelocity, stick.x == 0f ? 0.24f : 0.36f);
            }
            desired.x += movementLookAhead * (1f - criticalFocusBlend);
            float minViewY = levelMin.y + Mathf.Min(0f, lookOffset);
            float maxViewY = levelMax.y + Mathf.Max(0f, lookOffset);
            desired = Vector2.Lerp(desired, restFocusPoint, restFocusBlend);
            desired.z = transform.position.z;
            float desiredZoom = Mathf.Lerp(zoom, zoom * 0.60f, criticalFocusBlend);
            desiredZoom = Mathf.Lerp(desiredZoom, restZoom, restFocusBlend);
            view.orthographicSize = frameRest ? desiredZoom
                : Mathf.Lerp(view.orthographicSize, desiredZoom, 1f - Mathf.Exp(-10f * Time.deltaTime));
            if (limitView)
            {
                float halfY = view.orthographicSize;
                float halfX = halfY * view.aspect;
                desired.x = Bound(desired.x, levelMin.x, levelMax.x, halfX);
                desired.y = Bound(desired.y, levelMin.y, levelMax.y, halfY);
            }
            desired.x += stickLookX * (1f - criticalFocusBlend) * (1f - restFocusBlend);
            desired.y += lookOffset * (1f - criticalFocusBlend) * (1f - restFocusBlend);
            bool teleport = tracking && Vector2.Distance(transform.position, desired) > 18f;
            if (!tracking || teleport || frameRest || followDelay <= 0f)
            {
                followCatchUp = 0f;
                transform.position = desired;
            }
            else
            {
                Vector3 current = transform.position;
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                float horizontalVelocity = velocity.x;
                Vector3 next = Vector3.SmoothDamp(current, desired, ref velocity, followDelay, Mathf.Infinity, dt);
                bool manualFraming = Mathf.Abs(stickLookX) >= 0.05f || criticalFocusBlend >= 0.05f;
                float gap = Mathf.Abs(desired.x - current.x);
                float desiredCatchUp = manualFraming ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 2.4f, gap)) * Mathf.InverseLerp(0.2f, 0.45f, steadyHeadingTime);
                followCatchUp = Mathf.Lerp(followCatchUp, desiredCatchUp, 1f - Mathf.Exp(-5f * dt));
                if (!manualFraming && followCatchUp > 0.001f)
                {
                    float horizontalDelay = followDelay * Mathf.Lerp(1f, 0.72f, followCatchUp);
                    next.x = Mathf.SmoothDamp(current.x, desired.x, ref horizontalVelocity, horizontalDelay, Mathf.Infinity, dt);
                    velocity.x = horizontalVelocity;
                }
                transform.position = next;
            }
            if (limitView)
            {
                Vector3 bounded = transform.position;
                float minViewX = levelMin.x + Mathf.Min(0f, stickLookX);
                float maxViewX = levelMax.x + Mathf.Max(0f, stickLookX);
                bounded.x = Bound(bounded.x, minViewX, maxViewX, view.orthographicSize * view.aspect);
                bounded.y = Bound(bounded.y, minViewY, maxViewY, view.orthographicSize);
                transform.position = bounded;
            }
            if (tracking)
            {
                if (wasGrounded && !target.IsGrounded && targetBody.linearVelocity.y > 1f) shake.Trigger(screenShake * movementFeedback * 0.35f);
                if (!wasDodging && target.IsDodging) shake.Trigger(screenShake * movementFeedback * 0.6f);
            }
            wasGrounded = target.IsGrounded;
            wasDodging = target.IsDodging;
            tracking = true;
        }

        private float GetLookOffset()
        {
            if (!target.IsGrounded || target.IsDodging) return 0f;
            if (target.IsCrouching && target.IsDuckHeld)
            {
                bool movingSideways = target.HasHorizontalInput || (targetBody != null && Mathf.Abs(targetBody.linearVelocity.x) > 0.15f);
                return movingSideways ? 0f : -crouchLookDown;
            }

            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            bool lookingUp = keyboard != null && (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
                || pad != null && (pad.leftStick.y.ReadValue() > 0.5f || pad.dpad.up.isPressed);
            return lookingUp ? lookUpDistance : 0f;
        }

        private static float Bound(float value, float min, float max, float extent)
            => max - min <= extent * 2f ? (min + max) * 0.5f : Mathf.Clamp(value, min + extent, max - extent);

        internal void Thaw()
        {
            if (!frozen) return;
            Time.timeScale = oldTimeScale;
            Time.fixedDeltaTime = frozenFixedDelta;
            frozen = false;
            thawAt = 0f;
        }

        private void OnDisable() { Thaw(); flashUntil = 0f; criticalFrameStarted = float.NegativeInfinity; }
        private void OnApplicationFocus(bool focused) { if (!focused) Thaw(); }

        private void DrawCriticalFrame(float age)
        {
            float exposure = 1f - Mathf.Clamp01(age / CriticalFrameDuration);
            Color previous = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            GUI.color = new Color(0.018f, 0.008f, 0.015f, 0.65f * exposure);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

            Vector3 screen = view.WorldToScreenPoint(criticalFramePosition);
            if (screen.z > 0f)
            {
                float size = Screen.height / 1080f;
                Vector2 point = new Vector2(screen.x, Screen.height - screen.y);
                GUI.color = new Color(0.85f, 0.07f, 0.14f, exposure);
                GUIUtility.RotateAroundPivot(-18f * criticalFrameDirection, point);
                GUI.DrawTexture(new Rect(point.x - 30f * size, point.y - 2f * size,
                    60f * size, 4f * size), Texture2D.whiteTexture);
                float whiteAccent = 1f - Mathf.Clamp01(age / 0.055f);
                GUI.color = new Color(1f, 0.95f, 0.9f, whiteAccent);
                GUI.DrawTexture(new Rect(point.x - 18f * size, point.y - 1f * size,
                    36f * size, 2f * size), Texture2D.whiteTexture);
                GUI.matrix = matrix;
                GUI.color = new Color(0.66f, 0.035f, 0.08f, exposure);
                GUIUtility.RotateAroundPivot(16f * criticalFrameDirection, point);
                GUI.DrawTexture(new Rect(point.x - 19f * size, point.y + 8f * size,
                    39f * size, 2f * size), Texture2D.whiteTexture);
            }
            GUI.matrix = matrix;
            GUI.color = previous;
        }

        private void OnGUI()
        {
            float criticalAge = Time.unscaledTime - criticalFrameStarted;
            if (criticalAge < CriticalFrameDuration) DrawCriticalFrame(criticalAge);
            if (hitFlash <= 0f || Time.unscaledTime >= flashUntil) return;
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, hitFlash * Mathf.Clamp01((flashUntil - Time.unscaledTime) / 0.06f));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
