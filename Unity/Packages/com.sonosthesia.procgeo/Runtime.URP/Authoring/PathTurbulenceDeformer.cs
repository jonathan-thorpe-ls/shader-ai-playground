using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Wind-like turbulence on every path. The wind direction is given in this
    /// transform's space. On branch graphs thick, low-generation branches respond less.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Turbulence Deformer")]
    public sealed class PathTurbulenceDeformer : PathDeformerComponent
    {
        [SerializeField, Range(0f, 1f)] private float amplitude = 0.25f;
        [SerializeField] private Vector3 localWindDirection = Vector3.right;
        [SerializeField, Min(0.0001f)] private float spatialFrequency = 2.5f;
        [SerializeField] private float temporalSpeed = 0.35f;
        [SerializeField] private float phase;
        [SerializeField] private int seed = 731;
        [SerializeField, Range(1, 6)] private int octaves = 3;
        [SerializeField, Min(1f)] private float lacunarity = 2f;
        [SerializeField, Range(0f, 1f)] private float gain = 0.5f;

        private readonly PathTurbulenceOperation _operation = new();

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = Mathf.Clamp01(value);
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, PhaseSlot = 3, DirectionSlot = 4;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("pathTurbulence", "amplitude"),
            FloatParameter("pathTurbulence", "frequency"),
            FloatParameter("pathTurbulence", "speed"),
            FloatParameter("pathTurbulence", "phase"),
            Vector3Parameter("pathTurbulence", "windDirection"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.Direction = HostDirection(host, Controlled(DirectionSlot, localWindDirection), Vector3.right);
            _operation.Amplitude = Mathf.Clamp01(Controlled(AmplitudeSlot, amplitude));
            _operation.Frequency = Mathf.Max(0.0001f, Controlled(FrequencySlot, spatialFrequency));
            _operation.Speed = Controlled(SpeedSlot, temporalSpeed);
            _operation.Phase = Controlled(PhaseSlot, phase);
            _operation.Seed = seed;
            _operation.Octaves = octaves;
            _operation.Lacunarity = lacunarity;
            _operation.Gain = gain;
        }

        private void OnDrawGizmosSelected() =>
            DrawSpatialGizmos(new Color(0.15f, 0.85f, 1f, 1f));
    }
}
