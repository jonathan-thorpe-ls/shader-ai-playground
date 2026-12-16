using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A soft band that sits on, or travels over, a per-vertex scalar: with distance
    /// from the root, a front running from root to tip.
    /// </summary>
    public sealed class AttributeBandChannelEffect : ChannelEffectComponent
    {
        [SerializeField, Tooltip("A per-vertex scalar attribute of the geometry, such as DistanceFromRoot.")]
        private string attribute = "DistanceFromRoot";
        [SerializeField, Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        private Vector2 range = Vector2.zero;
        [SerializeField, Tooltip("Where the band is, from 0 to 1 over the attribute's range.")]
        private float position;
        [SerializeField, Tooltip("How fast the band moves on its own, in ranges per second.")]
        private float speed;
        [SerializeField, Min(0f), Tooltip("Distance from the centre at which the band fades to zero.")]
        private float width = 0.15f;
        [SerializeField] private float amplitude = 1f;
        [SerializeField, Tooltip("A band leaving at 1 re-enters at 0.")]
        private bool loop = true;

        private readonly AttributeBandChannelOperation _operation = new();
        private string _attributeName;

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

        protected override void Configure(in ChannelEffectContext context)
        {
            // The id is rebuilt only when the name changes, so a frame allocates nothing.
            if (!string.Equals(_attributeName, attribute, System.StringComparison.Ordinal))
            {
                _attributeName = attribute;
                _operation.Attribute = string.IsNullOrWhiteSpace(attribute) ? default : new AttributeId(attribute);
            }
            _operation.Minimum = range.x;
            _operation.Maximum = range.y;
            _operation.Centre = Controlled(PositionSlot, position) +
                Controlled(SpeedSlot, speed) * context.Time;
            _operation.Width = Mathf.Max(0f, Controlled(WidthSlot, width));
            _operation.Amplitude = Controlled(AmplitudeSlot, amplitude);
            _operation.Loop = loop;
        }
    }
}
