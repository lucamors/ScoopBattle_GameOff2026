using System;

using UnityEngine;

namespace ScoopBattle.Audio
{
    /// <summary>
    /// Music and sound effect volumes chosen in the Settings screen, saved between sessions (PlayerPrefs).
    /// Values are 0..1 as shown on the sliders; use the Gain properties for AudioSource volumes
    /// (squared, so the slider feels even to the ear).
    /// </summary>
    public static class AudioVolumes
    {
        const string MusicKey = "ScoopBattle.MusicVolume";
        const string SfxKey = "ScoopBattle.SfxVolume";
        const float DefaultMusic = 0.6f;
        const float DefaultSfx = 0.6f;

        static float? music;
        static float? sfx;

        /// <summary>Raised whenever a volume changes.</summary>
        public static event Action Changed;

        public static float Music
        {
            get => music ?? (music = PlayerPrefs.GetFloat(MusicKey, DefaultMusic)).Value;
            set => Set(ref music, MusicKey, value);
        }

        public static float Sfx
        {
            get => sfx ?? (sfx = PlayerPrefs.GetFloat(SfxKey, DefaultSfx)).Value;
            set => Set(ref sfx, SfxKey, value);
        }

        /// <summary>Multiplier for music AudioSource volumes.</summary>
        public static float MusicGain => Music * Music;

        /// <summary>Multiplier for sound effect volumes (AudioSource.volume or PlayOneShot).</summary>
        public static float SfxGain => Sfx * Sfx;

        static void Set(ref float? field, string key, float value)
        {
            value = Mathf.Clamp01(value);
            if (field.HasValue && Mathf.Approximately(field.Value, value)) return;
            field = value;
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
