using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas
{
    [Serializable]
    public sealed class XasPlayableAsset : PlayableAsset, ITimelineClipAsset
    {
        [SerializeField] private XasAnalysisAsset source;
        [SerializeField] private double sourceTrimSeconds;
        [SerializeField, Min(0.001f)] private double playbackSpeed = 1;
        [SerializeField, Min(0f), Tooltip("Multiplies continuous values and event strengths. The Timeline weight only normalises the blend.")]
        private float gain = 1f;
        [SerializeField] private bool includeEvents = true;

        public ClipCaps clipCaps => ClipCaps.Blending;
        public XasAnalysisAsset Source => source;
        public float Gain => gain;
        public bool IncludeEvents => includeEvents;
        public double SourceTrimSeconds => sourceTrimSeconds;
        public double PlaybackSpeed => playbackSpeed;

        public void Configure(
            XasAnalysisAsset analysis,
            double trimSeconds = 0,
            double speed = 1,
            float clipGain = 1f,
            bool events = true)
        {
            source = analysis;
            sourceTrimSeconds = trimSeconds;
            playbackSpeed = Math.Max(speed, 0.001);
            gain = Mathf.Max(0f, clipGain);
            includeEvents = events;
        }

        public override double duration =>
            source != null
                ? Math.Max((source.DurationSeconds - sourceTrimSeconds) / playbackSpeed, 0.001)
                : 1;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            ScriptPlayable<XasPlayableBehaviour> playable = ScriptPlayable<XasPlayableBehaviour>.Create(graph);
            playable.GetBehaviour().Clip = this;
            return playable;
        }
    }

    /// <summary>Per-clip playback state. Sampling is done by the track mixer with a shared reader.</summary>
    public sealed class XasPlayableBehaviour : PlayableBehaviour
    {
        public XasPlayableAsset Clip;

        internal bool HasPrevious;
        internal double PreviousSourceTime;
        internal bool ErrorLogged;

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
