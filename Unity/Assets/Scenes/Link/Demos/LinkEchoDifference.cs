using System.Globalization;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The difference between what one graph writes in two places (Link Phase 4, scene <c>4 One
    /// Graph Two Places</c>): two pointer channels, one written by the scene's map and one by the
    /// hub's route, their streams paired by their <c>pointer</c> (the newest of each, since a pointer comes back while its last echo releases). Each refresh takes the largest
    /// difference of <c>pressure</c> between paired streams, pushes it to a trace and writes it in a
    /// label. The hub's streams come a little later than the scene's (the trip to the hub and
    /// back, and the hub's own ticks), so a level that moves differs by what it moved meanwhile.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Echo Difference")]
    public sealed class LinkEchoDifference : MonoBehaviour
    {
        [SerializeField] private string scene = "";
        [SerializeField] private string hub = "";
        [SerializeField] private LinkLevelTrace trace;
        [SerializeField] private TextMesh label;

        private ControlChannelHub _channels;
        private ControlChannel _a, _b;
        private ChannelFieldHandle _aPointer, _aPressure, _bPointer, _bPressure;

        /// <summary>The largest difference of pressure between paired streams at the last refresh.</summary>
        public float Current { get; private set; }
        /// <summary>The largest since the scene started.</summary>
        public float Peak { get; private set; }
        /// <summary>Streams paired at the last refresh.</summary>
        public int Paired { get; private set; }
        /// <summary>Streams of the scene's channel and of the hub's at the last refresh.</summary>
        public int SceneStreams { get; private set; }
        public int HubStreams { get; private set; }

        public void Configure(string sceneChannel, string hubChannel, LinkLevelTrace differenceTrace, TextMesh text)
        {
            scene = sceneChannel;
            hub = hubChannel;
            trace = differenceTrace;
            label = text;
        }

        private void Update() => Refresh();

        public void Refresh()
        {
            if (_channels == null) _channels = FindAnyObjectByType<ControlChannelHub>();
            Current = 0f;
            Paired = SceneStreams = HubStreams = 0;
            if (_channels != null && Bind())
            {
                System.ReadOnlySpan<int> a = _a.ActiveStrands, b = _b.ActiveStrands;
                SceneStreams = a.Length;
                HubStreams = b.Length;
                for (int i = 0; i < a.Length; i++)
                {
                    StreamView s = _a.View(a[i]);
                    int id = s.GetId(_aPointer);
                    // A pointer comes back while its last echo is still in its release: pair the newest of each side.
                    if (Newest(_a, _aPointer, a, id) != a[i]) continue;
                    int other = Newest(_b, _bPointer, b, id);
                    if (other < 0) continue;
                    Paired++;
                    Current = Mathf.Max(Current, Mathf.Abs(s.GetFloat(_aPressure) - _b.View(other).GetFloat(_bPressure)));
                }
            }
            Peak = Mathf.Max(Peak, Current);
            if (trace != null) trace.Push(Current);
            if (label != null) label.text = Text();
        }

        /// <summary>The strand of the newest stream of a pointer, or -1.</summary>
        private static int Newest(ControlChannel c, ChannelFieldHandle pointer, System.ReadOnlySpan<int> strands, int id)
        {
            int best = -1;
            double age = double.MaxValue;
            for (int i = 0; i < strands.Length; i++)
            {
                StreamView v = c.View(strands[i]);
                if (v.GetId(pointer) != id || v.Age >= age) continue;
                age = v.Age;
                best = strands[i];
            }
            return best;
        }

        private bool Bind()
        {
            if (!_channels.TryGetChannel(scene, out ControlChannel a) || !_channels.TryGetChannel(hub, out ControlChannel b)) return false;
            if (a != _a)
            {
                _a = a;
                _aPointer = a.Schema.TryGetHandle(ChannelSchemas.PointerFields.Pointer, out ChannelFieldHandle h) ? h : default;
                _aPressure = a.Schema.TryGetHandle(ChannelSchemas.PointerFields.Pressure, out h) ? h : default;
            }
            if (b != _b)
            {
                _b = b;
                _bPointer = b.Schema.TryGetHandle(ChannelSchemas.PointerFields.Pointer, out ChannelFieldHandle h) ? h : default;
                _bPressure = b.Schema.TryGetHandle(ChannelSchemas.PointerFields.Pressure, out h) ? h : default;
            }
            return _aPointer.IsValid && _aPressure.IsValid && _bPointer.IsValid && _bPressure.IsValid;
        }

        private string _text = "";
        private float _shownCurrent = -1f, _shownPeak = -1f;
        private int _shownPaired = -1, _shownScene = -1, _shownHub = -1;

        /// <summary>The label's text; made again only when what it shows changed.</summary>
        public string Text()
        {
            float current = Mathf.Round(Current * 1000f), peak = Mathf.Round(Peak * 1000f);
            if (current == _shownCurrent && peak == _shownPeak && Paired == _shownPaired && SceneStreams == _shownScene && HubStreams == _shownHub) return _text;
            _shownCurrent = current;
            _shownPeak = peak;
            _shownPaired = Paired;
            _shownScene = SceneStreams;
            _shownHub = HubStreams;
            CultureInfo c = CultureInfo.InvariantCulture;
            _text = HubStreams == 0 && SceneStreams > 0
                ? $"scene {SceneStreams} streams, hub none: load the session to see the hub's"
                : $"streams: scene {SceneStreams}, hub {HubStreams}, paired {Paired}\n" +
                  $"pressure differs by {Current.ToString("0.000", c)} now, {Peak.ToString("0.000", c)} at most";
            return _text;
        }
    }
}
