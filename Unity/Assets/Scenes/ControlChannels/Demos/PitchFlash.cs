using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A flash over the target a stream met (Control Channels Phase 7, scene
    /// <c>1 Pitched Targets</c>): placed over the endpoint the stream's <c>source</c> names, it
    /// shows the <c>pitch</c> read from the stream, as a number and as a hue (the pitch class:
    /// every C is red), lit while the stream lives and fading over its tail. It reads the stream
    /// only, never the target's <see cref="ContactPitch"/>: what it shows is what the channel carries.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PitchFlash : MonoBehaviour, IStreamHandler
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer lamp;
        [SerializeField] private TextMesh text;
        [SerializeField] private Vector3 offset = new(0f, 0.2f, 0f);
        [SerializeField] private float intensity = 2f;

        private MaterialPropertyBlock _block;
        private ChannelFieldHandle _source, _pitch;
        private float _shown = float.NaN;

        /// <summary>The pitch read from the current stream; NaN before one.</summary>
        public float Pitch { get; private set; } = float.NaN;
        /// <summary>The endpoint the current stream's <c>source</c> names (0 for none).</summary>
        public int Target { get; private set; }
        public float Level { get; private set; }
        public TextMesh Text => text;

        public void Configure(Renderer light, TextMesh label, Vector3 above, float emission = 2f)
        {
            lamp = light;
            text = label;
            offset = above;
            intensity = emission;
        }

        /// <summary>The colour of a pitch: its pitch class around the hue circle.</summary>
        public static Color ColorOf(float pitch) => Color.HSVToRGB(Mathf.Repeat(pitch / 12f, 1f), 0.7f, 1f);

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _source = schema.TryGetHandle("source", ChannelFieldType.Id, out ChannelFieldHandle source) ? source : default;
            _pitch = schema.TryGetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float, out ChannelFieldHandle pitch) ? pitch : default;
            Target = _source.IsValid ? stream.GetId(_source) : 0;
            Pitch = _pitch.IsValid ? stream.GetFloat(_pitch) : float.NaN;
            if (InteractionEndpoints.TryGet(Target, out InteractionEndpoint endpoint))
                transform.position = endpoint.transform.position + offset;
            if (text != null && Pitch != _shown)
            {
                _shown = Pitch;
                text.text = float.IsNaN(Pitch) ? "?" : Pitch.ToString("0.##");
                text.color = float.IsNaN(Pitch) ? Color.white : ColorOf(Pitch);
            }
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree()
        {
            Level = 0f;
            Target = 0;
            Pitch = float.NaN;
        }

        private void Apply(in StreamView stream)
        {
            Level = stream.IsReleased ? 1f - stream.TailProgress : 1f;
            if (lamp == null) return;
            Color lit = float.IsNaN(Pitch) ? Color.white : ColorOf(Pitch);
            _block ??= new MaterialPropertyBlock();
            lamp.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, lit * Mathf.Max(0.2f, Level));
            _block.SetColor(EmissionColor, lit * (Level * intensity));
            lamp.SetPropertyBlock(_block);
            lamp.transform.localScale = Vector3.one * (0.04f + 0.04f * Level);
        }
    }
}
