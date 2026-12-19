using System.Globalization;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scene 2: a dot at a stream's position (a vector3 field, in the world or in the
    /// frame of the pool's parent, which is not scaled), moved by an offset, lit while it lives; with a label, the stream's age
    /// when it arrived: for a stream that came back through the hub, its delay from the stroke
    /// it copies, since the bridge begins it at the hub's time of its source.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Stream Dot")]
    public sealed class LinkStreamDot : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private string field = "world";
        [Tooltip("The field is in the frame of this object's parent, not the world.")]
        [SerializeField] private bool local;
        [SerializeField] private Vector3 offset;
        [Tooltip("Multiplies the position before the offset: (1, 0, 1) draws it on the floor of its frame.")]
        [SerializeField] private Vector3 mask = Vector3.one;
        [SerializeField] private Renderer body;
        [SerializeField] private TextMesh age;
        [SerializeField] private Color lit = new(0.85f, 0.9f, 1f);
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);

        private ChannelFieldHandle _position;
        private MaterialPropertyBlock _block;

        /// <summary>The age of the last stream at its begin, in seconds.</summary>
        public float AgeAtBegin { get; private set; }

        public void Configure(string positionField, bool inParent, Vector3 shift, Renderer renderer, TextMesh ageLabel, Color colour, Vector3? positionMask = null)
        {
            mask = positionMask ?? Vector3.one;
            field = positionField;
            local = inParent;
            offset = shift;
            body = renderer;
            age = ageLabel;
            lit = colour;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            _position = stream.Channel.Schema.TryGetHandle(field, out ChannelFieldHandle h) ? h : default;
            AgeAtBegin = stream.Age;
            if (age != null) age.text = (AgeAtBegin * 1000f).ToString("0", CultureInfo.InvariantCulture) + " ms";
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
            if (_position.IsValid)
            {
                Vector3 p = Vector3.Scale(stream.GetVector3(_position), mask) + offset;
                if (local) transform.localPosition = p;
                else transform.position = p;
            }
            float level = stream.IsReleased ? 1f - stream.TailProgress : 1f;
            _block ??= new MaterialPropertyBlock();
            LinkDemoGlow.Set(body, _block, dark, lit, level);
        }
    }
}
