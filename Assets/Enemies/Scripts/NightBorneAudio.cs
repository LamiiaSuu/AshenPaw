using UnityEngine;

namespace AshenPaw
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class NightBorneAudio : MonoBehaviour
    {
        [Header("Falling Blade Echo SFX")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;
        [SerializeField, Range(0f, 0.3f)] private float pitchIncrease = 0.08f;
        [SerializeField] private AudioClip[] echoSounds;

        private NightBorne nightborne;
        private AudioSource source;

        private void Awake()
        {
            nightborne = GetComponent<NightBorne>();
            source = GetComponent<AudioSource>();
        }

        private void OnEnable()
        {
            nightborne.EchoSpawned += OnEchoSpawned;
        }
        private void OnDisable()
        {
            nightborne.EchoSpawned -= OnEchoSpawned;
        }

        private void OnEchoSpawned(int index) => Play(echoSounds, index * pitchIncrease);
        private void Play(AudioClip[] clips, float pitchIncrease)
        {
            if (clips == null || clips.Length == 0) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip == null) return;
            source.pitch = 1f + pitchIncrease;
            source.PlayOneShot(clip, volume);
        }
    }

}
