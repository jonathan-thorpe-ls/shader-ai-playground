using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A vertex deformer whose strength at each vertex is an attribute weight (model importer
    /// phase 2, M9a): its own, or a <see cref="AttributeWeightSource"/> shared with other
    /// components so that a swelling and its glow stay together.
    /// </summary>
    public abstract class AttributeWeightedVertexDeformer : VertexDeformerComponent
    {
        [SerializeField, Tooltip("A weight shared with other components on this host. When set, it replaces the weight below.")]
        private AttributeWeightSource weightSource;
        [SerializeField, Tooltip("Where the deformer acts: everywhere, round a band, behind a front, or by the attribute itself.")]
        private AttributeWeightSettings weight = AttributeWeightSettings.Default("ArrivalTime");

        protected abstract VertexAttributeDeformerOperation WeightedOperation { get; }

        protected sealed override VertexDeformerOperation Operation => WeightedOperation;

        /// <summary>A shared weight that replaces this deformer's own, or null.</summary>
        public AttributeWeightSource WeightSource
        {
            get => weightSource;
            set => weightSource = value;
        }

        /// <summary>The deformer's own weight, used when there is no <see cref="WeightSource"/>.</summary>
        public AttributeWeightSettings Weight
        {
            get => weight;
            set => weight = value;
        }

        /// <summary>Why the weight is zero everywhere on <paramref name="geometry"/>, or null. For Inspectors.</summary>
        public string WeightProblem(GeometryResource geometry)
        {
            AttributeWeight probe = new();
            if (weightSource != null)
                weightSource.Configure(probe, 0f);
            else
                probe.Configure(weight, 0f);
            return probe.Problem(geometry, AttributeDomain.Vertex);
        }

        /// <summary>
        /// Everything that makes this deformer do nothing on <paramref name="geometry"/>, or
        /// null. Subclasses add their own attribute checks.
        /// </summary>
        public virtual string Problem(GeometryResource geometry) => WeightProblem(geometry);

        /// <summary>
        /// Configures the weight at <paramref name="time"/>, with the controlled position, width
        /// and speed of the subclass (pass the serialized values when it has no slots for them).
        /// </summary>
        protected void ConfigureWeight(float time, float position, float width, float speed)
        {
            AttributeWeight target = WeightedOperation.Weight;
            if (weightSource != null)
                weightSource.Configure(target, time);
            else
                target.Configure(weight, position, width, speed, weight.amount, time);
        }

        protected float WeightPosition => weight.position;
        protected float WeightWidth => weight.width;
        protected float WeightSpeed => weight.speed;

        protected override void OnValidate()
        {
            base.OnValidate();
            weight.width = Mathf.Max(0f, weight.width);
        }
    }
}
