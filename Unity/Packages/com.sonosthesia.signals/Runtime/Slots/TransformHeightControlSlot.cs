using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>The height of a Transform, scaled from its base so that the bottom stays where it is.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Signals/Transform Height Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class TransformHeightControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>
    {
        public const string HeightSlot = "height";

        private const int HeightHandle = 0;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(HeightSlot, ControlSlotInfo.Continuous<float>())
        };

        [SerializeField] private Transform controlledTransform;
        [SerializeField, Min(0.01f)] private float minimumHeight = 0.1f;
        [SerializeField, Min(0.01f)] private float maximumHeight = 6f;

        public float LastHeight { get; private set; }

        public void Configure(
            Transform value,
            float newMinimumHeight = 0.1f,
            float newMaximumHeight = 6f)
        {
            controlledTransform = value;
            minimumHeight = Mathf.Max(0.01f, newMinimumHeight);
            maximumHeight = Mathf.Max(minimumHeight, newMaximumHeight);
            Apply(minimumHeight);
        }

        public bool TryGetControlSlot(ControlSignalId id, out int slotHandle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out slotHandle, out info);

        public void Write(int slotHandle, in float value)
        {
            if (slotHandle != HeightHandle)
                return;
            Apply(value);
        }

        private void OnValidate()
        {
            maximumHeight = Mathf.Max(minimumHeight, maximumHeight);
        }

        private void Apply(float height)
        {
            LastHeight = Mathf.Clamp(
                float.IsNaN(height) || float.IsInfinity(height)
                    ? minimumHeight
                    : height,
                minimumHeight,
                maximumHeight);
            if (controlledTransform == null)
                return;

            Vector3 scale = controlledTransform.localScale;
            Vector3 position = controlledTransform.localPosition;
            float previousHeight = scale.y;
            scale.y = LastHeight;
            position.y += (LastHeight - previousHeight) * 0.5f;
            controlledTransform.localScale = scale;
            controlledTransform.localPosition = position;
        }
    }
}
