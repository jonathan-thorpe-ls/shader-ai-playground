using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Generic transform slot: local position offset (Vector3), local
    /// rotation (Quaternion), uniform scale (float) and per-axis scale
    /// (Vector3), all applied relative to the rest pose captured on enable.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Signals/Transform Control Slot")]
    public sealed class TransformControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Vector3>,
        IControlSlotWriter<Quaternion>
    {
        public const string PositionSlot = "transform.position";
        public const string RotationSlot = "transform.rotation";
        public const string ScaleSlot = "transform.scale";
        public const string AxisScaleSlot = "transform.scale3";

        private const int Position = 0;
        private const int Rotation = 1;
        private const int Scale = 2;
        private const int AxisScale = 3;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(PositionSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(RotationSlot, ControlSlotInfo.Continuous<Quaternion>()),
            new(ScaleSlot, ControlSlotInfo.Continuous<float>()),
            new(AxisScaleSlot, ControlSlotInfo.Continuous<Vector3>())
        };

        [SerializeField] private Transform target;
        [SerializeField] private Vector3 restPosition;
        [SerializeField] private Quaternion restRotation = Quaternion.identity;
        [SerializeField] private Vector3 restScale = Vector3.one;

        private float _uniformScale = 1f;
        private Vector3 _axisScale = Vector3.one;

        public Transform TargetTransform => target ? target : transform;
        public Vector3 LastPosition { get; private set; }
        public Quaternion LastRotation { get; private set; } = Quaternion.identity;
        public float LastScale { get; private set; } = 1f;

        public void Configure(Transform value)
        {
            target = value;
            CaptureRest();
        }

        [ContextMenu("Capture Rest Pose")]
        public void CaptureRest()
        {
            Transform t = TargetTransform;
            restPosition = t.localPosition;
            restRotation = t.localRotation;
            restScale = t.localScale;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (handle != Scale)
                return;
            _uniformScale = value;
            LastScale = value;
            ApplyScale();
        }

        public void Write(int handle, in Vector3 value)
        {
            if (handle == Position)
            {
                LastPosition = value;
                TargetTransform.localPosition = restPosition + value;
            }
            else if (handle == AxisScale)
            {
                _axisScale = value;
                ApplyScale();
            }
        }

        public void Write(int handle, in Quaternion value)
        {
            if (handle != Rotation)
                return;
            LastRotation = value;
            TargetTransform.localRotation = restRotation * value;
        }

        private void ApplyScale()
        {
            TargetTransform.localScale = Vector3.Scale(restScale, _axisScale) * _uniformScale;
        }
    }
}
