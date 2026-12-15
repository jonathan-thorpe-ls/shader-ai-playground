using System;
using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// A clip that plays an XAS version 2 analysis. Timeline's clip-in and
    /// speed select which part of the file plays and how fast; the mix-in and
    /// mix-out blend overlapping clips.
    /// </summary>
    [Serializable]
    public sealed class Xas2Clip : PlayableAsset, ITimelineClipAsset
    {
        [SerializeField] private Xas2Analysis analysis;

        public ClipCaps clipCaps => ClipCaps.Blending | ClipCaps.ClipIn | ClipCaps.SpeedMultiplier;

        public Xas2Analysis Analysis
        {
            get => analysis;
            set => analysis = value;
        }

        public override double duration => analysis != null && analysis.Duration > 0 ? analysis.Duration : 1;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            ScriptPlayable<Xas2ClipBehaviour> playable = ScriptPlayable<Xas2ClipBehaviour>.Create(graph);
            playable.GetBehaviour().Clip = this;
            return playable;
        }
    }

    /// <summary>Per-clip playback state. Sampling is done by the track mixer.</summary>
    public sealed class Xas2ClipBehaviour : PlayableBehaviour
    {
        public Xas2Clip Clip;
        /// <summary>Source time at the start of the clip, from the Timeline clip.</summary>
        public double ClipIn;
        /// <summary>Source seconds per Timeline second, from the Timeline clip.</summary>
        public double TimeScale = 1;
        /// <summary>Length of the clip on the Timeline, in seconds.</summary>
        public double Duration = double.PositiveInfinity;

        internal bool HasPrevious;
        internal double PreviousSourceTime;
        internal Xas2Sampler[] Samplers;
        internal int SamplerVersion = -1;
        internal Xas2File SamplerFile;
        internal bool Failed;

        /// <summary>Problems found when the clip's file was matched to the graph's requests.</summary>
        public readonly List<string> Problems = new();

        public Xas2ClipRange Range(Xas2File file)
        {
            double speed = TimeScale > 0 ? TimeScale : 1;
            double start = Math.Max(ClipIn, 0);
            double end = double.IsInfinity(Duration) ? file.Duration : Math.Min(start + Duration * speed, file.Duration);
            return new Xas2ClipRange(start, Math.Max(end, start), speed);
        }

        public void ResetPlayback()
        {
            HasPrevious = false;
        }

        public override void OnGraphStop(Playable playable)
        {
            ResetPlayback();
        }
    }
}
