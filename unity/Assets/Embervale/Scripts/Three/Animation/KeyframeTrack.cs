// three.js keyframe tracks and their interpolants in C# (src/animation/KeyframeTrack.js, tracks/*.js,
// src/math/Interpolant.js, math/interpolants/*.js), ported line by line.
// Pure C#: nothing from UnityEngine in this file.
//
// Things to know when porting code that builds tracks by hand (aimodels.ts):
//   new THREE.QuaternionKeyframeTrack(name, times, values)        times / values: double[] or any IList<double>
//   track.name, track.times, track.values (double[]), track.getValueSize()
// three.js keeps times and values in Float32Arrays. So does this port: the numbers are stored in double[] but
// rounded to single precision when the track is made, exactly like `new Float32Array(values)`.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    // ---- constants (same names and numbers as three.js) ----
    public const int InterpolateDiscrete = 2300, InterpolateLinear = 2301, InterpolateSmooth = 2302;
    public const int ZeroCurvatureEnding = 2400, ZeroSlopeEnding = 2401, WrapAroundEnding = 2402;
    public const int NormalAnimationBlendMode = 2500, AdditiveAnimationBlendMode = 2501;

    /// <summary>What storing a number in a Float32Array does to it (Math.fround).</summary>
    internal static double fround(double v) { return (double)(float)v; }
    internal static double[] toFloat32Array(IList<double> source)
    {
        var a = new double[source.Count];
        for (int i = 0; i < a.Length; i++) a[i] = (double)(float)source[i];
        return a;
    }

    // ---------------------------------------------------------------- interpolants
    /// <summary>The `settings` object of an interpolant (how a cubic spline ends).</summary>
    public class InterpolantSettings
    {
        public int endingStart = ZeroCurvatureEnding, endingEnd = ZeroCurvatureEnding;
    }

    /// <summary>
    /// three.js Interpolant: finds the pair of keys around a time (remembering where it was last time) and
    /// lets a subclass blend them into `resultBuffer`.
    /// </summary>
    public abstract class Interpolant
    {
        public double[] parameterPositions;
        public int _cachedIndex = 0;
        public double[] resultBuffer;
        public double[] sampleValues;
        public int valueSize;
        public InterpolantSettings settings = null;
        public InterpolantSettings DefaultSettings_ = new InterpolantSettings();
        /// <summary>true when three.js would hold the result in a Float32Array (the mixer's weight / time-scale interpolants).</summary>
        public bool float32Result;

        protected Interpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer)
        {
            this.parameterPositions = parameterPositions;
            this.resultBuffer = resultBuffer != null ? resultBuffer : new double[sampleSize];
            this.sampleValues = sampleValues;
            this.valueSize = sampleSize;
        }

        /// <summary>pp[i], or NaN where JavaScript gives `undefined` (every comparison with it is false, as in JS).</summary>
        static double at(double[] pp, int i) { return i >= 0 && i < pp.Length ? pp[i] : double.NaN; }

        /// <summary>Evaluate the interpolant at position t. Returns the result buffer.</summary>
        public double[] evaluate(double t)
        {
            var pp = parameterPositions;
            int i1 = _cachedIndex;
            double t1 = at(pp, i1), t0 = at(pp, i1 - 1);
            int right = 0;

            // validate_interval: { seek: { linear_scan: {
            //- See http://jsperf.com/comparison-to-undefined/3
            //- slower code:
            //-
            //- 				if ( t >= t1 || t1 === undefined ) {
            if (!(t < t1))
            {
                // forward_scan
                for (int giveUpAt = i1 + 2; ;)
                {
                    if (double.IsNaN(t1))
                    {
                        if (t < t0) goto afterForwardScan; // break forward_scan

                        // after end
                        i1 = pp.Length;
                        _cachedIndex = i1;
                        return copySampleValue_(i1 - 1);
                    }

                    if (i1 == giveUpAt) break; // this loop

                    t0 = t1;
                    t1 = at(pp, ++i1);

                    if (t < t1)
                    {
                        // we have arrived at the sought interval
                        goto seekDone; // break seek
                    }
                }

                // prepare binary search on the right side of the index
                right = pp.Length;
                goto binarySearch; // break linear_scan
            }
        afterForwardScan:

            //- slower code:
            //-					if ( t < t0 || t0 === undefined ) {
            if (!(t >= t0))
            {
                // looping?
                double t1global = at(pp, 1);

                if (t < t1global)
                {
                    i1 = 2; // + 1, using the scan for the details
                    t0 = t1global;
                }

                // linear reverse scan
                for (int giveUpAt = i1 - 2; ;)
                {
                    if (double.IsNaN(t0))
                    {
                        // before start
                        _cachedIndex = 0;
                        return copySampleValue_(0);
                    }

                    if (i1 == giveUpAt) break; // this loop

                    t1 = t0;
                    t0 = at(pp, --i1 - 1);

                    if (t >= t0)
                    {
                        // we have arrived at the sought interval
                        goto seekDone; // break seek
                    }
                }

                // prepare binary search on the left side of the index
                right = i1;
                i1 = 0;
                goto binarySearch; // break linear_scan
            }

            // the interval is valid
            goto intervalValid; // break validate_interval

        binarySearch:
            // binary search
            while (i1 < right)
            {
                int mid = (int)(((uint)(i1 + right)) >> 1);
                if (t < pp[mid]) right = mid;
                else i1 = mid + 1;
            }

            t1 = at(pp, i1);
            t0 = at(pp, i1 - 1);

            // check boundary cases, again
            if (double.IsNaN(t0))
            {
                _cachedIndex = 0;
                return copySampleValue_(0);
            }
            if (double.IsNaN(t1))
            {
                i1 = pp.Length;
                _cachedIndex = i1;
                return copySampleValue_(i1 - 1);
            }

        seekDone:
            _cachedIndex = i1;
            intervalChanged_(i1, t0, t1);

        intervalValid:
            return interpolate_(i1, t0, t, t1);
        }

        public InterpolantSettings getSettings_() { return settings ?? DefaultSettings_; }

        /// <summary>Copies a sample value to the result buffer.</summary>
        public virtual double[] copySampleValue_(int index)
        {
            // copies a sample value to the result buffer
            double[] result = resultBuffer, values = sampleValues;
            int stride = valueSize, offset = index * stride;
            for (int i = 0; i != stride; ++i) result[i] = float32Result ? (double)(float)values[offset + i] : values[offset + i];
            return result;
        }

        public abstract double[] interpolate_(int i1, double t0, double t, double t1);
        public virtual void intervalChanged_(int i1, double t0, double t1) { }
    }

    public class LinearInterpolant : Interpolant
    {
        public LinearInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer = null)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer) { }

        public override double[] interpolate_(int i1, double t0, double t, double t1)
        {
            double[] result = resultBuffer, values = sampleValues;
            int stride = valueSize, offset1 = i1 * stride, offset0 = offset1 - stride;
            double weight1 = (t - t0) / (t1 - t0), weight0 = 1 - weight1;
            for (int i = 0; i != stride; ++i)
            {
                double v = values[offset0 + i] * weight0 + values[offset1 + i] * weight1;
                result[i] = float32Result ? (double)(float)v : v;
            }
            return result;
        }
    }

    /// <summary>Interpolant that evaluates to the sample value at the position preceding the parameter.</summary>
    public class DiscreteInterpolant : Interpolant
    {
        public DiscreteInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer = null)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer) { }

        public override double[] interpolate_(int i1, double t0, double t, double t1) { return copySampleValue_(i1 - 1); }
    }

    /// <summary>Fast and simple cubic spline interpolant (InterpolateSmooth).</summary>
    public class CubicInterpolant : Interpolant
    {
        double _weightPrev = -0.0, _offsetPrevD = -0.0, _weightNext = -0.0;
        int _offsetPrev, _offsetNext;

        public CubicInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer = null)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer)
        {
            DefaultSettings_ = new InterpolantSettings { endingStart = ZeroCurvatureEnding, endingEnd = ZeroCurvatureEnding };
        }

        public override void intervalChanged_(int i1, double t0, double t1)
        {
            var pp = parameterPositions;
            int iPrev = i1 - 2, iNext = i1 + 1;
            double tPrev = iPrev >= 0 && iPrev < pp.Length ? pp[iPrev] : double.NaN, tNext = iNext >= 0 && iNext < pp.Length ? pp[iNext] : double.NaN;

            if (double.IsNaN(tPrev))
            {
                switch (getSettings_().endingStart)
                {
                    case ZeroSlopeEnding:
                        // f'(t0) = 0
                        iPrev = i1;
                        tPrev = 2 * t0 - t1;
                        break;
                    case WrapAroundEnding:
                        // use the other end of the curve
                        iPrev = pp.Length - 2;
                        tPrev = t0 + pp[iPrev] - pp[iPrev + 1];
                        break;
                    default: // ZeroCurvatureEnding
                        // f''(t0) = 0 a.k.a. Natural Spline
                        iPrev = i1;
                        tPrev = t1;
                        break;
                }
            }

            if (double.IsNaN(tNext))
            {
                switch (getSettings_().endingEnd)
                {
                    case ZeroSlopeEnding:
                        // f'(tN) = 0
                        iNext = i1;
                        tNext = 2 * t1 - t0;
                        break;
                    case WrapAroundEnding:
                        // use the other end of the curve
                        iNext = 1;
                        tNext = t1 + pp[1] - pp[0];
                        break;
                    default: // ZeroCurvatureEnding
                        // f''(tN) = 0, a.k.a. Natural Spline
                        iNext = i1 - 1;
                        tNext = t0;
                        break;
                }
            }

            double halfDt = (t1 - t0) * 0.5;
            int stride = valueSize;

            _weightPrev = halfDt / (t0 - tPrev);
            _weightNext = halfDt / (tNext - t1);
            _offsetPrev = iPrev * stride;
            _offsetNext = iNext * stride;
        }

        public override double[] interpolate_(int i1, double t0, double t, double t1)
        {
            double[] result = resultBuffer, values = sampleValues;
            int stride = valueSize, o1 = i1 * stride, o0 = o1 - stride, oP = _offsetPrev, oN = _offsetNext;
            double wP = _weightPrev, wN = _weightNext, p = (t - t0) / (t1 - t0), pp = p * p, ppp = pp * p;

            // evaluate polynomials
            double sP = -wP * ppp + 2 * wP * pp - wP * p;
            double s0 = (1 + wP) * ppp + (-1.5 - 2 * wP) * pp + (-0.5 + wP) * p + 1;
            double s1 = (-1 - wN) * ppp + (1.5 + wN) * pp + 0.5 * p;
            double sN = wN * ppp - wN * pp;

            // combine data linearly
            for (int i = 0; i != stride; ++i)
            {
                result[i] = sP * values[oP + i] + s0 * values[o0 + i] + s1 * values[o1 + i] + sN * values[oN + i];
            }
            return result;
        }
    }

    /// <summary>Spherical linear unit quaternion interpolant.</summary>
    public class QuaternionLinearInterpolant : Interpolant
    {
        public QuaternionLinearInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer = null)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer) { }

        public override double[] interpolate_(int i1, double t0, double t, double t1)
        {
            double[] result = resultBuffer, values = sampleValues;
            int stride = valueSize;
            double alpha = (t - t0) / (t1 - t0);
            int offset = i1 * stride;
            for (int end = offset + stride; offset != end; offset += 4)
            {
                Quaternion.slerpFlat(result, 0, values, offset - stride, values, offset, alpha);
            }
            return result;
        }
    }

    // ---------------------------------------------------------------- tracks
    /// <summary>
    /// A timed sequence of keyframes: a list of times and the values at those times, for one property of one node.
    /// The name is "nodeName.property" (for example "handR.quaternion").
    /// </summary>
    public class KeyframeTrack
    {
        public string name;
        /// <summary>Key times in seconds (single precision numbers, like three.js's Float32Array).</summary>
        public double[] times;
        /// <summary>getValueSize() numbers per key (single precision numbers, like three.js's Float32Array).</summary>
        public double[] values;
        /// <summary>'vector', 'quaternion', 'number' or '' (the plain KeyframeTrack).</summary>
        public virtual string ValueTypeName { get { return ""; } }
        public virtual int DefaultInterpolation { get { return InterpolateLinear; } }

        int _interpolation;
        /// <summary>
        /// A custom interpolant maker that replaces the standard ones (three.js: assigning `track.createInterpolant`).
        /// The glTF loader uses it for CUBICSPLINE tracks. It is given the track and the result buffer.
        /// </summary>
        public Func<KeyframeTrack, double[], Interpolant> customInterpolantFactory;
        /// <summary>three.js: track.createInterpolant.isInterpolantFactoryMethodGLTFCubicSpline</summary>
        public bool isInterpolantFactoryMethodGLTFCubicSpline;

        public KeyframeTrack(string name, IList<double> times, IList<double> values, int interpolation = 0)
        {
            if (name == null) throw new Exception("THREE.KeyframeTrack: track name is undefined");
            if (times == null || times.Count == 0) throw new Exception("THREE.KeyframeTrack: no keyframes in track named " + name);

            this.name = name;
            this.times = toFloat32Array(times);
            this.values = values != null ? toFloat32Array(values) : null;

            setInterpolation(interpolation != 0 ? interpolation : DefaultInterpolation);
        }

        public virtual Interpolant InterpolantFactoryMethodDiscrete(double[] result) { return new DiscreteInterpolant(times, values, getValueSize(), result); }
        public virtual Interpolant InterpolantFactoryMethodLinear(double[] result) { return new LinearInterpolant(times, values, getValueSize(), result); }
        /// <summary>null when the track type has no smooth interpolation (quaternions).</summary>
        public virtual Interpolant InterpolantFactoryMethodSmooth(double[] result) { return new CubicInterpolant(times, values, getValueSize(), result); }
        protected virtual bool hasSmooth { get { return true; } }

        /// <summary>Make the interpolant that samples this track into `result` (a new buffer when null).</summary>
        public Interpolant createInterpolant(double[] result = null)
        {
            if (customInterpolantFactory != null) return customInterpolantFactory(this, result);
            switch (_interpolation)
            {
                case InterpolateDiscrete: return InterpolantFactoryMethodDiscrete(result);
                case InterpolateSmooth: return InterpolantFactoryMethodSmooth(result);
                default: return InterpolantFactoryMethodLinear(result);
            }
        }

        public KeyframeTrack setInterpolation(int interpolation)
        {
            bool supported = interpolation == InterpolateDiscrete || interpolation == InterpolateLinear || (interpolation == InterpolateSmooth && hasSmooth);
            if (!supported)
            {
                string message = "unsupported interpolation for " + ValueTypeName + " keyframe track named " + name;
                if (_interpolation == 0 && customInterpolantFactory == null)
                {
                    // fall back to default, unless the default itself is messed up
                    if (interpolation != DefaultInterpolation) setInterpolation(DefaultInterpolation);
                    else throw new Exception(message); // fatal, in this case
                }
                Embervale.JS.warn("THREE.KeyframeTrack: " + message);
                return this;
            }
            _interpolation = interpolation;
            customInterpolantFactory = null; isInterpolantFactoryMethodGLTFCubicSpline = false;
            return this;
        }

        /// <summary>InterpolateDiscrete / InterpolateLinear / InterpolateSmooth, or 0 when a custom interpolant is used (three.js: undefined).</summary>
        public int getInterpolation() { return customInterpolantFactory != null ? 0 : _interpolation; }

        public int getValueSize() { return values.Length / times.Length; }

        /// <summary>Moves all keyframes either forward or backward in time.</summary>
        public KeyframeTrack shift(double timeOffset)
        {
            if (timeOffset != 0.0)
            {
                for (int i = 0, n = times.Length; i != n; ++i) times[i] = (double)(float)(times[i] + timeOffset);
            }
            return this;
        }

        /// <summary>Scale all keyframe times by a factor (useful for frame - seconds conversions).</summary>
        public KeyframeTrack scale(double timeScale)
        {
            if (timeScale != 1.0)
            {
                for (int i = 0, n = times.Length; i != n; ++i) times[i] = (double)(float)(times[i] * timeScale);
            }
            return this;
        }

        /// <summary>Removes keyframes before and after animation without changing any values within the defined time range.</summary>
        public KeyframeTrack trim(double startTime, double endTime)
        {
            int nKeys = times.Length, from = 0, to = nKeys - 1;
            while (from != nKeys && times[from] < startTime) ++from;
            while (to != -1 && times[to] > endTime) --to;
            ++to; // inclusive -> exclusive bound

            if (from != 0 || to != nKeys)
            {
                // empty tracks are forbidden, so keep at least one keyframe
                if (from >= to)
                {
                    to = SM.Max(to, 1);
                    from = to - 1;
                }
                int stride = getValueSize();
                var t = new double[to - from]; Array.Copy(times, from, t, 0, t.Length);
                var v = new double[(to - from) * stride]; Array.Copy(values, from * stride, v, 0, v.Length);
                times = t; values = v;
            }
            return this;
        }

        /// <summary>Performs minimal validation on the tracks. Returns true if all tracks are valid.</summary>
        public bool validate()
        {
            bool valid = true;
            if (times.Length == 0 || values.Length % times.Length != 0) valid = false;
            int nKeys = times.Length;
            double prevTime = double.NaN;
            for (int i = 0; i != nKeys; i++)
            {
                double currTime = times[i];
                if (double.IsNaN(currTime)) { valid = false; break; }
                if (!double.IsNaN(prevTime) && prevTime > currTime) { valid = false; break; }
                prevTime = currTime;
            }
            for (int i = 0, n = values.Length; i != n; ++i) if (double.IsNaN(values[i])) { valid = false; break; }
            return valid;
        }

        /// <summary>
        /// Removes equivalent sequential keys as common in morph target sequences:
        /// (0,0,0,0,1,1,1,0,0,0,0,0,0,0) --> (0,0,1,1,0,0)
        /// </summary>
        public KeyframeTrack optimize()
        {
            // (0,0,0,0,1,1,1,0,0,0,0,0,0,0) --> (0,0,1,1,0,0)
            var times = (double[])this.times.Clone(); var values = (double[])this.values.Clone();
            int stride = getValueSize();
            bool smoothInterpolation = getInterpolation() == InterpolateSmooth;
            int lastIndex = times.Length - 1;
            int writeIndex = 1;

            for (int i = 1; i < lastIndex; ++i)
            {
                bool keep = false;
                double time = times[i], timeNext = times[i + 1];

                // remove adjacent keyframes scheduled at the same time
                if (time != timeNext && (i != 1 || time != times[0]))
                {
                    if (!smoothInterpolation)
                    {
                        // remove unnecessary keyframes same as their neighbors
                        int offset = i * stride, offsetP = offset - stride, offsetN = offset + stride;
                        for (int j = 0; j != stride; ++j)
                        {
                            double value = values[offset + j];
                            if (value != values[offsetP + j] || value != values[offsetN + j]) { keep = true; break; }
                        }
                    }
                    else keep = true;
                }

                // in-place compaction
                if (keep)
                {
                    if (i != writeIndex)
                    {
                        times[writeIndex] = times[i];
                        int readOffset = i * stride, writeOffset = writeIndex * stride;
                        for (int j = 0; j != stride; ++j) values[writeOffset + j] = values[readOffset + j];
                    }
                    ++writeIndex;
                }
            }

            // flush last keyframe (compaction looks ahead)
            if (lastIndex > 0)
            {
                times[writeIndex] = times[lastIndex];
                for (int readOffset = lastIndex * stride, writeOffset = writeIndex * stride, j = 0; j != stride; ++j) values[writeOffset + j] = values[readOffset + j];
                ++writeIndex;
            }

            if (writeIndex != times.Length)
            {
                var t = new double[writeIndex]; Array.Copy(times, t, writeIndex);
                var v = new double[writeIndex * stride]; Array.Copy(values, v, writeIndex * stride);
                this.times = t; this.values = v;
            }
            else { this.times = times; this.values = values; }
            return this;
        }

        protected virtual KeyframeTrack _new(string name, double[] times, double[] values) { return new KeyframeTrack(name, times, values); }

        /// <summary>A copy with its own times and values.</summary>
        public KeyframeTrack clone()
        {
            var track = _new(name, times, values);
            // Interpolant argument to constructor is not saved, so copy the factory method directly.
            track._interpolation = _interpolation;
            track.customInterpolantFactory = customInterpolantFactory;
            track.isInterpolantFactoryMethodGLTFCubicSpline = isInterpolantFactoryMethodGLTFCubicSpline;
            return track;
        }
    }

    /// <summary>A track of vector keyframe values (position, scale).</summary>
    public class VectorKeyframeTrack : KeyframeTrack
    {
        public VectorKeyframeTrack(string name, IList<double> times, IList<double> values, int interpolation = 0) : base(name, times, values, interpolation) { }
        public override string ValueTypeName { get { return "vector"; } }
        protected override KeyframeTrack _new(string name, double[] times, double[] values) { return new VectorKeyframeTrack(name, times, values); }
    }

    /// <summary>A track of quaternion keyframe values (x, y, z, w per key).</summary>
    public class QuaternionKeyframeTrack : KeyframeTrack
    {
        public QuaternionKeyframeTrack(string name, IList<double> times, IList<double> values, int interpolation = 0) : base(name, times, values, interpolation) { }
        public override string ValueTypeName { get { return "quaternion"; } }
        public override Interpolant InterpolantFactoryMethodLinear(double[] result) { return new QuaternionLinearInterpolant(times, values, getValueSize(), result); }
        // ValueBufferType is inherited, DefaultInterpolation is inherited;
        // InterpolantFactoryMethodSmooth = undefined: not yet implemented in three.js
        public override Interpolant InterpolantFactoryMethodSmooth(double[] result) { return null; }
        protected override bool hasSmooth { get { return false; } }
        protected override KeyframeTrack _new(string name, double[] times, double[] values) { return new QuaternionKeyframeTrack(name, times, values); }
    }

    /// <summary>A track of numeric keyframe values.</summary>
    public class NumberKeyframeTrack : KeyframeTrack
    {
        public NumberKeyframeTrack(string name, IList<double> times, IList<double> values, int interpolation = 0) : base(name, times, values, interpolation) { }
        public override string ValueTypeName { get { return "number"; } }
        protected override KeyframeTrack _new(string name, double[] times, double[] values) { return new NumberKeyframeTrack(name, times, values); }
    }
}
