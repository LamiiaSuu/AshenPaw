using UnityEngine;

namespace AshenPaw
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class TestEnemyAudio : MonoBehaviour
    {
        [Header("Attacks")]
        [SerializeField, Range(0f, 1f)] private float windupVolume = 0.25f;
        [SerializeField] private AudioClip[] simpleWindup;
        [SerializeField] private AudioClip[] whirlwindWindup;
        [SerializeField] private AudioClip[] lungeWindup;

        
        [SerializeField, Range(0f, 1f)] private float attackVolume = 0.25f;
        [SerializeField] private AudioClip[] swing;
        [SerializeField] private AudioClip[] whirlwindTurn;
        [SerializeField] private AudioClip[] finisherSwing;
        [SerializeField] private AudioClip[] lungeStep;
        [SerializeField] private AudioClip[] lungeStrike;

        [Header("Health")]
        [SerializeField] private AudioClip[] biteDamage;
        [SerializeField, Range(0f,1f)] private float biteDamageVolume = 0.1875f;
        [SerializeField] private AudioClip[] heavyBiteDamage;
        [SerializeField, Range(0f,1f)] private float heavyBiteDamageVolume = 0.1875f;
        [SerializeField] private AudioClip[] deathSounds;
        [SerializeField, Range(0f, 1f)] private float deathVolume = 0.09375f;
        [SerializeField] private AudioClip[] reviveSounds;
        [SerializeField, Range(0f, 1f)] private float reviveVolume = 0.065625f;

        [Header("Movement")]
        [SerializeField] private AudioClip[] footsteps;
        [SerializeField, Range(0f,1f)] private float footstepsVolume = 0.25f;


        [Header("Mix")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.2f;
        [SerializeField, Range(0f, 0.3f)] private float pitchVariation = 0.08f;

        private TestEnemy testEnemy;
        private AudioSource source;

        private void Awake()
        {
            testEnemy = GetComponent<TestEnemy>();
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 10.8f;
            source.maxDistance = 18f;
            source.dopplerLevel = 0f;
        }

        private void OnEnable()
        {
            if (testEnemy == null) return;
            testEnemy.DamageTaken += OnDamageTaken;
            testEnemy.Footstep += OnFootstep;
            testEnemy.Death += OnDeath;
            testEnemy.Revive += OnRevive;
            testEnemy.AttackCueStarted += OnAttackCue;
        }

        private void OnDisable()
        {
            if (testEnemy == null) return;
            testEnemy.DamageTaken -= OnDamageTaken;
            testEnemy.Footstep -= OnFootstep;
            testEnemy.Death -= OnDeath;
            testEnemy.Revive -= OnRevive;
            testEnemy.AttackCueStarted -= OnAttackCue;
        }

        private void OnAttackCue(AttackCue cue)
        {
            AudioClip[] clips = cue switch
            {
                AttackCue.SimpleWindup    => simpleWindup,
                AttackCue.WhirlwindWindup => whirlwindWindup,
                AttackCue.LungeWindup     => lungeWindup,
                AttackCue.Swing           => swing,
                AttackCue.WhirlwindTurn   => whirlwindTurn,
                AttackCue.FinisherSwing   => finisherSwing,
                AttackCue.LungeStep       => lungeStep,
                AttackCue.LungeStrike     => lungeStrike,
                _ => null
            };
            bool isWindup = cue is AttackCue.SimpleWindup or AttackCue.WhirlwindWindup or AttackCue.LungeWindup;
            bool isWeaponSwing = cue is AttackCue.Swing or AttackCue.WhirlwindTurn or AttackCue.FinisherSwing or AttackCue.LungeStrike;
            float cueVolume = isWindup ? windupVolume : attackVolume;
            Play(clips, isWeaponSwing ? cueVolume * 0.88f : cueVolume);
}
        private void OnDamageTaken(bool heavyHit)
        {
            Play(heavyHit ? heavyBiteDamage : biteDamage, heavyHit ? biteDamageVolume : heavyBiteDamageVolume);
        }

        internal void PlayAttack(AudioClip[] clips, bool windup)
            => Play(clips, windup ? windupVolume : attackVolume * .88f);

        private void OnDeath() => Play(deathSounds, deathVolume);

        private void OnRevive() => Play(reviveSounds, reviveVolume);
        private void OnFootstep() => Play(footsteps, footstepsVolume);
        private void Play(AudioClip[] clips, float volumeScale = 1f)
        {
            if (clips == null || clips.Length == 0) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip == null) return;

            source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
            source.PlayOneShot(clip, volume*volumeScale);
        }
    }
}
