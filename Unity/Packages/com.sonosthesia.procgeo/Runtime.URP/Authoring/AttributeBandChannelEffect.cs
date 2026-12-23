using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A soft band that sits on, or travels over, a per-vertex scalar: with distance
    /// from the root, a front running from root to tip. Its shape is the shared attribute
    /// weight's: a band, a front that keeps what it has passed, a ramp or everywhere. On a
    /// two-wide channel it writes the weight and the rim of the band or front.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Attribute Band Channel Effect")]
    public sealed class AttributeBandChannelEffect : ChannelEffectComponent
    {
        [SerializeField, Tooltip("A weight shared with other components on this host. When set, its shape, attribute, " +
                                 "range, position, width, speed and amount replace the ones below; amplitude still scales it.")]
        private AttributeWeightSource weightSource;
        [SerializeField, Tooltip("Band: round the position. Front: everything the position has passed. " +
                                 "Ramp: the attribute itself. Uniform: everywhere.")]
        private AttributeWeightShape shape = AttributeWeightShape.Band;
        [SerializeField, Tooltip("A per-vertex scalar attribute of the geometry, such as DistanceFromRoot.")]
        private string attribute = "DistanceFromRoot";
        [SerializeField, Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        private Vector2 range = Vector2.zero;
        [SerializeField, Tooltip("Where the band is, from 0 to 1 over the attribute's range.")]
        private float position;
        [SerializeField, Tooltip("How fast the band moves on its own, in ranges per second.")]
        private float speed;
        [SerializeField, Min(0f), Tooltip("Band: distance from the centre at which it fades to zero. Front: softness of its edge.")]
        private float width = 0.15f;
        [SerializeField] private float amplitude = 1f;
        [SerializeField, Tooltip("A band leaving at 1 re-enters at 0.")]
        private bool loop = true;
        [SerializeField, Tooltip("Ramp only: more where the attribute is smaller.")]
        private bool invert;

        private readonly AttributeBandChannelOperation _operation = new();
        private readonly AttributeWeight _sourceWeight = new();
        private string _attributeName;
        private AttributeId _attributeId;

        /// <summary>A shared weight that replaces this effect's own, or null.</summary>
        public AttributeWeightSource WeightSource
        {
            get => weightSource;
            set => weightSource = value;
        }

        public AttributeWeightShape Shape
        {
            get => shape;
            set => shape = value;
        }

        public bool Invert
        {
            get => invert;
            set => invert = value;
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

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = value;
        }

        public bool Loop
        {
            get => loop;
            set => loop = value;
        }

        private const int AmplitudeSlot = 0, PositionSlot = 1, WidthSlot = 2, SpeedSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("channelBand", "amplitude"),
            FloatParameter("channelBand", "position"),
            FloatParameter("channelBand", "width"),
            FloatParameter("channelBand", "speed"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override ChannelEffectOperation Operation => _operation;

        /// <summary>Why this effect's weight is zero everywhere on <paramref name="geometry"/>, or null. For Inspectors.</summary>
        public string WeightProblem(GeometryResource geometry)
        {
            AttributeWeight probe = new();
            if (weightSource != null)
                weightSource.Configure(probe, 0f);
            else
            {
                probe.Shape = shape;
                probe.SetAttribute(attribute);
            }
            return probe.Problem(geometry, AttributeDomain.Vertex);
        }

        protected override void Configure(in ChannelEffectContext context)
        {
            // The id is rebuilt only when the name changes, so a frame allocates nothing.
            if (!string.Equals(_attributeName, attribute, System.StringComparison.Ordinal))
            {
                _attributeName = attribute;
                _attributeId = string.IsNullOrWhiteSpace(attribute) ? default : new AttributeId(attribute);
            }
            _operation.Attribute = _attributeId;
            _operation.Minimum = range.x;
            _operation.Maximum = range.y;
            _operation.Centre = Controlled(PositionSlot, position) +
                Controlled(SpeedSlot, speed) * context.Time;
            _operation.Width = Mathf.Max(0f, Controlled(WidthSlot, width));
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Loop = loop;
            _operation.Shape = shape;
            _operation.Invert = invert;
            if (weightSource != null)
            {
                weightSource.Configure(_sourceWeight, context.Time);
                _operation.Shape = _sourceWeight.Shape;
                _operation.Attribute = _sourceWeight.Attribute;
                _operation.Minimum = _sourceWeight.Minimum;
                _operation.Maximum = _sourceWeight.Maximum;
                _operation.Centre = _sourceWeight.Position;
                _operation.Width = _sourceWeight.Width;
                _operation.Loop = _sourceWeight.Loop;
                _operation.Invert = _sourceWeight.Invert;
                _operation.Amplitude *= _sourceWeight.Amount;
            }
        }
    }
}
