using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Twists path frames about their tangent, masked along each path.</summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Twist Deformer")]
    public sealed class PathTwistDeformer : PathDeformerComponent
    {
        [SerializeField, Range(-360f, 360f)] private float angle = 45f;
        [SerializeField, Range(0f, 1f)] private float falloffStart;
        [SerializeField, Range(0f, 1f)] private float falloffEnd = 1f;

        private readonly PathTwistOperation _operation = new();

        public float Angle
        {
            get => angle;
            set => angle = value;
        }

        private const int AngleSlot = 0, FalloffStartSlot = 1, FalloffEndSlot = 2;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("pathTwist", "angle"),
            FloatParameter("pathTwist", "falloffStart"),
            FloatParameter("pathTwist", "falloffEnd"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.AngleRadians = Controlled(AngleSlot, angle) * Mathf.Deg2Rad;
            _operation.MaskStart = Mathf.Clamp01(Controlled(FalloffStartSlot, falloffStart));
            _operation.MaskEnd = Mathf.Clamp01(Controlled(FalloffEndSlot, falloffEnd));
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
