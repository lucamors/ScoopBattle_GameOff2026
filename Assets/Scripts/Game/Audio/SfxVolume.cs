using UnityEngine;

namespace ScoopBattle.Audio
{
    /// <summary>
    /// Put on any AudioSource that plays sound effects: its volume follows the SFX slider of the
    /// Settings screen (the volume set in the Inspector is the maximum).
    /// For PlayOneShot calls, multiply the volume by AudioVolumes.SfxGain instead.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SfxVolume : MonoBehaviour
    {
        AudioSource source;
        float baseVolume;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            baseVolume = source.volume;
        }

        void OnEnable()
        {
            AudioVolumes.Changed += Apply;
            Apply();
        }

        void OnDisable() => AudioVolumes.Changed -= Apply;

        void Apply() => source.volume = baseVolume * AudioVolumes.SfxGain;
    }
}
