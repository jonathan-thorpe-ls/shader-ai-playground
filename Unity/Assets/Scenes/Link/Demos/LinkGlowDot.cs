using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scene 3: a stream of the <c>glow</c> schema drawn as a disc on the floor, at its
    /// <c>where</c>, of its <c>tint</c>, as bright as its <c>level</c> and as wide as its
    /// <c>size</c> (a diameter in metres). Every value comes from the hub's mapping, so editing the
    /// route in the hub's window changes what is drawn. The disc fades over the channel's tail.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Glow Dot")]
    public sealed class LinkGlowDot : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Renderer body;
        [Tooltip("Lifts the disc off the floor, in metres.")]
        [SerializeField] private float lift = 0.003f;
        [SerializeField] private float thickness = 0.004f;
        [SerializeField] private Color dark = new(0.05f, 0.05f, 0.06f);
        [Tooltip("Dims the disc through its stream's tail. Off where the level itself falls through the tail, as when a graph map holds the stream (Link Phase 4).")]
        [SerializeField] private bool fadeInTail = true;

        private ChannelFieldHandle _where, _tint, _level, _size;
        private MaterialPropertyBlock _block;

        /// <summary>The values drawn last, for tests.</summary>
        public Vector3 Where { get; private set; }
        public Color Tint { get; private set; }
        public float Level { get; private set; }
        public float Size { get; private set; }

        private void OnEnable() => LinkGlowSchema.EnsureRegistered();

        public void Configure(Renderer renderer, float liftAbove = 0.003f, float discThickness = 0.004f, bool dimInTail = true)
        {
            body = renderer;
            fadeInTail = dimInTail;
            lift = liftAbove;
            thickness = discThickness;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _where = schema.TryGetHandle(LinkGlowSchema.Fields.Where, out ChannelFieldHandle w) ? w : default;
            _tint = schema.TryGetHandle(LinkGlowSchema.Fields.Tint, out ChannelFieldHandle t) ? t : default;
            _level = schema.TryGetHandle(LinkGlowSchema.Fields.Level, out ChannelFieldHandle l) ? l : default;
            _size = schema.TryGetHandle(LinkGlowSchema.Fields.Size, out ChannelFieldHandle s) ? s : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() { }

        private void Apply(in StreamView stream)
        {
            // A channel hub disabled as its scene unloads ends its streams after the pool's
            // instances are destroyed: nothing to draw then.
            if (this == null) return;
            Where = _where.IsValid ? stream.GetVector3(_where) : Vector3.zero;
            Tint = _tint.IsValid ? stream.GetColor(_tint) : Color.white;
            Level = _level.IsValid ? stream.GetFloat(_level) : 1f;
            Size = _size.IsValid ? stream.GetFloat(_size) : 0.1f;
            transform.position = Where + new Vector3(0f, lift, 0f);
            float d = Mathf.Max(0.001f, Size);
            transform.localScale = new Vector3(d, thickness, d);
            float fade = fadeInTail && stream.IsReleased ? 1f - stream.TailProgress : 1f;
            _block ??= new MaterialPropertyBlock();
            LinkDemoGlow.Set(body, _block, dark, Tint, Level * fade, 2f);
        }
    }
}
