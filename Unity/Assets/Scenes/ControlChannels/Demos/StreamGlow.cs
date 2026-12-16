using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Lights a renderer for its stream (plan §5.6): the colour and emission, through a property
    /// block, from a float field (1 without one), faded to dark over the tail. A hue field, if
    /// named, sets the colour; a colour field, if named, sets it instead, and a second float field,
    /// if named, multiplies the level (Phase 2, scene 1: an envelope times the finger's height).
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class StreamGlow : MonoBehaviour, IStreamHandler
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer target;
        [Tooltip("A float field 0 to 1; empty: fully lit while live.")]
        [SerializeField] private string field = "";
        [Tooltip("A second float field 0 to 1 that multiplies the level; empty: none.")]
        [SerializeField] private string scaleField = "";
        [Tooltip("A float field 0 to 1 that sets the hue; empty: the colour below.")]
        [SerializeField] private string hueField = "";
        [Tooltip("A colour field that sets the colour; empty: the hue field or the colour below.")]
        [SerializeField] private string colorField = "";
        [Tooltip("Fade the level to dark over the tail. Off where the level itself falls over the tail (an envelope).")]
        [SerializeField] private bool fadeOverTail = true;
        [SerializeField] private Color color = new(1f, 0.6f, 0.2f);
        [SerializeField] private Color dark = new(0.08f, 0.08f, 0.1f);
        [SerializeField] private float intensity = 1f;

        private MaterialPropertyBlock _block;
        private ChannelFieldHandle _field, _scale, _hue, _color;

        /// <summary>The level applied last, 0 to 1: the field's value faded over the tail.</summary>
        public float Level { get; private set; }

        public void Configure(Renderer renderer, string levelField, Color litColor, float emission = 1f, string hue = "",
            string colour = "", bool fade = true, string scale = "")
        {
            target = renderer;
            field = levelField;
            color = litColor;
            intensity = emission;
            hueField = hue;
            colorField = colour;
            fadeOverTail = fade;
            scaleField = scale;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _field = !string.IsNullOrEmpty(field) && schema.TryGetHandle(field, out ChannelFieldHandle level) ? level : default;
            _scale = !string.IsNullOrEmpty(scaleField) && schema.TryGetHandle(scaleField, out ChannelFieldHandle scale) ? scale : default;
            _hue = !string.IsNullOrEmpty(hueField) && schema.TryGetHandle(hueField, out ChannelFieldHandle hue) ? hue : default;
            _color = !string.IsNullOrEmpty(colorField) && schema.TryGetHandle(colorField, out ChannelFieldHandle tint) &&
                     tint.Type == ChannelFieldType.Color ? tint : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() => Set(0f, color);

        private void Apply(in StreamView stream)
        {
            float level = _field.IsValid ? Mathf.Clamp01(stream.GetFloat(_field)) : 1f;
            if (_scale.IsValid)
                level *= Mathf.Clamp01(stream.GetFloat(_scale));
            if (fadeOverTail && stream.IsReleased)
                level *= 1f - stream.TailProgress;
            Color lit = _color.IsValid ? stream.GetColor(_color) : _hue.IsValid ? Color.HSVToRGB(Mathf.Repeat(stream.GetFloat(_hue), 1f), 0.75f, 1f) : color;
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
