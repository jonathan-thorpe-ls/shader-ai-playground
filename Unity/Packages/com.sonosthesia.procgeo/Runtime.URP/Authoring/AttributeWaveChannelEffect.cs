using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Crests whose phase is a scalar attribute: <c>amplitude × weight × c^sharpness</c>, with
    /// <c>c = 0.5 + 0.5 sin(2π (cycles × a − speed × time))</c>. The glow twin of the
    /// <see cref="VertexAttributeWaveDeformer"/>: given one in <see cref="Follow"/>, it takes the
    /// deformer's phase attribute, range, cycles and speed (routed values included), so its
    /// crests stay on the wave's crests.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Attribute Wave Channel Effect")]
    public sealed class AttributeWaveChannelEffect : AttributeWeightedChannelEffect
    {
        [SerializeField, Tooltip("A wave deformer on this host to keep in phase with. When set, its phase attribute, " +
                                 "range, cycles and speed replace the ones below.")]
        private VertexAttributeWaveDeformer follow;
        [SerializeField, Tooltip("A per-vertex scalar the phase follows, such as SurfaceDistance.")]
        private string phaseAttribute = "SurfaceDistance";
        [SerializeField, Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        private Vector2 phaseRange = Vector2.zero;
        [SerializeField] private float amplitude = 1f;
        [SerializeField, Tooltip("Crests over the attribute's range.")]
        private float cycles = 4f;
        [SerializeField, Tooltip("Cycles per second; positive runs towards larger attribute values.")]
        private float speed = 0.5f;
        [SerializeField, Min(1f), Tooltip("1 for a soft wave; larger values make thin rings or pulses.")]
        private float sharpness = 1f;

        private readonly AttributeWaveChannelOperation _operation = new();
        private string _phaseName;

        public VertexAttributeWaveDeformer Follow
        {
            get => follow;
            set => follow = value;
        }

        public string PhaseAttribute
        {
            get => phaseAttribute;
            set => phaseAttribute = value;
        }

        public Vector2 PhaseRange
        {
            get => phaseRange;
            set => phaseRange = value;
        }

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = value;
        }

        public float Cycles
        {
            get => cycles;
            set => cycles = value;
        }

        public float Speed
        {
            get => speed;
            set => speed = value;
        }

        public float Sharpness
        {
            get => sharpness;
            set => sharpness = Mathf.Max(1f, value);
        }

        /// <summary>The operation as last configured, for tests and Inspectors.</summary>
        public AttributeWaveChannelOperation WaveOperation => _operation;

        private const int AmplitudeSlot = 0, CyclesSlot = 1, SpeedSlot = 2, SharpnessSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("channelWave", "amplitude"),
            FloatParameter("channelWave", "cycles"),
            FloatParameter("channelWave", "speed"),
            FloatParameter("channelWave", "sharpness"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override AttributeWeightedChannelOperation WeightedOperation => _operation;

        public override string Problem(GeometryResource geometry)
        {
            SetPhase();
            return _operation.PhaseProblem(geometry) ?? base.Problem(geometry);
        }

        protected override void Configure(in ChannelEffectContext context)
        {
            ConfigureWeight(context.Time);
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Sharpness = Mathf.Max(1f, Controlled(SharpnessSlot, sharpness));
            _operation.Cycles = Controlled(CyclesSlot, cycles);
            _operation.Speed = Controlled(SpeedSlot, speed);
            SetPhase();
        }

        private void SetPhase()
        {
            string name = phaseAttribute;
            Vector2 range = phaseRange;
            if (follow != null)
            {
                name = follow.PhaseAttribute;
                range = follow.PhaseRange;
                // The deformer runs before the channels each frame, so once it has run its
                // operation holds this frame's cycles and speed, routed values included.
                VertexAttributeWaveOperation wave = follow.WaveOperation;
                bool configured = !string.IsNullOrEmpty(wave.PhaseAttribute.Value);
                _operation.Cycles = configured ? wave.Cycles : follow.Cycles;
                _operation.Speed = configured ? wave.Speed : follow.Speed;
            }
            _operation.PhaseMinimum = range.x;
            _operation.PhaseMaximum = range.y;
            if (!string.Equals(_phaseName, name, System.StringComparison.Ordinal))
            {
                _phaseName = name;
                _operation.PhaseAttribute = string.IsNullOrWhiteSpace(name) ? default : new AttributeId(name);
            }
        }
    }
}
