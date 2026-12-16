using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Lights a renderer for its stream (plan §5.6): the colour and emission, through a property
    /// block, from a float field (1 without one), faded to dark over the tail. A hue field, if
    /// named, sets the colour.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class StreamGlow : MonoBehaviour, IStreamHandler
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer target;
        [Tooltip("A float field 0 to 1; empty: fully lit while live.")]
        [SerializeField] private string field = "";
        [Tooltip("A float field 0 to 1 that sets the hue; empty: the colour below.")]
        [SerializeField] private string hueField = "";
        [SerializeField] private Color color = new(1f, 0.6f, 0.2f);
        [SerializeField] private Color dark = new(0.08f, 0.08f, 0.1f);
        [SerializeField] private float intensity = 3f;

        private MaterialPropertyBlock _block;
        private ChannelFieldHandle _field, _hue;

        /// <summary>The level applied last, 0 to 1: the field's value faded over the tail.</summary>
        public float Level { get; private set; }

        public void Configure(Renderer renderer, string levelField, Color litColor, float emission = 3f, string hue = "")
        {
            target = renderer;
            field = levelField;
            color = litColor;
            intensity = emission;
            hueField = hue;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _field = !string.IsNullOrEmpty(field) && schema.TryGetHandle(field, out ChannelFieldHandle level) ? level : default;
            _hue = !string.IsNullOrEmpty(hueField) && schema.TryGetHandle(hueField, out ChannelFieldHandle hue) ? hue : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() => Set(0f, color);

        private void Apply(in StreamView stream)
        {
            float level = _field.IsValid ? Mathf.Clamp01(stream.GetFloat(_field)) : 1f;
            if (stream.IsReleased)
                level *= 1f - stream.TailProgress;
            Color lit = _hue.IsValid ? Color.HSVToRGB(Mathf.Repeat(stream.GetFloat(_hue), 1f), 0.75f, 1f) : color;
            Set(level, lit);
        }

        private void Set(float level, Color lit)
        {
            Level = level;
            if (target == null) return;
            _block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, Color.Lerp(dark, lit, level));
            _block.SetColor(EmissionColor, lit * (level * intensity));
            target.SetPropertyBlock(_block);
        }
    }
}
