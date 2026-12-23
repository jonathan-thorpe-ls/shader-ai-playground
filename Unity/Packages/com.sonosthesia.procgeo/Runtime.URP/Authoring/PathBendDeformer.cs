using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Rotates path samples about a pivot. With a pivot transform the axis is its up
    /// vector; otherwise localPivot is in host space and localAxis in this transform's space.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Bend Deformer")]
    public sealed class PathBendDeformer : PathDeformerComponent
    {
        [SerializeField] private Transform pivot;
        [SerializeField] private Vector3 localPivot = Vector3.zero;
        [SerializeField] private Vector3 localAxis = Vector3.up;
        [SerializeField, Range(-180f, 180f)] private float angle = 30f;
        [SerializeField, Range(0f, 1f)] private float falloffStart;
        [SerializeField, Range(0f, 1f)] private float falloffEnd = 1f;

        private readonly PathBendOperation _operation = new();

        public float Angle
        {
            get => angle;
            set => angle = value;
        }

        private const int AngleSlot = 0, FalloffStartSlot = 1, FalloffEndSlot = 2;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("pathBend", "angle"),
            FloatParameter("pathBend", "falloffStart"),
            FloatParameter("pathBend", "falloffEnd"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            Transform hostTransform = host.transform;
            _operation.Pivot = pivot != null
                ? hostTransform.InverseTransformPoint(pivot.position)
                : localPivot;
            Vector3 axis = hostTransform.InverseTransformDirection(
                pivot != null ? pivot.up : transform.TransformDirection(localAxis));
            _operation.Axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.up;
            _operation.AngleRadians = Controlled(AngleSlot, angle) * Mathf.Deg2Rad;
            _operation.FalloffStart = Mathf.Clamp01(Controlled(FalloffStartSlot, falloffStart));
            _operation.FalloffEnd = Mathf.Clamp01(Controlled(FalloffEndSlot, falloffEnd));
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
