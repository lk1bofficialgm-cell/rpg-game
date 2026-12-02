// A small software synthesiser for fx.ts.
// The web game made every sound from WebAudio nodes at the moment it was needed (see `tone` and `noise` in Fx.cs).
// Unity has no such nodes, so this file renders those two node graphs to plain samples, following the Web Audio
// rules for oscillators, parameter automation and the band-pass filter. Pure C#: no UnityEngine here.
using System.Collections.Generic;

namespace Embervale
{
    public static class Synth
    {
        /// <summary>
        /// An AudioParam with the two automation calls fx.ts uses. Times are in seconds from the start of the sound.
        /// Values follow the Web Audio rules: a set value holds until the next event; an exponential ramp runs from
        /// the previous event's value V0 at T0 to V1 at T1 as V0 * (V1 / V0) ^ ((t - T0) / (T1 - T0)).
        /// </summary>
        public class Param
        {
            struct Ev { public double time, value; public bool ramp; }
            readonly List<Ev> events = new List<Ev>();
            /// <summary>The value before the first event (AudioParam.value).</summary>
            public double value;
            int cur = -1;
            public Param(double value) { this.value = value; }
            public Param setValueAtTime(double value, double time) { insert(new Ev { time = time, value = value }); return this; }
            public Param exponentialRampToValueAtTime(double value, double time) { insert(new Ev { time = time, value = value, ramp = true }); return this; }
            void insert(Ev e)
            {
                // kept in time order; an event at the same time as an older one goes after it
                int i = events.Count;
                while (i > 0 && events[i - 1].time > e.time) i--;
                events.Insert(i, e);
                cur = -1;
            }
            public double valueAt(double time)
            {
                int n = events.Count;
                // `cur` is the last event at or before `time`; sounds are rendered forwards, so it rarely moves back
                int i = cur;
                if (i >= n || (i >= 0 && events[i].time > time)) i = -1;
                while (i + 1 < n && events[i + 1].time <= time) i++;
                cur = i;
                double v0 = i >= 0 ? events[i].value : value, t0 = i >= 0 ? events[i].time : 0;
                if (i + 1 < n && events[i + 1].ramp)
                {
                    double v1 = events[i + 1].value, t1 = events[i + 1].time;
                    // no ramp is possible from or through zero: the value holds until the ramp's end time
                    if (v0 == v1 || v0 == 0 || v1 == 0 || (v0 < 0) != (v1 < 0) || t1 <= t0 || time < t0) return v0;
                    return v0 * Math.pow(v1 / v0, (time - t0) / (t1 - t0));
                }
                return v0;
            }
        }

        /// <summary>
        /// A BiquadFilterNode of type "bandpass", with the Web Audio formulas (the "constant 0 dB peak gain" band-pass
        /// of the Audio EQ Cookbook) run as a direct form I filter.
        /// </summary>
        public class Biquad
        {
            double b0, b1, b2, a1, a2;
            double x1, x2, y1, y2;
            double lastF = double.NaN, lastQ = double.NaN, lastRate = double.NaN;
            public void bandpass(double frequency, double Q, double sampleRate)
            {
                if (frequency == lastF && Q == lastQ && sampleRate == lastRate) return;
                lastF = frequency; lastQ = Q; lastRate = sampleRate;
                double nyquist = sampleRate / 2;
                // the frequency is kept between 0 and half the sample rate
                double f = frequency < 0 ? 0 : frequency > nyquist ? nyquist : frequency;
                if (f <= 0 || f >= nyquist) { b0 = b1 = b2 = a1 = a2 = 0; return; } // nothing passes at the two ends
                if (Q <= 0) { b0 = 1; b1 = b2 = a1 = a2 = 0; return; }               // an endlessly wide band passes everything
                double w0 = 2 * Math.PI * f / sampleRate;
                double alpha = Math.sin(w0) / (2 * Q);
                double a0 = 1 + alpha;
                b0 = alpha / a0; b1 = 0; b2 = -alpha / a0;
                a1 = -2 * Math.cos(w0) / a0; a2 = (1 - alpha) / a0;
            }
            public double process(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        // Smooths the jump of a square or sawtooth wave over the two samples around it ("polyBLEP"), which
        // removes most of the harsh ringing a naive digital square / sawtooth has. `t` is the phase (0..1) counted
        // from the jump, `dt` the phase step per sample.
        static double polyBlep(double t, double dt)
        {
            if (t < dt) { t /= dt; return t + t - t * t - 1; }
            if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
            return 0;
        }

        /// <summary>
        /// One sample of an OscillatorNode wave. `phase` is the place in the cycle (0..1), `dt` the phase step per sample.
        /// The shapes start like the WebAudio ones: every type starts at zero and goes up first.
        /// </summary>
        public static double wave(string type, double phase, double dt)
        {
            switch (type)
            {
                case "square":
                {
                    double v = phase < 0.5 ? 1 : -1;
                    double h = phase + 0.5; if (h >= 1) h -= 1;
                    return v + polyBlep(phase, dt) - polyBlep(h, dt);
                }
                case "sawtooth":
                {
                    // 0 at the start of the cycle, up to 1 in the middle, jump to -1, back up to 0
                    double h = phase + 0.5; if (h >= 1) h -= 1;
                    return 2 * h - 1 - polyBlep(h, dt);
                }
                case "triangle":
                    return phase < 0.25 ? 4 * phase : phase < 0.75 ? 2 - 4 * phase : 4 * phase - 4;
                default: // "sine"
                    return Math.sin(2 * Math.PI * phase);
            }
        }

        /// <summary>The extra time fx.ts lets an oscillator run after its sound has faded out: o.stop(t + len + 0.05).</summary>
        public const double TONE_TAIL = 0.05;

        /// <summary>
        /// The `tone` graph of fx.ts: oscillator → gain.
        ///   o.frequency.setValueAtTime(freq, t);  if (slide) o.frequency.exponentialRampToValueAtTime(Math.max(20, freq * slide), t + len);
        ///   g.gain.setValueAtTime(0.0001, t);  g.gain.exponentialRampToValueAtTime(vol, t + 0.01);  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
        ///   o.start(t);  o.stop(t + len + 0.05);
        /// Returns mono samples, (len + 0.05) seconds long. The master and music-bus gains are not included.
        /// </summary>
        public static float[] tone(double freq, double len, string type, double vol, double slide, int sampleRate)
        {
            var frequency = new Param(440);
            var gain = new Param(1);
            frequency.setValueAtTime(freq, 0);
            if (slide != 0) frequency.exponentialRampToValueAtTime(Math.max(20, freq * slide), len);
            gain.setValueAtTime(0.0001, 0);
            gain.exponentialRampToValueAtTime(vol, 0.01);
            gain.exponentialRampToValueAtTime(0.0001, len);

            int n = (int)Math.round((len + TONE_TAIL) * sampleRate);
            if (n < 0) n = 0;
            var samples = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double time = (double)i / sampleRate;
                double dt = frequency.valueAt(time) / sampleRate;
                if (dt < 0) dt = 0;
                // an oscillator above half the sample rate is silent
                double v = dt >= 0.5 ? 0 : wave(type, phase, dt);
                samples[i] = (float)(v * gain.valueAt(time));
                phase += dt; phase -= Math.floor(phase);
            }
            return samples;
        }

        /// <summary>
        /// The `noise` graph of fx.ts: noise buffer → band-pass filter → gain.
        ///   f.type = 'bandpass';  f.Q.value = q;  f.frequency.setValueAtTime(freq, t);  if (slideTo) f.frequency.exponentialRampToValueAtTime(slideTo, t + len);
        ///   g.gain.setValueAtTime(vol, t);  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
        ///   s.start(t);  s.stop(t + len);
        /// `noiseBuf` is the shared buffer of white noise (-1..1) at `sampleRate`; it is played from its start and not
        /// looped, as in the web code. Returns mono samples, len seconds long, without the master gain.
        /// </summary>
        public static float[] noise(float[] noiseBuf, double len, double vol, double freq, double q, double slideTo, int sampleRate)
        {
            var frequency = new Param(350);
            var gain = new Param(1);
            frequency.setValueAtTime(freq, 0);
            if (slideTo != 0) frequency.exponentialRampToValueAtTime(slideTo, len);
            gain.setValueAtTime(vol, 0);
            gain.exponentialRampToValueAtTime(0.0001, len);

            int n = (int)Math.round(len * sampleRate);
            if (n < 0) n = 0;
            var samples = new float[n];
            var f = new Biquad();
            for (int i = 0; i < n; i++)
            {
                double time = (double)i / sampleRate;
                double x = noiseBuf != null && i < noiseBuf.Length ? noiseBuf[i] : 0;
                f.bandpass(frequency.valueAt(time), q, sampleRate);
                samples[i] = (float)(f.process(x) * gain.valueAt(time));
            }
            return samples;
        }
    }
}
