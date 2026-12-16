using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Scales a transform by a float field (plan §5.6): <c>size × (minimum + factor × value)</c>,
    /// the value clamped to <c>maximum</c>; it shrinks to nothing over the tail if asked.
    /// </summary>
    public sealed class StreamScale : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Transform target;
        [SerializeField] private string field = "speed";
        [SerializeField] private float size = 0.3f;
        [SerializeField] private float minimum = 1f;
        [SerializeField] private float factor = 0.5f;
        [SerializeField] private float maximum = 4f;
        [SerializeField] private bool shrinkOverTail = true;

        private ChannelFieldHandle _field;

        public void Configure(Transform scaled, string fieldName, float baseSize, float min, float perUnit, float max, bool shrink = true)
        {
            target = scaled;
            field = fieldName;
            size = baseSize;
            minimum = min;
            factor = perUnit;
            maximum = max;
            shrinkOverTail = shrink;
        }

        /// <summary>The scale a stream gives.</summary>
        public float ScaleOf(in StreamView stream)
        {
            float value = Mathf.Min(stream.GetFloat(_field), maximum);
            float scale = size * (minimum + factor * value);
            if (shrinkOverTail && stream.IsReleased)
                scale *= 1f - stream.TailProgress;
            return scale;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            _field = stream.Channel.Schema.TryGetHandle(field, out ChannelFieldHandle handle) ? handle : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree() { }

        private void Apply(in StreamView stream)
        {
            Transform scaled = target != null ? target : transform;
            scaled.localScale = Vector3.one * ScaleOf(stream);
        }
    }
}
