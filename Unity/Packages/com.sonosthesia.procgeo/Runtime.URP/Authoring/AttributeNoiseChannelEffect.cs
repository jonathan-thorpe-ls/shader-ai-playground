using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Animated noise of the rest position, scaled by an attribute weight, with a threshold:
    /// a shimmer over thin parts at threshold 0, sparse glitter near 1. With the frequency,
    /// speed and seed of a <see cref="VertexAttributeNoiseDeformer"/> it is the same field, so
    /// it is brightest where the deformer pushes furthest out.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Attribute Noise Channel Effect")]
    public sealed class AttributeNoiseChannelEffect : AttributeWeightedChannelEffect
    {
        [SerializeField] private float amplitude = 1f;
        [SerializeField, Min(0f), Tooltip("Noise cells per unit of rest position.")]
        private float frequency = 2f;
        [SerializeField, Tooltip("How fast the noise changes, in cells per second.")]
        private float speed = 0.5f;
        [SerializeField, Range(0f, 0.99f), Tooltip("The share of the noise's range that stays dark: 0 for a shimmer, " +
                                                   "near 1 for sparse glitter.")]
        private float threshold;
        [SerializeField, Tooltip("Another seed gives another pattern.")]
        private int seed;

        private readonly AttributeNoiseChannelOperation _operation = new();

        public AttributeNoiseChannelEffect() =>
            Weight = new AttributeWeightSettings
            {
                shape = AttributeWeightShape.Ramp, attribute = "Thickness", invert = true, width = 0.15f, amount = 1f
            };

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = value;
        }

        public float Frequency
        {
            get => frequency;
            set => frequency = Mathf.Max(0f, value);
        }

        public float Speed
        {
            get => speed;
            set => speed = value;
        }

        public float Threshold
        {
            get => threshold;
            set => threshold = Mathf.Clamp(value, 0f, 0.99f);
        }

        public int Seed
        {
            get => seed;
            set => seed = value;
        }

        /// <summary>The operation as last configured, for tests and Inspectors.</summary>
        public AttributeNoiseChannelOperation NoiseOperation => _operation;

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, ThresholdSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("channelNoise", "amplitude"),
            FloatParameter("channelNoise", "frequency"),
            FloatParameter("channelNoise", "speed"),
            FloatParameter("channelNoise", "threshold"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override AttributeWeightedChannelOperation WeightedOperation => _operation;

        protected override void Configure(in ChannelEffectContext context)
        {
            ConfigureWeight(context.Time);
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Frequency = Mathf.Max(0f, Controlled(FrequencySlot, frequency));
            _operation.Speed = Controlled(SpeedSlot, speed);
            _operation.Threshold = Mathf.Clamp(Controlled(ThresholdSlot, threshold), 0f, 0.99f);
            _operation.Seed = seed;
        }
    }
}
