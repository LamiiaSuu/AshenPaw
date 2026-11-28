using System;
using UnityEngine;
using UnityEngine.Audio;

namespace AshenPaw
{
    public enum AudioCategory
    {
        Ambience,
        Bgm,
        Sfx,
        Voices
    }

    public static class GameAudioSettings
    {
        private static AudioMixer mixer;
        private static float gameplayGain = 1f;
        private static float gameplayMuffle;

        private static AudioMixer Mixer
        {
            get
            {
                if (mixer == null)
                    mixer = Resources.Load<AudioMixer>("AshenPawAudio");

                return mixer;
            }
        }

        public static AudioMixerGroup GetGroup(AudioCategory category)
        {
            if (Mixer == null) return null;

            string name = CategoryName(category);
            string parent = category == AudioCategory.Bgm ? "Master/" : "Master/World/";
            foreach (var group in Mixer.FindMatchingGroups(parent + name))
                if (group.name == name) return group;
            return null;
        }

        internal static AudioMixerGroup GetDeathImpactGroup()
        {
            if (Mixer == null) return null;
            var groups = Mixer.FindMatchingGroups("Master/Death Impact");
            return groups.Length > 0 ? groups[0] : null;
        }

        public static float GetVolume(AudioCategory category)
        {
            return Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey(category), 0.5f));
        }

        public static void SetVolume(AudioCategory category, float volume)
        {
            volume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(VolumeKey(category), volume);
            ApplyVolume(category, volume);
        }

        public static void ApplySavedVolumes()
        {
            foreach (AudioCategory category in Enum.GetValues(typeof(AudioCategory)))
                ApplyVolume(category, GetVolume(category));
        }

        internal static void SetDeathMix(float worldGain, float muffle)
        {
            if (Mixer == null) return;
            if (gameplayGain != worldGain)
            {
                gameplayGain = worldGain;
                Mixer.SetFloat("WorldVolume", GainToDecibels(worldGain));
            }
            if (gameplayMuffle != muffle)
            {
                gameplayMuffle = muffle;
                Mixer.SetFloat("WorldCutoff", 22000f * Mathf.Pow(420f / 22000f, muffle));
                Mixer.SetFloat("BGMCutoff", 22000f * Mathf.Pow(720f / 22000f, muffle));
                ApplyVolume(AudioCategory.Bgm, GetVolume(AudioCategory.Bgm));
            }
        }

        public static void Save()
        {
            PlayerPrefs.Save();
        }

        private static void ApplyVolume(AudioCategory category, float volume)
        {
            if (Mixer == null) return;

            float decibels = GainToDecibels(volume * 2f);
            if (category == AudioCategory.Bgm) decibels = Mathf.Max(-80f, decibels - 20f * gameplayMuffle);
            Mixer.SetFloat(CategoryName(category) + "Volume", decibels);
            if (category == AudioCategory.Sfx) Mixer.SetFloat("DeathImpactVolume", decibels);
        }

        private static float GainToDecibels(float gain)
            => gain > 0f ? Mathf.Max(-80f, 20f * Mathf.Log10(gain)) : -80f;

        private static string VolumeKey(AudioCategory category) => "Audio." + CategoryName(category);

        private static string CategoryName(AudioCategory category)
        {
            return category switch
            {
                AudioCategory.Bgm => "BGM",
                AudioCategory.Sfx => "SFX",
                _ => category.ToString()
            };
        }
    }
}
