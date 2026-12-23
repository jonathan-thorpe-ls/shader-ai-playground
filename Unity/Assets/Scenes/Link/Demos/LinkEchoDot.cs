using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// A stream of a pointer channel written by a graph (Link Phase 4, scene <c>4 One Graph Two
    /// Places</c>), drawn as a ball at its <c>world</c> moved by an offset, as wide and as bright as
    /// its <c>pressure</c>. Keeps the stream's <c>pointer</c> so that the streams of two channels
    /// written by the same graph can be paired.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Echo Dot")]
    public sealed class LinkEchoDot : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Vector3 offset;
        [SerializeField] private Renderer body;
        [SerializeField] private float least = 0.04f;
        [SerializeField] private float most = 0.22f;
        [SerializeField] private Color lit = new(0.85f, 0.9f, 1f);
        [SerializeField] private Color dark = new(0.08f, 0.08f, 0.1f);

        private ChannelFieldHandle _world, _pressure, _pointer;
        private MaterialPropertyBlock _block;

        public int Pointer { get; private set; }
        public Vector3 World { get; private set; }
        public float Pressure { get; private set; }

        public void Configure(Vector3 shift, Renderer renderer, Color colour, float smallest = 0.04f, float largest = 0.22f)
        {
            offset = shift;
            body = renderer;
            lit = colour;
            least = smallest;
            most = largest;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _world = schema.TryGetHandle(ChannelSchemas.PointerFields.World, out ChannelFieldHandle w) ? w : default;
            _pressure = schema.TryGetHandle(ChannelSchemas.PointerFields.Pressure, out ChannelFieldHandle p) ? p : default;
            _pointer = schema.TryGetHandle(ChannelSchemas.PointerFields.Pointer, out ChannelFieldHandle i) ? i : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() { }

        private void Apply(in StreamView stream)
        {
            if (this == null) return;
            Pointer = _pointer.IsValid ? stream.GetId(_pointer) : 0;
            World = _world.IsValid ? stream.GetVector3(_world) : Vector3.zero;
            Pressure = _pressure.IsValid ? stream.GetFloat(_pressure) : 0f;
            transform.position = World + offset;
            transform.localScale = Vector3.one * Mathf.Lerp(least, most, Mathf.Clamp01(Pressure));
            _block ??= new MaterialPropertyBlock();
            LinkDemoGlow.Set(body, _block, dark, lit, Mathf.Clamp01(Pressure), 2f);
        }
    }
}
