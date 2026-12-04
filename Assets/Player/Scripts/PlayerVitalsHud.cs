using UnityEngine;
using UnityEngine.UI;

namespace AshenPaw
{
    public sealed class PlayerVitalsHud : MonoBehaviour
    {
        // Existing prefabs can reference either the RectTransform or the RawImage.
        [SerializeField] private Component healthFill;
        [SerializeField] private RectTransform damageTrail;
        [SerializeField] private RectTransform healthMeter;
        [SerializeField] private RectTransform staminaMeter;
        [SerializeField] private Component staminaFill;
        [SerializeField] private RectTransform abilityIcons;
        [Header("Meter Scale")]
        [Tooltip("HP represented by the prefab's default bar width. Set the player's max HP on Player Health.")]
        [SerializeField, Min(1f)] private float baseHealth = 100f;
        [Tooltip("Stamina represented by the prefab's default bar width. Set the player's max stamina on Player Health.")]
        [SerializeField, Min(1f)] private float baseStamina = 100f;

        private PlayerHealth health;
        private bool initialized;
        private RawImage healthFillImage, staminaFillImage;
        private int shownHealth, shownMaxHealth;
        private float healthTileWidth, staminaTileWidth;
        private float healthUnitsPerPoint, staminaUnitsPerPoint;
        private float healthFramePadding, staminaFramePadding;
        private float trailUnitsPerSecond;
        private float trailWaitUntil;
        private RawImage staminaTrail;
        private float staminaTrailWaitUntil, shownStaminaMax = -1f;
        private RawImage upgradeFill;
        private float upgradeStartedAt, initialFillWidth, initialMeterWidth;
        private Color initialFillColor;
        public RectTransform AbilityIcons => abilityIcons;

        internal void AnimateUpgrade(LevelUpCard card)
        {
            upgradeFill = card == LevelUpCard.Health ? healthFillImage : staminaFillImage;
            var meter = card == LevelUpCard.Health ? healthMeter : staminaMeter;
            initialFillWidth = upgradeFill.rectTransform.rect.width;
            initialMeterWidth = meter.rect.width;
            initialFillColor = upgradeFill.color;
            upgradeStartedAt = Time.unscaledTime;
        }

        internal bool TryGetUpgradeBar(out Rect screenRect)
        {
            screenRect = default;
            if (upgradeFill == null) return false;
            RectTransform fill = upgradeFill.rectTransform;
            Vector2 addedStart = new Vector2(Mathf.Min(fill.rect.xMin + initialFillWidth, fill.rect.xMax), fill.rect.yMin);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(null, fill.TransformPoint(addedStart));
            Vector2 max = RectTransformUtility.WorldToScreenPoint(null, fill.TransformPoint(fill.rect.max));
            screenRect = Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y);
            return true;
        }

        private void UpdateUpgrade()
        {
            if (upgradeFill == null) return;
            bool upgradingHealth = upgradeFill == healthFillImage;
            var meter = upgradingHealth ? healthMeter : staminaMeter;
            float age = Time.unscaledTime - upgradeStartedAt;
            float progress = Mathf.SmoothStep(0f, 1f, (age - 1.10f) / 2.10f);
            float maxWidth = upgradingHealth ? healthFramePadding + health.MaxHealth * healthUnitsPerPoint
                : staminaFramePadding + health.MaxStamina * staminaUnitsPerPoint;
            float fillWidth = upgradingHealth ? health.Health * healthUnitsPerPoint : health.Stamina * staminaUnitsPerPoint;
            float width = Mathf.Lerp(initialFillWidth, fillWidth, progress);
            SetWidth(meter, Mathf.Lerp(initialMeterWidth, maxWidth, progress));
            SetWidth(upgradeFill.rectTransform, width);
            SetWidth(upgradingHealth ? damageTrail : staminaTrail.rectTransform, width);
            UpdateFillTexture(upgradeFill, upgradingHealth ? healthTileWidth : staminaTileWidth,
                upgradingHealth ? 4f : 2.5f, Time.time);
            float glow = Mathf.SmoothStep(0f, 1f, (age - 1.10f) / 0.45f)
                * (1f - Mathf.SmoothStep(0f, 1f, (age - 2.65f) / 0.85f));
            upgradeFill.color = Color.Lerp(initialFillColor, new Color(1f, 0.78f, 0.49f, initialFillColor.a), glow);
            if (age >= 3.5f) upgradeFill = null;
        }

        private void OnEnable()
        {
            healthFillImage = FindFillImage(healthFill, healthMeter);
            staminaFillImage = FindFillImage(staminaFill, staminaMeter);
            if (initialized) return;

            initialized = true;
            healthTileWidth = healthFillImage.rectTransform.rect.width;
            staminaTileWidth = staminaFillImage.rectTransform.rect.width;
            staminaTrail = Instantiate(staminaFillImage, staminaFillImage.transform.parent);
            staminaTrail.name = "Stamina Trail";
            staminaTrail.transform.SetSiblingIndex(staminaFillImage.transform.GetSiblingIndex());
            staminaTrail.texture = Texture2D.whiteTexture;
            staminaTrail.color = new Color32(196, 169, 104, 230);
            staminaTrail.raycastTarget = false;
            healthUnitsPerPoint = healthTileWidth / Mathf.Max(1f, baseHealth);
            staminaUnitsPerPoint = staminaTileWidth / Mathf.Max(1f, baseStamina);
            healthFramePadding = healthMeter.rect.width - healthTileWidth;
            staminaFramePadding = staminaMeter.rect.width - staminaTileWidth;
            trailUnitsPerSecond = healthTileWidth * 0.95f;
        }

        public void Bind(PlayerHealth target)
        {
            health = target;
            UpdateHealth();
            SetWidth(damageTrail, healthFillImage.rectTransform.rect.width);
            UpdateFillTexture(healthFillImage, healthTileWidth, 4f, Time.time);
            shownStaminaMax = -1f;
            UpdateStamina();
        }

        public void SetStamina(float current, float maximum)
        {
            maximum = Mathf.Max(0f, maximum);
            current = Mathf.Clamp(current, 0f, maximum);
            SetWidth(staminaMeter, staminaFramePadding + maximum * staminaUnitsPerPoint);
            float width = current * staminaUnitsPerPoint;
            float previousWidth = staminaFillImage.rectTransform.rect.width;
            SetWidth(staminaFillImage.rectTransform, width);

            var trail = staminaTrail.rectTransform;
            if (maximum != shownStaminaMax || width >= trail.rect.width)
            {
                SetWidth(trail, width);
                staminaTrailWaitUntil = 0f;
            }
            else
            {
                if (width < previousWidth)
                    staminaTrailWaitUntil = Time.time + 0.18f;
                if (Time.time >= staminaTrailWaitUntil)
                    SetWidth(trail, Mathf.MoveTowards(trail.rect.width, width, Time.deltaTime * staminaTileWidth * 0.95f));
            }
            shownStaminaMax = maximum;
            staminaTrail.enabled = trail.rect.width > width + 0.01f;
            UpdateFillTexture(staminaFillImage, staminaTileWidth, 2.5f, Time.time);
        }

        private void LateUpdate()
        {
            if (health == null) return;
            bool capacityChanged = health.MaxHealth != shownMaxHealth;
            if (capacityChanged || health.Health != shownHealth)
            {
                int previousHealth = shownHealth;
                UpdateHealth();
                if (capacityChanged || shownHealth >= previousHealth)
                    SetWidth(damageTrail, healthFillImage.rectTransform.rect.width);
                else
                    trailWaitUntil = Time.time + 0.18f;
            }

            if (Time.time >= trailWaitUntil)
            {
                float healthWidth = healthFillImage.rectTransform.rect.width;
                float trailWidth = Mathf.MoveTowards(damageTrail.rect.width, healthWidth, Time.deltaTime * trailUnitsPerSecond);
                SetWidth(damageTrail, trailWidth);
            }

            UpdateFillTexture(healthFillImage, healthTileWidth, 4f, Time.time);
            UpdateStamina();
            UpdateUpgrade();
        }

        private void UpdateHealth()
        {
            shownHealth = health.Health;
            shownMaxHealth = health.MaxHealth;
            SetWidth(healthMeter, healthFramePadding + shownMaxHealth * healthUnitsPerPoint);
            SetWidth(healthFillImage.rectTransform, shownHealth * healthUnitsPerPoint);
        }

        private void UpdateStamina() => SetStamina(health.Stamina, health.MaxStamina);

        private static RawImage FindFillImage(Component reference, RectTransform meter)
        {
            return reference != null
                ? reference.GetComponent<RawImage>()
                : meter.GetComponentInChildren<RawImage>(true);
        }

        private static void UpdateFillTexture(RawImage fill, float tileWidth, float scrollSpeed, float time)
        {
            // Mirrored wrapping repeats after two texture widths.
            float offset = Mathf.Repeat(-time * scrollSpeed / tileWidth, 2f);
            float width = fill.rectTransform.rect.width / tileWidth;
            fill.uvRect = new Rect(offset, 0f, width, 1f);
        }

        private static void SetWidth(RectTransform rect, float width)
        {
            if (!Mathf.Approximately(rect.rect.width, width))
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
    }
}
