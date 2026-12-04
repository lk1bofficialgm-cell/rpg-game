// Sound output for the game's sound module (Scripts/Game/Fx.cs).
// Fx renders every sound to samples (Game/Synth.cs); this file turns them into AudioClips and plays them on a small
// pool of AudioSources. It stands in for the web game's AudioContext: now() is ac.currentTime, the master volume is
// the master gain node. Only things that also work in a WebGL build are used: clips made with AudioClip.Create
// (not streamed) + SetData, Play and PlayScheduled. (OnAudioFilterRead does not exist on WebGL.)
using System;
using System.Collections.Generic;
using UE = UnityEngine;

namespace Embervale
{
    public class AudioOut : UE.MonoBehaviour
    {
        /// <summary>How many sounds can play (or wait for their start time) at once.</summary>
        const int VOICES = 24;
        /// <summary>Most clips kept by key, and most samples in them (about 24 MB); the ones not used for longest go first.</summary>
        const int MAX_CLIPS = 256;
        const long MAX_SAMPLES = 6000000;

        class Clip { public string key; public UE.AudioClip clip; public int samples; public double busyUntil; public long used; }
        class Voice { public UE.AudioSource src; public double end; public double gain; public Clip clip; public UE.AudioClip oneOff; }

        static AudioOut instance;
        static readonly List<Voice> voices = new List<Voice>();
        static readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        static long totalSamples, useCounter;
        // the web game's master gain: 0.6, or 0 when muted
        static double masterNow = 0.6, masterTarget = 0.6, masterTime = 0;

        /// <summary>Plug this file into Fx. Fx itself must not know Unity, so it only has delegates.</summary>
        [UE.RuntimeInitializeOnLoadMethod(UE.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Fx.audioTime = now;
            Fx.audioSampleRate = () => sampleRate;
            Fx.playSamples = playAt;
            Fx.hasSamples = has;
            Fx.setMasterGain = setMaster;
        }

        /// <summary>The audio clock in seconds (ac.currentTime in the web game).</summary>
        public static double now() { return UE.AudioSettings.dspTime; }
        /// <summary>The sample rate of the sound output (ac.sampleRate).</summary>
        public static int sampleRate { get { int r = UE.AudioSettings.outputSampleRate; return r > 0 ? r : 44100; } }
        /// <summary>The master volume right now (it glides after setMaster with a time constant).</summary>
        public static double master { get { return masterNow; } }

        /// <summary>
        /// Set the master volume. timeConstant 0 sets it at once; otherwise it glides towards the value like
        /// WebAudio's setTargetAtTime (after one timeConstant about 63% of the way).
        /// </summary>
        public static void setMaster(double value, double timeConstant = 0)
        {
            masterTarget = value < 0 ? 0 : value;
            masterTime = timeConstant;
            if (timeConstant <= 0) { masterNow = masterTarget; applyMaster(); }
        }

        /// <summary>Does the cache hold a clip for this key?</summary>
        public static bool has(string key)
        {
            Clip c;
            return key != null && clips.TryGetValue(key, out c) && c.clip != null;
        }

        /// <summary>Play mono samples once, `delaySeconds` from now, at `gain` times the master volume. Nothing is kept.</summary>
        public static void play(float[] samples, int sampleRate, double delaySeconds, double gain)
        {
            playAt(null, samples, sampleRate, now() + delaySeconds, gain);
        }
        /// <summary>
        /// The same, keeping the clip under `key` for the next time: the same key must always mean the same samples.
        /// `samples` may be null when has(key) is true.
        /// </summary>
        public static void play(string key, float[] samples, int sampleRate, double delaySeconds, double gain)
        {
            playAt(key, samples, sampleRate, now() + delaySeconds, gain);
        }
        /// <summary>
        /// The same, with the start given as a time on the now() clock (a time that has passed means: at once).
        /// Notes scheduled this way keep their exact spacing, whenever the calls are made.
        /// </summary>
        public static void playAt(string key, float[] samples, int sampleRate, double time, double gain)
        {
            if (!UE.Application.isPlaying) return;
            ensure();
            double dsp = UE.AudioSettings.dspTime;
            Clip c = null;
            if (key != null && clips.TryGetValue(key, out c) && c.clip == null) { forget(c); c = null; }
            UE.AudioClip oneOff = null;
            if (c == null)
            {
                if (samples == null || samples.Length == 0 || sampleRate <= 0) return;
                var made = UE.AudioClip.Create(key ?? "fx", samples.Length, 1, sampleRate, false);
                made.SetData(samples, 0);
                if (key != null)
                {
                    c = new Clip { key = key, clip = made, samples = samples.Length };
                    clips[key] = c; totalSamples += c.samples;
                }
                else oneOff = made;
            }
            var playClip = c != null ? c.clip : oneOff;
            var v = freeVoice(dsp);
            v.src.clip = playClip;
            v.gain = gain;
            v.src.volume = volume(gain);
            double start = time > dsp ? time : dsp;
            if (time > dsp) v.src.PlayScheduled(time); else v.src.Play();
            // a little slack: the mixer starts a sound at its next block, not at the very moment asked for
            v.end = start + (double)playClip.samples / playClip.frequency + 0.1;
            v.clip = c; v.oneOff = oneOff;
            if (c != null) { c.used = ++useCounter; if (v.end > c.busyUntil) c.busyUntil = v.end; evict(dsp); }
        }

        static float volume(double gain)
        {
            double v = gain * masterNow;
            return (float)(v < 0 ? 0 : v > 1 ? 1 : v);
        }

        static void ensure()
        {
            if (instance != null) return;
            var go = new UE.GameObject("EmbervaleAudio");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AudioOut>();
            voices.Clear();
            for (int i = 0; i < VOICES; i++)
            {
                var s = go.AddComponent<UE.AudioSource>();
                s.playOnAwake = false; s.loop = false;
                s.spatialBlend = 0; s.dopplerLevel = 0; s.reverbZoneMix = 0;
                s.bypassEffects = true; s.bypassListenerEffects = true; s.bypassReverbZones = true;
                voices.Add(new Voice { src = s });
            }
        }

        /// <summary>A voice that has finished; when all are busy, the one that will finish first is cut short.</summary>
        static Voice freeVoice(double dsp)
        {
            Voice best = null;
            foreach (var v in voices)
            {
                if (v.end <= dsp) { best = v; break; }
                if (best == null || v.end < best.end) best = v;
            }
            if (best.end > dsp) best.src.Stop();
            release(best);
            return best;
        }
        static void release(Voice v)
        {
            if (v.oneOff != null) { v.src.clip = null; Destroy(v.oneOff); v.oneOff = null; }
            v.clip = null; v.end = 0;
        }

        /// <summary>Keep the cache under its limits: destroy the clips that were not used for longest and are not playing.</summary>
        static void evict(double dsp)
        {
            while (clips.Count > MAX_CLIPS || totalSamples > MAX_SAMPLES)
            {
                Clip old = null;
                foreach (var c in clips.Values) if (c.busyUntil <= dsp && (old == null || c.used < old.used)) old = c;
                if (old == null) return; // everything left is playing
                forget(old);
            }
        }
        static void forget(Clip c)
        {
            foreach (var v in voices) if (v.clip == c) { v.src.Stop(); v.src.clip = null; v.clip = null; v.end = 0; }
            clips.Remove(c.key);
            totalSamples -= c.samples;
            if (c.clip != null) Destroy(c.clip);
            c.clip = null;
        }

        static void applyMaster()
        {
            foreach (var v in voices) if (v.src != null && v.end > 0) v.src.volume = volume(v.gain);
        }

        void Update()
        {
            if (masterNow != masterTarget)
            {
                if (masterTime <= 0) masterNow = masterTarget;
                else
                {
                    masterNow += (masterTarget - masterNow) * (1 - Math.exp(-UE.Time.unscaledDeltaTime / masterTime));
                    if (Math.abs(masterNow - masterTarget) < 0.001) masterNow = masterTarget;
                }
                applyMaster();
            }
            // one-off clips are destroyed once they have played
            double dsp = UE.AudioSettings.dspTime;
            foreach (var v in voices) if (v.oneOff != null && v.end <= dsp) release(v);
        }

        void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            voices.Clear();
            foreach (var c in clips.Values) if (c.clip != null) Destroy(c.clip);
            clips.Clear(); totalSamples = 0;
        }
    }
}
