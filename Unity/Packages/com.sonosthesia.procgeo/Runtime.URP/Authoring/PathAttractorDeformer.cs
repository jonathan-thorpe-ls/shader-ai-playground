using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Pulls path samples towards a target, perpendicular to their rest tangent. The
    /// target is the attractor transform, or localTarget in host space.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Attractor Deformer")]
    public sealed class PathAttractorDeformer : PathDeformerComponent
    {
        [SerializeField] private Transform attractor;
        [SerializeField] private Vector3 localTarget = new(0f, 3f, 2f);
        [SerializeField, Range(0f, 1f)] private float strength = 0.35f;
        [SerializeField, Min(0.01f)] private float power = 1f;

        private readonly PathAttractorOperation _operation = new();

        public float Strength
        {
            get => strength;
            set => strength = Mathf.Clamp01(value);
        }

        private const int StrengthSlot = 0, PowerSlot = 1, TargetSlot = 2;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("pathAttractor", "strength"),
            FloatParameter("pathAttractor", "power"),
            Vector3Parameter("pathAttractor", "target"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host)
        {
            _operation.Target = Controlled(TargetSlot, attractor != null
                ? host.transform.InverseTransformPoint(attractor.position)
                : localTarget);
            _operation.Strength = Mathf.Clamp01(Controlled(StrengthSlot, strength));
            _operation.Power = Mathf.Max(0.01f, Controlled(PowerSlot, power));
        }

        private void OnDrawGizmosSelected()
        {
            DrawSpatialGizmos(new Color(1f, 0.72f, 0.15f, 1f));
            IGeometryHost host = Target;
            if (host == null) return;
            Gizmos.color = new Color(1f, 0.3f, 0.1f, 1f);
            Vector3 point = attractor != null
                ? attractor.position
                : host.transform.TransformPoint(localTarget);
            Gizmos.DrawWireSphere(point, 0.1f);
        }
    }
}
