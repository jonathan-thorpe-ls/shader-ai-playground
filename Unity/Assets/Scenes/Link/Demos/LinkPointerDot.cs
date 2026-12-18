using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>Scene 4: a dot where a pointer stream touches the pad (its <c>world</c> field), lit by its pressure.</summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Pointer Dot")]
    public sealed class LinkPointerDot : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Renderer body;
        [SerializeField] private Vector3 lift = new(0f, 0.15f, 0f);
        [SerializeField] private Color lit = new(0.85f, 0.9f, 1f);
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);

        private ChannelFieldHandle _world, _pressure;
        private MaterialPropertyBlock _block;

        public void Configure(Renderer renderer, Color colour)
        {
            body = renderer;
            lit = colour;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _world = schema.TryGetHandle("world", out ChannelFieldHandle world) ? world : default;
            _pressure = schema.TryGetHandle("pressure", out ChannelFieldHandle pressure) ? pressure : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() { }

        private void Apply(in StreamView stream)
        {
            if (_world.IsValid) transform.position = stream.GetVector3(_world) + lift;
            float level = (_pressure.IsValid ? Mathf.Lerp(0.4f, 1f, stream.GetFloat(_pressure)) : 1f)
                          * (stream.IsReleased ? 1f - stream.TailProgress : 1f);
            _block ??= new MaterialPropertyBlock();
            LinkDemoGlow.Set(body, _block, dark, lit, level);
        }
    }
}
