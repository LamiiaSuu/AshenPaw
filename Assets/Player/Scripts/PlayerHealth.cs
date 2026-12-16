using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AshenPaw
{
    internal enum LevelUpCard { Health, Stamina, Strength }

    [RequireComponent(typeof(PlayerMovement))]
    public sealed class PlayerHealth : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField] private PlayerVitalsHud hudPrefab;
        [Header("Stamina")]
        [SerializeField, Min(1)] private int maxStamina = 100;
        [SerializeField, Min(0f)] private float staminaRegenPerSecond = 55f;
        [SerializeField, Min(0f)] private float staminaRegenDelay = 0.40f;
        [SerializeField, Min(0f)] private float exhaustedRegenDelay = 0.60f;
        [SerializeField, Range(0.01f, 1f)] private float exhaustionRecoveryFraction = 0.20f;
        [SerializeField, Min(0f)] private float stamina = 100f;

        internal PlayerAsh AshWallet { get; private set; }
        internal int LevelUpCost => (int)System.Math.Min(int.MaxValue, 100d + levelUps * (75d + 25d * levelUps));
        internal bool CanLevelUp => AshWallet != null && AshWallet.Balance >= LevelUpCost;
        internal bool IsNextLevelUpSpecial => (levelUps + 1) % 5 == 0;
        private int levelUps;
        private float strengthUpgrades;
        internal int ScaleAttackDamage(int damage)
            => Mathf.RoundToInt(damage * (1f + 0.15f * strengthUpgrades));

        public int Health { get; private set; }
        public bool IsDead => Health == 0;
        internal bool BlocksActions => IsDead || revealRemaining > 0f || (movement != null && movement.IsResting);
        internal float DeathElapsed { get; private set; }
        public int MaxHealth => Mathf.Max(1, maxHealth);
        public int MaxStamina => Mathf.Max(1, maxStamina);
        public float Stamina => Mathf.Clamp(stamina, 0f, MaxStamina);
        public bool IsExhausted { get; private set; }
        public float StaminaRegenDelayRemaining { get; private set; }
        public float StaminaRegenPerSecond => staminaRegenPerSecond;
        private bool HasUnlimitedStamina => TryGetComponent(out PlayerDebug debug) && debug.UnlimitedStamina;
        private PlayerMovement movement;
        private PlayerCombat combat;
        private PlayerVisuals visuals;
        private PlayerAudio playerAudio;
        private const float DissolveDuration = 0.85f;
        private const float AshClearTime = 0.55f;
        private const float FadeOutDuration = 0.90f;
        private const float DeathMixDuration = 3f;
        private const float DeathTitleHold = 5.35f;
        private const float TitleOutroDuration = 1.10f;
        private const float FadeInDuration = 1.65f;
        private float dissolveEnd;
        private float deathFade, titleAlpha, muffle;
        private float worldGain = 1f;
        private float revealFrom, gainAtRespawn, muffleAtRespawn, revealRemaining;
        internal float RespawnProgress => 1f - Mathf.Clamp01(revealRemaining / FadeInDuration);
        private GUIStyle deathTitle;
        private static readonly GUIContent ReturnTo = new GUIContent("RETURN TO");
        private static readonly GUIContent Ash = new GUIContent("ASH");
        private static readonly Color EmberRed = new Color32(202, 77, 62, 255);
        private float ashHeat;
        private bool deathImpactStarted;
        internal float DeathDissolve => Mathf.Clamp01(1f - (dissolveEnd - DeathElapsed) / DissolveDuration);
        private float protectedUntil, flashUntil;
        public bool IsHitFlashing => Time.time < flashUntil;
        public float HitFlashRemaining => Mathf.Max(0f, flashUntil - Time.time);
        private float rumbleUntil;
        private Gamepad rumblingPad;
        internal PlayerVitalsHud VitalsHud => hud;
        private PlayerVitalsHud hud;
        private HitCameraShake cameraShake;

        public event System.Action<DamageType> EnemyHitLanded;
        public event System.Action Death;

        private void Awake()
        {
            movement = GetComponent<PlayerMovement>();
            combat = GetComponent<PlayerCombat>();
            visuals = GetComponent<PlayerVisuals>();
            playerAudio = GetComponent<PlayerAudio>();
            RestoreVitals();
            if (Application.isPlaying)
                AshWallet = GetComponent<PlayerAsh>() ?? gameObject.AddComponent<PlayerAsh>();
            if (Application.isPlaying && hudPrefab != null)
            {
                hud = Instantiate(hudPrefab);
                SceneManager.MoveGameObjectToScene(hud.gameObject, gameObject.scene);
                hud.Bind(this);
            }
        }

        public bool TakeDamage(int damage, DamageType damageType)
            => TakeDamage(damage, Vector2.right * -movement.Facing, damageType);

        internal bool TryLevelUp(LevelUpCard card)
        {
            if (IsDead || AshWallet == null || !AshWallet.TrySpend(LevelUpCost)) return false;

            float multiplier = IsNextLevelUpSpecial ? 1.5f : 1f;
            levelUps++;
            if (card == LevelUpCard.Health)
            {
                SetMaxHealth(MaxHealth + Mathf.RoundToInt(20 * multiplier));
                RefillHealth();
            }
            else if (card == LevelUpCard.Stamina)
            {
                SetMaxStamina(MaxStamina + Mathf.RoundToInt(10 * multiplier));
                RefillStamina();
            }
            else if (card == LevelUpCard.Strength)
                strengthUpgrades += multiplier;
            return true;
        }

        public void SetMaxHealth(int value)
        {
            maxHealth = Mathf.Max(1, value);
            Health = Mathf.Min(Health, maxHealth);
        }

        public void SetMaxStamina(int value)
        {
            maxStamina = Mathf.Max(1, value);
            stamina = Stamina;
        }

        public bool CanSpendStamina(float amount)
            => amount <= 0f || HasUnlimitedStamina || amount > 0f && HasStaminaToSpend;

        private bool HasStaminaToSpend => !IsExhausted && Stamina > 0f;

        public bool TrySpendStamina(float amount)
        {
            if (amount <= 0f || HasUnlimitedStamina) return true;
            if (!(amount > 0f) || !HasStaminaToSpend) return false;

            stamina = Mathf.Max(0f, Stamina - amount);
            IsExhausted = stamina <= 0f;
            StaminaRegenDelayRemaining = IsExhausted ? Mathf.Max(staminaRegenDelay, exhaustedRegenDelay) : staminaRegenDelay;
            return true;
        }

        internal void RestoreVitals(bool finishedDeath = false)
        {
            if (IsDead && (deathFade > 0f || muffle > 0f))
            {
                revealFrom = deathFade;
                gainAtRespawn = worldGain;
                muffleAtRespawn = muffle;
                revealRemaining = FadeInDuration;
            }
            Health = MaxHealth;
            DeathElapsed = 0f;
            if (deathImpactStarted && !finishedDeath) playerAudio?.StopDeathImpact();
            deathImpactStarted = false;
            ashHeat = 0f;
            RefillStamina();
        }

        internal void ResetStageEnemies()
        {
            foreach (var enemy in FindObjectsByType<TestEnemy>(FindObjectsInactive.Include))
                if (enemy.gameObject.scene == gameObject.scene) enemy.ResetAfterPlayerDeath();
        }

        internal void RefillHealth()
        {
            if (!IsDead) Health = MaxHealth;
        }

        internal void RefillStamina()
        {
            stamina = MaxStamina;
            IsExhausted = false;
            StaminaRegenDelayRemaining = 0f;
        }

        public bool TakeDamage(int damage, Vector2 direction, DamageType damageType)
            => TakeDamage(damage, direction, false, damageType);

        public bool TakeDamage(int damage, Vector2 direction, bool heavy, DamageType damageType)
        {
            if (damage <= 0 || BlocksActions) return false;
            if (movement.IsInvulnerable)
            {
                movement.ConfirmDodge();
                PlayerDebug.Report(0, true, transform.position + Vector3.up * 2f, "DODGED");
                return false;
            }
            if (GetComponent<PlayerDebug>() is PlayerDebug debug && debug.Invincible) { PlayerDebug.Report(0, true, transform.position + Vector3.up * 2f, "INVINCIBLE"); return false; }
            if (Time.time < protectedUntil) { PlayerDebug.Report(0, true, transform.position + Vector3.up * 2f, "PROTECTED"); return false; }
            int actualDamage = Mathf.Min(Health, damage);
            Health = Mathf.Max(0, Health - damage);
            PlayerDebug.Report(actualDamage, true, transform.position + Vector3.up * 2f, "PLAYER HIT");
            protectedUntil = Time.time + 0.45f;
            flashUntil = Time.time + 0.22f;
            EnemyHitLanded?.Invoke(damageType);
            if (cameraShake == null && Camera.main != null)
            {
                cameraShake = Camera.main.GetComponent<HitCameraShake>();
                if (cameraShake == null) cameraShake = Camera.main.gameObject.AddComponent<HitCameraShake>();
            }
            if (Camera.main != null && Camera.main.GetComponent<CameraFeel>() != null) CameraFeel.Hit(true, heavy);
            else if (cameraShake != null) cameraShake.Trigger(heavy ? 1.4f : 1f);
            combat?.CancelAttack();
            rumblingPad = Gamepad.current;
            if (rumblingPad != null)
            {
                rumblingPad.SetMotorSpeeds(heavy ? 0.65f : 0.35f, heavy ? 0.9f : 0.65f);
                rumbleUntil = Time.unscaledTime + (heavy ? 0.16f : 0.12f);
            }
            if (IsDead)
            {
                StartDeath();
            }
            else movement.ReceiveHit(direction, heavy);
            return true;
        }

        internal void Kill()
        {
            if (IsDead) return;
            Health = 0;
            combat?.CancelAttack();
            StartDeath();
        }

        private void StartDeath()
        {
            movement.BeginDeath();
            AshWallet?.DropAsh();
            DeathElapsed = 0f;
            Death?.Invoke();
            float animationTime = visuals != null ? visuals.DeathAnimationLength : 0f;
            float soundTime = playerAudio != null && playerAudio.isActiveAndEnabled ? playerAudio.DeathSoundDuration : 0f;
            dissolveEnd = Mathf.Max(animationTime + 0.55f + DissolveDuration, soundTime + 0.15f);
        }

        private void Update()
        {
            Health = Mathf.Min(Health, MaxHealth);
            if (rumblingPad != null && Time.unscaledTime >= rumbleUntil) StopRumble();
            if (IsDead)
            {
                DeathElapsed += Time.deltaTime;
                float fadeTime = DeathElapsed - dissolveEnd - AshClearTime;
                float titleTime = fadeTime - FadeOutDuration;
                ashHeat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 2.75f, titleTime));
                float titleOut = Mathf.SmoothStep(0f, 1f, (titleTime - DeathTitleHold) / TitleOutroDuration);
                float mixTime = DeathElapsed / DeathMixDuration;
                float gain = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.18f, 1f, mixTime));
                SetDeathFade(Mathf.SmoothStep(0f, 1f, fadeTime / FadeOutDuration),
                    gain, Mathf.SmoothStep(0f, 1f, titleTime / 0.36f) * (1f - titleOut),
                    Mathf.SmoothStep(0f, 1f, mixTime));
                if (fadeTime >= -0.70f && !deathImpactStarted)
                {
                    deathImpactStarted = true;
                    playerAudio?.PlayDeathImpact();
                }
                if (titleTime >= DeathTitleHold + TitleOutroDuration)
                {
                    movement.RespawnAfterDeath();
                    ResetStageEnemies();
                    if (Camera.main != null && Camera.main.TryGetComponent(out CameraFeel camera))
                        camera.SnapAfterRespawn(movement);
                }
                return;
            }
            if (revealRemaining > 0f)
            {
                revealRemaining = Mathf.Max(0f, revealRemaining - Time.deltaTime);
                float eased = Mathf.SmoothStep(0f, 1f, revealRemaining / FadeInDuration);
                SetDeathFade(revealFrom * eased, Mathf.Lerp(1f, gainAtRespawn, eased), 0f, muffleAtRespawn * eased);
            }
            UpdateStamina(Time.deltaTime);
        }

        private void SetDeathFade(float amount, float gain, float title, float muffleAmount)
        {
            deathFade = amount;
            worldGain = gain;
            titleAlpha = title;
            muffle = muffleAmount;
            bool paused = PauseMenu.IsPaused;
            GameAudioSettings.SetDeathMix(paused ? 1f : worldGain, paused ? 0f : muffle);
        }

        private void OnGUI()
        {
            if (deathFade <= 0f || Event.current.type != EventType.Repaint) return;

            var color = GUI.color;
            var matrix = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -90;
            GUI.matrix = Matrix4x4.identity;
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            GUI.color = new Color(0f, 0f, 0f, deathFade);
            GUI.DrawTexture(screen, Texture2D.whiteTexture);

            if (titleAlpha > 0f) DrawDeathTitle(screen);
            GUI.color = color;
            GUI.matrix = matrix;
            GUI.depth = depth;
        }

        private void DrawDeathTitle(Rect screen)
        {
            deathTitle ??= new GUIStyle(GUIStyle.none)
            {
                font = UiTheme.MenuFont,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = Color.white }
            };

            float scale = Mathf.Min(screen.width / 1920f, screen.height / 1080f);
            deathTitle.fontSize = Mathf.Max(16, Mathf.RoundToInt(94f * scale));
            float prefixWidth = Mathf.Ceil(deathTitle.CalcSize(ReturnTo).x);
            float ashWidth = Mathf.Ceil(deathTitle.CalcSize(Ash).x);
            float gap = deathTitle.fontSize * 0.28f;
            float left = (screen.width - prefixWidth - gap - ashWidth) * 0.5f;
            float y = screen.y + (1f - titleAlpha) * 10f * scale;

            Color paper = Color.Lerp(UiTheme.Muted, UiTheme.Ivory, 0.42f);
            paper.a = titleAlpha;
            GUI.color = paper;
            GUI.Label(new Rect(left, y, prefixWidth + 1f, screen.height), ReturnTo, deathTitle);
            Color ash = Color.Lerp(paper, EmberRed, ashHeat);
            ash.a = titleAlpha;
            GUI.color = ash;
            GUI.Label(new Rect(left + prefixWidth + gap, y, ashWidth + 1f, screen.height), Ash, deathTitle);
        }

        private void UpdateStamina(float dt)
        {
            if (movement != null && movement.IsDodging) return;
            if (combat != null && (combat.IsAttacking || combat.IsCharging || combat.IsParrying)) return;

            float regenTime = Mathf.Max(0f, dt - StaminaRegenDelayRemaining);
            StaminaRegenDelayRemaining = Mathf.Max(0f, StaminaRegenDelayRemaining - dt);
            stamina = Mathf.MoveTowards(Stamina, MaxStamina, regenTime * staminaRegenPerSecond);
            float recoveryThreshold = MaxStamina * exhaustionRecoveryFraction;
            if (IsExhausted && (stamina >= recoveryThreshold || Mathf.Approximately(stamina, recoveryThreshold)))
                IsExhausted = false;
        }

        private void StopRumble()
        {
            if (rumblingPad != null && rumblingPad.added) rumblingPad.SetMotorSpeeds(0f, 0f);
            rumblingPad = null;
        }

        private void OnEnable()
        {
            if (hud != null) hud.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (hud != null) hud.gameObject.SetActive(false);
            playerAudio?.StopDeathImpact();
            SetDeathFade(0f, 1f, 0f, 0f);
            StopRumble();
        }

        private void OnDestroy()
        {
            if (hud != null) Destroy(hud.gameObject);
        }

        private void OnApplicationFocus(bool focused) { if (!focused) StopRumble(); }
    }
}
