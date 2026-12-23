using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// A Wind Zone's strength, turbulence, pulses and direction. A Wind Zone
    /// moves particle systems with External Forces on, and terrain trees; it
    /// does not move rigid bodies or cloth (route the same wind to a
    /// <see cref="ControlForceField"/> and to Cloth Control Slots).
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Signals/Wind Zone Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class WindZoneControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Vector3>
    {
        public const string MainSlot = "wind.main";
        public const string TurbulenceSlot = "wind.turbulence";
        public const string PulseMagnitudeSlot = "wind.pulseMagnitude";
        public const string PulseFrequencySlot = "wind.pulseFrequency";
        public const string DirectionSlot = "wind.direction";
        public const string YawSlot = "wind.yaw";

        private const int MainHandle = 0, TurbulenceHandle = 1, PulseMagnitudeHandle = 2, PulseFrequencyHandle = 3,
            DirectionHandle = 4, YawHandle = 5;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(MainSlot, ControlSlotInfo.Continuous<float>()),
            new(TurbulenceSlot, ControlSlotInfo.Continuous<float>()),
            new(PulseMagnitudeSlot, ControlSlotInfo.Continuous<float>()),
            new(PulseFrequencySlot, ControlSlotInfo.Continuous<float>()),
            new(DirectionSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(YawSlot, ControlSlotInfo.Continuous<float>())
        };

        [SerializeField, Tooltip("The Wind Zone. Default: the one on this GameObject.")]
        private WindZone zone;

        [SerializeField, Tooltip("wind.yaw turns the zone about Y from this rotation. Set by Capture Rest.")]
        private Quaternion restRotation = Quaternion.identity;

        [SerializeField, HideInInspector] private bool captured;

        public WindZone Zone => zone != null ? zone : zone = GetComponent<WindZone>();

        public void Configure(WindZone value)
        {
            zone = value;
            CaptureRest();
        }

        [ContextMenu("Capture Rest")]
        public void CaptureRest()
        {
            restRotation = transform.rotation;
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
            WindZone wind = Zone;
            if (wind == null || !float.IsFinite(value))
                return;
            switch (handle)
            {
                case MainHandle: wind.windMain = value; break;
                case TurbulenceHandle: wind.windTurbulence = value; break;
                case PulseMagnitudeHandle: wind.windPulseMagnitude = value; break;
                case PulseFrequencyHandle: wind.windPulseFrequency = value; break;
                case YawHandle: transform.rotation = Quaternion.AngleAxis(value, Vector3.up) * restRotation; break;
            }
        }

        public void Write(int handle, in Vector3 value)
        {
            if (handle != DirectionHandle || !ControlFinite.Is(value)
                || value.sqrMagnitude < 1e-12f)
                return;
            transform.rotation = Quaternion.LookRotation(value.normalized,
                Mathf.Abs(Vector3.Dot(value.normalized, Vector3.up)) > 0.999f ? Vector3.forward : Vector3.up);
        }
    }
}
