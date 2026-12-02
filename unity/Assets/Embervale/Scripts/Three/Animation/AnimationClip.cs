// three.js AnimationClip in C# (src/animation/AnimationClip.js): a reusable set of keyframe tracks.
// Pure C#: nothing from UnityEngine in this file.
//
//   new THREE.AnimationClip(clip.name, clip.duration, tracks)       tracks: List<KeyframeTrack> (or any IList)
//   clip.name, clip.duration, clip.tracks, clip.resetDuration(), clip.clone(), THREE.AnimationClip.findByName(clips, "Walk")
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public class AnimationClip
    {
        public string name;
        public List<KeyframeTrack> tracks;
        /// <summary>Length in seconds. Pass -1 to the constructor to have it worked out from the tracks.</summary>
        public double duration;
        public int blendMode;
        public string uuid = MathUtils.generateUUID();
        public Dictionary<string, object> userData = new Dictionary<string, object>();

        /// <param name="tracks">A List is kept as it is (like the array in three.js); any other list is copied.</param>
        public AnimationClip(string name = "", double duration = -1, IList<KeyframeTrack> tracks = null, int blendMode = NormalAnimationBlendMode)
        {
            this.name = name;
            this.tracks = tracks == null ? new List<KeyframeTrack>() : (tracks as List<KeyframeTrack> ?? new List<KeyframeTrack>(tracks));
            this.duration = duration;
            this.blendMode = blendMode;

            // this means it should figure out its duration by scanning the tracks
            if (this.duration < 0) resetDuration();
        }

        /// <summary>Searches for an animation clip by name in a list of clips. Null when there is none.</summary>
        public static AnimationClip findByName(IList<AnimationClip> clipArray, string name)
        {
            if (clipArray == null) return null;
            for (int i = 0; i < clipArray.Count; i++) if (clipArray[i].name == name) return clipArray[i];
            return null;
        }

        /// <summary>Sets the duration of this clip to the duration of its longest keyframe track.</summary>
        public AnimationClip resetDuration()
        {
            double duration = 0;
            for (int i = 0, n = tracks.Count; i != n; ++i)
            {
                var track = tracks[i];
                duration = SM.Max(duration, track.times[track.times.Length - 1]);
            }
            this.duration = duration;
            return this;
        }

        /// <summary>Trims all tracks to the clip's duration.</summary>
        public AnimationClip trim()
        {
            for (int i = 0; i < tracks.Count; i++) tracks[i].trim(0, duration);
            return this;
        }

        /// <summary>Performs a minimal validation on each track in the clip. Returns true if all tracks are valid.</summary>
        public bool validate()
        {
            bool valid = true;
            for (int i = 0; i < tracks.Count; i++) valid = valid && tracks[i].validate();
            return valid;
        }

        /// <summary>Optimizes each track by removing equivalent sequential keys.</summary>
        public AnimationClip optimize()
        {
            for (int i = 0; i < tracks.Count; i++) tracks[i].optimize();
            return this;
        }

        /// <summary>A copy of this clip (the tracks are copied too).</summary>
        public AnimationClip clone()
        {
            var tracks = new List<KeyframeTrack>();
            for (int i = 0; i < this.tracks.Count; i++) tracks.Add(this.tracks[i].clone());
            var clip = new AnimationClip(name, duration, tracks, blendMode);
            clip.userData = new Dictionary<string, object>(userData);
            return clip;
        }
    }
}
