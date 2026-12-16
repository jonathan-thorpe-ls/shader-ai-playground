using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Moves the regions of region-bound geometry (the plates of a fractured shell) as
    /// rigid pieces: each lifts along its axis, drifts, spins, tumbles and scales by a
    /// weight. The weight is the same for every region, or follows a per-region scalar
    /// of the geometry so that a wave or a front crosses the regions as the position
    /// moves. The spatial falloff, when enabled, limits it to regions near this transform.
    /// </summary>
    public sealed class RegionMotionDeformer : SpatialDeformerComponent, IRegionDeformer
    {
        [SerializeField] private bool deformationEnabled = true;
        [SerializeField, Tooltip("Uniform moves every region. Band moves the regions round the position and lets " +
            "them settle behind it. Front moves every region the position has passed.")]
        private RegionWeightShape shape = RegionWeightShape.Band;
        [SerializeField, Tooltip("A per-region scalar attribute of the geometry, such as RegionOrder. Not used by Uniform.")]
        private string attribute = "RegionOrder";
        [SerializeField, Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        private Vector2 range = Vector2.zero;
        [SerializeField, Tooltip("Where the band or front is, from 0 to 1 over the attribute's range.")]
        private float position;
        [SerializeField, Tooltip("How fast the band or front moves on its own, in ranges per second.")]
        private float speed;
        [SerializeField, Min(0f), Tooltip("Band: distance from the position at which it fades to zero. Front: softness of its edge.")]
        private float width = 0.2f;
        [SerializeField, Tooltip("Band only: a band leaving at 1 re-enters at 0.")]
        private bool loop;
        [SerializeField, Tooltip("Scales the weight of every region. 0 leaves the geometry at rest.")]
        private float amount = 1f;

        [Header("Motion at weight 1")]
        [SerializeField, Tooltip("Distance along each region's axis (outward for a shell), in geometry units.")]
        private float lift = 0.3f;
        [SerializeField, Tooltip("Offset of every region, in this transform's space.")]
        private Vector3 drift = Vector3.zero;
        [SerializeField, Tooltip("Turn about each region's axis, in degrees.")]
        private float spin;
        [SerializeField, Tooltip("Turn about a direction of each region's own, in degrees.")]
        private float tumble;
        [SerializeField, Min(0f), Tooltip("Scale about each region's centre. 1 keeps its size.")]
        private float scale = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("How much less than the full motion a region may get, region by region.")]
        private float variation;
        [SerializeField] private int seed;

        private readonly RegionMotionOperation _operation = new();
        private string _attributeName;

        public bool DeformationEnabled
        {
            get => deformationEnabled;
            set => deformationEnabled = value;
        }

        public RegionWeightShape Shape
        {
            get => shape;
            set => shape = value;
        }

        public string Attribute
        {
            get => attribute;
            set => attribute = value;
        }

        public float Position
        {
            get => position;
            set => position = value;
        }

        public float Speed
        {
            get => speed;
            set => speed = value;
        }

        public float Width
        {
            get => width;
            set => width = Mathf.Max(0f, value);
        }

        public bool Loop
        {
            get => loop;
            set => loop = value;
        }

        public float Amount
        {
            get => amount;
            set => amount = value;
        }

        public float Lift
        {
            get => lift;
            set => lift = value;
        }

        public Vector3 Drift
        {
            get => drift;
            set => drift = value;
        }

        public float Spin
        {
            get => spin;
            set => spin = value;
        }

        public float Tumble
        {
            get => tumble;
            set => tumble = value;
        }

        public float Scale
        {
            get => scale;
            set => scale = Mathf.Max(0f, value);
        }

        public float Variation
        {
            get => variation;
            set => variation = Mathf.Clamp01(value);
        }

        public int Seed
        {
            get => seed;
            set => seed = value;
        }

        public bool Enabled => isActiveAndEnabled && deformationEnabled;

        private const int AmountSlot = 0, PositionSlot = 1, WidthSlot = 2, SpeedSlot = 3,
            LiftSlot = 4, SpinSlot = 5, TumbleSlot = 6, ScaleSlot = 7, DriftSlot = 8;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("regionMotion", "amount"),
            FloatParameter("regionMotion", "position"),
            FloatParameter("regionMotion", "width"),
            FloatParameter("regionMotion", "speed"),
            FloatParameter("regionMotion", "lift"),
            FloatParameter("regionMotion", "spin"),
            FloatParameter("regionMotion", "tumble"),
            FloatParameter("regionMotion", "scale"),
            Vector3Parameter("regionMotion", "drift"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        public void Record(CommandBuffer command, in RegionDeformerContext context)
        {
            IPathDeformerHost host = ResolveTarget();
            if (host == null) return;
            // The id is rebuilt only when the name changes, so a frame allocates nothing.
            if (!string.Equals(_attributeName, attribute, System.StringComparison.Ordinal))
            {
                _attributeName = attribute;
                _operation.Attribute = string.IsNullOrWhiteSpace(attribute) ? default : new AttributeId(attribute);
            }
            _operation.Source = ResolveSource(host);
            _operation.Shape = shape;
            _operation.Minimum = range.x;
            _operation.Maximum = range.y;
            _operation.Position = Controlled(PositionSlot, position) +
                Controlled(SpeedSlot, speed) * context.Time;
            _operation.Width = Mathf.Max(0f, Controlled(WidthSlot, width));
            _operation.Loop = loop;
            _operation.Amount = Controlled(AmountSlot, amount);
            _operation.Lift = Controlled(LiftSlot, lift);
            _operation.Drift = host.transform.InverseTransformVector(
                transform.TransformVector(Controlled(DriftSlot, drift)));
            _operation.SpinRadians = Controlled(SpinSlot, spin) * Mathf.Deg2Rad;
            _operation.TumbleRadians = Controlled(TumbleSlot, tumble) * Mathf.Deg2Rad;
            _operation.Scale = Mathf.Max(0f, Controlled(ScaleSlot, scale));
            _operation.Variation = variation;
            _operation.Seed = seed;
            _operation.Record(command, context);
        }

        /// <summary>
        /// Why this component moves nothing on its host, or <c>null</c> when it can.
        /// For Inspectors and tests: it allocates.
        /// </summary>
        public string Problem()
        {
            if (ResolveTarget() is not ProceduralMeshRenderer host)
                return "No host found. Put this component on a Procedural Mesh Renderer or one of its children.";
            if (!host.IsGenerated)
                return null;
            if (host.RegionDeformation == null)
                return $"The geometry of '{host.name}' is not region-bound, so it has no regions to move.";
            if (shape == RegionWeightShape.Uniform)
                return null;
            if (string.IsNullOrWhiteSpace(attribute))
                return $"A {shape} needs a per-region scalar attribute to travel over.";
            if (!host.Resource.Attributes.TryGet(new AttributeId(attribute), out AttributeSet.Entry entry))
                return $"The geometry has no attribute '{attribute}'.";
            if (entry.Descriptor.Domain != AttributeDomain.Region ||
                entry.Descriptor.Format != AttributeFormat.Float)
                return $"Attribute '{attribute}' is {entry.Descriptor.Domain} {entry.Descriptor.Format}; " +
                       "a band or front needs a per-region scalar.";
            return null;
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as IRegionDeformerHost)?.RegisterRegionDeformer(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as IRegionDeformerHost)?.UnregisterRegionDeformer(this);

        private void OnDrawGizmosSelected() => DrawSpatialGizmos(new Color(1f, 0.6f, 0.2f, 0.9f));
    }
}
