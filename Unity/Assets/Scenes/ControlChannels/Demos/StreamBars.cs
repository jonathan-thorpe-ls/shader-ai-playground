using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Bars that show float fields of a stream (Control Channels Phase 6): each bar is a
    /// transform whose height is the field's value times a scale, clamped to a maximum, standing
    /// on its base. Fixed fields show from the begin, changing ones as they change, a final one
    /// at the end. The bars keep their last height over the tail.
    /// </summary>
    public sealed class StreamBars : MonoBehaviour, IStreamHandler
    {
        [Serializable]
        public struct Bar
        {
            public string Field;
            public Transform Shape;
            [Tooltip("Metres of bar per unit of the field.")]
            public float Scale;
            [Tooltip("Shows the value's size, its sign left out (a twist either way).")]
            public bool Absolute;

            public Bar(string field, Transform shape, float scale, bool absolute = false)
            {
                Field = field;
                Shape = shape;
                Scale = scale;
                Absolute = absolute;
            }
        }

        [SerializeField] private Bar[] bars = Array.Empty<Bar>();
        [SerializeField] private float maximum = 0.5f;
        [SerializeField] private float width = 0.04f;

        private ChannelFieldHandle[] _handles = Array.Empty<ChannelFieldHandle>();

        public int Count => bars.Length;

        public void Configure(float tallest, float barWidth, params Bar[] shown)
        {
            maximum = tallest;
            width = barWidth;
            bars = shown;
        }

        /// <summary>The height a bar shows now.</summary>
        public float HeightOf(int index) => bars[index].Shape != null ? bars[index].Shape.localScale.y : 0f;

        public void OnStreamBegin(in StreamView stream)
        {
            if (_handles.Length != bars.Length) _handles = new ChannelFieldHandle[bars.Length];
            for (int i = 0; i < bars.Length; i++)
                _handles[i] = stream.Channel.Schema.TryGetHandle(bars[i].Field, ChannelFieldType.Float, out ChannelFieldHandle handle) ? handle : default;
            Apply(stream);
        }

        public void OnStreamUpdate(in StreamView stream) => Apply(stream);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Apply(stream);

        public void OnStreamFree() { }

        private void Apply(in StreamView stream)
        {
            for (int i = 0; i < bars.Length; i++)
            {
                Transform shape = bars[i].Shape;
                if (shape == null) continue;
                float value = _handles[i].IsValid ? stream.GetFloat(_handles[i]) : 0f;
                if (bars[i].Absolute) value = Mathf.Abs(value);
                float height = Mathf.Clamp(value * bars[i].Scale, 0.002f, maximum);
                shape.localScale = new Vector3(width, height, width);
                Vector3 place = shape.localPosition;
                shape.localPosition = new Vector3(place.x, 0.5f * height, place.z);
            }
        }
    }
}
