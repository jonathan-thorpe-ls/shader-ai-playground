using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    public enum StreamPlacementMode
    {
        /// <summary>At a Vector3 field, plus the offset.</summary>
        Vector3Field,
        /// <summary>Along the line from <c>from</c> to <c>to</c>, by a float field taken over a range.</summary>
        FloatAlongLine,
        /// <summary>By the strand's index: <c>from</c> plus the strand times <c>spacing</c>.</summary>
        Strand,
    }

    /// <summary>
    /// Places its object for its stream (plan §5.6): at a Vector3 field, along a line by a float
    /// field, or by the strand. Follows the stream while it is live and stays where it was over
    /// the tail.
    /// </summary>
    public sealed class StreamPlacement : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private StreamPlacementMode mode = StreamPlacementMode.Vector3Field;
        [SerializeField] private string field = "world";
        [SerializeField] private Vector3 from = new(-5f, 0f, 0f);
        [SerializeField] private Vector3 to = new(5f, 0f, 0f);
        [Tooltip("The field's values at 'from' and at 'to'.")]
        [SerializeField] private Vector2 range = new(0f, 1f);
        [SerializeField] private Vector3 spacing = new(1f, 0f, 0f);
        [SerializeField] private Vector3 offset;

        private ChannelFieldHandle _field;

        public StreamPlacementMode Mode => mode;

        public void Configure(StreamPlacementMode placement, string fieldName, Vector3 start = default, Vector3 end = default,
            Vector2 valueRange = default, Vector3 strandSpacing = default, Vector3 added = default)
        {
            mode = placement;
            field = fieldName;
            from = start;
            to = end;
            range = valueRange == default ? new Vector2(0f, 1f) : valueRange;
            spacing = strandSpacing;
            offset = added;
        }

        /// <summary>Where a stream puts the object.</summary>
        public Vector3 PlaceOf(in StreamView stream) => mode switch
        {
            StreamPlacementMode.Vector3Field => stream.GetVector3(_field) + offset,
            StreamPlacementMode.FloatAlongLine =>
                Vector3.LerpUnclamped(from, to, Mathf.InverseLerp(range.x, range.y, stream.GetFloat(_field))) + offset,
            _ => from + spacing * stream.Strand + offset,
        };

        public void OnStreamBegin(in StreamView stream)
        {
            _field = stream.Channel.Schema.TryGetHandle(field, out ChannelFieldHandle handle) ? handle : default;
            transform.position = PlaceOf(stream);
        }

        public void OnStreamUpdate(in StreamView stream)
        {
            if (stream.IsLive)
                transform.position = PlaceOf(stream);
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree() { }
    }
}
