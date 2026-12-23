using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// A trace of a level over the last seconds, drawn with a line renderer on a plane of the scene
    /// (Link Phase 4). Each refresh takes one sample: the largest value of a float field among the
    /// streams of a channel (those in their tail too), or a value pushed by another script. Nothing
    /// is allocated after the first refresh.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Level Trace")]
    [RequireComponent(typeof(LineRenderer))]
    public sealed class LinkLevelTrace : MonoBehaviour
    {
        [Tooltip("The channel to read; empty when another script pushes the values.")]
        [SerializeField] private string channel = "";
        [SerializeField] private string field = "level";
        [Tooltip("Samples kept: at 60 frames a second, 240 are four seconds.")]
        [Min(2)] [SerializeField] private int samples = 240;
        [Tooltip("Width and height of the trace in metres, for the values from 0 to the top.")]
        [SerializeField] private Vector2 size = new(2f, 0.6f);
        [SerializeField] private float top = 1f;

        private ControlChannelHub _hub;
        private ChannelFieldHandle _handle;
        private ControlChannel _bound;
        private float[] _values;
        private Vector3[] _points;
        private int _next, _count;
        private LineRenderer _line;
        private float _pushed;
        private bool _hasPushed;

        public string Channel => channel;
        public string Field => field;
        public int Count => _count;
        /// <summary>The newest sample.</summary>
        public float Latest { get; private set; }
        /// <summary>The largest sample kept.</summary>
        public float Peak { get; private set; }

        public void Configure(string channelName, string fieldName, Vector2 traceSize, float topValue, int kept = 240)
        {
            channel = channelName;
            field = fieldName;
            size = traceSize;
            top = topValue;
            samples = Mathf.Max(2, kept);
            _values = null;
            _bound = null;
        }

        /// <summary>The value of the next sample, for a trace that reads no channel.</summary>
        public void Push(float value)
        {
            _pushed = value;
            _hasPushed = true;
        }

        /// <summary>The sample <paramref name="back"/> refreshes ago (0 the newest).</summary>
        public float Sample(int back) => back < _count ? _values[(_next - 1 - back + samples * 2) % samples] : 0f;

        private void Update() => Refresh();

        public void Refresh()
        {
            if (_values == null || _values.Length != samples)
            {
                _values = new float[samples];
                _points = new Vector3[samples];
                _next = _count = 0;
            }
            float v = _hasPushed ? _pushed : Read();
            _hasPushed = false;
            _values[_next] = v;
            _next = (_next + 1) % samples;
            if (_count < samples) _count++;
            Latest = v;
            float peak = 0f;
            for (int i = 0; i < _count; i++) peak = Mathf.Max(peak, _values[i]);
            Peak = peak;
            Draw();
        }

        private float Read()
        {
            if (string.IsNullOrEmpty(channel)) return 0f;
            if (_hub == null) _hub = FindAnyObjectByType<ControlChannelHub>();
            if (_hub == null || !_hub.TryGetChannel(channel, out ControlChannel c)) return 0f;
            if (c != _bound)
            {
                _bound = c;
                _handle = c.Schema.TryGetHandle(field, out ChannelFieldHandle h) ? h : default;
            }
            if (!_handle.IsValid) return 0f;
            float best = 0f;
            System.ReadOnlySpan<int> active = c.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView s = c.View(active[i]);
                float level = s.GetFloat(_handle);
                if (level > best) best = level;
            }
            return best;
        }

        private void Draw()
        {
            if (_line == null) _line = GetComponent<LineRenderer>();
            if (_line == null) return;
            _line.useWorldSpace = false;
            float scale = top > 0f ? size.y / top : 0f;
            for (int i = 0; i < _count; i++)
            {
                // The oldest sample at the left, the newest at the right edge.
                int back = _count - 1 - i;
                float x = size.x * (1f - (float)back / (samples - 1));
                _points[i] = new Vector3(x, Mathf.Clamp(Sample(back), 0f, top) * scale, 0f);
            }
            _line.positionCount = _count;
            _line.SetPositions(_points);
        }
    }
}
