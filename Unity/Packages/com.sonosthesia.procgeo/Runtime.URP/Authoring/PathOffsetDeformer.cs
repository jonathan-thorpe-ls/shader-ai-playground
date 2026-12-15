using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Translates path samples by an offset in the host's local space.</summary>
    [DisallowMultipleComponent]
    public sealed class PathOffsetDeformer : PathDeformerComponent
    {
        [SerializeField] private Vector3 offset = Vector3.zero;

        private readonly PathOffsetOperation _operation = new();

        public Vector3 Offset
        {
            get => offset;
            set => offset = value;
        }

        private const int OffsetSlot = 0;
        private static readonly ControlSlotDefinition[] Slots =
        {
            Vector3Slot("pathOffset", "offset"),
        };

        protected override ControlSlotDefinition[] ControlSlots => Slots;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IPathDeformerHost host) => _operation.Offset = Controlled(OffsetSlot, offset);

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
