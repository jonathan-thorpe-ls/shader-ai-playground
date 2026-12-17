using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A line per touch stream between its two endpoints (Control Channels Phase 3, scene 4): the
    /// <c>source</c> and <c>actor</c> fields are endpoint identifiers, and the endpoint registry
    /// gives their objects. The line follows both while the stream lives and fades over the tail.
    /// </summary>
    public sealed class TouchLine : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private LineRenderer line;
        [SerializeField] private float width = 0.015f;

        private ChannelFieldHandle _source, _actor;
        private Color _start, _end;

        public LineRenderer Line => line;

        /// <summary>The endpoints found at the last update; false when either is missing.</summary>
        public bool Connected { get; private set; }

        public void Configure(LineRenderer renderer, float lineWidth)
        {
            line = renderer;
            width = lineWidth;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _source = schema.TryGetHandle(ChannelSchemas.TouchFields.Source, out ChannelFieldHandle source) ? source : default;
            _actor = schema.TryGetHandle(ChannelSchemas.TouchFields.Actor, out ChannelFieldHandle actor) ? actor : default;
            if (line == null) return;
            _start = line.startColor;
            _end = line.endColor;
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.enabled = true;
            Follow(stream, 1f);
        }

        public void OnStreamUpdate(in StreamView stream)
        {
            if (line == null) return;
            Follow(stream, stream.IsReleased ? 1f - stream.TailProgress : 1f);
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree()
        {
            Connected = false;
            if (line != null) line.enabled = false;
        }

        private void Follow(in StreamView stream, float fade)
        {
            Connected = InteractionEndpoints.TryGet(stream.GetId(_source), out InteractionEndpoint source)
                        & InteractionEndpoints.TryGet(stream.GetId(_actor), out InteractionEndpoint actor);
            if (!Connected) return;
            line.SetPosition(0, source.transform.position);
            line.SetPosition(1, actor.transform.position);
            line.startColor = new Color(_start.r, _start.g, _start.b, _start.a * fade);
            line.endColor = new Color(_end.r, _end.g, _end.b, _end.a * fade);
        }
    }
}
