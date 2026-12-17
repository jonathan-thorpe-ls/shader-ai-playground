using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Midi.Demos
{
    /// <summary>
    /// A stream of the <c>note</c> schema, on an object of a stream pool (scenes 3 to 5): its
    /// pitch and bend move it along a row, its velocity lifts it, its pressure sizes it, its slide
    /// colours it, and it fades over the tail. Fields it does not find are left at rest.
    /// </summary>
    [AddComponentMenu("Sonosthesia/MIDI/Demos/Note Stream View")]
    public sealed class NoteStreamView : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Renderer body;
        [SerializeField] private Vector3 from = new(-6f, 0.5f, 0f);
        [SerializeField] private Vector3 to = new(6f, 0.5f, 0f);
        [SerializeField] private Vector2 pitches = new(36f, 96f);
        [SerializeField] private float lift = 1.5f;
        [SerializeField] private Vector2 sizes = new(0.3f, 1.1f);
        [Tooltip("The hue at slide 0; slide 1 moves it by the span below.")]
        [SerializeField] private float hue = 0.6f;
        [SerializeField] private float hueSpan = -0.6f;
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);

        private ChannelFieldHandle _pitch, _bend, _velocity, _pressure, _slide;
        private MaterialPropertyBlock _block;

        /// <summary>The pitch shown last, bend included.</summary>
        public float Pitch { get; private set; }

        public void Configure(Renderer renderer, Vector3 left, Vector3 right, Vector2 pitchRange, float baseHue, float span)
        {
            body = renderer;
            from = left;
            to = right;
            pitches = pitchRange;
            hue = baseHue;
            hueSpan = span;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _pitch = Handle(schema, "pitch");
            _bend = Handle(schema, "bend");
            _velocity = Handle(schema, "velocity");
            _pressure = Handle(schema, "pressure");
            _slide = Handle(schema, "slide");
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree()
        {
            _block ??= new MaterialPropertyBlock();
            DemoGlow.Set(body, _block, dark, dark, 0f);
        }

        private static ChannelFieldHandle Handle(ChannelSchema schema, string name) =>
            schema.TryGetHandle(name, out ChannelFieldHandle handle) && handle.Type == ChannelFieldType.Float ? handle : default;

        private static float Read(in StreamView stream, ChannelFieldHandle handle, float otherwise) =>
            handle.IsValid ? stream.GetFloat(handle) : otherwise;

        private void Apply(in StreamView stream)
        {
            Pitch = Read(stream, _pitch, 60f) + Read(stream, _bend, 0f);
            float velocity = Read(stream, _velocity, 0.8f);
            float pressure = Read(stream, _pressure, 0f);
            float slide = Read(stream, _slide, 0f);
            float level = stream.IsReleased ? 1f - stream.TailProgress : 1f;
            float along = Mathf.InverseLerp(pitches.x, pitches.y, Pitch);
            transform.position = Vector3.LerpUnclamped(from, to, along) + Vector3.up * (velocity * lift);
            if (body != null) body.transform.localScale = Vector3.one * Mathf.Lerp(sizes.x, sizes.y, pressure);
            _block ??= new MaterialPropertyBlock();
            DemoGlow.Set(body, _block, dark, DemoGlow.Hue(hue + slide * hueSpan), level * Mathf.Lerp(0.5f, 1f, velocity));
        }
    }
}
