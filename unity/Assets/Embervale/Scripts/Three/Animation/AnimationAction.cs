// three.js AnimationAction in C# (src/animation/AnimationAction.js), ported line by line.
// An action schedules the playback of one clip on one mixer root. Get one with mixer.clipAction(clip).
// Pure C#: nothing from UnityEngine in this file.
//
//   a.reset(); a.setLoop(once ? THREE.LoopOnce : THREE.LoopRepeat, double.PositiveInfinity); a.clampWhenFinished = once;
//   a.enabled = true; a.setEffectiveWeight(1); a.play(); prev.crossFadeTo(a, 0.15, false); a.fadeIn(0.05);
//   a.timeScale, a.time, a.getClip().duration
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public class AnimationAction
    {
        internal AnimationMixer _mixer;
        internal AnimationClip _clip;
        internal Object3D _localRoot;

        public int blendMode;

        internal InterpolantSettings _interpolantSettings;
        internal Interpolant[] _interpolants; // bound by the mixer

        // inside: PropertyMixer (managed by the mixer)
        internal PropertyMixer[] _propertyBindings;

        internal int? _cacheIndex = null; // for the memory manager
        internal int? _byClipCacheIndex = null; // for the memory manager

        internal Interpolant _timeScaleInterpolant = null;
        internal Interpolant _weightInterpolant = null;

        /// <summary>THREE.LoopOnce, THREE.LoopRepeat (default) or THREE.LoopPingPong.</summary>
        public int loop = LoopRepeat;
        internal double _loopCount = -1;

        // global mixer time when the action is to be started
        // it's set back to 'null' upon start of the action
        internal double? _startTime = null;

        /// <summary>
        /// The local time of this action (in seconds, starting with 0). It gets clamped or wrapped to
        /// [0, clip.duration] (according to the loop state), and can be set directly.
        /// </summary>
        public double time = 0;

        /// <summary>Scaling factor for the time. 0 pauses, negative plays backwards.</summary>
        public double timeScale = 1;
        internal double _effectiveTimeScale = 1;

        /// <summary>The degree of influence of this action (in the interval [0, 1]).</summary>
        public double weight = 1;
        internal double _effectiveWeight = 1;

        /// <summary>The number of repetitions of the performed clip over the course of this action.</summary>
        public double repetitions = double.PositiveInfinity; // no. of repetitions when looping

        /// <summary>If set to true, the playback of the action is paused.</summary>
        public bool paused = false; // true -> zero effective time scale
        /// <summary>If set to false, the action is disabled so it has no impact.</summary>
        public bool enabled = true; // false -> zero effective weight

        /// <summary>If set to true the animation will automatically be paused on its last frame.</summary>
        public bool clampWhenFinished = false; // keep feeding the last frame?

        /// <summary>Enables smooth interpolation without separate clips for start, loop and end.</summary>
        public bool zeroSlopeAtStart = true; // for smooth interpolation w/o separate
        public bool zeroSlopeAtEnd = true; // clips for start, loop and end

        internal AnimationAction(AnimationMixer mixer, AnimationClip clip, Object3D localRoot = null, int? blendMode = null)
        {
            _mixer = mixer;
            _clip = clip;
            _localRoot = localRoot;
            this.blendMode = blendMode ?? clip.blendMode;

            var tracks = clip.tracks;
            int nTracks = tracks.Count;
            var interpolants = new Interpolant[nTracks];

            var interpolantSettings = new InterpolantSettings { endingStart = ZeroCurvatureEnding, endingEnd = ZeroCurvatureEnding };

            for (int i = 0; i != nTracks; ++i)
            {
                var interpolant = tracks[i].createInterpolant(null);
                interpolants[i] = interpolant;
                interpolant.settings = interpolantSettings;
            }

            _interpolantSettings = interpolantSettings;
            _interpolants = interpolants; // bound by the mixer

            // inside: PropertyMixer (managed by the mixer)
            _propertyBindings = new PropertyMixer[nTracks];
        }

        // State & Scheduling

        /// <summary>Starts the playback of the animation.</summary>
        public AnimationAction play()
        {
            _mixer._activateAction(this);
            return this;
        }

        /// <summary>Stops the playback of the animation (and resets it).</summary>
        public AnimationAction stop()
        {
            _mixer._deactivateAction(this);
            return reset();
        }

        /// <summary>Resets the playback of the animation: time 0, not paused, enabled, no fading or warping.</summary>
        public AnimationAction reset()
        {
            paused = false;
            enabled = true;

            time = 0; // restart clip
            _loopCount = -1; // forget previous loops
            _startTime = null; // forget scheduling

            return stopFading().stopWarping();
        }

        /// <summary>Returns true if the animation is running.</summary>
        public bool isRunning()
        {
            return enabled && !paused && timeScale != 0 && _startTime == null && _mixer._isActiveAction(this);
        }

        /// <summary>Returns true when play() has been called (it stays true while paused or waiting to start).</summary>
        public bool isScheduled()
        {
            return _mixer._isActiveAction(this);
        }

        /// <summary>Defines the time when the animation should start (in mixer time).</summary>
        public AnimationAction startAt(double time)
        {
            _startTime = time;
            return this;
        }

        /// <summary>Configures the loop settings for this action.</summary>
        public AnimationAction setLoop(int mode, double repetitions = double.PositiveInfinity)
        {
            loop = mode;
            this.repetitions = repetitions;
            return this;
        }

        // Weight

        /// <summary>
        /// Sets the effective weight of this action: set the weight and stop any scheduled fading.
        /// This method chains.
        /// </summary>
        public AnimationAction setEffectiveWeight(double weight)
        {
            this.weight = weight;

            // note: same logic as when updated at runtime
            _effectiveWeight = enabled ? weight : 0;

            return stopFading();
        }

        /// <summary>Returns the effective weight of this action.</summary>
        public double getEffectiveWeight()
        {
            return _effectiveWeight;
        }

        /// <summary>Fades the animation in by increasing its weight gradually from 0 to 1, within the passed time interval.</summary>
        public AnimationAction fadeIn(double duration)
        {
            return _scheduleFading(duration, 0, 1);
        }

        /// <summary>Fades the animation out by decreasing its weight gradually from 1 to 0, within the passed time interval.</summary>
        public AnimationAction fadeOut(double duration)
        {
            return _scheduleFading(duration, 1, 0);
        }

        /// <summary>Causes this action to fade in and the given action to fade out, within the passed time interval.</summary>
        public AnimationAction crossFadeFrom(AnimationAction fadeOutAction, double duration, bool warp = false)
        {
            fadeOutAction.fadeOut(duration);
            fadeIn(duration);

            if (warp == true)
            {
                double fadeInDuration = _clip.duration,
                    fadeOutDuration = fadeOutAction._clip.duration,

                    startEndRatio = fadeOutDuration / fadeInDuration,
                    endStartRatio = fadeInDuration / fadeOutDuration;

                fadeOutAction.warp(1.0, startEndRatio, duration);
                warp_(endStartRatio, 1.0, duration);
            }

            return this;
        }

        /// <summary>Causes this action to fade out and the given action to fade in, within the passed time interval.</summary>
        public AnimationAction crossFadeTo(AnimationAction fadeInAction, double duration, bool warp = false)
        {
            return fadeInAction.crossFadeFrom(this, duration, warp);
        }

        /// <summary>Stops any fading which is applied to this action.</summary>
        public AnimationAction stopFading()
        {
            var weightInterpolant = _weightInterpolant;

            if (weightInterpolant != null)
            {
                _weightInterpolant = null;
                _mixer._takeBackControlInterpolant(weightInterpolant);
            }

            return this;
        }

        // Time Scale Control

        /// <summary>Sets the effective time scale of this action: set the time scale and stop any scheduled warping.</summary>
        public AnimationAction setEffectiveTimeScale(double timeScale)
        {
            this.timeScale = timeScale;
            _effectiveTimeScale = paused ? 0 : timeScale;

            return stopWarping();
        }

        /// <summary>Returns the effective time scale of this action.</summary>
        public double getEffectiveTimeScale()
        {
            return _effectiveTimeScale;
        }

        /// <summary>Sets the duration for a single loop of this action.</summary>
        public AnimationAction setDuration(double duration)
        {
            timeScale = _clip.duration / duration;

            return stopWarping();
        }

        /// <summary>Synchronizes this action with the passed other action.</summary>
        public AnimationAction syncWith(AnimationAction action)
        {
            time = action.time;
            timeScale = action.timeScale;

            return stopWarping();
        }

        /// <summary>Decelerates this animation's speed to 0 within the passed time interval.</summary>
        public AnimationAction halt(double duration)
        {
            return warp(_effectiveTimeScale, 0, duration);
        }

        /// <summary>Changes the playback speed, within the passed time interval, by modifying timeScale gradually from startTimeScale to endTimeScale.</summary>
        public AnimationAction warp(double startTimeScale, double endTimeScale, double duration)
        {
            return warp_(startTimeScale, endTimeScale, duration);
        }
        // (crossFadeFrom has a parameter called `warp`, like three.js, so the method needs a second name in there)
        AnimationAction warp_(double startTimeScale, double endTimeScale, double duration)
        {
            var mixer = _mixer;
            double now = mixer.time,
                timeScale = this.timeScale;

            var interpolant = _timeScaleInterpolant;

            if (interpolant == null)
            {
                interpolant = mixer._lendControlInterpolant();
                _timeScaleInterpolant = interpolant;
            }

            double[] times = interpolant.parameterPositions,
                values = interpolant.sampleValues;

            // (Float32Arrays in three.js)
            times[0] = fround(now);
            times[1] = fround(now + duration);

            values[0] = fround(startTimeScale / timeScale);
            values[1] = fround(endTimeScale / timeScale);

            return this;
        }

        /// <summary>Stops any scheduled warping which is applied to this action.</summary>
        public AnimationAction stopWarping()
        {
            var timeScaleInterpolant = _timeScaleInterpolant;

            if (timeScaleInterpolant != null)
            {
                _timeScaleInterpolant = null;
                _mixer._takeBackControlInterpolant(timeScaleInterpolant);
            }

            return this;
        }

        // Object Accessors

        /// <summary>Returns the animation mixer of this animation action.</summary>
        public AnimationMixer getMixer()
        {
            return _mixer;
        }

        /// <summary>Returns the animation clip of this animation action.</summary>
        public AnimationClip getClip()
        {
            return _clip;
        }

        /// <summary>Returns the root object of this animation action.</summary>
        public Object3D getRoot()
        {
            return _localRoot ?? _mixer._root;
        }

        // Internal

        internal void _update(double time, double deltaTime, double timeDirection, int accuIndex)
        {
            // called by the mixer

            if (!enabled)
            {
                // call ._updateWeight() to update ._effectiveWeight

                _updateWeight(time);
                return;
            }

            double? startTime = _startTime;

            if (startTime != null)
            {
                // check for scheduled start of action

                double timeRunning = (time - startTime.Value) * timeDirection;
                if (timeRunning < 0 || timeDirection == 0)
                {
                    deltaTime = 0;
                }
                else
                {
                    _startTime = null; // unschedule
                    deltaTime = timeDirection * timeRunning;
                }
            }

            // apply time scale and advance time

            deltaTime *= _updateTimeScale(time);
            double clipTime = _updateTime(deltaTime);

            // note: _updateTime may disable the action resulting in
            // an effective weight of 0

            double weight = _updateWeight(time);

            if (weight > 0)
            {
                var interpolants = _interpolants;
                var propertyMixers = _propertyBindings;

                switch (blendMode)
                {
                    case AdditiveAnimationBlendMode:

                        for (int j = 0, m = interpolants.Length; j != m; ++j)
                        {
                            interpolants[j].evaluate(clipTime);
                            propertyMixers[j].accumulateAdditive(weight);
                        }

                        break;

                    case NormalAnimationBlendMode:
                    default:

                        for (int j = 0, m = interpolants.Length; j != m; ++j)
                        {
                            interpolants[j].evaluate(clipTime);
                            propertyMixers[j].accumulate(accuIndex, weight);
                        }

                        break;
                }
            }
        }

        internal double _updateWeight(double time)
        {
            double weight = 0;

            if (enabled)
            {
                weight = this.weight;
                var interpolant = _weightInterpolant;

                if (interpolant != null)
                {
                    double interpolantValue = interpolant.evaluate(time)[0];

                    weight *= interpolantValue;

                    if (time > interpolant.parameterPositions[1])
                    {
                        stopFading();

                        if (interpolantValue == 0)
                        {
                            // faded out, disable
                            enabled = false;
                        }
                    }
                }
            }

            _effectiveWeight = weight;
            return weight;
        }

        internal double _updateTimeScale(double time)
        {
            double timeScale = 0;

            if (!paused)
            {
                timeScale = this.timeScale;

                var interpolant = _timeScaleInterpolant;

                if (interpolant != null)
                {
                    double interpolantValue = interpolant.evaluate(time)[0];

                    timeScale *= interpolantValue;

                    if (time > interpolant.parameterPositions[1])
                    {
                        stopWarping();

                        if (timeScale == 0)
                        {
                            // motion has halted, pause
                            paused = true;
                        }
                        else
                        {
                            // warp done - apply final time scale
                            this.timeScale = timeScale;
                        }
                    }
                }
            }

            _effectiveTimeScale = timeScale;
            return timeScale;
        }

        internal double _updateTime(double deltaTime)
        {
            double duration = _clip.duration;
            int loop = this.loop;

            double time = this.time + deltaTime;
            double loopCount = _loopCount;

            bool pingPong = (loop == LoopPingPong);

            if (deltaTime == 0)
            {
                if (loopCount == -1) return time;

                return (pingPong && ((long)loopCount & 1) == 1) ? duration - time : time;
            }

            if (loop == LoopOnce)
            {
                if (loopCount == -1)
                {
                    // just started

                    _loopCount = 0;
                    _setEndings(true, true, false);
                }

                // handle_stop:
                if (time >= duration)
                {
                    time = duration;
                }
                else if (time < 0)
                {
                    time = 0;
                }
                else
                {
                    this.time = time;

                    return time; // break handle_stop (nothing else happens after the block)
                }

                if (clampWhenFinished) paused = true;
                else enabled = false;

                this.time = time;

                _mixer.dispatchEvent(new AnimationMixerEvent
                {
                    type = "finished", action = this,
                    direction = deltaTime < 0 ? -1 : 1
                });
            }
            else
            { // repetitive Repeat or PingPong

                if (loopCount == -1)
                {
                    // just started

                    if (deltaTime >= 0)
                    {
                        loopCount = 0;

                        _setEndings(true, repetitions == 0, pingPong);
                    }
                    else
                    {
                        // when looping in reverse direction, the initial
                        // transition through zero counts as a repetition,
                        // so leave loop count at -1

                        _setEndings(repetitions == 0, true, pingPong);
                    }
                }

                if (time >= duration || time < 0)
                {
                    // wrap around

                    double loopDelta = SM.Floor(time / duration); // signed
                    time -= duration * loopDelta;

                    loopCount += SM.Abs(loopDelta);

                    double pending = repetitions - loopCount;

                    if (pending <= 0)
                    {
                        // have to stop (switch state, clamp time, fire event)

                        if (clampWhenFinished) paused = true;
                        else enabled = false;

                        time = deltaTime > 0 ? duration : 0;

                        this.time = time;

                        _mixer.dispatchEvent(new AnimationMixerEvent
                        {
                            type = "finished", action = this,
                            direction = deltaTime > 0 ? 1 : -1
                        });
                    }
                    else
                    {
                        // keep running

                        if (pending == 1)
                        {
                            // entering the last round

                            bool atStart = deltaTime < 0;
                            _setEndings(atStart, !atStart, pingPong);
                        }
                        else
                        {
                            _setEndings(false, false, pingPong);
                        }

                        _loopCount = loopCount;

                        this.time = time;

                        _mixer.dispatchEvent(new AnimationMixerEvent
                        {
                            type = "loop", action = this, loopDelta = loopDelta
                        });
                    }
                }
                else
                {
                    this.time = time;
                }

                if (pingPong && ((long)loopCount & 1) == 1)
                {
                    // invert time for the "pong round"

                    return duration - time;
                }
            }

            return time;
        }

        internal void _setEndings(bool atStart, bool atEnd, bool pingPong)
        {
            var settings = _interpolantSettings;

            if (pingPong)
            {
                settings.endingStart = ZeroSlopeEnding;
                settings.endingEnd = ZeroSlopeEnding;
            }
            else
            {
                // assuming for LoopOnce atStart == atEnd == true

                if (atStart)
                {
                    settings.endingStart = zeroSlopeAtStart ? ZeroSlopeEnding : ZeroCurvatureEnding;
                }
                else
                {
                    settings.endingStart = WrapAroundEnding;
                }

                if (atEnd)
                {
                    settings.endingEnd = zeroSlopeAtEnd ? ZeroSlopeEnding : ZeroCurvatureEnding;
                }
                else
                {
                    settings.endingEnd = WrapAroundEnding;
                }
            }
        }

        internal AnimationAction _scheduleFading(double duration, double weightNow, double weightThen)
        {
            var mixer = _mixer; double now = mixer.time;
            var interpolant = _weightInterpolant;

            if (interpolant == null)
            {
                interpolant = mixer._lendControlInterpolant();
                _weightInterpolant = interpolant;
            }

            double[] times = interpolant.parameterPositions,
                values = interpolant.sampleValues;

            // (Float32Arrays in three.js)
            times[0] = fround(now);
            values[0] = fround(weightNow);
            times[1] = fround(now + duration);
            values[1] = fround(weightThen);

            return this;
        }
    }
}
