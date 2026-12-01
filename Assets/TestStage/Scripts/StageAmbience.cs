using System.Collections;
using UnityEngine;

namespace AshenPaw
{
    public sealed class StageAmbience : MonoBehaviour
    {
        [SerializeField] private AudioClip windLoop;
        [SerializeField] private AudioClip[] distantCalls;
        [SerializeField, Range(0f, 1f)] private float windVolume = .028f;
        [SerializeField, Range(0f, 1f)] private float callVolume = .101f;

        private AudioSource wind;
        private AudioSource voice;
        private PlayerHealth player;
        private AudioClip[] playbackOrder;
        private AudioClip lastCall;
        private int playbackIndex;

        private void OnEnable()
        {
            if (windLoop != null)
            {
                if (wind == null) wind = CreateSource("Ruin wind", AudioCategory.Ambience);
                wind.clip = windLoop;
                wind.loop = true;
                wind.volume = windVolume;
                wind.Play();
            }

            if (distantCalls == null) return;
            playbackOrder = System.Array.FindAll(distantCalls, clip => clip != null);
            if (playbackOrder.Length == 0) return;

            playbackIndex = playbackOrder.Length;
            if (voice == null) voice = CreateSource("Distant call", AudioCategory.Voices);
            StartCoroutine(PlayCalls());
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (wind != null) wind.Stop();
            if (voice != null) voice.Stop();
        }

        private IEnumerator PlayCalls()
        {
            yield return new WaitForSeconds(Random.Range(18f, 26f));
            var retry = new WaitForSeconds(2f);
            while (true)
            {
                if (player == null) player = FindAnyObjectByType<PlayerHealth>();
                if (player == null || player.BlocksActions || PauseMenu.BlocksGameplayInput)
                {
                    yield return retry;
                    continue;
                }

                voice.pitch = Random.Range(.99f, 1.035f);
                voice.panStereo = Random.Range(.16f, .34f);
                float nextCallTime = Time.time + Random.Range(20f, 45f);
                yield return PlayCall(NextCall());
                yield return new WaitForSeconds(Mathf.Max(0f, nextCallTime - Time.time));
            }
        }

        private IEnumerator PlayCall(AudioClip clip)
        {
            float volume = callVolume * Random.Range(.74f, .96f);
            float fadeIn = Mathf.Min(Random.Range(.18f, .72f), clip.length * .22f);
            float fadeOut = Mathf.Min(Random.Range(.45f, 1.35f), clip.length * .24f);
            float dipCenter = clip.length * Random.Range(.35f, .60f);
            float dipWidth = clip.length * Random.Range(.07f, .15f);
            float dipDepth = Random.value < .55f ? Random.Range(.14f, .38f) : 0f;

            voice.clip = clip;
            voice.volume = 0f;
            voice.Play();
            while (voice.isPlaying)
            {
                float time = voice.time;
                float attack = Mathf.SmoothStep(0f, 1f, time / fadeIn);
                float release = Mathf.SmoothStep(0f, 1f, (clip.length - time) / fadeOut);
                float dip = Mathf.SmoothStep(dipDepth, 0f, Mathf.Abs(time - dipCenter) / dipWidth);
                voice.volume = volume * attack * release * (1f - dip);
                yield return null;
            }
        }

        private AudioClip NextCall()
        {
            if (playbackIndex == playbackOrder.Length)
            {
                for (int i = playbackOrder.Length - 1; i > 0; i--)
                {
                    int other = Random.Range(0, i + 1);
                    (playbackOrder[i], playbackOrder[other]) = (playbackOrder[other], playbackOrder[i]);
                }

                if (playbackOrder.Length > 1 && playbackOrder[0] == lastCall)
                {
                    int other = Random.Range(1, playbackOrder.Length);
                    (playbackOrder[0], playbackOrder[other]) = (playbackOrder[other], playbackOrder[0]);
                }

                playbackIndex = 0;
            }

            lastCall = playbackOrder[playbackIndex++];
            return lastCall;
        }

        private AudioSource CreateSource(string objectName, AudioCategory category)
        {
            var obj = new GameObject(objectName);
            obj.transform.SetParent(transform, false);
            var source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.outputAudioMixerGroup = GameAudioSettings.GetGroup(category);
            return source;
        }
    }
}
