using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Periodic fBM along each path; localBasis weights the (tangent, normal, binormal)
    /// rest frame axes.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Noise Deformer")]
    public sealed class PathNoiseDeformer : PathDeformerComponent
    {
        [SerializeField, Min(0f)] private float amplitude = 0.15f;
        [SerializeField, Min(0.0001f)] private float spatialFrequency = 3f;
        [SerializeField] private float temporalSpeed = 0.3f;
        [SerializeField] private float phase;
        [SerializeField] private int seed;
        [SerializeField, Range(1, 6)] private int octaves = 3;
        [SerializeField, Min(1f)] private float lacunarity = 2f;
        [SerializeField, Range(0f, 1f)] private float gain = 0.5f;
        [SerializeField] private Vector3 localBasis = new(0f, 1f, 0.35f);

        private readonly PathNoiseOperation _operation = new();

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = Mathf.Max(0f, value);
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, PhaseSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("pathNoise", "amplitude"),
            FloatParameter("pathNoise", "frequency"),
            FloatParameter("pathNoise", "speed"),
            FloatParameter("pathNoise", "phase"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.Amplitude = Mathf.Max(0f, Controlled(AmplitudeSlot, amplitude));
            _operation.Frequency = Mathf.Max(0.0001f, Controlled(FrequencySlot, spatialFrequency));
            _operation.Speed = Controlled(SpeedSlot, temporalSpeed);
            _operation.Phase = Controlled(PhaseSlot, phase);
            _operation.Seed = seed;
            _operation.Octaves = octaves;
            _operation.Lacunarity = lacunarity;
            _operation.Gain = gain;
            _operation.Basis = localBasis;
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
