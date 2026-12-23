using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Translates path samples by an offset in the host's local space.</summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Offset Deformer")]
    public sealed class PathOffsetDeformer : PathDeformerComponent
    {
        [SerializeField] private Vector3 offset = Vector3.zero;

        private readonly PathOffsetOperation _operation = new();

        public Vector3 Offset
        {
            get => offset;
            set => offset = value;
        }

        private const int OffsetSlot = 0;
        private static readonly GeometryParameter[] ParameterList =
        {
            Vector3Parameter("pathOffset", "offset"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        protected override PathDeformerOperation Operation => _operation;

        protected override void Configure(IGeometryHost host) => _operation.Offset = Controlled(OffsetSlot, offset);

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.cyan);
    }
}
