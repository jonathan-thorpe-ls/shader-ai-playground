using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Smooth noise along the normal, scaled by the weight. The noise is a function of the
    /// rest position, so it sticks to the surface however the surface moves. With an
    /// inverted ramp over Thickness (the default), thin parts flutter and thick ones stay.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Vertex Attribute Noise Deformer")]
    public sealed class VertexAttributeNoiseDeformer : AttributeWeightedVertexDeformer
    {
        [SerializeField, Tooltip("Largest offset along the normal, in local units.")]
        private float amplitude = 0.03f;
        [SerializeField, Min(0f), Tooltip("Noise cells per local unit of rest position.")]
        private float frequency = 2f;
        [SerializeField, Tooltip("How fast the noise changes, in cells per second.")]
        private float speed = 0.5f;
        [SerializeField] private int seed;

        private readonly VertexAttributeNoiseOperation _operation = new();

        public VertexAttributeNoiseDeformer()
        {
            AttributeWeightSettings defaults = AttributeWeightSettings.Default("Thickness", AttributeWeightShape.Ramp);
            defaults.invert = true;
            Weight = defaults;
        }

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

        public int Seed
        {
            get => seed;
            set => seed = value;
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("vertexNoise", "amplitude"),
            FloatParameter("vertexNoise", "frequency"),
            FloatParameter("vertexNoise", "speed"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override VertexAttributeDeformerOperation WeightedOperation => _operation;

        protected override void Configure(IGeometryHost host)
        {
        }

        protected override void Configure(IGeometryHost host, in VertexDeformerContext context)
        {
            ConfigureWeight(context.Time, WeightPosition, WeightWidth, WeightSpeed);
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Frequency = Mathf.Max(0f, Controlled(FrequencySlot, frequency));
            _operation.Speed = Controlled(SpeedSlot, speed);
            _operation.Seed = seed;
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            frequency = Mathf.Max(0f, frequency);
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.magenta);
    }
}
