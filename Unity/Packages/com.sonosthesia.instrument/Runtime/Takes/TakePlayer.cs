using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// A source that plays a take into a channel (D13): each stream begins, changes and ends at
    /// the times of the take, on the hub's clock, so the same contacts can be heard again through
    /// another mapping or another response. Writes the take's values as they were at each step
    /// (no interpolation); fixed fields at the begin only, final fields at the end. Loops if
    /// asked. A function of the time: playing, seeking and replaying give the same streams.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Instrument/Take Player")]
    public sealed class TakePlayer : MonoBehaviour
    {
        [Tooltip("The channel written: its schema must have the take's fields.")]
        [SerializeField] private string channelName = "collision";

        [Tooltip("A take written by a Take Recorder or a test (JSON).")]
        [SerializeField] private TextAsset take;

        [Tooltip("Play the take again when it ends.")]
        [SerializeField] private bool loop = true;

        [Tooltip("Seconds of silence between two passes of a loop.")]
        [Min(0f)] [SerializeField] private float gap = 1f;

        [Tooltip("Play only in Play Mode (a test calls Tick itself).")]
        [SerializeField] private bool playModeOnly = true;

        /// <summary>Times within this of each other are the same time: the take's and the hub's are differences of doubles.</summary>
        public const double Epsilon = 1e-6;

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ControlChannel _channel;
        private ChannelTake _take;
        private TextAsset _parsed;
        private ChannelFieldHandle[] _handles = Array.Empty<ChannelFieldHandle>();
        private StreamId[] _ids = Array.Empty<StreamId>();
        private int[] _rows = Array.Empty<int>();
        private bool[] _begun = Array.Empty<bool>();
        private bool[] _ended = Array.Empty<bool>();
        private double _start = double.NaN;
        private int _pass = -1;
        private string _problem;

        public string ChannelName => channelName;
        public ChannelTake Take => _take ??= ChannelTake.FromAsset(take);
        public string Problem => _binding.Problem ?? _problem;
        public long StreamsBegun { get; private set; }

        /// <summary>The length of one pass, gap included.</summary>
        public double Period => Take != null ? Take.duration + gap : 0;

        /// <summary>The pass being played, from 0; −1 before the first tick.</summary>
        public int Pass => _pass;

        /// <summary>Seconds into the present pass (in the gap once past the take's duration); NaN before the first tick.</summary>
        public double PassTime { get; private set; } = double.NaN;

        /// <summary>For builders and tests.</summary>
        public void Configure(string channel, TextAsset takeFile, bool looping = true, float silence = 1f, bool onlyInPlayMode = true)
        {
            Release();
            channelName = channel;
            take = takeFile;
            _take = null;
            _parsed = null;
            loop = looping;
            gap = Mathf.Max(0f, silence);
            playModeOnly = onlyInPlayMode;
            _binding.Clear();
        }

        /// <summary>Plays a take given in code; for tests and the harness.</summary>
        public void Play(ChannelTake playing, string channel, bool looping = false, float silence = 0f)
        {
            Release();
            channelName = channel;
            take = null;
            _take = playing;
            _parsed = null;
            loop = looping;
            gap = silence;
            playModeOnly = false;
            _binding.Clear();
            _start = double.NaN;
        }

        /// <summary>Starts again from the take's beginning at the next tick.</summary>
        public void Restart()
        {
            EndOpen(StreamEndReason.Killed);
            _start = double.NaN;
            _pass = -1;
            PassTime = double.NaN;
        }

        private void Release()
        {
            if (_writer.IsValid) _writer.Release(StreamEndReason.SourceLost);
            _writer = default;
            _channel = null;
        }

        private bool Bind()
        {
            _binding.Refresh(this, channelName);
            ControlChannel channel = _binding.Channel;
            if (!ReferenceEquals(channel, _channel))
            {
                Release();
                _channel = channel;
                if (channel != null) _writer = channel.CreateWriter(this);
                _start = double.NaN;
                _pass = -1;
                if (channel != null && Take != null)
                {
                    _problem = Take.Fits(channel.Schema, out string problem) ? null : problem;
                    _handles = new ChannelFieldHandle[Take.fields.Length];
                    for (int i = 0; i < _handles.Length; i++) _handles[i] = channel.Schema[i].Handle;
                }
            }
            if (take != _parsed && take != null)
            {
                _parsed = take;
                _take = ChannelTake.FromAsset(take);
            }
            return _channel != null && Take != null && _problem == null;
        }

        private void PreparePass()
        {
            int n = Take.streams.Count;
            if (_ids.Length < n)
            {
                _ids = new StreamId[n];
                _rows = new int[n];
                _begun = new bool[n];
                _ended = new bool[n];
            }
            Array.Clear(_ids, 0, n);
            Array.Clear(_rows, 0, n);
            Array.Clear(_begun, 0, n);
            Array.Clear(_ended, 0, n);
        }

        private void EndOpen(StreamEndReason reason)
        {
            if (!_writer.IsValid || _take == null) return;
            for (int i = 0; i < _take.streams.Count && i < _ids.Length; i++)
                if (_begun[i] && !_ended[i])
                {
                    _writer.End(_ids[i], reason);
                    _ended[i] = true;
                }
        }

        /// <summary>Writes what the take holds up to the hub's present time. Called each frame; tests call it before the hub steps.</summary>
        public void Tick()
        {
            if (!Bind()) return;
            double now = _channel.Now;
            if (double.IsNaN(_start)) _start = now;
            double elapsed = now - _start;
            double period = Math.Max(1e-3, Period);
            int pass = loop ? (int)Math.Floor(elapsed / period) : 0;
            if (pass != _pass)
            {
                EndOpen(StreamEndReason.Released);
                _pass = pass;
                PreparePass();
            }
            double t = elapsed - (loop ? pass * period : 0) + Epsilon;
            PassTime = t - Epsilon;
            List<ChannelTake.Stream> streams = Take.streams;
            for (int i = 0; i < streams.Count; i++)
            {
                ChannelTake.Stream s = streams[i];
                if (_ended[i] || s.begin > t) continue;
                if (!_begun[i])
                {
                    _ids[i] = _writer.Begin(Math.Min(0, s.begin - t + Epsilon));
                    _begun[i] = true;
                    StreamsBegun++;
                    if (s.rows.Count > 0) Write(_ids[i], s.rows[0].values, ChannelFieldMode.Fixed, true);
                    _rows[i] = 0;
                }
                int row = _rows[i];
                while (row + 1 < s.rows.Count && s.rows[row + 1].time <= t && (!s.Ended || s.rows[row + 1].time < s.end)) row++;
                if (row != _rows[i])
                {
                    _rows[i] = row;
                    Write(_ids[i], s.rows[row].values, ChannelFieldMode.Changing, false);
                }
                if (s.Ended && s.end <= t)
                {
                    if (s.rows.Count > 0)
                    {
                        float[] last = s.rows[^1].values;
                        Write(_ids[i], last, ChannelFieldMode.Changing, false);
                        Write(_ids[i], last, ChannelFieldMode.Final, false);
                    }
                    _writer.End(_ids[i], s.reason == StreamEndReason.None ? StreamEndReason.Released : s.reason, Math.Min(0, s.end - t + Epsilon));
                    _ended[i] = true;
                }
            }
        }

        private void Write(StreamId id, float[] values, ChannelFieldMode mode, bool atBegin)
        {
            if (values == null) return;
            for (int f = 0; f < _handles.Length; f++)
            {
                ChannelFieldHandle h = _handles[f];
                bool due = atBegin ? h.Mode != ChannelFieldMode.Final : h.Mode == mode;
                if (!due || h.Offset + h.Width > values.Length) continue;
                _writer.Set(id, h, new ReadOnlySpan<float>(values, h.Offset, h.Width));
            }
        }

        private void OnEnable() => GestureSchema.EnsureRegistered();

        private void OnDisable()
        {
            Release();
            _binding.Clear();
            _start = double.NaN;
            _pass = -1;
        }

        private void Update()
        {
            if (playModeOnly && !Application.isPlaying) return;
            Tick();
        }
    }
}
