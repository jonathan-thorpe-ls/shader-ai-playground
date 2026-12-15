// SPDX-License-Identifier: MIT
//
// MIDI 1.0 byte-stream parser for channel voice messages, written from the MIDI 1.0 Detailed
// Specification (MIDI Manufacturers Association, 4.2.1): status bytes 0x80 to 0xEF carry their
// channel in the low nibble and are followed by one or two data bytes; running status lets
// further messages of the same status omit it; system real-time bytes (0xF8 to 0xFF) may appear
// anywhere and do not affect running status; system common and exclusive messages cancel it.

namespace Sonosthesia.Sound.Midi
{
    public enum MidiMessageKind : byte
    {
        NoteOff,
        NoteOn,
        ControlChange,
        PitchBend,
    }

    public struct MidiMessage
    {
        public MidiMessageKind kind;
        /// <summary>0 to 15.</summary>
        public byte channel;
        /// <summary>Note number or controller number.</summary>
        public byte data1;
        /// <summary>Velocity or controller value. A note-on with velocity 0 is reported as a note-off.</summary>
        public byte data2;
        /// <summary>Pitch bend, -8192 to 8191.</summary>
        public int bend;

        public static MidiMessage NoteOn(int channel, int note, int velocity) =>
            new MidiMessage { kind = MidiMessageKind.NoteOn, channel = (byte)channel, data1 = (byte)note, data2 = (byte)velocity };

        public static MidiMessage NoteOff(int channel, int note, int velocity = 0) =>
            new MidiMessage { kind = MidiMessageKind.NoteOff, channel = (byte)channel, data1 = (byte)note, data2 = (byte)velocity };

        public static MidiMessage ControlChange(int channel, int controller, int value) =>
            new MidiMessage { kind = MidiMessageKind.ControlChange, channel = (byte)channel, data1 = (byte)controller, data2 = (byte)value };

        public static MidiMessage PitchBend(int channel, int bend) =>
            new MidiMessage { kind = MidiMessageKind.PitchBend, channel = (byte)channel, bend = bend };

        public override string ToString() => kind == MidiMessageKind.PitchBend
            ? $"{kind} ch{channel} {bend}"
            : $"{kind} ch{channel} {data1} {data2}";
    }

    /// <summary>
    /// Turns a MIDI byte stream into <see cref="MidiMessage"/>s: note on and off, control change
    /// and pitch bend. Other channel messages are consumed and skipped, as are system messages.
    /// </summary>
    public struct MidiParser
    {
        byte _status;
        byte _first;
        int _have;
        bool _inSysEx;

        public void Reset()
        {
            _status = 0;
            _have = 0;
            _inSysEx = false;
        }

        static int DataLength(byte status)
        {
            switch (status & 0xF0)
            {
                case 0xC0: // program change
                case 0xD0: // channel pressure
                    return 1;
                default:
                    return 2;
            }
        }

        /// <summary>Feeds one byte; true when it completes a message this parser reports.</summary>
        public bool Feed(byte b, out MidiMessage message)
        {
            message = default;
            if (b >= 0xF8) return false; // system real-time: ignored, running status kept
            if (b >= 0x80)
            {
                if (b == 0xF0) { _inSysEx = true; _status = 0; return false; }
                if (b == 0xF7) { _inSysEx = false; return false; }
                _inSysEx = false;
                _have = 0;
                // System common messages cancel running status; their data bytes are then skipped.
                _status = b < 0xF0 ? b : (byte)0;
                return false;
            }
            if (_inSysEx || _status == 0) return false;

            if (_have == 0 && DataLength(_status) == 2)
            {
                _first = b;
                _have = 1;
                return false;
            }
            byte first = DataLength(_status) == 2 ? _first : b;
            byte second = b;
            _have = 0;

            int channel = _status & 0x0F;
            switch (_status & 0xF0)
            {
                case 0x80:
                    message = MidiMessage.NoteOff(channel, first, second);
                    return true;
                case 0x90:
                    message = second == 0 ? MidiMessage.NoteOff(channel, first) : MidiMessage.NoteOn(channel, first, second);
                    return true;
                case 0xB0:
                    message = MidiMessage.ControlChange(channel, first, second);
                    return true;
                case 0xE0:
                    message = MidiMessage.PitchBend(channel, (first | (second << 7)) - 8192);
                    return true;
                default:
                    return false;
            }
        }
    }
}
