// Particles, sound effects and music.
using System;
using System.Collections.Generic;

namespace Embervale
{
    public static partial class Fx
    {
        // ---------- Particles ----------
        class P { public double x, y, z, vx, vy, vz, life, max, size, grav, r, g, b; }

        public class Particles
        {
            List<P> list = new List<P>();
            THREE.InstancedMesh mesh;
            THREE.Matrix4 m = new THREE.Matrix4();
            THREE.Color c = new THREE.Color();
            readonly int max;
            double boost = 1;
            public Particles(THREE.Scene scene, int max = 900, bool glow = true)
            {
                this.max = max;
                var mat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters
                {
                    transparent = true, depthWrite = false, blending = glow ? THREE.AdditiveBlending : THREE.NormalBlending, toneMapped = false,
                });
                this.boost = glow ? 2.5 : 1;
                this.mesh = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(1, 0), mat, max);
                this.mesh.instanceColor = new THREE.InstancedBufferAttribute(new double[max * 3], 3);
                this.mesh.frustumCulled = false;
                this.mesh.count = 0;
                scene.add(this.mesh);
            }
            public void burst(double x, double y, double z, THREE.ColorRepresentation color, double n, double speed = 4, double size = 0.12, double life = 0.6, double grav = -9, double up = 2)
            {
                var c = new THREE.Color(color);
                for (int i = 0; i < n && this.list.Count < this.max; i++)
                {
                    double a = Math.random() * Math.PI * 2, e = Math.random() * 2 - 1;
                    double s = speed * (0.3 + Math.random() * 0.7);
                    this.list.Add(new P
                    {
                        x = x, y = y, z = z, vx = Math.cos(a) * Math.sqrt(1 - e * e) * s, vy = e * s + up, vz = Math.sin(a) * Math.sqrt(1 - e * e) * s,
                        life = life * (0.6 + Math.random() * 0.6), max = life, size = size * (0.6 + Math.random() * 0.8), grav = grav, r = c.r, g = c.g, b = c.b,
                    });
                }
            }
            public void ring(double x, double y, double z, THREE.ColorRepresentation color, double n, double speed, double size = 0.15, double life = 0.6)
            {
                var c = new THREE.Color(color);
                for (int i = 0; i < n && this.list.Count < this.max; i++)
                {
                    double a = (i / n) * Math.PI * 2;
                    this.list.Add(new P { x = x, y = y, z = z, vx = Math.cos(a) * speed, vy = 0.5, vz = Math.sin(a) * speed, life = life, max = life, size = size, grav = 0, r = c.r, g = c.g, b = c.b });
                }
            }
            public void update(double dt)
            {
                int n = 0;
                for (int i = this.list.Count - 1; i >= 0; i--)
                {
                    var p = this.list[i];
                    p.life -= dt;
                    if (p.life <= 0) { this.list[i] = this.list[this.list.Count - 1]; this.list.RemoveAt(this.list.Count - 1); continue; }
                    p.vy += p.grav * dt;
                    p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
                    p.vx *= 0.97; p.vz *= 0.97;
                }
                foreach (var p in this.list)
                {
                    double k = Math.max(0.01, p.life / p.max);
                    double s = p.size * (0.4 + k * 0.6);
                    this.m.makeScale(s, s, s).setPosition(p.x, p.y, p.z);
                    this.mesh.setMatrixAt(n, this.m);
                    this.mesh.setColorAt(n, this.c.setRGB(p.r * k * this.boost, p.g * k * this.boost, p.b * k * this.boost));
                    n++;
                }
                this.mesh.count = n;
                this.mesh.instanceMatrix.needsUpdate = true;
                if (this.mesh.instanceColor != null) this.mesh.instanceColor.needsUpdate = true;
            }
        }

        // ---------- Sound ----------
        // The web code makes every sound from WebAudio nodes. Here Synth.cs renders the same node graphs to samples
        // and the Unity side (Dom/AudioOut.cs) plays them. This file must not know Unity, so the Unity side plugs
        // itself in through the delegates below. With none installed (plain .NET tests) audioStart() finds no
        // audio, like a browser without an AudioContext, and everything stays silent.

        /// <summary>ac.currentTime: the audio clock, in seconds.</summary>
        public static Func<double> audioTime;
        /// <summary>ac.sampleRate (44100 when not installed).</summary>
        public static Func<int> audioSampleRate;
        /// <summary>
        /// Play mono samples: (key, samples, sampleRate, time, gain).
        /// `time` is on the audioTime clock; a time that has passed means now. `gain` is the gain of the path up to the
        /// master (1, or 0.35 for the music bus); the backend multiplies it by the master gain.
        /// `key` names the sound: the same key always means the same samples, so the backend can keep what it made
        /// from them. `samples` is null when hasSamples(key) has just said the backend still has that sound.
        /// </summary>
        public static Action<string, float[], int, double, double> playSamples;
        /// <summary>Does the backend still hold the sound it was given under this key? (null: it never keeps any)</summary>
        public static Func<string, bool> hasSamples;
        /// <summary>master.gain: (value, timeConstant). timeConstant 0 sets it at once, otherwise it glides like setTargetAtTime.</summary>
        public static Action<double, double> setMasterGain;

        static bool ac = false;        // let ac: AudioContext | null   (here: has audioStart() found a backend)
        static double? master = null;  // the master bus: the gain of the path from it to the master gain node (the 0.6 / muted 0 lives in the backend)
        static double? musicBus = null; // the music bus: its gain on the way to master
        static float[] noiseBuf = null;
        static int sampleRate = 44100; // ac.sampleRate
        static bool muted = false;
        // try { muted = localStorage.getItem('embervale-muted') === '1'; } catch { /* ignore */ }
        // The web code reads this when the module loads. Here it is read on first use instead: the storage backend
        // is plugged in at start-up, and this class can be touched (by the audio backend installing itself) before that.
        static bool mutedRead = false;
        static void readMuted()
        {
            if (mutedRead) return;
            mutedRead = true;
            try { muted = localStorage.getItem("embervale-muted") == "1"; } catch { /* ignore */ }
        }

        // ac.currentTime stands still while a piece of script runs. The Unity audio clock may move on between two
        // reads, so musicTick pins one reading for the whole tick (the notes it schedules stay evenly spaced).
        static double? pinnedTime = null;
        static double currentTime() { return pinnedTime ?? audioTime(); }

        public static void audioStart()
        {
            readMuted();
            try
            {
                if (!ac)
                {
                    if (playSamples == null || audioTime == null) return; // no audio
                    ac = true;
                    sampleRate = audioSampleRate != null ? audioSampleRate() : 44100;
                    if (sampleRate <= 0) sampleRate = 44100;
                    master = 1;
                    if (setMasterGain != null) setMasterGain(muted ? 0 : 0.6, 0);
                    musicBus = 0.35;
                    noiseBuf = new float[sampleRate];
                    var d = noiseBuf;
                    for (int i = 0; i < d.Length; i++) d[i] = (float)(Math.random() * 2 - 1);
                }
                // if (ac.state === 'suspended') void ac.resume();   (Unity wakes its own audio on the first click or key)
            }
            catch { /* no audio */ }
        }
        public static bool isMuted() { readMuted(); return muted; }
        public static bool toggleMute()
        {
            readMuted();
            muted = !muted;
            try { localStorage.setItem("embervale-muted", muted ? "1" : "0"); } catch { /* ignore */ }
            if (master != null && ac && setMasterGain != null) setMasterGain(muted ? 0 : 0.6, 0.05);
            return muted;
        }

        // Sounds are kept by the backend under a key made of everything that shapes them. The pitch in the key is
        // rounded to an eighth of a semitone so that the random pitch of the talk blips (440-640 Hz) lands on about
        // fifty keys instead of a new one every time; the first pitch asked for under a key is the one that is kept.
        static string freqKey(double freq) { return freq > 0 ? JS.str(Math.round(96 * Math.log2(freq / 440))) : "0"; }

        static void tone(double freq, double len, string type, double vol = 0.2, double slide = 0, double when = 0, double? bus = null)
        {
            if (!ac || master == null) return;
            double t = currentTime() + when;
            // const o = ac.createOscillator(), g = ac.createGain();  ...  o.start(t); o.stop(t + len + 0.05);   → Synth.tone
            string key = $"tone {type} {freqKey(freq)} {JS.str(len)} {JS.str(vol)} {JS.str(slide)} {JS.str(sampleRate)}";
            float[] samples = hasSamples != null && hasSamples(key) ? null : Synth.tone(freq, len, type, vol, slide, sampleRate);
            playSamples(key, samples, sampleRate, t, bus ?? master.Value);
        }
        static void noise(double len, double vol, double freq, double q = 1, double slideTo = 0)
        {
            if (!ac || master == null || noiseBuf == null) return;
            double t = currentTime();
            // const s = ac.createBufferSource(); const f = ac.createBiquadFilter(); const g = ac.createGain();  ...  s.start(t); s.stop(t + len);   → Synth.noise
            // (the web code plays the same noise buffer from its start every time, so equal settings give equal samples)
            string key = $"noise {JS.str(len)} {JS.str(vol)} {JS.str(freq)} {JS.str(q)} {JS.str(slideTo)} {JS.str(sampleRate)}";
            float[] samples = hasSamples != null && hasSamples(key) ? null : Synth.noise(noiseBuf, len, vol, freq, q, slideTo, sampleRate);
            playSamples(key, samples, sampleRate, t, master.Value);
        }

        static readonly double[] HEAL = { 523, 659, 784, 1047 };
        static readonly double[] LEVEL = { 523, 659, 784, 1047, 1319 };
        static readonly double[] QUEST = { 392, 523, 659 };
        public static class sfx
        {
            public static void swing() { noise(0.18, 0.35, 900, 2, 3000); }
            public static void hit() { noise(0.12, 0.5, 1800, 1); tone(140, 0.12, "square", 0.15, 0.5); }
            public static void crit() { noise(0.15, 0.6, 2500, 1); tone(880, 0.15, "triangle", 0.15, 1.5); }
            public static void hurt() { tone(220, 0.25, "sawtooth", 0.18, 0.4); noise(0.15, 0.3, 600); }
            public static void roll() { noise(0.25, 0.25, 400, 1, 150); }
            public static void fire() { tone(200, 0.35, "sawtooth", 0.12, 3); noise(0.35, 0.2, 800, 1, 2000); }
            public static void boom() { noise(0.6, 0.7, 300, 0.7, 60); tone(80, 0.5, "sine", 0.4, 0.4); }
            public static void heal() { for (int i = 0; i < HEAL.Length; i++) tone(HEAL[i], 0.25, "sine", 0.12, 1, i * 0.07); }
            public static void level() { for (int i = 0; i < LEVEL.Length; i++) tone(LEVEL[i], 0.35, "triangle", 0.15, 1, i * 0.09); }
            public static void coin() { tone(988, 0.08, "square", 0.08); tone(1319, 0.2, "square", 0.08, 1, 0.07); }
            public static void ui() { tone(660, 0.06, "square", 0.06); }
            public static void talk() { tone(440 + Math.random() * 200, 0.04, "square", 0.03); }
            public static void roar() { tone(70, 1.2, "sawtooth", 0.35, 0.6); noise(1.0, 0.5, 200, 0.5, 80); }
            public static void quest() { for (int i = 0; i < QUEST.Length; i++) tone(QUEST[i], 0.4, "triangle", 0.13, 1, i * 0.12); }
            public static void step() { noise(0.05, 0.05, 300, 1); }
            public static void clang() { tone(1400, 0.18, "square", 0.07, 0.7); tone(2100, 0.12, "triangle", 0.06); noise(0.1, 0.35, 4000, 2); }
        }

        // ---------- Music: a gentle adventure loop, and a tense boss loop ----------
        static readonly double[][] ADVENTURE =
        {
            // chord roots (MIDI) per bar, melody notes chosen from the scale
            new double[] { 57, 64 }, new double[] { 53, 60 }, new double[] { 48, 55 }, new double[] { 55, 62 },
        };
        static readonly double[] SCALE = { 57, 60, 62, 64, 67, 69, 72, 74, 76 };
        static readonly double[] BOSS_BASS = { 45, 45, 48, 45, 50, 45, 48, 44 };
        static double midi(double n) { return 440 * Math.pow(2, (n - 69) / 12); }
        static string musicMode = "off"; // 'off' | 'adventure' | 'boss' | 'night' | 'dungeon'
        static readonly double[] DUNGEON_SCALE = { 45, 48, 50, 51, 55, 56, 57, 60 };
        static double nextNote = 0, step = 0;
        public static void setMusic(string m)
        {
            if (musicMode != m) { musicMode = m; step = 0; }
        }
        public static void musicTick()
        {
            if (!ac || musicMode == "off") return;
            pinnedTime = audioTime();
            try
            {
                double beat = musicMode == "boss" ? 0.16 : 0.32;
                if (nextNote < currentTime()) nextNote = currentTime() + 0.05;
                while (nextNote < currentTime() + 0.2)
                {
                    double when = nextNote - currentTime();
                    if (musicMode == "boss")
                    {
                        double n = BOSS_BASS[(int)(Math.floor(step / 2) % 8)];
                        tone(midi(n - 12), beat * 0.9, "sawtooth", 0.12, 1, when, musicBus);
                        if (step % 4 == 0) tone(60, 0.15, "sine", 0.3, 0.5, when, musicBus);
                        if (step % 8 == 6) tone(midi(n + 12 + (step % 16 == 6 ? 3 : 7)), beat * 2, "square", 0.04, 1, when, musicBus);
                    }
                    else if (musicMode == "dungeon")
                    {
                        if (step % 16 == 0) { tone(midi(33), beat * 15, "sawtooth", 0.05, 1, when, musicBus); tone(midi(40), beat * 15, "sine", 0.05, 1, when, musicBus); }
                        if (step % 2 == 0 && Math.random() < 0.35) tone(midi(DUNGEON_SCALE[(int)Math.floor(Math.random() * DUNGEON_SCALE.Length)]), beat * 3, "triangle", 0.05, 1, when, musicBus);
                        if (step % 32 == 24) tone(midi(69), beat * 6, "sine", 0.025, 0.5, when, musicBus);
                    }
                    else
                    {
                        int bar = (int)(Math.floor(step / 8) % 4);
                        double root = ADVENTURE[bar][0], fifth = ADVENTURE[bar][1];
                        if (step % 8 == 0)
                        {
                            tone(midi(root - 12), beat * 7, "triangle", 0.1, 1, when, musicBus);
                            tone(midi(fifth), beat * 7, "sine", 0.04, 1, when, musicBus);
                        }
                        bool night = musicMode == "night";
                        if (Math.random() < (night ? 0.3 : 0.55))
                        {
                            double note = SCALE[(int)Math.floor(Math.random() * SCALE.Length)] + (night ? -12 : 0);
                            tone(midi(note), beat * 1.8, "triangle", night ? 0.05 : 0.07, 1, when, musicBus);
                        }
                    }
                    nextNote += beat;
                    step++;
                }
            }
            finally { pinnedTime = null; }
        }
    }
}
