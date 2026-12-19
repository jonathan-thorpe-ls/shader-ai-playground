using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A text made from float fields of a stream (Control Channels Phase 6): a format with
    /// <c>{0}</c>, <c>{1}</c> and so on for the fields in order, written at the begin and again
    /// whenever a value changes, so the text is not made every frame.
    /// </summary>
    public sealed class StreamText : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private TextMesh text;
        [SerializeField] private string format = "{0:0.00}";
        [SerializeField] private string[] fields = Array.Empty<string>();

        private ChannelFieldHandle[] _handles = Array.Empty<ChannelFieldHandle>();
        private object[] _values = Array.Empty<object>();
        private float[] _shown = Array.Empty<float>();

        public TextMesh Text => text;

        public void Configure(TextMesh mesh, string textFormat, params string[] shown)
        {
            text = mesh;
            format = textFormat;
            fields = shown;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            if (_handles.Length != fields.Length)
            {
                _handles = new ChannelFieldHandle[fields.Length];
                _values = new object[fields.Length];
                _shown = new float[fields.Length];
            }
            for (int i = 0; i < fields.Length; i++)
                _handles[i] = stream.Channel.Schema.TryGetHandle(fields[i], ChannelFieldType.Float, out ChannelFieldHandle handle) ? handle : default;
            Write(stream, true);
        }

        public void OnStreamUpdate(in StreamView stream) => Write(stream, false);

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) => Write(stream, false);

        public void OnStreamFree() { }

        private void Write(in StreamView stream, bool always)
        {
            if (text == null) return;
            bool changed = always;
            for (int i = 0; i < _handles.Length; i++)
            {
                float value = _handles[i].IsValid ? stream.GetFloat(_handles[i]) : 0f;
                if (value != _shown[i]) changed = true;
                _shown[i] = value;
            }
            if (!changed) return;
            for (int i = 0; i < _handles.Length; i++) _values[i] = _shown[i];
            text.text = string.Format(format, _values);
        }
    }
}
