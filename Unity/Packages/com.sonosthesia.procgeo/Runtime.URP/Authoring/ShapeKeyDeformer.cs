using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Blends one shape of the host's geometry (an imported model's shape key, sculpted in
    /// Blender) by a weight, optionally masked by an attribute weight so that the shape
    /// shows only round a band or behind a front: a bulge that travels along a tentacle
    /// (model importer phase 2, M13).
    /// <para>
    /// The shape is applied before the skin of a path-bound host, so it turns with the
    /// paths, and before the vertex deformers, which act on the shaped surface. Several
    /// deformers may blend the same shape with different masks; their offsets add up.
    /// </para>
    /// </summary>
    public sealed class ShapeKeyDeformer : HostBoundComponent, IShapeDriver
    {
        [SerializeField, Tooltip("Name of a shape of the host's geometry, as in Blender.")]
        private string shape = string.Empty;
        [SerializeField, Tooltip("0 is the rest shape, 1 the sculpted one. Beyond 1 exaggerates it; below 0 inverts it.")]
        private float weight = 1f;
        [SerializeField, Tooltip("The weight is clamped to this range, routed values included.")]
        private Vector2 weightRange = new(-1f, 2f);
        [SerializeField, Tooltip("A weight shared with other components on this host. When set, it replaces the mask below.")]
        private AttributeWeightSource weightSource;
        [SerializeField, Tooltip("Where the shape shows: everywhere (Uniform), round a band, behind a front, or by the attribute itself.")]
        private AttributeWeightSettings mask = AttributeWeightSettings.Default("DistanceFromRoot", AttributeWeightShape.Uniform);

        private readonly AttributeWeight _mask = new();
        private int _shapeIndex = -1;
        private string _resolvedName;
        private ShapeSetData _resolvedSet;
        private string _problem;

        private const int WeightSlot = 0, PositionSlot = 1, WidthSlot = 2, SpeedSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("shapeKey", "weight"),
            FloatParameter("shapeKey", "position"),
            FloatParameter("shapeKey", "width"),
            FloatParameter("shapeKey", "speed"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        public bool Enabled => isActiveAndEnabled;

        /// <summary>The name of the shape blended.</summary>
        public string Shape
        {
            get => shape;
            set => shape = value ?? string.Empty;
        }

        /// <summary>The serialized weight; a routed value overrides it.</summary>
        public float Weight
        {
            get => weight;
            set => weight = value;
        }

        /// <summary>The range the weight is clamped to.</summary>
        public Vector2 WeightRange
        {
            get => weightRange;
            set => weightRange = new Vector2(Mathf.Min(value.x, value.y), Mathf.Max(value.x, value.y));
        }

        /// <summary>A shared weight that replaces this deformer's own mask, or null.</summary>
        public AttributeWeightSource WeightSource
        {
            get => weightSource;
            set => weightSource = value;
        }

        /// <summary>The deformer's own mask, used when there is no <see cref="WeightSource"/>.</summary>
        public AttributeWeightSettings Mask
        {
            get => mask;
            set => mask = value;
        }

        /// <summary>The weight this update uses: the routed or serialized weight, clamped to the range.</summary>
        public float EffectiveWeight
        {
            get
            {
                float value = Controlled(WeightSlot, weight);
                return Mathf.Clamp(value, weightRange.x, weightRange.y);
            }
        }

        /// <summary>
        /// Why the shape does not show, or null. Set when the host's geometry has been driven and
        /// lacks the shape; see also <see cref="ProblemFor"/>.
        /// </summary>
        public string Problem => _problem;

        /// <summary>Everything that keeps this deformer from showing on <paramref name="host"/>, or null. For Inspectors.</summary>
        public string ProblemFor(IShapeHost host, GeometryResource geometry)
        {
            ShapeStage stage = host?.Shapes;
            if (stage == null)
                return "The host's geometry has no shapes. An imported model has them when it was exported " +
                       "with shape keys and its host uses its paths or the surface stage.";
            if (stage.Shapes.Find(shape) < 0)
                return $"The geometry has no shape called '{shape}'. It has: {stage.Shapes.DescribeNames()}.";
            AttributeWeight probe = new();
            if (weightSource != null)
                weightSource.Configure(probe, 0f);
            else
                probe.Configure(mask, 0f);
            return probe.Problem(geometry, AttributeDomain.Vertex);
        }

        public void Drive(ShapeStage shapes, float time)
        {
            Resolve(shapes.Shapes);
            if (_shapeIndex < 0)
                return;
            if (weightSource != null)
                weightSource.Configure(_mask, time);
            else
                _mask.Configure(mask, Controlled(PositionSlot, mask.position), Controlled(WidthSlot, mask.width),
                    Controlled(SpeedSlot, mask.speed), mask.amount, time);
            shapes.AddLayer(_shapeIndex, EffectiveWeight, _mask);
        }

        // Names resolve when the name or the geometry changes, not every update.
        private void Resolve(ShapeSetData shapes)
        {
            if (ReferenceEquals(shapes, _resolvedSet) &&
                string.Equals(shape, _resolvedName, System.StringComparison.Ordinal))
                return;
            _resolvedSet = shapes;
            _resolvedName = shape;
            _shapeIndex = shapes.Find(shape);
            _problem = _shapeIndex >= 0
                ? null
                : $"The geometry has no shape called '{shape}'. It has: {shapes.DescribeNames()}.";
        }

        protected override void OnEnable()
        {
            _resolvedSet = null;
            base.OnEnable();
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            if (weightRange.x > weightRange.y)
                weightRange = new Vector2(weightRange.y, weightRange.x);
            mask.width = Mathf.Max(0f, mask.width);
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as IShapeHost)?.RegisterShapeDriver(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as IShapeHost)?.UnregisterShapeDriver(this);
    }
}
