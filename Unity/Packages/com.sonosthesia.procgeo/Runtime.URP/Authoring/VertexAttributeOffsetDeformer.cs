using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Pushes vertices by <c>direction × amount × weight</c>: along the normal (a swelling
    /// where a front has passed), along a direction attribute such as FlowDirection (a bulge
    /// that slides along the surface), or along a fixed axis.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Vertex Attribute Offset Deformer")]
    public sealed class VertexAttributeOffsetDeformer : AttributeWeightedVertexDeformer
    {
        [SerializeField, Tooltip("How far a vertex of full weight moves, in local units. The stage clamps the total.")]
        private float amount = 0.05f;
        [SerializeField, Tooltip("Normal: outwards. Attribute: along a per-vertex Float3 attribute, turned with the " +
                                 "surface. Axis: one direction in local space.")]
        private VertexOffsetDirection direction = VertexOffsetDirection.Normal;
        [SerializeField, Tooltip("The Float3 attribute for the Attribute direction, such as FlowDirection.")]
        private string directionAttribute = "FlowDirection";
        [SerializeField, Tooltip("The local axis for the Axis direction.")]
        private Vector3 axis = Vector3.up;

        private readonly VertexAttributeOffsetOperation _operation = new();
        private string _directionName;

        public float Amount
        {
            get => amount;
            set => amount = value;
        }

        public VertexOffsetDirection Direction
        {
            get => direction;
            set => direction = value;
        }

        public string DirectionAttribute
        {
            get => directionAttribute;
            set => directionAttribute = value;
        }

        public Vector3 Axis
        {
            get => axis;
            set => axis = value;
        }

        private const int AmountSlot = 0, PositionSlot = 1, WidthSlot = 2, SpeedSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("vertexOffset", "amount"),
            FloatParameter("vertexOffset", "position"),
            FloatParameter("vertexOffset", "width"),
            FloatParameter("vertexOffset", "speed"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override VertexAttributeDeformerOperation WeightedOperation => _operation;

        public override string Problem(GeometryResource geometry)
        {
            SetDirection();
            return _operation.DirectionProblem(geometry) ?? base.Problem(geometry);
        }

        protected override void Configure(IGeometryHost host)
        {
        }

        protected override void Configure(IGeometryHost host, in VertexDeformerContext context)
        {
            ConfigureWeight(context.Time, Controlled(PositionSlot, WeightPosition),
                Controlled(WidthSlot, WeightWidth), Controlled(SpeedSlot, WeightSpeed));
            _operation.Amount = Controlled(AmountSlot, amount);
            SetDirection();
        }

        private void SetDirection()
        {
            _operation.Direction = direction;
            _operation.Axis = axis;
            // The id is rebuilt only when the name changes, so a frame allocates nothing.
            if (!string.Equals(_directionName, directionAttribute, System.StringComparison.Ordinal))
            {
                _directionName = directionAttribute;
                _operation.DirectionAttribute = string.IsNullOrWhiteSpace(directionAttribute)
                    ? default
                    : new AttributeId(directionAttribute);
            }
        }

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(Color.magenta);
    }
}
