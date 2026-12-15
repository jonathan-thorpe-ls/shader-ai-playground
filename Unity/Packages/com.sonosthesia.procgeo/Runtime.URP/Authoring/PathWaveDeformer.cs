using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Travelling sine displacement along each path (direction in host space).</summary>
    [DisallowMultipleComponent]
    public sealed class PathWaveDeformer : PathDeformerComponent
    {
        [SerializeField, Min(0f)] private float amplitude = 0.1f;
        [SerializeField] private Vector3 localDirection = Vector3.up;
        [SerializeField, Min(0f),
         Tooltip("Open path: radians per local unit. Closed path: cycles per loop.")]
        private float spatialFrequency = 2f;
        [SerializeField] private float speed = 1f;
        [SerializeField] private float phase;

        private readonly PathWaveOperation _operation = new();

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = Mathf.Max(0f, value);
        }

        private const int AmplitudeSlot = 0, FrequencySlot = 1, SpeedSlot = 2, PhaseSlot = 3, DirectionSlot = 4;
        private static readonly ControlSlotDefinition[] Slots =
        {
            FloatSlot("pathWave", "amplitude"),
            FloatSlot("pathWave", "frequency"),
            FloatSlot("pathWave", "speed"),
            FloatSlot("pathWave", "phase"),
            Vector3Slot("pathWave", "direction"),
        };

        protected override ControlSlotDefinition[] ControlSlots => Slots;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IPathDeformerHost host)
        {
            _operation.Dynamic = false;
            _operation.Direction = Controlled(DirectionSlot, localDirection);
            _operation.Amplitude = Mathf.Abs(Controlled(AmplitudeSlot, amplitude));
            _operation.Frequency = Mathf.Max(0f, Controlled(FrequencySlot, spatialFrequency));
            _operation.Speed = Controlled(SpeedSlot, speed);
            _operation.Phase = Controlled(PhaseSlot, phase);
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
