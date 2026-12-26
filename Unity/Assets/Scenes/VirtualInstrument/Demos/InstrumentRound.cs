using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>One instrument of the round: its host, the player that plays it and the block that stands for it.</summary>
    [Serializable]
    public sealed class InstrumentLane
    {
        public string label = "";
        public SynthHostBase host;
        public VoicePlayer player;
        public Transform block;
    }

    /// <summary>
    /// Scene 1 of Phase 4, <c>1 One Mapping, Many Synths</c> (plan §5.9): one take of gestures through
    /// one mapping into one voice channel, and four instruments that read that channel in turn, a
    /// pass each. A table says which fields of a voice each instrument has.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Instrument Round")]
    public sealed class InstrumentRound : MonoBehaviour, IDemoStatus
    {
        [SerializeField] private TakePlayer take;
        [SerializeField] private InstrumentLane[] lanes = Array.Empty<InstrumentLane>();

        private readonly List<SoundReach> _reach = new();
        private bool[][] _has = Array.Empty<bool[]>();
        private long[] _cursors = Array.Empty<long>();
        private float[] _shown = Array.Empty<float>();
        private Vector3[] _sizes = Array.Empty<Vector3>();
        private int _lane = -1, _kept = -1;
        private GUIStyle _style, _bold;

        public int LaneCount => lanes.Length;
        public InstrumentLane LaneAt(int i) => lanes[i];
        public int Lane => _lane;
        /// <summary>The loudest sample of each lane since the scene began.</summary>
        public float PeakOf(int lane) => _peaks[lane];
        /// <summary>The voices each lane has begun.</summary>
        public long NotesOf(int lane) => lanes[lane].player.VoicesBegun;
        private float[] _peaks = Array.Empty<float>();

        public void Configure(TakePlayer player, InstrumentLane[] played)
        {
            take = player;
            lanes = played;
        }

        /// <summary>Whether a lane's instrument has a field of a voice, with its patch of now.</summary>
        public bool Has(int lane, string field)
        {
            ISoundTarget target = SoundTargets.For(lanes[lane].host);
            _reach.Clear();
            return target != null && target.TryReachVoice(field, _reach, out _);
        }

        private void Start()
        {
            _has = new bool[lanes.Length][];
            _cursors = new long[lanes.Length];
            _peaks = new float[lanes.Length];
            _shown = new float[lanes.Length];
            _sizes = new Vector3[lanes.Length];
            for (int l = 0; l < lanes.Length; l++)
            {
                _has[l] = new bool[SoundVoiceSchema.Schema.FieldCount];
                for (int f = 0; f < _has[l].Length; f++) _has[l][f] = Has(l, SoundVoiceSchema.Schema[f].Name);
                _sizes[l] = lanes[l].block.localScale;
            }
            Use(0);
        }

        private void Use(int lane)
        {
            if (lane == _lane) return;
            _lane = lane;
            // The one that stops lets go of its voices, before the next begins one.
            for (int l = 0; l < lanes.Length; l++)
                if (l != lane) lanes[l].player.enabled = false;
            lanes[lane].player.enabled = true;
        }

        private void Update()
        {
            if (_has.Length != lanes.Length || lanes.Length == 0) return;
#if ENABLE_INPUT_SYSTEM
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                for (int l = 0; l < lanes.Length && l < 9; l++)
                    if (keys[Key.Digit1 + l].wasPressedThisFrame) _kept = l;
                if (keys.digit0Key.wasPressedThisFrame) _kept = -1;
            }
#endif
            if (_kept >= 0) Use(_kept);
            else if (take != null && take.Take != null && take.Pass >= 0)
                // In the gap after the take the next instrument is made ready.
                Use((take.Pass + (take.PassTime > take.Take.duration + 0.3 ? 1 : 0)) % lanes.Length);
            for (int l = 0; l < lanes.Length; l++)
            {
                if (lanes[l].host.ReadPeaks(ref _cursors[l], out float left, out float right, out _))
                {
                    float peak = Mathf.Max(left, right);
                    _peaks[l] = Mathf.Max(_peaks[l], peak);
                    _shown[l] = Mathf.Max(peak, _shown[l] * Mathf.Exp(-6f * Time.deltaTime));
                }
                Vector3 size = _sizes[l];
                size.y *= 0.3f + 3f * _shown[l];
                lanes[l].block.localScale = size;
            }
        }

        public string Status => _lane < 0 ? "Starting" :
            $"{lanes[_lane].label.Replace('\n', ' ')} ({_lane + 1} of {lanes.Length}), {(_kept < 0 ? "in turn" : "kept")}. Keys 1 to {lanes.Length} keep an instrument, 0 plays them in turn";

        private static string Db(float peak) => peak > 1e-4f ? (20f * Mathf.Log10(peak)).ToString("0", CultureInfo.InvariantCulture) + " dB" : "-";

        private void OnGUI()
        {
            if (_has.Length != lanes.Length) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white } };
            _bold ??= new GUIStyle(_style) { fontStyle = FontStyle.Bold, wordWrap = true };
            GUIStyle left = new(_style) { alignment = TextAnchor.UpperLeft };
            const float name = 90f, column = 96f, line = 16f;
            float width = name + lanes.Length * column, x = Screen.width - width - 14f, y = 10f;
            int fields = SoundVoiceSchema.Schema.FieldCount;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 6f, y - 6f, width + 12f, 34f + (fields + 2) * line + 12f), Texture2D.whiteTexture);
            for (int l = 0; l < lanes.Length; l++)
            {
                GUI.color = l == _lane ? new Color(1f, 0.85f, 0.4f) : Color.white;
                GUI.Label(new Rect(x + name + l * column, y, column, 34f), lanes[l].label, _bold);
            }
            y += 34f;
            for (int f = 0; f < fields; f++)
            {
                GUI.color = Color.white;
                GUI.Label(new Rect(x, y, name, line + 4f), SoundVoiceSchema.Schema[f].Name, left);
                for (int l = 0; l < lanes.Length; l++)
                {
                    GUI.color = _has[l][f] ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.35f);
                    GUI.Label(new Rect(x + name + l * column, y, column, line + 4f), _has[l][f] ? "yes" : "-", _style);
                }
                y += line;
            }
            GUI.color = Color.white;
            y += 6f;
            GUI.Label(new Rect(x, y, name, line + 4f), "loudest", left);
            for (int l = 0; l < lanes.Length; l++) GUI.Label(new Rect(x + name + l * column, y, column, line + 4f), Db(_peaks[l]), _style);
        }
    }
}
