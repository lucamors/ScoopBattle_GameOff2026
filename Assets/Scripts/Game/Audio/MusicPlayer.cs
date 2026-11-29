using System.Collections;

using UnityEngine;

namespace ScoopBattle.Audio
{
    /// <summary>
    /// Persistent music player: put one in every scene with the clip of that scene. The first one survives
    /// scene loads; the ones of later scenes hand their clip over and destroy themselves. Changing clip
    /// crossfades the two tracks (equal power); SceneFader fades the music out before a scene change.
    /// A stinger (<see cref="PlayStinger"/>, e.g. the VS theme) plays once, and the next scene's track waits for
    /// its end: it starts on the exact sample where the stinger ends, so the beat carries on.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MusicPlayer : MonoBehaviour
    {
        [SerializeField] AudioClip clip;
        [Tooltip("Seconds the previous track takes to fade out while this one fades in")]
        [Min(0f)] [SerializeField] float crossfadeDuration = 1.2f;
        [Tooltip("Seconds of fade-in for the very first track of the game")]
        [Min(0f)] [SerializeField] float firstFadeIn = 0.6f;

        static MusicPlayer instance;

        AudioSource current;
        AudioSource other;
        float volume;                                    // Inspector volume (the maximum)
        float Target => volume * AudioVolumes.MusicGain;   // what the music plays at
        Coroutine fade;

        const float OpenCutoff = 22000f;
        AudioLowPassFilter filterA;
        AudioLowPassFilter filterB;
        float cutoff = OpenCutoff;
        float pitch = 1f;
        Coroutine effect;
        Coroutine stutter;

        enum Curve { Smooth, Linear, EaseIn }

        // stinger: the source playing it, when it ends (DSP clock) and how long the hand-over blend is
        AudioSource stingerSource;
        double stingerEnd;
        float stingerBlend;
        Coroutine handOver;

        bool StingerPlaying => stingerSource != null && AudioSettings.dspTime < stingerEnd;

        void Awake()
        {
            if (instance != null)
            {
                instance.Play(clip, crossfadeDuration);
                Destroy(gameObject);
                return;
            }

            instance = this;
            current = GetComponent<AudioSource>();
            current.loop = true;
            current.playOnAwake = false;
            volume = current.volume;

            // second source with the same settings, used to crossfade (own object: each source gets its own filter)
            var second = new GameObject("MusicB");
            second.transform.SetParent(transform, false);
            other = second.AddComponent<AudioSource>();
            other.outputAudioMixerGroup = current.outputAudioMixerGroup;
            other.priority = current.priority;
            other.spatialBlend = current.spatialBlend;
            other.pitch = current.pitch;
            other.loop = true;
            other.playOnAwake = false;
            other.volume = 0f;

            // low-pass filters for the muffled effect (fully open = no effect)
            filterA = gameObject.AddComponent<AudioLowPassFilter>();
            filterB = second.AddComponent<AudioLowPassFilter>();
            ApplyEffect(OpenCutoff, 1f);

            DontDestroyOnLoad(gameObject);
            AudioVolumes.Changed += OnVolumesChanged;
            Play(clip, firstFadeIn);
        }

        void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                AudioVolumes.Changed -= OnVolumesChanged;
            }
        }

        /// <summary>Fades the music down to silence (the track keeps playing); used while the screen fades out.</summary>
        public static void FadeOutCurrent(float duration)
        {
            if (instance != null) instance.FadeTo(0f, duration);
        }

        /// <summary>
        /// Plays a short clip once (the VS theme) after a quick fade of the current track. The next track asked
        /// for (<see cref="Play"/>, e.g. by the battle scene's MusicPlayer) is held back and starts on the exact
        /// sample where the stinger ends; for <paramref name="blend"/> seconds the stinger's tail fades out while
        /// the new track fades in. Returns false when there is no music player.
        /// </summary>
        public static bool PlayStinger(AudioClip stinger, float blend, float fadeOutCurrent = 0.25f)
        {
            if (instance == null || stinger == null) return false;
            instance.StartStinger(stinger, blend, fadeOutCurrent);
            return true;
        }

        void StartStinger(AudioClip stinger, float blend, float fadeOutCurrent)
        {
            StopStutterNow();
            SetEffectNow(OpenCutoff, 1f);
            if (handOver != null) StopCoroutine(handOver);
            handOver = null;

            AudioSource incoming = other, outgoing = current;
            incoming.Stop();
            incoming.clip = stinger;
            incoming.loop = false;
            incoming.volume = Target;
            double start = AudioSettings.dspTime + 0.02;
            incoming.PlayScheduled(start);
            current = incoming;
            other = outgoing;

            stingerSource = incoming;
            stingerEnd = start + (double)stinger.samples / stinger.frequency;
            stingerBlend = Mathf.Max(0f, blend);

            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeOutAndStop(outgoing, outgoing.isPlaying ? outgoing.volume : 0f, fadeOutCurrent));
        }

        // the next track starts on the stinger's last sample; the seam is blended
        IEnumerator HandOver(AudioClip next)
        {
            if (fade != null) StopCoroutine(fade);
            fade = null;
            AudioSource incoming = other, stinger = stingerSource;
            incoming.Stop();
            incoming.clip = next;
            incoming.loop = true;
            incoming.volume = 0f;
            incoming.PlayScheduled(stingerEnd);
            current = incoming;
            other = stinger;

            double half = stingerBlend * 0.5;
            float stingerStart = stinger.volume;
            // the stinger's tail dips in the half blend before the seam
            while (AudioSettings.dspTime < stingerEnd)
            {
                double left = stingerEnd - AudioSettings.dspTime;
                if (half > 0 && left < half) stinger.volume = stingerStart * Mathf.Cos((float)(1.0 - left / half) * Mathf.PI * 0.5f * 0.6f);
                yield return null;
            }
            stinger.Stop();
            stinger.volume = 0f;
            stinger.loop = true;
            stingerSource = null;

            // the new track rises from half volume to full, starting on the seam
            for (double t = AudioSettings.dspTime - stingerEnd; t < stingerBlend; t = AudioSettings.dspTime - stingerEnd)
            {
                incoming.volume = Target * Mathf.Lerp(0.55f, 1f, Mathf.Sin((float)(t / stingerBlend) * Mathf.PI * 0.5f));
                yield return null;
            }
            incoming.volume = Target;
            handOver = null;
        }

        IEnumerator FadeOutAndStop(AudioSource source, float from, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                source.volume = from * (1f - t / duration);
                yield return null;
            }
            source.volume = 0f;
            source.Stop();
            fade = null;
        }

        /// <summary>
        /// Crossfades to a clip. Null clip or the clip already playing: the same track continues
        /// (and comes back up if it had been faded out by a scene change). While a stinger plays, the clip
        /// waits for the stinger's end.
        /// </summary>
        public void Play(AudioClip newClip, float duration)
        {
            if (StingerPlaying && newClip != null && newClip != stingerSource.clip)
            {
                if (handOver != null) StopCoroutine(handOver);
                handOver = StartCoroutine(HandOver(newClip));
                return;
            }
            if (stingerSource != null && !StingerPlaying)
            {
                stingerSource.loop = true;   // the stinger is over: back to a normal looping source
                stingerSource = null;
            }

            if (newClip == null || (current.clip == newClip && current.isPlaying))
            {
                if (current.isPlaying) FadeTo(Target, duration);
                return;
            }

            StopStutterNow();
            SetEffectNow(OpenCutoff, 1f);   // a new track always starts clean

            // the idle source takes the new track, the playing one fades out
            AudioSource incoming = other, outgoing = current;
            incoming.Stop();
            incoming.clip = newClip;
            incoming.loop = true;
            incoming.volume = 0f;
            incoming.Play();
            current = incoming;
            other = outgoing;

            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(Crossfade(incoming, outgoing, outgoing.isPlaying ? outgoing.volume : 0f, duration));
        }

        // the Settings slider moved: follow it at once (unless a fade is running, it will end on the new value)
        void OnVolumesChanged()
        {
            if (fade == null && handOver == null && current.isPlaying) current.volume = Target;
        }

        // ---------- Effects ----------

        /// <summary>
        /// Muffles (low-pass cutoff in Hz, 22000 = clear) and slows the music (pitch, 1 = normal) over some real
        /// seconds, e.g. while the final lick freezes time. Works with Time.timeScale at 0.
        /// </summary>
        public static void SetEffect(float cutoffHz, float pitch, float seconds)
        {
            if (instance != null) instance.TweenEffect(cutoffHz, pitch, seconds, Curve.Smooth);
        }

        /// <summary>Tape stop: the music winds down to a halt (pitch to ~0) like a record losing power.</summary>
        public static void TapeStop(float seconds)
        {
            if (instance == null) return;
            instance.StopStutterNow();
            instance.TweenEffect(1200f, 0.02f, seconds, Curve.Linear);
        }

        /// <summary>Spins the music back up (after a tape stop) to a pitch, accelerating like a turntable.</summary>
        public static void SpinUp(float targetPitch, float seconds)
        {
            if (instance == null) return;
            float cut = targetPitch >= 0.99f ? OpenCutoff : 5000f;
            instance.TweenEffect(cut, targetPitch, seconds, Curve.EaseIn);
        }

        /// <summary>
        /// DJ stutter roll: repeats the current bit of music in a loop that gets shorter and higher until
        /// <see cref="StopStutter"/> drops it. Slices in seconds; the ramp lasts rampSeconds (real time).
        /// </summary>
        public static void StartStutter(float startSlice, float endSlice, float rampSeconds, float endPitch)
        {
            if (instance == null || instance.current.clip == null) return;
            instance.StopStutterNow();
            instance.stutter = instance.StartCoroutine(instance.StutterRoutine(startSlice, endSlice, rampSeconds, endPitch));
        }

        /// <summary>Ends the stutter roll: the music goes on from the looped bit at normal pitch (the drop).</summary>
        public static void StopStutter()
        {
            if (instance == null) return;
            instance.StopStutterNow();
            instance.SetEffectNow(OpenCutoff, 1f);
        }

        void StopStutterNow()
        {
            if (stutter != null) StopCoroutine(stutter);
            stutter = null;
        }

        IEnumerator StutterRoutine(float startSlice, float endSlice, float rampSeconds, float endPitch)
        {
            if (effect != null) StopCoroutine(effect);
            effect = null;
            int loopStart = current.timeSamples;
            float sinceJump = 0f;
            for (float t = 0f; ; t += Time.unscaledDeltaTime)
            {
                float k = rampSeconds > 0f ? Mathf.Clamp01(t / rampSeconds) : 1f;
                float slice = Mathf.Lerp(startSlice, endSlice, k * k);
                ApplyEffect(Mathf.Lerp(OpenCutoff, 6000f, k), Mathf.Lerp(1f, endPitch, k));
                sinceJump += Time.unscaledDeltaTime;
                if (sinceJump >= slice)
                {
                    sinceJump = 0f;
                    current.timeSamples = loopStart;   // back to the start of the bit: the repeat
                }
                yield return null;
            }
        }

        /// <summary>Back to clear music at normal speed.</summary>
        public static void ClearEffect(float seconds) => SetEffect(OpenCutoff, 1f, seconds);

        void SetEffectNow(float cutoffHz, float newPitch)
        {
            if (effect != null) StopCoroutine(effect);
            effect = null;
            ApplyEffect(cutoffHz, newPitch);
        }

        void TweenEffect(float cutoffHz, float newPitch, float seconds, Curve curve)
        {
            if (effect != null) StopCoroutine(effect);
            effect = StartCoroutine(EffectRoutine(cutoff, Mathf.Clamp(cutoffHz, 10f, OpenCutoff), pitch, newPitch, seconds, curve));
        }

        IEnumerator EffectRoutine(float fromCutoff, float toCutoff, float fromPitch, float toPitch, float seconds, Curve curve)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float x = t / seconds;
                float k = curve == Curve.Linear ? x : curve == Curve.EaseIn ? x * x : Mathf.SmoothStep(0f, 1f, x);
                // cutoff moves on a log scale, as the ear hears it
                float c = Mathf.Exp(Mathf.Lerp(Mathf.Log(fromCutoff), Mathf.Log(toCutoff), k));
                ApplyEffect(c, Mathf.Lerp(fromPitch, toPitch, k));
                yield return null;
            }
            ApplyEffect(toCutoff, toPitch);
            effect = null;
        }

        void ApplyEffect(float cutoffHz, float newPitch)
        {
            cutoff = cutoffHz;
            pitch = newPitch;
            if (filterA != null) filterA.cutoffFrequency = cutoffHz;
            if (filterB != null) filterB.cutoffFrequency = cutoffHz;
            current.pitch = newPitch;
            other.pitch = newPitch;
        }

        void FadeTo(float target, float duration)
        {
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeVolume(current, current.volume, target, duration));
        }

        IEnumerator FadeVolume(AudioSource source, float from, float to, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                source.volume = Mathf.Lerp(from, to, t / duration);
                yield return null;
            }
            source.volume = to;
            fade = null;
        }

        IEnumerator Crossfade(AudioSource incoming, AudioSource outgoing, float outgoingStart, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = t / duration;
                // equal power: the total loudness stays even in the middle of the fade
                incoming.volume = Target * Mathf.Sin(k * Mathf.PI * 0.5f);
                outgoing.volume = outgoingStart * Mathf.Cos(k * Mathf.PI * 0.5f);
                yield return null;
            }
            incoming.volume = Target;
            outgoing.volume = 0f;
            outgoing.Stop();
            fade = null;
        }
    }
}
