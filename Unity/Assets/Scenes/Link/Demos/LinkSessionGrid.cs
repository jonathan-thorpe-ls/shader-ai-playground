using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// A session as a grid (Phase 1 scene 6, Phase 2 scene 1), made from a state mirror: a column
    /// per track with its name, a cell per clip slot (the clip's colour, lit while it plays,
    /// blinking while it is triggered, with the beats left to its <c>start_beat</c> when the
    /// clock has time, pulsing on the beat of a clock), and a bar per parameter of its devices. A
    /// click on a clip launches it, a click on the clip that plays stops its track (LiveSession
    /// §5); pressing and dragging a bar sets its parameter. What the
    /// grid shows changes only when the mirror does: a command's effect comes back as state
    /// (Design §9.2). The grid is made again when the mirror's tree changes.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Session Grid")]
    public sealed class LinkSessionGrid : MonoBehaviour
    {
        [SerializeField] private LinkStateMirror mirror;
        [Tooltip("A clock whose beat pulses the clips that play; none: no pulse.")]
        [SerializeField] private LinkClock clock;
        [Tooltip("The camera that clicks are cast from.")]
        [SerializeField] private Camera view;
        [Tooltip("A clip slot: children Body (with a collider) and Label.")]
        [SerializeField] private GameObject cellPrefab;
        [Tooltip("A parameter: children Frame (with a collider), Fill and Label.")]
        [SerializeField] private GameObject barPrefab;
        [Tooltip("A track's name: a text.")]
        [SerializeField] private GameObject headerPrefab;
        [SerializeField] private float column = 2.6f;
        [SerializeField] private float row = 1.0f;
        [SerializeField] private float barRow = 0.5f;
        [SerializeField] private float barWidth = 2.2f;
        [SerializeField] private int maxTracks = 8;
        [SerializeField] private int maxSlots = 8;
        [SerializeField] private int maxParameters = 4;
        [SerializeField] private Color dark = new(0.06f, 0.06f, 0.08f);
        [SerializeField] private Color empty = new(0.25f, 0.26f, 0.3f);

        private sealed class Cell
        {
            public int Track, Slot;
            public string Path;
            public GameObject Object;
            public Renderer Renderer;
            public TextMesh Label;
            public Collider Collider;
            public string TrackPath;
            public LinkStateNode HasClip, Playing, Triggered, StartBeat, Name, Colour, Mute;
            public float Level;
        }

        private sealed class Bar
        {
            public int Track;
            public string Path;
            public GameObject Object;
            public Transform Frame, Fill;
            public Renderer FillRenderer;
            public TextMesh Label;
            public Collider Collider;
            public LinkStateNode Value, Min, Max, Name, TrackColour;
            public double Sent = double.NaN;
        }

        private sealed class Header
        {
            public TextMesh Label;
            public LinkStateNode Name, Mute;
        }

        private readonly List<Cell> _cells = new();
        private readonly List<Bar> _bars = new();
        private readonly List<Header> _headers = new();
        private readonly List<GameObject> _made = new();
        private LinkStateFeed _bound;
        private bool _dirty = true;
        private Bar _dragging;
        private MaterialPropertyBlock _block;

        public int CellCount => _cells.Count;
        public int BarCount => _bars.Count;
        public int Tracks => _headers.Count;
        public int CommandsSent { get; private set; }
        public LinkCommandResult LastResult { get; private set; }

        public void Configure(LinkStateMirror state, LinkClock beat, Camera camera, GameObject cell, GameObject bar, GameObject header)
        {
            mirror = state;
            clock = beat;
            view = camera;
            cellPrefab = cell;
            barPrefab = bar;
            headerPrefab = header;
        }

        /// <summary>Where a clip slot's cell is, in the world; for tests.</summary>
        public Vector3 CellPosition(int track, int slot)
        {
            Cell c = _cells.Find(x => x.Track == track && x.Slot == slot);
            // The transform, not the collider's bounds: those of an object just made can be stale.
            return c != null ? c.Collider.transform.position : Vector3.zero;
        }

        /// <summary>A point on a parameter's bar (0 its left end, 1 its right), in the world; for tests.</summary>
        public Vector3 BarPoint(int index, float along)
        {
            Bar b = _bars[index];
            return b.Frame.TransformPoint(new Vector3(along - 0.5f, 0f, -0.5f));
        }

        public string BarPath(int index) => _bars[index].Path;

        public string BarText(int index) => _bars[index].Label != null ? _bars[index].Label.text : string.Empty;

        public string HeaderText(int track) => track < _headers.Count && _headers[track].Label != null ? _headers[track].Label.text : string.Empty;

        public float LevelOf(int track, int slot) => _cells.Find(x => x.Track == track && x.Slot == slot)?.Level ?? 0f;

        public string LabelOf(int track, int slot) => _cells.Find(x => x.Track == track && x.Slot == slot)?.Label.text ?? string.Empty;

        private void Update()
        {
            Refresh(Time.unscaledTime);
            Pointer();
        }

        private void OnDisable()
        {
            if (_bound != null) _bound.TreeChanged -= OnTreeChanged;
            _bound = null;
            _dirty = true;
        }

        /// <summary>Makes the grid again if the tree changed, and shows the mirror (tests call it).</summary>
        public void Refresh(float time)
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
            Show(time);
        }

        private void OnTreeChanged(LinkStateFeed _) => _dirty = true;

        // ------------------------------------------------------------------ making the grid

        private void Clear()
        {
            foreach (GameObject o in _made)
            {
                if (o == null) continue;
                if (Application.isPlaying) Destroy(o);
                else DestroyImmediate(o);
            }
            _made.Clear();
            _cells.Clear();
            _bars.Clear();
            _headers.Clear();
            _dragging = null;
        }

        private GameObject Make(GameObject prefab, Vector3 local, string name)
        {
            GameObject o = Instantiate(prefab, transform);
            o.name = name;
            o.transform.localPosition = local;
            o.transform.localRotation = Quaternion.identity;
            _made.Add(o);
            return o;
        }

        private void Rebuild()
        {
            Clear();
            if (_bound == null || cellPrefab == null || barPrefab == null || headerPrefab == null) return;
            CultureInfo c = CultureInfo.InvariantCulture;
            for (int t = 0; t < maxTracks; t++)
            {
                string track = "tracks/" + t.ToString(c);
                if (_bound.Find(track) == null) break;
                float x = t * column;
                GameObject header = Make(headerPrefab, new Vector3(x, 0.8f, 0f), "Track " + t.ToString(c));
                _headers.Add(new Header { Label = header.GetComponentInChildren<TextMesh>(), Name = _bound.Find(track + "/name"), Mute = _bound.Find(track + "/mute") });

                int slots = 0;
                for (int s = 0; s < maxSlots; s++)
                {
                    string path = track + "/clips/" + s.ToString(c);
                    if (_bound.Find(path) == null) break;
                    GameObject o = Make(cellPrefab, new Vector3(x, -s * row, 0f), $"Clip {t}.{s}");
                    Transform body = o.transform.Find("Body");
                    _cells.Add(new Cell
                    {
                        Track = t,
                        Slot = s,
                        Path = path,
                        TrackPath = track,
                        Object = o,
                        Renderer = body.GetComponent<Renderer>(),
                        Collider = body.GetComponent<Collider>(),
                        Label = o.GetComponentInChildren<TextMesh>(),
                        HasClip = _bound.Find(path + "/has_clip"),
                        Playing = _bound.Find(path + "/playing"),
                        Triggered = _bound.Find(path + "/triggered"),
                        StartBeat = _bound.Find(path + "/start_beat"),
                        Name = _bound.Find(path + "/name"),
                        Colour = _bound.Find(path + "/colour"),
                        Mute = _bound.Find(track + "/mute")
                    });
                    slots++;
                }

                int bars = 0;
                for (int d = 0; d < 8 && bars < maxParameters; d++)
                {
                    string device = track + "/devices/" + d.ToString(c);
                    if (_bound.Find(device) == null) break;
                    for (int p = 0; p < 16 && bars < maxParameters; p++)
                    {
                        string parameter = device + "/parameters/" + p.ToString(c);
                        if (_bound.Find(parameter) == null) break;
                        GameObject o = Make(barPrefab, new Vector3(x, -slots * row - 0.2f - bars * barRow, 0f), $"Parameter {t}.{d}.{p}");
                        Transform frame = o.transform.Find("Frame");
                        Transform fill = o.transform.Find("Fill");
                        _bars.Add(new Bar
                        {
                            Track = t,
                            Path = parameter + "/value",
                            Object = o,
                            Frame = frame,
                            Fill = fill,
                            FillRenderer = fill.GetComponent<Renderer>(),
                            Collider = frame.GetComponent<Collider>(),
                            Label = o.GetComponentInChildren<TextMesh>(),
                            Value = _bound.Find(parameter + "/value"),
                            Min = _bound.Find(parameter + "/min"),
                            Max = _bound.Find(parameter + "/max"),
                            Name = _bound.Find(parameter + "/name"),
                            TrackColour = _bound.Find(track + "/colour")
                        });
                        bars++;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ showing it

        private static Color ColourOf(LinkStateNode node, Color fallback)
        {
            if (node == null || node.Value.Type != LinkValueType.Colour) return fallback;
            LinkValue v = node.Value;
            return new Color(v.R / 255f, v.G / 255f, v.B / 255f);
        }

        private static bool Bool(LinkStateNode node) => node != null && node.Value.AsBool;

        private void Show(float time)
        {
            _block ??= new MaterialPropertyBlock();
            float pulse = 1f;
            if (clock != null && clock.HasTime && clock.Playing)
            {
                double beat = clock.Beat;
                pulse = 0.75f + 0.25f * (float)(1.0 - (beat - System.Math.Floor(beat)));
            }
            bool blink = Mathf.Repeat(time * 4f, 1f) < 0.5f;
            foreach (Header h in _headers)
            {
                string name = h.Name != null ? h.Name.Value.AsText : "";
                if (Bool(h.Mute)) name += " (muted)";
                if (h.Label != null && h.Label.text != name) h.Label.text = name;
            }
            foreach (Cell cell in _cells)
            {
                bool hasClip = Bool(cell.HasClip);
                Color colour = hasClip ? ColourOf(cell.Colour, empty) : empty;
                float level = !hasClip ? 0.05f
                    : Bool(cell.Playing) ? 0.9f * pulse
                    : Bool(cell.Triggered) ? (blink ? 0.8f : 0.2f)
                    : 0.2f;
                if (Bool(cell.Mute)) level *= 0.4f;
                cell.Level = level;
                LinkDemoGlow.Set(cell.Renderer, _block, dark, colour, level, 1.2f);
                string label = hasClip && cell.Name != null ? cell.Name.Value.AsText : "";
                // A triggered clip counts down to its start beat (LiveSession §3.3).
                if (Bool(cell.Triggered) && cell.StartBeat != null && cell.StartBeat.Value.Type == LinkValueType.Float && clock != null && clock.HasTime)
                {
                    double left = System.Math.Max(0.0, cell.StartBeat.Value.AsDouble - clock.Beat);
                    label += "\nin " + left.ToString("0.0", CultureInfo.InvariantCulture);
                }
                if (cell.Label != null && cell.Label.text != label) cell.Label.text = label;
            }
            foreach (Bar bar in _bars)
            {
                double min = bar.Min?.Value.AsDouble ?? 0, max = bar.Max?.Value.AsDouble ?? 1;
                double value = bar.Value?.Value.AsDouble ?? min;
                float n = max > min ? Mathf.Clamp01((float)((value - min) / (max - min))) : 0f;
                bar.Fill.localScale = new Vector3(Mathf.Max(0.001f, n * barWidth), bar.Fill.localScale.y, bar.Fill.localScale.z);
                bar.Fill.localPosition = new Vector3((n - 1f) * barWidth * 0.5f, bar.Fill.localPosition.y, bar.Fill.localPosition.z);
                LinkDemoGlow.Set(bar.FillRenderer, _block, dark, ColourOf(bar.TrackColour, empty), 0.7f);
                string label = (bar.Name != null ? bar.Name.Value.AsText : "") + " " + value.ToString("0.00", CultureInfo.InvariantCulture);
                if (bar.Label != null && bar.Label.text != label) bar.Label.text = label;
            }
        }

        // ------------------------------------------------------------------ clicks and drags

        private void Pointer()
        {
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
            if (pointer == null || view == null) return;
            Ray ray = view.ScreenPointToRay(pointer.position.ReadValue());
            if (pointer.press.wasPressedThisFrame) Press(ray);
            else if (pointer.press.isPressed) Drag(ray);
            else if (pointer.press.wasReleasedThisFrame) Release();
#endif
        }

        /// <summary>A press along a ray: launches the clip hit, or starts dragging the bar hit. True when something was hit.</summary>
        public bool Press(Ray ray)
        {
            Physics.SyncTransforms();
            if (!Physics.Raycast(ray, out RaycastHit hit, 500f)) return false;
            foreach (Cell cell in _cells)
            {
                if (cell.Collider != hit.collider) continue;
                if (!Bool(cell.HasClip)) return true;
                // The clip that plays: its track stops; another: it launches.
                bool stop = Bool(cell.Playing) && !Bool(cell.Triggered);
                if (stop ? mirror.Call(cell.TrackPath, "stop", r => LastResult = r) : mirror.Call(cell.Path, "launch", r => LastResult = r)) CommandsSent++;
                return true;
            }
            foreach (Bar bar in _bars)
            {
                if (bar.Collider != hit.collider) continue;
                _dragging = bar;
                SetFrom(bar, ray);
                return true;
            }
            return false;
        }

        /// <summary>A drag along a ray: sets the parameter whose bar is held.</summary>
        public void Drag(Ray ray)
        {
            if (_dragging != null) SetFrom(_dragging, ray);
        }

        public void Release() => _dragging = null;

        private void SetFrom(Bar bar, Ray ray)
        {
            Plane plane = new(bar.Frame.forward, bar.Frame.position);
            if (!plane.Raycast(ray, out float distance)) return;
            float along = Mathf.Clamp01(bar.Frame.InverseTransformPoint(ray.GetPoint(distance)).x + 0.5f);
            double min = bar.Min?.Value.AsDouble ?? 0, max = bar.Max?.Value.AsDouble ?? 1;
            double value = min + along * (max - min);
            if (!double.IsNaN(bar.Sent) && System.Math.Abs(value - bar.Sent) < (max - min) * 0.002) return;
            bar.Sent = value;
            // Sets of one node wait at the hub while one is in flight, and a later one replaces
            // the earlier: dragging sends as often as it moves (Protocol §12).
            if (mirror.Set(bar.Path, LinkValue.Of(value), r => LastResult = r)) CommandsSent++;
        }
    }
}
