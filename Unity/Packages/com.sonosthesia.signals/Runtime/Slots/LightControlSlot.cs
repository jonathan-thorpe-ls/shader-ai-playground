using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// A light's intensity and range as multiples of their rest values, and
    /// its colour. The rest values are serialized, so a scene saved while a
    /// value was routed does not drift; capture them again after changing
    /// the light by hand.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Signals/Light Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class LightControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Color>
    {
        public const string IntensitySlot = "light.intensity";
        public const string RangeSlot = "light.range";
        public const string ColorSlot = "light.color";

        private const int IntensityHandle = 0;
        private const int RangeHandle = 1;
        private const int ColorHandle = 2;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(IntensitySlot, ControlSlotInfo.Continuous<float>()),
            new(RangeSlot, ControlSlotInfo.Continuous<float>()),
            new(ColorSlot, ControlSlotInfo.Continuous<Color>())
        };

        [SerializeField, Tooltip("The light. Default: the one on this GameObject.")]
        private Light targetLight;

        [SerializeField, Tooltip("light.intensity multiplies this. Set by Capture Rest.")]
        private float restIntensity = 1f;

        [SerializeField, Tooltip("light.range multiplies this. Set by Capture Rest.")]
        private float restRange = 10f;

        [SerializeField, HideInInspector] private bool captured;

        public Light TargetLight => targetLight != null ? targetLight : targetLight = GetComponent<Light>();
        public float RestIntensity => restIntensity;
        public float RestRange => restRange;

        public void Configure(Light value)
        {
            targetLight = value;
            CaptureRest();
        }

        [ContextMenu("Capture Rest")]
        public void CaptureRest()
        {
            Light value = TargetLight;
            if (value == null)
                return;
            restIntensity = value.intensity;
            restRange = value.range;
            captured = true;
        }

        private void OnEnable()
        {
            if (!captured)
                CaptureRest();
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            Light light = TargetLight;
            if (light == null || !float.IsFinite(value))
                return;
            if (handle == IntensityHandle)
                light.intensity = Mathf.Max(0f, restIntensity * value);
            else if (handle == RangeHandle)
                light.range = Mathf.Max(0f, restRange * value);
        }

        public void Write(int handle, in Color value)
        {
            Light light = TargetLight;
            if (handle != ColorHandle || light == null || !float.IsFinite(value.r) || !float.IsFinite(value.g)
                || !float.IsFinite(value.b))
                return;
            light.color = value;
        }
    }
}
