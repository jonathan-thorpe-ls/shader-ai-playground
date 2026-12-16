using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A line between two Vector3 fields of its stream (plan §5.6), for example from
    /// <c>startWorld</c> to <c>world</c>; it thins to nothing over the tail.
    /// </summary>
    public sealed class StreamLine : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private LineRenderer line;
        [SerializeField] private string fromField = "startWorld";
        [SerializeField] private string toField = "world";
        [SerializeField] private float width = 0.05f;
        [Tooltip("Added to both ends, to lift the line off a surface.")]
        [SerializeField] private Vector3 lift;

        private ChannelFieldHandle _from, _to;

        public LineRenderer Line => line;

        public void Configure(LineRenderer renderer, string start, string end, float lineWidth = 0.05f, Vector3 raise = default)
        {
            line = renderer;
            fromField = start;
            toField = end;
            width = lineWidth;
            lift = raise;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _from = schema.TryGetHandle(fromField, out ChannelFieldHandle from) ? from : default;
            _to = schema.TryGetHandle(toField, out ChannelFieldHandle to) ? to : default;
            if (line == null) return;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.enabled = true;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree()
        {
            if (line != null) line.enabled = false;
        }

        private void Apply(in StreamView stream)
        {
            if (line == null) return;
            line.SetPosition(0, stream.GetVector3(_from) + lift);
            line.SetPosition(1, stream.GetVector3(_to) + lift);
            line.widthMultiplier = width * (stream.IsReleased ? 1f - stream.TailProgress : 1f);
        }
    }
}
