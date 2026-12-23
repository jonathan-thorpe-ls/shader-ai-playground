using System;
using System.Diagnostics;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// The clock of an input or an output (Design §4): microseconds, on a time base the input or
    /// output states. A reader compares a message's time with <see cref="Now"/> to tell how old it is.
    /// </summary>
    public interface IMidiClock
    {
        long Now { get; }
    }

    /// <summary>The process's monotonic clock (<see cref="Stopwatch"/>), in microseconds. Local ports and patterns use it.</summary>
    public sealed class StopwatchMidiClock : IMidiClock
    {
        public long Now => MidiTime.Now();
    }

    /// <summary>A clock set by hand, for tests and scripted inputs.</summary>
    public sealed class ManualMidiClock : IMidiClock
    {
        public long Now { get; set; }

        public ManualMidiClock(long now = 0) => Now = now;

        /// <summary>Moves the clock on by seconds.</summary>
        public void Advance(double seconds) => Now += MidiTime.FromSeconds(seconds);
    }

    /// <summary>Microseconds.</summary>
    public static class MidiTime
    {
        public const long PerSecond = 1_000_000;

        /// <summary>The <see cref="Stopwatch"/> time in microseconds. Thread-safe; allocates nothing.</summary>
        public static long Now() => (long)(Stopwatch.GetTimestamp() * (1e6 / Stopwatch.Frequency));

        public static long FromSeconds(double seconds) => (long)Math.Round(seconds * 1e6);

        public static double ToSeconds(long microseconds) => microseconds * 1e-6;
    }

    /// <summary>
    /// Something that gives timed messages (Design §4): a port, a feed of the Link hub, a script.
    /// Read once per frame on the main thread. For one reader: what one call returns, the next
    /// does not; components share an input through <c>MidiInputComponent</c>.
    /// </summary>
    public interface IMidiInput
    {
        string Name { get; }

        /// <summary>The clock of the messages' times.</summary>
        IMidiClock Clock { get; }

        /// <summary>
        /// Moves the messages that arrived since the last call into <paramref name="destination"/>,
        /// oldest first, and returns how many. Fewer than the span holds means there are no more
        /// now; as many means call again.
        /// </summary>
        int Read(Span<TimedMidiMessage> destination);

        /// <summary>
        /// Raised each time the input was interrupted (a connection lost, a port unplugged, a
        /// pattern restarted). A note decoder that sees it change ends its notes.
        /// </summary>
        long Interruptions { get; }
    }

    /// <summary>Takes messages on the thread that receives them (Design §4).</summary>
    public interface IMidiReceiver
    {
        /// <summary>Called on the receiving thread, one message at a time, in order. Must not block or allocate.</summary>
        void Receive(in TimedMidiMessage message);
    }

    /// <summary>
    /// The second way to read an input, for a consumer that cannot wait for a frame, such as a
    /// synthesizer (Design §4): the sound section's MIDI input takes its notes this way.
    /// </summary>
    public interface IMidiThreadInput
    {
        void AddReceiver(IMidiReceiver receiver);
        void RemoveReceiver(IMidiReceiver receiver);
    }

    /// <summary>Something that takes timed messages (Design §4): a port, a feed of the Link hub, a recorder.</summary>
    public interface IMidiOutput
    {
        string Name { get; }

        /// <summary>The clock of the times given to <see cref="Send"/>.</summary>
        IMidiClock Clock { get; }

        /// <summary>
        /// Takes a message meant for its time. A time at or before <see cref="IMidiClock.Now"/>
        /// means now; an output that cannot schedule sends at once.
        /// </summary>
        void Send(in TimedMidiMessage message);

        /// <summary>Ends every note this output has sounding: a note-off for each, at once.</summary>
        void Silence();
    }

    /// <summary>
    /// Which notes an output has sounding, by group, channel and key, from the messages it sent:
    /// what <see cref="IMidiOutput.Silence"/> ends. Allocates at construction only.
    /// </summary>
    public sealed class MidiSoundingNotes
    {
        private readonly ulong[] _bits = new ulong[16 * 16 * 2]; // group, channel, 128 keys in two words
        private int _cursor;

        public int Count { get; private set; }

        /// <summary>Follows a message sent: a note-on sets, a note-off clears, All Notes Off and All Sound Off clear the channel.</summary>
        public void Track(in MidiMessage message)
        {
            if (message.MessageType != MidiMessage.MessageTypeMidi1ChannelVoice) return;
            int row = (message.Group * 16 + message.Channel) * 2;
            if (message.IsNoteStart)
            {
                ref ulong word = ref _bits[row + (message.Key >> 6)];
                ulong bit = 1UL << (message.Key & 63);
                if ((word & bit) == 0) Count++;
                word |= bit;
            }
            else if (message.IsNoteEnd)
            {
                ref ulong word = ref _bits[row + (message.Key >> 6)];
                ulong bit = 1UL << (message.Key & 63);
                if ((word & bit) != 0) Count--;
                word &= ~bit;
            }
            else if (message.Kind == MidiMessageKind.ControlChange && (message.Controller == 123 || message.Controller == 120))
            {
                Count -= PopCount(_bits[row]) + PopCount(_bits[row + 1]);
                _bits[row] = 0;
                _bits[row + 1] = 0;
            }
        }

        public bool IsSounding(int channel, int key, int group = 0) =>
            (_bits[(group * 16 + channel) * 2 + (key >> 6)] & (1UL << (key & 63))) != 0;

        /// <summary>Takes one sounding note away and gives the note-off that ends it; false when none is left.</summary>
        public bool TryTakeNoteOff(out MidiMessage noteOff)
        {
            for (int n = 0; n < _bits.Length; n++, _cursor = (_cursor + 1) % _bits.Length)
            {
                ulong word = _bits[_cursor];
                if (word == 0) continue;
                int bit = TrailingZeroCount(word);
                _bits[_cursor] = word & ~(1UL << bit);
                Count--;
                int row = _cursor / 2;
                int key = (_cursor & 1) * 64 + bit;
                noteOff = MidiMessage.NoteOff(row % 16, key, 0, row / 16);
                return true;
            }
            noteOff = default;
            return false;
        }

        public void Clear()
        {
            Array.Clear(_bits, 0, _bits.Length);
            Count = 0;
        }

        private static int PopCount(ulong value)
        {
            int count = 0;
            while (value != 0)
            {
                value &= value - 1;
                count++;
            }
            return count;
        }

        private static int TrailingZeroCount(ulong value)
        {
            int count = 0;
            while ((value & 1) == 0)
            {
                value >>= 1;
                count++;
            }
            return count;
        }
    }
}
