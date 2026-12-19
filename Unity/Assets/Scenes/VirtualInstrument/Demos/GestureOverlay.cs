using System.Globalization;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// The overlay of the Phase 1 scenes (plan D15): the latest contact's fields that the mapping
    /// reads, the latest gesture's ten fields as bars, and the envelope of each note the synth
    /// plays (the level of each voice over the last two seconds). With a <see cref="StrikeBench"/>,
    /// the patch and the step of the sweep. Drawn with IMGUI; a demo's tool, it allocates.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Gesture Overlay")]
    public sealed class GestureOverlay : MonoBehaviour, IChannelListener
    {
        private const int History = 120;
        private const int MaxVoices = 8;

        [SerializeField] private string title = "";
        [SerializeField] private string contactChannel = "collision";
        [SerializeField] private string gestureChannel = "gestures";
        [SerializeField] private string[] contactFields = { "incidence", "momentum", "mass", "sourceHardness", "actorSharpness", "actorHardness", "force", "grazeSpeed", "partSpeed" };
        [SerializeField] private SynthState synthState;
        [SerializeField] private StrikeBench bench;

        private readonly ChannelBinding _contactBinding = new(), _gestureBinding = new();
        private ControlChannel _contacts, _gestures;
        private int _contactStrand = -1, _gestureStrand = -1;
        private ChannelFieldHandle[] _contactHandles = System.Array.Empty<ChannelFieldHandle>();
        private readonly float[][] _levels = new float[MaxVoices][];
        private int _head;
        private long _contactsSeen, _gesturesSeen;
        private GUIStyle _style;
        private float _height = 560f;

        public void Configure(string heading, string contacts, string gestures, SynthState state, StrikeBench strikeBench = null)
        {
            title = heading;
            contactChannel = contacts;
            gestureChannel = gestures;
            synthState = state;
            bench = strikeBench;
            _contactBinding.Clear();
            _gestureBinding.Clear();
        }

        public long ContactsSeen => _contactsSeen;
        public long GesturesSeen => _gesturesSeen;

        private void Bind()
        {
            _contactBinding.Refresh(this, contactChannel);
            if (!ReferenceEquals(_contactBinding.Channel, _contacts))
            {
                _contacts?.RemoveListener(this);
                _contacts = _contactBinding.Channel;
                _contactStrand = -1;
                if (_contacts != null)
                {
                    _contactHandles = new ChannelFieldHandle[contactFields.Length];
                    for (int i = 0; i < contactFields.Length; i++) _contactHandles[i] = _contacts.Schema.GetHandle(contactFields[i]);
                    _contacts.AddListener(this);
                }
            }
            _gestureBinding.Refresh(this, gestureChannel);
            if (!ReferenceEquals(_gestureBinding.Channel, _gestures))
            {
                _gestures?.RemoveListener(this);
                _gestures = _gestureBinding.Channel;
                _gestureStrand = -1;
                _gestures?.AddListener(this);
            }
        }

        private void OnEnable()
        {
            for (int v = 0; v < MaxVoices; v++) _levels[v] ??= new float[History];
            Bind();
        }

        private void OnDisable()
        {
            _contacts?.RemoveListener(this);
            _gestures?.RemoveListener(this);
            _contacts = _gestures = null;
            _contactBinding.Clear();
            _gestureBinding.Clear();
        }

        private void Update()
        {
            Bind();
            _head = (_head + 1) % History;
            for (int v = 0; v < MaxVoices; v++) _levels[v][_head] = 0f;
            if (synthState == null) return;
            var voices = synthState.Voices;
            for (int v = 0; v < voices.Count && v < MaxVoices; v++)
                if (voices[v].voiceId > 0) _levels[v][_head] = voices[v].level;
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel == _contacts)
            {
                _contactStrand = strand;
                _contactsSeen++;
            }
            else if (channel == _gestures)
            {
                _gestureStrand = strand;
                _gesturesSeen++;
            }
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
        void IChannelListener.OnFree(ControlChannel channel, int strand) { }
        void IChannelListener.OnStepped(ControlChannel channel) { }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private void Bar(Rect r, float value, float min, float max, Color color)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            float zero = Mathf.InverseLerp(min, max, Mathf.Clamp(0f, min, max));
            float at = Mathf.InverseLerp(min, max, Mathf.Clamp(value, min, max));
            float from = Mathf.Min(zero, at), to = Mathf.Max(zero, at);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x + from * r.width, r.y, Mathf.Max(1f, (to - from) * r.width), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void OnGUI()
        {
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = Color.white } };
            const float x = 10f, width = 380f, line = 17f;
            float y = 10f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 6, y - 6, width + 12, _height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUIStyle heading = new(_style) { fontSize = 14, fontStyle = FontStyle.Bold, wordWrap = true };
            float titleHeight = heading.CalcHeight(new GUIContent(title), width);
            GUI.Label(new Rect(x, y, width, titleHeight), title, heading);
            y += titleHeight + 4;
            if (bench != null && bench.Strikes > 0)
            {
                StrikePlan p = bench.Current;
                GestureResponse r = p.Response < bench.ResponseCount ? bench.ResponseAt(p.Response) : null;
                GUI.Label(new Rect(x, y, width, line), $"Patch: {(r != null ? r.name : "-")}   strike {p.Index + 1}", _style);
                y += line;
                string what = p.Sweep switch
                {
                    StrikeSweep.Incidence => $"angle {p.AngleDegrees:0}°",
                    StrikeSweep.Sharpness => $"sharpness {F(p.Sharpness)}, hardness {F(p.Hardness)}",
                    _ => $"mass {p.Mass:0.000} kg, momentum {p.Momentum:0.000}",
                };
                GUI.Label(new Rect(x, y, width, line), $"Sweep: {p.Sweep}, step {p.Step + 1}/{StrikeBench.StepsPerSweep}: {what}", _style);
                y += line + 4;
            }

            GUI.Label(new Rect(x, y, width, line), $"Contact ({contactChannel}, {_contactsSeen} so far)", new GUIStyle(_style) { fontStyle = FontStyle.Bold });
            y += line;
            if (_contacts != null && _contactStrand >= 0 && _contactStrand < _contacts.Capacity)
            {
                var values = _contacts.Values(_contactStrand);
                for (int i = 0; i < _contactHandles.Length; i += 3)
                {
                    string row = "";
                    for (int k = i; k < i + 3 && k < _contactHandles.Length; k++)
                        if (_contactHandles[k].IsValid) row += $"{contactFields[k]} {F(values[_contactHandles[k].Offset])}   ";
                    GUI.Label(new Rect(x, y, width, line), row, _style);
                    y += line;
                }
            }
            else y += line;
            y += 4;

            GUI.Label(new Rect(x, y, width, line), $"Gesture ({gestureChannel}, {_gesturesSeen} so far)", new GUIStyle(_style) { fontStyle = FontStyle.Bold });
            y += line;
            if (_gestures != null && _gestureStrand >= 0 && _gestureStrand < _gestures.Capacity)
            {
                var values = _gestures.Values(_gestureStrand);
                for (int f = 0; f < GestureSchema.FieldCount && f < values.Length; f++)
                {
                    GestureField field = (GestureField)f;
                    GestureSchema.RangeOf(field, out float min, out float max);
                    float shown = values[f];
                    GUI.Label(new Rect(x, y, 90, line), field.ToString(), _style);
                    Bar(new Rect(x + 92, y + 3, 220, line - 6), shown, min, max, GestureSchema.ModeOf(field) switch
                    {
                        ChannelFieldMode.Fixed => new Color(1f, 0.75f, 0.3f),
                        ChannelFieldMode.Changing => new Color(0.4f, 0.8f, 1f),
                        _ => new Color(0.8f, 0.5f, 1f),
                    });
                    GUI.Label(new Rect(x + 318, y, 60, line), field == GestureField.Pitch ? values[f].ToString("0.0", CultureInfo.InvariantCulture) : F(values[f]), _style);
                    y += line;
                }
            }
            else y += line;
            y += 4;

            GUI.Label(new Rect(x, y, width, line), "Notes: the level of each voice, last 2 s", new GUIStyle(_style) { fontStyle = FontStyle.Bold });
            y += line;
            Rect plot = new(x, y, width, 90f);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(plot, Texture2D.whiteTexture);
            float step = plot.width / History;
            for (int v = 0; v < MaxVoices; v++)
            {
                GUI.color = Color.HSVToRGB(v / (float)MaxVoices, 0.6f, 1f);
                for (int i = 0; i < History; i++)
                {
                    float level = _levels[v][(_head + 1 + i) % History];
                    if (level <= 0.001f) continue;
                    float h = Mathf.Clamp01(level) * (plot.height - 2);
                    GUI.DrawTexture(new Rect(plot.x + i * step, plot.yMax - h - 1, Mathf.Max(1f, step), 2f), Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;
            _height = plot.yMax + 6f - 4f;
        }
    }
}
