using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A wave along the normal whose phase is an attribute:
    /// <c>amplitude × sin(2π (cycles × a − speed × time)) × weight</c>, <c>a</c> being the
    /// attribute mapped to 0 to 1. Over SurfaceDistance its crests are lines of equal distance
    /// along the surface, so ripples follow a bend instead of jumping across it. The weight is
    /// the envelope: everywhere, a band, a front, or a ramp.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Vertex Attribute Wave Deformer")]
    public sealed class VertexAttributeWaveDeformer : AttributeWeightedVertexDeformer
    {
        [SerializeField, Tooltip("A per-vertex scalar the phase follows, such as SurfaceDistance.")]
        private string phaseAttribute = "SurfaceDistance";
        [SerializeField, Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        private Vector2 phaseRange = Vector2.zero;
        [SerializeField, Tooltip("Largest offset along the normal, in local units.")]
        private float amplitude = 0.03f;
        [SerializeField, Tooltip("Crests over the attribute's range.")]
        private float cycles = 4f;
        [SerializeField, Tooltip("Cycles per second; positive runs towards larger attribute values.")]
        private float speed = 0.5f;

        private readonly VertexAttributeWaveOperation _operation = new();
        private string _phaseName;

        public VertexAttributeWaveDeformer() =>
            Weight = AttributeWeightSettings.Default("SurfaceDistance", AttributeWeightShape.Uniform);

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

        /// <summary>The operation as last configured, for tests and Inspectors.</summary>
        public VertexAttributeWaveOperation WaveOperation => _operation;

        private const int AmplitudeSlot = 0, CyclesSlot = 1, SpeedSlot = 2, PositionSlot = 3, WidthSlot = 4;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("vertexWave", "amplitude"),
            FloatParameter("vertexWave", "cycles"),
            FloatParameter("vertexWave", "speed"),
            FloatParameter("vertexWave", "position"),
            FloatParameter("vertexWave", "width"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override VertexAttributeDeformerOperation WeightedOperation => _operation;

        public override string Problem(GeometryResource geometry)
        {
            SetPhase();
            return _operation.PhaseProblem(geometry) ?? base.Problem(geometry);
        }

        protected override void Configure(IGeometryHost host)
        {
        }

        protected override void Configure(IGeometryHost host, in VertexDeformerContext context)
        {
            ConfigureWeight(context.Time, Controlled(PositionSlot, WeightPosition),
                Controlled(WidthSlot, WeightWidth), WeightSpeed);
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Cycles = Controlled(CyclesSlot, cycles);
            _operation.Speed = Controlled(SpeedSlot, speed);
            SetPhase();
        }

        private void SetPhase()
        {
            _operation.PhaseMinimum = phaseRange.x;
            _operation.PhaseMaximum = phaseRange.y;
            if (!string.Equals(_phaseName, phaseAttribute, System.StringComparison.Ordinal))
            {
                _phaseName = phaseAttribute;
                _operation.PhaseAttribute = string.IsNullOrWhiteSpace(phaseAttribute)
                    ? default
                    : new AttributeId(phaseAttribute);
            }
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.magenta);
    }
}
