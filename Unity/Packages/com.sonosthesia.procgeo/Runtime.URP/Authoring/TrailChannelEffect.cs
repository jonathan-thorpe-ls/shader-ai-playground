using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// An afterglow: per vertex, the larger of what it kept, decayed, and what other effects
    /// wrote to a source channel this frame. It runs after every other effect of its host,
    /// whatever the component order. Its memory starts empty when the host regenerates or the
    /// component is enabled; it decays by the time missed when a host out of view catches up,
    /// and it does not rewind when a Timeline is scrubbed backwards.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Trail Channel Effect")]
    public sealed class TrailChannelEffect : ChannelEffectComponent, IChannelReadingEffect
    {
        [SerializeField, Tooltip("A dynamic channel that other effects on this host write, such as Glow.")]
        private string sourceChannel = "Glow";
        [SerializeField, Range(0f, 1f), Tooltip("The share of the trail that remains after one second.")]
        private float decay = 0.2f;
        [SerializeField, Min(0f), Tooltip("Multiplies the source before it is compared with the trail.")]
        private float gain = 1f;

        private readonly TrailChannelOperation _operation = new();

        public string SourceChannel
        {
            get => sourceChannel;
            set => sourceChannel = value;
        }

        public float Decay
        {
            get => decay;
            set => decay = Mathf.Clamp01(value);
        }

        public float Gain
        {
            get => gain;
            set => gain = Mathf.Max(0f, value);
        }

        /// <summary>The operation as last configured, for tests.</summary>
        public TrailChannelOperation TrailOperation => _operation;

        private const int DecaySlot = 0, GainSlot = 1;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("channelTrail", "decay"),
            FloatParameter("channelTrail", "gain"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override ChannelEffectOperation Operation => _operation;

        /// <summary>Why the trail reads nothing on a geometry with <paramref name="layout"/>, or null. For Inspectors.</summary>
        public string SourceProblem(ChannelLayout layout)
        {
            _operation.SourceChannel = sourceChannel;
            return _operation.SourceProblem(layout);
        }

        protected override void Configure(in ChannelEffectContext context)
        {
            _operation.SourceChannel = sourceChannel;
            _operation.Decay = Mathf.Clamp01(Controlled(DecaySlot, decay));
            _operation.Gain = Mathf.Max(0f, Controlled(GainSlot, gain));
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _operation.Clear();
        }
    }
}
