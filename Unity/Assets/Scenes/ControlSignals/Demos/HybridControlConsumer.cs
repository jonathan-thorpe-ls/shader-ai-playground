using Sonosthesia.Signals;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ControlSignals.Demos
{
    /// <summary>The Phase 2 demo's consumer: two slots of different widths, each moving a Transform.</summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    public sealed class HybridControlConsumer :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<Vector2>,
        IControlSlotWriter<Vector3>
    {
        private const int Position2Handle = 0;
        private const int Position3Handle = 1;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new("hybrid.position2", ControlSlotInfo.Continuous<Vector2>()),
            new("hybrid.position3", ControlSlotInfo.Continuous<Vector3>())
        };

        [SerializeField] private Transform vector2Target;
        [SerializeField] private Transform vector3Target;

        public Vector2 LastVector2 { get; private set; }
        public Vector3 LastVector3 { get; private set; }

        public bool TryGetControlSlot(ControlSignalId id, out int slotHandle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out slotHandle, out info);

        public void Write(int slotHandle, in Vector2 value)
        {
            if (slotHandle != Position2Handle)
                return;
            LastVector2 = value;
            if (vector2Target != null)
            {
                Vector3 position = vector2Target.localPosition;
                position.x = value.x;
                position.y = value.y;
                vector2Target.localPosition = position;
            }
        }

        public void Write(int slotHandle, in Vector3 value)
        {
            if (slotHandle != Position3Handle)
                return;
            LastVector3 = value;
            if (vector3Target != null)
                vector3Target.localPosition = value;
        }

        public void Configure(Transform vector2, Transform vector3)
        {
            vector2Target = vector2;
            vector3Target = vector3;
        }
    }
}
