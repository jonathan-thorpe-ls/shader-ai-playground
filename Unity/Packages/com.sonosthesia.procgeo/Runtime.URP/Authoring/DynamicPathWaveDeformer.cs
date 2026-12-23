using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Travelling sine force for the bounded path integrator: the path follows with
    /// inertia, restoring and damping set on the host.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Dynamic Path Wave Deformer")]
    public sealed class DynamicPathWaveDeformer : PathDeformerComponent
    {
        [SerializeField, Min(0f)] private float forceAmplitude = 2f;
        [SerializeField] private Vector3 localDirection = Vector3.up;
        [SerializeField, Min(0f),
         Tooltip("Open path: radians per local unit. Closed path: cycles per loop.")]
        private float spatialFrequency = 2f;
        [SerializeField] private float speed = 1f;
        [SerializeField] private float phase;

        private readonly PathWaveOperation _operation = new() { Dynamic = true };

        public float ForceAmplitude
        {
            get => forceAmplitude;
            set => forceAmplitude = Mathf.Max(0f, value);
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, PhaseSlot = 3, DirectionSlot = 4;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("dynamicPathWave", "forceAmplitude"),
            FloatParameter("dynamicPathWave", "frequency"),
            FloatParameter("dynamicPathWave", "speed"),
            FloatParameter("dynamicPathWave", "phase"),
            Vector3Parameter("dynamicPathWave", "direction"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.Dynamic = true;
            _operation.Direction = Controlled(DirectionSlot, localDirection);
            _operation.Amplitude = Mathf.Min(Mathf.Abs(Controlled(AmplitudeSlot, forceAmplitude)), 100f);
            _operation.Frequency = Mathf.Max(0f, Controlled(FrequencySlot, spatialFrequency));
            _operation.Speed = Controlled(SpeedSlot, speed);
            _operation.Phase = Controlled(PhaseSlot, phase);
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
