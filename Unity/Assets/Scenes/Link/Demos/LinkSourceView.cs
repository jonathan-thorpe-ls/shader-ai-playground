using System.Globalization;
using System.Text;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// What a Live source says beside its time (Phase 2 scene 2), read from a state mirror: who
    /// tells the tree and in which Live, the audio buffer and the offset from the beat of
    /// <c>live/time</c> to Live's MIDI output at the hub (LiveSession §3.8, §6.3), the launch
    /// quantisation, the Arrangement's loop, the root and scale, and the locators with their beats.
    /// The text is made again only when the mirror applies a frame.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Source View")]
    public sealed class LinkSourceView : MonoBehaviour
    {
        [SerializeField] private LinkStateMirror mirror;
        [SerializeField] private TextMesh source;
        [SerializeField] private TextMesh song;
        [SerializeField] private int maxLocators = 6;

        private static readonly string[] Keys = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private LinkStateFeed _bound;
        private bool _dirty = true;
        private readonly StringBuilder _text = new();

        public string SourceText => source != null ? source.text : string.Empty;
        public string SongText => song != null ? song.text : string.Empty;

        public void Configure(LinkStateMirror state, TextMesh sourceText, TextMesh songText)
        {
            mirror = state;
            source = sourceText;
            song = songText;
        }

        private void Update() => Refresh();

        private void OnDisable()
        {
            if (_bound != null) _bound.Applied -= OnApplied;
            _bound = null;
            _dirty = true;
        }

        private void OnApplied(LinkStateFeed _) => _dirty = true;

        /// <summary>Shows the mirror now if a frame came since (tests call it).</summary>
        public void Refresh()
        {
            LinkStateFeed state = mirror != null ? mirror.State : null;
            if (state != _bound)
            {
                if (_bound != null) _bound.Applied -= OnApplied;
                _bound = state;
                if (_bound != null) _bound.Applied += OnApplied;
                _dirty = true;
            }
            if (!_dirty) return;
            _dirty = false;
            Set(source, SourceLines());
            Set(song, SongLines());
        }

        private static void Set(TextMesh mesh, string text)
        {
            if (mesh != null && mesh.text != text) mesh.text = text;
        }

        private LinkValue Value(string path) => _bound?.Find(path)?.Value ?? default;

        private string SourceLines()
        {
            if (_bound == null || _bound.Find("source") == null) return "No source: waiting for live/state";
            CultureInfo c = CultureInfo.InvariantCulture;
            _text.Clear();
            _text.Append("Told by ").Append(Value("source/form").AsText);
            string live = Value("source/live").AsText;
            if (live.Length > 0) _text.Append(", Live ").Append(live);
            _text.Append('\n');
            LinkValue buffer = Value("source/buffer"), offset = Value("source/output_offset");
            _text.Append("Audio buffer ").Append(buffer.IsNothing ? "not known" : buffer.AsLong.ToString(c) + " samples").Append('\n');
            _text.Append("Live's MIDI output at the hub ")
                .Append(offset.IsNothing ? "not known" : offset.AsDouble.ToString("0.00", c) + " ms after the beat");
            return _text.ToString();
        }

        private string SongLines()
        {
            if (_bound == null || _bound.Find("song") == null) return string.Empty;
            CultureInfo c = CultureInfo.InvariantCulture;
            _text.Clear();
            long q = Value("song/quantisation").AsLong;
            string quantum = Value("names/quantisation/" + q.ToString(c)).AsText;
            _text.Append("Launch quantisation ").Append(quantum.Length > 0 ? quantum : q.ToString(c)).Append('\n');
            if (Value("song/loop").AsBool)
            {
                double start = Value("song/loop_start").AsDouble, length = Value("song/loop_length").AsDouble;
                _text.Append("Loop from beat ").Append(start.ToString("0.##", c)).Append(" to ").Append((start + length).ToString("0.##", c)).Append('\n');
            }
            else _text.Append("Loop off\n");
            LinkValue root = Value("song/root");
            string scale = Value("song/scale").AsText;
            if (!root.IsNothing)
                _text.Append("Scale ").Append(Keys[(int)(((root.AsLong % 12) + 12) % 12)]).Append(' ').Append(scale).Append('\n');
            for (int n = 0; n < maxLocators; n++)
            {
                string l = "song/locators/" + n.ToString(c);
                if (_bound.Find(l) == null) break;
                if (n == 0) _text.Append("Locators:");
                _text.Append(n == 0 ? " " : ", ").Append(Value(l + "/name").AsText).Append(" at beat ").Append(Value(l + "/beat").AsDouble.ToString("0.##", c));
            }
            return _text.ToString().TrimEnd('\n');
        }
    }
}
