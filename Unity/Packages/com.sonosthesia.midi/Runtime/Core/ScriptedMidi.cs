using System;
using System.Collections.Generic;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// An input that plays a recorded sequence at stated times (Design §4): each message is given
    /// out by <see cref="Read"/> once its time is reached on <see cref="Clock"/>. A test sets the
    /// clock by hand; nothing opens a port. Messages are added in any order and kept sorted by
    /// time (stable: equal times keep the order they were added in). Adding allocates when the
    /// list grows; reading allocates nothing.
    /// </summary>
    public sealed class ScriptedMidiInput : IMidiInput, IMidiMessageSink
    {
        private TimedMidiMessage[] _messages;
        private int _count;
        private int _next;
        private readonly MidiByteParser _parser = new();
        private long _parseTime;

        public string Name { get; }
        public IMidiClock Clock { get; }
        public long Interruptions { get; private set; }

        /// <summary>Messages not given out yet.</summary>
        public int Pending => _count - _next;
        public int Count => _count;

        public ScriptedMidiInput(string name = "Scripted", IMidiClock clock = null, int capacity = 256)
        {
            Name = name;
            Clock = clock ?? new ManualMidiClock();
            _messages = new TimedMidiMessage[Math.Max(1, capacity)];
        }

        /// <summary>The clock, when it is the manual clock made by default.</summary>
        public ManualMidiClock ManualClock => Clock as ManualMidiClock;

        public void Add(long time, MidiMessage message)
        {
            if (_count == _messages.Length)
                Array.Resize(ref _messages, _messages.Length * 2);
            int at = _count;
            while (at > _next && _messages[at - 1].Time > time)
            {
                _messages[at] = _messages[at - 1];
                at--;
            }
            _messages[at] = new TimedMidiMessage(time, message);
            _count++;
        }

        public void Add(in TimedMidiMessage message) => Add(message.Time, message.Message);

        /// <summary>Adds the messages of MIDI 1.0 bytes, running status understood, all at one time.</summary>
        public void AddBytes(long time, params byte[] bytes)
        {
            _parseTime = time;
            _parser.Parse(bytes, this);
        }

        void IMidiMessageSink.Write(in MidiMessage message) => Add(_parseTime, message);

        public void AddAll(IEnumerable<TimedMidiMessage> messages)
        {
            foreach (TimedMidiMessage message in messages)
                Add(message);
        }

        public int Read(Span<TimedMidiMessage> destination)
        {
            long now = Clock.Now;
            int written = 0;
            while (written < destination.Length && _next < _count && _messages[_next].Time <= now)
                destination[written++] = _messages[_next++];
            return written;
        }

        /// <summary>Says that the input was interrupted: a decoder that reads it ends its notes.</summary>
        public void Interrupt() => Interruptions++;

        /// <summary>Forgets every message.</summary>
        public void Clear()
        {
            _count = 0;
            _next = 0;
            _parser.Reset();
        }

        /// <summary>Plays the sequence again from its first message.</summary>
        public void Rewind() => _next = 0;
    }

    /// <summary>
    /// An output that records what it was given (Design §4), for tests and displays. Its list is
    /// allocated at construction; it grows only if more is sent than it holds. Silencing sends a
    /// note-off for each note still sounding, as a port would, and counts.
    /// </summary>
    public sealed class RecordingMidiOutput : IMidiOutput
    {
        private TimedMidiMessage[] _messages;
        private int _count;
        private readonly MidiSoundingNotes _sounding = new();

        public string Name { get; }
        public IMidiClock Clock { get; }
        public int Count => _count;
        public ReadOnlySpan<TimedMidiMessage> Messages => new(_messages, 0, _count);
        public int SilenceCount { get; private set; }
        public int Sounding => _sounding.Count;

        public RecordingMidiOutput(string name = "Recording", IMidiClock clock = null, int capacity = 1024)
        {
            Name = name;
            Clock = clock ?? new ManualMidiClock();
            _messages = new TimedMidiMessage[Math.Max(1, capacity)];
        }

        public TimedMidiMessage this[int index] => _messages[index];

        public void Send(in TimedMidiMessage message)
        {
            if (_count == _messages.Length)
                Array.Resize(ref _messages, _messages.Length * 2);
            _messages[_count++] = message;
            _sounding.Track(message.Message);
        }

        public void Silence()
        {
            SilenceCount++;
            long now = Clock.Now;
            while (_sounding.TryTakeNoteOff(out MidiMessage noteOff))
            {
                if (_count == _messages.Length)
                    Array.Resize(ref _messages, _messages.Length * 2);
                _messages[_count++] = new TimedMidiMessage(now, noteOff);
            }
        }

        public bool IsSounding(int channel, int key) => _sounding.IsSounding(channel, key);

        public void Clear()
        {
            _count = 0;
            _sounding.Clear();
        }

        /// <summary>The messages of one kind, as a new list: for tests.</summary>
        public List<MidiMessage> OfKind(MidiMessageKind kind)
        {
            List<MidiMessage> found = new();
            for (int i = 0; i < _count; i++)
                if (_messages[i].Message.Kind == kind)
                    found.Add(_messages[i].Message);
            return found;
        }
    }
}
