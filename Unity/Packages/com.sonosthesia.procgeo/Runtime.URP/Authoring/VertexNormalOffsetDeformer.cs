using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Offsets vertices along their path-skinned normal with a travelling sine.</summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Vertex Normal Offset Deformer")]
    public sealed class VertexNormalOffsetDeformer : VertexDeformerComponent
    {
        [SerializeField, Min(0f)] private float amplitude = 0.05f;
        [SerializeField, Min(0f)] private float spatialFrequency = 0.15f;
        [SerializeField] private float speed = 1f;
        [SerializeField] private float phase = 90f * Mathf.Deg2Rad;

        private readonly VertexNormalOffsetOperation _operation = new();

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = Mathf.Max(0f, value);
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, PhaseSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("vertexNormalOffset", "amplitude"),
            FloatParameter("vertexNormalOffset", "frequency"),
            FloatParameter("vertexNormalOffset", "speed"),
            FloatParameter("vertexNormalOffset", "phase"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override VertexDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.Amplitude = Mathf.Max(0f, Controlled(AmplitudeSlot, amplitude));
            _operation.Frequency = Mathf.Max(0f, Controlled(FrequencySlot, spatialFrequency));
            _operation.Speed = Controlled(SpeedSlot, speed);
            _operation.Phase = Controlled(PhaseSlot, phase);
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.magenta);
    }
}
