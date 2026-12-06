using System;
using UnityEngine;

namespace Sonosthesia.Signals
{
    [DisallowMultipleComponent]
    public sealed class HybridControlConsumer :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<Vector2>,
        IControlSlotWriter<Vector3>
    {
        private static readonly ControlSignalId Position2Id =
            ControlSignalId.FromString("hybrid.position2");
        private static readonly ControlSignalId Position3Id =
            ControlSignalId.FromString("hybrid.position3");

        [SerializeField] private Transform vector2Target;
        [SerializeField] private Transform vector3Target;

        public int ControlSlotCount => 2;
        public Vector2 LastVector2 { get; private set; }
        public Vector3 LastVector3 { get; private set; }

        public bool TryGetControlSlot(ControlSignalId id, out int slotHandle, out ControlSlotInfo info)
        {
            if (id == Position2Id)
            {
                slotHandle = 0;
                info = ControlSlotInfo.Continuous<Vector2>();
                return true;
            }
            if (id == Position3Id)
            {
                slotHandle = 1;
                info = ControlSlotInfo.Continuous<Vector3>();
                return true;
            }
            slotHandle = -1;
            info = default;
            return false;
        }

        public void Write(int slotHandle, in Vector2 value)
        {
            if (slotHandle != 0)
                throw new ArgumentOutOfRangeException(nameof(slotHandle));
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
            if (slotHandle != 1)
                throw new ArgumentOutOfRangeException(nameof(slotHandle));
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
