using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    // The ten-line handler of Demos.md §2: on the prefab of a StreamPool, it raises its object by
    // the stream's 'level', stands it on its strand's place in a row, and lays it flat over the tail.
    public sealed class ExampleLevelHandler : MonoBehaviour, IStreamHandler
    {
        private ChannelFieldHandle _level;

        public void OnStreamBegin(in StreamView stream)
        {
            _level = stream.Channel.Schema.GetHandle("level");
            OnStreamUpdate(stream);
        }

        public void OnStreamUpdate(in StreamView stream) =>
            transform.localPosition = new Vector3(stream.Strand, stream.GetFloat(_level) * (1f - stream.TailProgress), 0f);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }
        public void OnStreamFree() { }
    }
}
