using System;
using System.Globalization;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>One way of hearing a take: a mapping and a response.</summary>
    [Serializable]
    public sealed class ComparisonLane
    {
        public string label = "";
        public GestureMapping mapping;
        public GestureResponse response;

        public ComparisonLane() { }

        public ComparisonLane(string name, GestureMapping gestureMapping, GestureResponse gestureResponse)
        {
            label = name;
            mapping = gestureMapping;
            response = gestureResponse;
        }
    }

    /// <summary>
    /// Scene 4, <c>4 Mapping Comparison</c> (plan §5.5): one take played again and again into the
    /// contact channel, each pass through the next lane, a mapping and a response, switched in the
    /// gap between passes. Each note's fixed gesture fields and its loudest moment are kept per
    /// lane and drawn side by side, the take's notes in rows and the lanes in columns, so that a
    /// change of mapping or of response can be heard and read on the same contacts.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Mapping Comparison")]
    public sealed class MappingComparison : MonoBehaviour, IChannelListener, IDemoStatus
    {
        public const int MaximumNotes = 32;

        /// <summary>What a note of a lane did: its fixed fields at the begin and the highest peak of its voice.</summary>
        public struct NoteReading
        {
            public bool Seen;
            public float Energy, Hardness, Brightness;
            public float Peak;
        }

        [SerializeField] private TakePlayer player;
        [SerializeField] private GestureMap map;
        [SerializeField] private GestureVoices voices;
        [SerializeField] private NoteSynthState synthState;
        [SerializeField] private string gestureChannel = "gestures";
        [SerializeField] private ComparisonLane[] lanes = Array.Empty<ComparisonLane>();

        private readonly ChannelBinding _binding = new();
        private ControlChannel _gestures;
        private int _lane = -1;
        private int _pass = -1;
        private int _notesInPass;
        private NoteReading[][] _readings = Array.Empty<NoteReading[]>();
        private int[] _strandNote = Array.Empty<int>();
        private GUIStyle _style;

        public int LaneCount => lanes.Length;
        public ComparisonLane LaneAt(int i) => lanes[i];
        /// <summary>The lane the present pass plays through; −1 before the first.</summary>
        public int Lane => _lane;
        public int Pass => _pass;
        public NoteReading Reading(int lane, int note) => _readings[lane][note];

        public void Configure(TakePlayer takePlayer, GestureMap gestureMap, GestureVoices consumer, NoteSynthState state, string gestures, ComparisonLane[] played)
        {
            player = takePlayer;
            map = gestureMap;
            voices = consumer;
            synthState = state;
            gestureChannel = gestures;
            lanes = played ?? Array.Empty<ComparisonLane>();
        }

        /// <summary>The lane a pass plays through.</summary>
        public static int LaneOf(int pass, int laneCount) => laneCount > 0 ? ((pass % laneCount) + laneCount) % laneCount : 0;

        private void OnEnable()
        {
            _readings = new NoteReading[lanes.Length][];
            for (int l = 0; l < lanes.Length; l++) _readings[l] = new NoteReading[MaximumNotes];
            _lane = -1;
            _pass = -1;
        }

        private void OnDisable()
        {
            _gestures?.RemoveListener(this);
            _gestures = null;
            _binding.Clear();
        }

        private void Bind()
        {
            _binding.Refresh(this, gestureChannel);
            if (ReferenceEquals(_binding.Channel, _gestures)) return;
            _gestures?.RemoveListener(this);
            _gestures = _binding.Channel;
            _gestures?.AddListener(this);
        }

        private void SetLane(int lane)
        {
            if (lane == _lane || lane < 0 || lane >= lanes.Length) return;
            _lane = lane;
            ComparisonLane l = lanes[lane];
            if (map != null) map.SetMapping(l.mapping);
            if (voices != null) voices.SetResponse(l.response, applyPatch: true);
        }

        private void Update()
        {
            Bind();
            if (player == null || lanes.Length == 0) return;
            if (_lane < 0) SetLane(0);
            int pass = player.Pass;
            double inPass = player.PassTime;
            ChannelTake take = player.Take;
            if (pass >= 0 && pass != _pass)
            {
                _pass = pass;
                _notesInPass = 0;
                SetLane(LaneOf(pass, lanes.Length));
                Array.Clear(_readings[_lane], 0, MaximumNotes);
            }
            // In the gap after the take: the next pass's lane, before its first begin.
            if (take != null && !double.IsNaN(inPass) && inPass > take.duration + 0.05)
                SetLane(LaneOf(pass + 1, lanes.Length));

            // The loudest moment of each note of this pass.
            if (synthState == null || voices == null || _lane < 0 || _gestures == null) return;
            for (int s = 0; s < _strandNote.Length && s < _gestures.Capacity; s++)
            {
                int note = _strandNote[s];
                if (note < 0) continue;
                int voice = voices.VoiceOf(s);
                if (voice < 0) continue;
                var states = synthState.Voices;
                for (int v = 0; v < states.Count; v++)
                    if (states[v].voiceId == voice)
                        _readings[_lane][note].Peak = Mathf.Max(_readings[_lane][note].Peak, states[v].outputPeak);
            }
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (_lane < 0) return;
            if (_strandNote.Length < channel.Capacity)
            {
                int old = _strandNote.Length;
                Array.Resize(ref _strandNote, channel.Capacity);
                for (int i = old; i < _strandNote.Length; i++) _strandNote[i] = -1;
            }
            int note = _notesInPass++;
            _strandNote[strand] = note < MaximumNotes ? note : -1;
            if (note >= MaximumNotes) return;
            var values = channel.Values(strand);
            _readings[_lane][note] = new NoteReading
            {
                Seen = true,
                Energy = values[(int)GestureField.Energy],
                Hardness = values[(int)GestureField.Hardness],
                Brightness = values[(int)GestureField.Brightness],
            };
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            if (strand < _strandNote.Length) _strandNote[strand] = -1;
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
        void IChannelListener.OnStepped(ControlChannel channel) { }

        public string Status
        {
            get
            {
                if (_lane < 0) return "Starting";
                ComparisonLane l = lanes[_lane];
                return $"Pass {_pass + 1}, lane {_lane + 1}/{lanes.Length}: {l.label}\n" +
                       $"Mapping {(l.mapping != null ? l.mapping.name : "-")}, response {(l.response != null ? l.response.name : "-")}";
            }
        }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static string Db(float peak) => peak > 1e-5f ? (20f * Mathf.Log10(peak)).ToString("0", CultureInfo.InvariantCulture) : "-";

        // The table, on the right of the screen: the take's notes in rows, each lane's energy,
        // hardness, brightness and peak (dB) in columns. A demo's tool: it allocates.
        private void OnGUI()
        {
            if (lanes.Length == 0) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 11, normal = { textColor = Color.white } };
            const float line = 15f, column = 34f, laneGap = 10f;
            float laneWidth = 4 * column + laneGap;
            float width = 30f + lanes.Length * laneWidth;
            float x = Screen.width - width - 12f, y = 10f;
            int rows = 0;
            for (int l = 0; l < lanes.Length; l++)
                for (int n = 0; n < MaximumNotes; n++)
                    if (_readings.Length > l && _readings[l][n].Seen) rows = Mathf.Max(rows, n + 1);
            float height = (rows + 3) * line + 10f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 6, y - 6, width + 12, height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUIStyle bold = new(_style) { fontStyle = FontStyle.Bold };
            for (int l = 0; l < lanes.Length; l++)
            {
                float lx = x + 30f + l * laneWidth;
                GUI.color = l == _lane ? new Color(1f, 0.85f, 0.4f) : Color.white;
                GUI.Label(new Rect(lx, y, laneWidth, line), $"{l + 1}. {lanes[l].label}", bold);
                GUI.Label(new Rect(lx, y + line, laneWidth, line), "  e      h      b     dB", _style);
            }
            GUI.color = Color.white;
            y += 2 * line + 4f;
            for (int n = 0; n < rows; n++)
            {
                GUI.Label(new Rect(x, y, 30f, line), (n + 1).ToString(CultureInfo.InvariantCulture), _style);
                for (int l = 0; l < lanes.Length; l++)
                {
                    NoteReading r = _readings[l][n];
                    if (!r.Seen) continue;
                    float lx = x + 30f + l * laneWidth;
                    GUI.Label(new Rect(lx, y, column, line), F(r.Energy), _style);
                    GUI.Label(new Rect(lx + column, y, column, line), F(r.Hardness), _style);
                    GUI.Label(new Rect(lx + 2 * column, y, column, line), F(r.Brightness), _style);
                    GUI.Label(new Rect(lx + 3 * column, y, column, line), Db(r.Peak), _style);
                }
                y += line;
            }
        }
    }
}
