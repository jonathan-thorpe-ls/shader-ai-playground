using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A channel effect scaled by an attribute weight (model importer phase 2, M9b): its own,
    /// or an <see cref="AttributeWeightSource"/> shared with deformers and other effects, so a
    /// look stays on the motion it marks.
    /// </summary>
    public abstract class AttributeWeightedChannelEffect : ChannelEffectComponent
    {
        [SerializeField, Tooltip("A weight shared with other components on this host. When set, it replaces the weight below.")]
        private AttributeWeightSource weightSource;
        [SerializeField, Tooltip("Where the effect writes: everywhere, round a band, behind a front, or by the attribute itself.")]
        private AttributeWeightSettings weight = AttributeWeightSettings.Default("SurfaceDistance", AttributeWeightShape.Uniform);

        protected abstract AttributeWeightedChannelOperation WeightedOperation { get; }

        protected sealed override ChannelEffectOperation Operation => WeightedOperation;

        /// <summary>A shared weight that replaces this effect's own, or null.</summary>
        public AttributeWeightSource WeightSource
        {
            get => weightSource;
            set => weightSource = value;
        }

        /// <summary>The effect's own weight, used when there is no <see cref="WeightSource"/>.</summary>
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

        /// <summary>Everything that makes this effect write 0 on <paramref name="geometry"/>, or null.</summary>
        public virtual string Problem(GeometryResource geometry) => WeightProblem(geometry);

        /// <summary>Configures the weight on the channel clock, from the source or the effect's own settings.</summary>
        protected void ConfigureWeight(float time)
        {
            AttributeWeight target = WeightedOperation.Weight;
            if (weightSource != null)
                weightSource.Configure(target, time);
            else
                target.Configure(weight, time);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            weight.width = Mathf.Max(0f, weight.width);
        }
    }
}
