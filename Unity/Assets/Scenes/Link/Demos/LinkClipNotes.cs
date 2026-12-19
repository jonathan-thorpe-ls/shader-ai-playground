using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The notes of the clips that play (Phase 2 scene 3): a lane per MIDI track, the notes of its
    /// playing clip drawn ahead of a line that is now, moving towards it, and lit while they sound;
    /// a triggered clip's notes come in from its <c>start_beat</c>, dimmer. Read from a clip's
    /// <c>notes</c> (LiveSession §3.3: pitch, start, duration, velocity, muted), its loop, and the
    /// time of a <see cref="LinkClock"/>, moved back by <c>source/output_offset</c> so that a note
    /// is lit when Live's MIDI output reaches the hub.
    /// <para>
    /// Where a clip is in its loop is counted from the beat it started at: its <c>start_beat</c>
    /// seen while it was triggered. A clip that played before the scene connected is counted
    /// from the beat at which the scene first saw it play, and may be placed wrongly (LiveSession
    /// §9, point 9). A clip is taken to start at its loop's start (its start marker is not
    /// published). Makes its note objects once; allocates nothing while the tree stays the same.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Clip Notes")]
    public sealed class LinkClipNotes : MonoBehaviour
    {
        [SerializeField] private LinkStateMirror mirror;
        [SerializeField] private LinkClock clock;
        [Tooltip("A note: an object with a Renderer, one unit wide and high.")]
        [SerializeField] private GameObject notePrefab;
        [Tooltip("A lane's name: an object with a TextMesh.")]
        [SerializeField] private GameObject labelPrefab;
        [SerializeField] private int maxLanes = 6;
        [SerializeField] private int maxNotes = 512;
        [Tooltip("Beats shown ahead of now.")]
        [SerializeField] private float ahead = 8f;
        [Tooltip("Beats shown behind now.")]
        [SerializeField] private float behind = 1f;
        [Tooltip("The width of the lanes, in units, for ahead and behind together.")]
        [SerializeField] private float width = 12f;
        [SerializeField] private float laneHeight = 1.2f;
        [SerializeField] private Color dark = new(0.06f, 0.06f, 0.08f);
        [SerializeField] private Color fallback = new(0.5f, 0.6f, 0.9f);

        private sealed class Lane
        {
            public int Track;
            public string Path;
            public TextMesh Label;
            public LinkStateNode Name, Colour, PlayingSlot, FiredSlot;
            public int Playing = -1;
            public double Start = double.NaN;
            public bool StartSeen;
            public int Fired = -1;
            public double FiredStart = double.NaN;
            public double Position = double.NaN;
            public int Sounding;
        }

        private struct Clip
        {
            public float[] Notes;
            public double LoopStart, LoopEnd, Length;
            public bool Looping;
        }

        private readonly List<Lane> _lanes = new();
        private readonly List<GameObject> _made = new();
        private Transform[] _notes = System.Array.Empty<Transform>();
        private Renderer[] _renderers = System.Array.Empty<Renderer>();
        private LinkStateFeed _bound;
        private LinkStateNode _offset;
        private bool _dirty = true;
        private int _shown;
        private MaterialPropertyBlock _block;
        private readonly string[] _clipPaths = new string[64];

        public int Lanes => _lanes.Count;
        /// <summary>The note objects shown, and those lit (sounding), in the last refresh: for tests.</summary>
        public int ShownNotes => _shown;
        public int SoundingNotes { get; private set; }
        /// <summary>The beat that sounds now: the clock's, less the offset to Live's output.</summary>
        public double SoundingBeat { get; private set; } = double.NaN;
        public string LaneText(int lane) => lane < _lanes.Count && _lanes[lane].Label != null ? _lanes[lane].Label.text : string.Empty;
        /// <summary>Where the playing clip of a lane is, in beats of the clip; NaN when none plays.</summary>
        public double PositionOf(int lane) => lane < _lanes.Count ? _lanes[lane].Position : double.NaN;
        public int SoundingIn(int lane) => lane < _lanes.Count ? _lanes[lane].Sounding : 0;
        /// <summary>A shown note's place along the lanes, 0 at now, in beats: for tests.</summary>
        public float BeatsAheadOf(int index) => index < _shown ? _notes[index].localPosition.x * (ahead + behind) / width : float.NaN;

        public void Configure(LinkStateMirror state, LinkClock time, GameObject note, GameObject label)
        {
            mirror = state;
            clock = time;
            notePrefab = note;
            labelPrefab = label;
        }

        private void Update() => Refresh();

        private void OnDisable()
        {
            if (_bound != null) _bound.TreeChanged -= OnTreeChanged;
            _bound = null;
            _dirty = true;
        }

        private void OnTreeChanged(LinkStateFeed _) => _dirty = true;

        /// <summary>Makes the lanes again if the tree changed, and shows the notes now (tests call it).</summary>
        public void Refresh()
        {
            LinkStateFeed state = mirror != null ? mirror.State : null;
            if (state != _bound)
            {
                if (_bound != null) _bound.TreeChanged -= OnTreeChanged;
                _bound = state;
                if (_bound != null) _bound.TreeChanged += OnTreeChanged;
                _dirty = true;
            }
            if (_dirty)
            {
                _dirty = false;
                Rebuild();
            }
            Show();
        }

        // ------------------------------------------------------------------ making the lanes

        private void Rebuild()
        {
            foreach (GameObject o in _made)
            {
                if (o == null) continue;
                if (Application.isPlaying) Destroy(o);
                else DestroyImmediate(o);
            }
            _made.Clear();
            _lanes.Clear();
            _notes = System.Array.Empty<Transform>();
            _renderers = System.Array.Empty<Renderer>();
            _shown = 0;
            if (_bound == null || notePrefab == null) return;
            CultureInfo c = CultureInfo.InvariantCulture;
            _offset = _bound.Find("source/output_offset");
            for (int t = 0; t < 128 && _lanes.Count < maxLanes; t++)
            {
                string track = "tracks/" + t.ToString(c);
                if (_bound.Find(track) == null) break;
                LinkStateNode type = _bound.Find(track + "/type");
                if (type == null || type.Value.AsText != "midi") continue;
                float y = -_lanes.Count * laneHeight;
                TextMesh label = null;
                if (labelPrefab != null)
                {
                    GameObject l = Instantiate(labelPrefab, transform);
                    l.name = "Lane " + t.ToString(c);
                    l.transform.localPosition = new Vector3(-behind * width / (ahead + behind) - 0.2f, y + laneHeight * 0.4f, 0f);
                    _made.Add(l);
                    label = l.GetComponentInChildren<TextMesh>();
                }
                _lanes.Add(new Lane
                {
                    Track = t,
                    Path = track,
                    Label = label,
                    Name = _bound.Find(track + "/name"),
                    Colour = _bound.Find(track + "/colour"),
                    PlayingSlot = _bound.Find(track + "/playing_slot"),
                    FiredSlot = _bound.Find(track + "/fired_slot")
                });
            }
            _notes = new Transform[maxNotes];
            _renderers = new Renderer[maxNotes];
            for (int i = 0; i < maxNotes; i++)
            {
                GameObject o = Instantiate(notePrefab, transform);
                o.name = "Note " + i.ToString(c);
                o.SetActive(false);
                _made.Add(o);
                _notes[i] = o.transform;
                _renderers[i] = o.GetComponentInChildren<Renderer>();
            }
        }

        // ------------------------------------------------------------------ showing the notes

        private string ClipPath(Lane lane, int slot)
        {
            // Paths are made once per slot index and track, then kept: no string a frame.
            int key = slot & 63;
            string p = _clipPaths[key];
            string want = lane.Path + "/clips/" + slot.ToString(CultureInfo.InvariantCulture);
            if (p != want) _clipPaths[key] = p = want;
            return p;
        }

        private bool Read(string clip, out Clip c)
        {
            c = default;
            LinkStateNode notes = _bound.Find(clip + "/notes");
            if (notes == null || notes.Value.Type != LinkValueType.Floats) return false;
            c.Notes = notes.Value.AsFloats;
            c.LoopStart = _bound.Find(clip + "/loop_start")?.Value.AsDouble ?? 0;
            c.Length = _bound.Find(clip + "/length")?.Value.AsDouble ?? 0;
            c.LoopEnd = _bound.Find(clip + "/loop_end")?.Value.AsDouble ?? c.Length;
            c.Looping = _bound.Find(clip + "/looping")?.Value.AsBool ?? false;
            return true;
        }

        private void Show()
        {
            _block ??= new MaterialPropertyBlock();
            int used = 0;
            SoundingNotes = 0;
            SoundingBeat = double.NaN;
            bool timed = clock != null && clock.HasTime && _bound != null;
            if (timed)
            {
                double offsetMs = _offset != null ? _offset.Value.AsDouble : 0.0;
                SoundingBeat = clock.Beat - offsetMs / 60000.0 * clock.Tempo;
            }
            float perBeat = width / (ahead + behind);
            for (int li = 0; li < _lanes.Count; li++)
            {
                Lane lane = _lanes[li];
                lane.Sounding = 0;
                lane.Position = double.NaN;
                string name = lane.Name != null ? lane.Name.Value.AsText : "";
                if (lane.Label != null && lane.Label.text != name) lane.Label.text = name;
                if (!timed) continue;
                double beat = SoundingBeat;
                int playing = (int)(lane.PlayingSlot?.Value.AsLong ?? -1);
                int fired = (int)(lane.FiredSlot?.Value.AsLong ?? -1);

                // The beat a triggered clip starts at, kept for when it plays.
                if (fired >= 0)
                {
                    LinkStateNode sb = _bound.Find(ClipPath(lane, fired) + "/start_beat");
                    if (sb != null && sb.Value.Type == LinkValueType.Float)
                    {
                        lane.Fired = fired;
                        lane.FiredStart = sb.Value.AsDouble;
                    }
                }
                if (playing != lane.Playing)
                {
                    lane.Playing = playing;
                    lane.StartSeen = playing >= 0 && lane.Fired == playing && !double.IsNaN(lane.FiredStart);
                    lane.Start = lane.StartSeen ? lane.FiredStart : beat;
                }
                Color colour = fallback;
                if (lane.Colour != null && lane.Colour.Value.Type == LinkValueType.Colour)
                {
                    LinkValue v = lane.Colour.Value;
                    colour = new Color(v.R / 255f, v.G / 255f, v.B / 255f);
                }
                float y = -li * laneHeight;

                if (playing >= 0 && Read(ClipPath(lane, playing), out Clip clip))
                {
                    double since = beat - lane.Start;
                    double loop = clip.LoopEnd - clip.LoopStart;
                    bool looping = clip.Looping && loop > 1e-6;
                    double pos = looping ? clip.LoopStart + Repeat(since, loop) : clip.LoopStart + since;
                    lane.Position = pos;
                    used = Place(clip, y, pos, looping, loop, 0.0, since, 1f, colour, perBeat, used, lane);
                }
                if (fired >= 0 && fired != playing && lane.Fired == fired && Read(ClipPath(lane, fired), out Clip next))
                {
                    double loop = next.LoopEnd - next.LoopStart;
                    bool looping = next.Looping && loop > 1e-6;
                    // Its loop start sounds at its start beat: so many beats from now.
                    used = Place(next, y, next.LoopStart, looping, loop, lane.FiredStart - beat, 0.0, 0.5f, colour, perBeat, used, lane);
                }
            }
            for (int i = used; i < _shown; i++) _notes[i].gameObject.SetActive(false);
            _shown = used;
        }

        private static double Repeat(double x, double length) => x - System.Math.Floor(x / length) * length;

        /// <summary>
        /// The notes of a clip whose time <paramref name="pos"/> sounds <paramref name="delay"/>
        /// beats from now: each occurrence between behind and ahead of now becomes an object. Of
        /// the occurrences before now, only those after the clip started (<paramref name="elapsed"/>
        /// beats ago) are shown.
        /// </summary>
        private int Place(Clip clip, float y, double pos, bool looping, double loop, double delay, double elapsed, float strength, Color colour, float perBeat, int used, Lane lane)
        {
            float[] n = clip.Notes;
            int count = n.Length / 5;
            if (count == 0) return used;
            float low = float.MaxValue, high = float.MinValue;
            for (int k = 0; k < count; k++)
            {
                low = Mathf.Min(low, n[k * 5]);
                high = Mathf.Max(high, n[k * 5]);
            }
            float range = Mathf.Max(12f, high - low + 1f);
            float noteHeight = laneHeight * 0.8f / range;
            for (int k = 0; k < count && used < _notes.Length; k++)
            {
                float pitch = n[k * 5], start = n[k * 5 + 1], duration = n[k * 5 + 2], velocity = n[k * 5 + 3];
                bool muted = n[k * 5 + 4] != 0f;
                if (looping && (start < clip.LoopStart - 1e-6 || start >= clip.LoopEnd - 1e-6)) continue;
                // Beats from now to its first occurrence that has not ended.
                double offset = delay + (start - pos);
                if (!looping && offset < -elapsed - 1e-9) continue;
                if (looping)
                {
                    offset = delay + Repeat(start - pos, loop);
                    if (delay <= 0 && offset - loop + duration > -behind && loop - offset <= elapsed + 1e-9) offset -= loop;
                }
                for (; offset < ahead && used < _notes.Length; offset += looping ? loop : double.PositiveInfinity)
                {
                    if (offset + duration <= -behind) continue;
                    bool sounding = offset <= 0 && offset + duration > 0 && strength >= 1f;
                    Transform t = _notes[used];
                    if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    float x0 = (float)System.Math.Max(offset, -behind) * perBeat;
                    float x1 = (float)System.Math.Min(offset + duration, ahead) * perBeat;
                    float w = Mathf.Max(0.02f, x1 - x0);
                    t.localPosition = new Vector3(x0 + w * 0.5f, y + (pitch - low) * noteHeight - laneHeight * 0.4f + noteHeight * 0.5f, 0f);
                    t.localScale = new Vector3(w, noteHeight * 0.9f, 0.1f);
                    float level = (sounding ? 1f : 0.3f + 0.3f * velocity / 127f) * strength * (muted ? 0.3f : 1f);
                    LinkDemoGlow.Set(_renderers[used], _block, dark, colour, level, 1.4f);
                    if (sounding)
                    {
                        SoundingNotes++;
                        lane.Sounding++;
                    }
                    used++;
                    if (!looping) break;
                }
            }
            return used;
        }
    }
}
