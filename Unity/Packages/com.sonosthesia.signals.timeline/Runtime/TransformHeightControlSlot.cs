using System;
using UnityEngine;

namespace Sonosthesia.Signals.Timeline
{
    [DisallowMultipleComponent]
    public sealed class TransformHeightControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>
    {
        private static readonly ControlSignalId HeightId =
            ControlSignalId.FromString("height");

        [SerializeField] private Transform controlledTransform;
        [SerializeField, Min(0.01f)] private float minimumHeight = 0.1f;
        [SerializeField, Min(0.01f)] private float maximumHeight = 6f;

        public int ControlSlotCount => 1;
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

        public bool TryGetControlSlot(ControlSignalId id, out int slotHandle, out ControlSlotInfo info)
        {
            info = ControlSlotInfo.Continuous<float>();
            slotHandle = id == HeightId ? 0 : -1;
            return slotHandle == 0;
        }

        public void Write(int slotHandle, in float value)
        {
            if (slotHandle != 0)
                throw new ArgumentOutOfRangeException(nameof(slotHandle));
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
