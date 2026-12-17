using System;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// Shows what is sent (Design §4): keeps the last messages and counts them by kind, then
    /// passes each on to the next output, if one is named. Allocates at set-up only.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Output Monitor")]
    public sealed class MidiOutputMonitor : MidiOutputComponent
    {
        public const int RecentCapacity = 64;

        [Tooltip("The output each message is passed on to; none to keep them here only.")]
        [SerializeField] private MidiOutputComponent next;

        private readonly StopwatchMidiClock _clock = new();
        private readonly TimedMidiMessage[] _recent = new TimedMidiMessage[RecentCapacity];
        private readonly long[] _byKind = new long[Enum.GetValues(typeof(MidiMessageKind)).Length];
        private readonly MidiSoundingNotes _sounding = new();
        private int _recentStart;
        private int _recentCount;

        public MidiOutputComponent Next
        {
            get => next;
            set => next = value == this ? null : value;
        }

        public override string OutputName => name;
        public override IMidiClock Clock => next != null ? next.Clock : _clock;

        public long Total { get; private set; }
        public int SilenceCount { get; private set; }

        /// <summary>Notes sounding, from what was sent.</summary>
        public int Sounding => _sounding.Count;

        public bool IsSounding(int channel, int key) => _sounding.IsSounding(channel, key);

        public long CountOf(MidiMessageKind kind) => _byKind[(int)kind];

        public int RecentCount => _recentCount;

        /// <summary>The recent message at a position, 0 the oldest kept.</summary>
        public TimedMidiMessage Recent(int index) => _recent[(_recentStart + index) % RecentCapacity];

        public void Configure(MidiOutputComponent nextOutput) => Next = nextOutput;

        public override void Send(in TimedMidiMessage message)
        {
            Record(message);
            if (next != null) next.Send(message);
        }

        public override void Silence()
        {
            SilenceCount++;
            long now = Clock.Now;
            while (_sounding.TryTakeNoteOff(out MidiMessage noteOff))
                Record(new TimedMidiMessage(now, noteOff));
            if (next != null) next.Silence();
        }

        public void ClearRecord()
        {
            _recentStart = 0;
            _recentCount = 0;
            Total = 0;
            Array.Clear(_byKind, 0, _byKind.Length);
            _sounding.Clear();
        }

        private void Record(in TimedMidiMessage message)
        {
            Total++;
            _byKind[(int)message.Message.Kind]++;
            _sounding.Track(message.Message);
            if (_recentCount < RecentCapacity)
            {
                _recent[(_recentStart + _recentCount) % RecentCapacity] = message;
                _recentCount++;
            }
            else
            {
                _recent[_recentStart] = message;
                _recentStart = (_recentStart + 1) % RecentCapacity;
            }
        }
    }
}
