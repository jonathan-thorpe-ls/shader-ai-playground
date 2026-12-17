using System;
using System.Globalization;

namespace Sonosthesia.Midi
{
    /// <summary>What a message is, read from its UMP message type and status (Design §3).</summary>
    public enum MidiMessageKind : byte
    {
        /// <summary>A message type this section does not read (types 5 to 15), or an empty message.</summary>
        Other,
        /// <summary>UMP type 0: no-op and jitter reduction.</summary>
        Utility,
        NoteOff,
        /// <summary>A note-on. With a velocity of 0 it ends a note, as MIDI 1.0 says.</summary>
        NoteOn,
        PolyPressure,
        ControlChange,
        ProgramChange,
        ChannelPressure,
        PitchBend,
        /// <summary>UMP type 1, status F1 to F7: time code, song position, song select, tune request.</summary>
        SystemCommon,
        /// <summary>UMP type 1, status F8 to FF: clock, start, continue, stop, active sensing, reset.</summary>
        SystemRealTime,
        /// <summary>UMP type 3: one packet of up to six bytes of a system exclusive message.</summary>
        SysEx,
        /// <summary>UMP type 4: a MIDI 2.0 channel voice message. Held and passed on; not read in Phase 1.</summary>
        Midi2ChannelVoice
    }

    /// <summary>Where a packet of system exclusive data falls in its message (UMP type 3 status).</summary>
    public enum MidiSysExPart : byte
    {
        Complete = 0,
        Start = 1,
        Continue = 2,
        End = 3
    }

    /// <summary>
    /// One MIDI message as Universal MIDI Packet words (Design §3): MIDI 1.0 channel voice and
    /// system messages in one word, system exclusive and MIDI 2.0 channel voice in two. A value
    /// of eight bytes: reading a field is a shift and a mask, and nothing allocates. Messages of
    /// three and four words (UMP types 5, B to F) do not fit; the byte parser never makes them,
    /// and a receiver skips them by their type, as the Link protocol says.
    /// </summary>
    public readonly struct MidiMessage : IEquatable<MidiMessage>
    {
        public const int MessageTypeUtility = 0;
        public const int MessageTypeSystem = 1;
        public const int MessageTypeMidi1ChannelVoice = 2;
        public const int MessageTypeSysEx7 = 3;
        public const int MessageTypeMidi2ChannelVoice = 4;

        // MIDI 1.0 status nibbles.
        public const int StatusNoteOff = 0x80;
        public const int StatusNoteOn = 0x90;
        public const int StatusPolyPressure = 0xA0;
        public const int StatusControlChange = 0xB0;
        public const int StatusProgramChange = 0xC0;
        public const int StatusChannelPressure = 0xD0;
        public const int StatusPitchBend = 0xE0;

        /// <summary>The first word: message type, group, status and the first data bytes.</summary>
        public readonly uint Word0;
        /// <summary>The second word of a two-word message; 0 otherwise.</summary>
        public readonly uint Word1;

        public MidiMessage(uint word0, uint word1 = 0)
        {
            Word0 = word0;
            Word1 = word1;
        }

        /// <summary>The UMP message type, 0 to 15.</summary>
        public int MessageType => (int)(Word0 >> 28);

        /// <summary>The UMP group, 0 to 15. The Link protocol sends 0.</summary>
        public int Group => (int)((Word0 >> 24) & 0xF);

        /// <summary>The number of 32-bit words of a message of this type.</summary>
        public int WordCount => WordCountOf(MessageType);

        /// <summary>The status byte of a MIDI 1.0 or system message (types 1 and 2): 0x90 | channel, 0xF8, ...</summary>
        public int StatusByte => (int)((Word0 >> 16) & 0xFF);

        /// <summary>The status without the channel: 0x80 to 0xE0 for channel voice.</summary>
        public int Status => StatusByte & 0xF0;

        /// <summary>The MIDI channel, 0 to 15 (channel 1 is 0).</summary>
        public int Channel => (int)((Word0 >> 16) & 0xF);

        /// <summary>The first data byte: the key, the controller, the program, the low seven bits of a bend.</summary>
        public int Data1 => (int)((Word0 >> 8) & 0x7F);

        /// <summary>The second data byte: the velocity, the value, the high seven bits of a bend.</summary>
        public int Data2 => (int)(Word0 & 0x7F);

        public int Key => Data1;
        public int Velocity => Data2;
        public int Controller => Data1;
        public int Value => Data2;

        /// <summary>The 14-bit value of a pitch bend, 0 to 16383, centre 8192.</summary>
        public int PitchBend => Data1 | (Data2 << 7);

        /// <summary>The pressure of a channel pressure message (its only data byte).</summary>
        public int ChannelPressure => Data1;

        /// <summary>The 14-bit song position of a song position message, in sixteenth notes.</summary>
        public int SongPosition => Data1 | (Data2 << 7);

        /// <summary>The part of a system exclusive packet.</summary>
        public MidiSysExPart SysExPart => (MidiSysExPart)((Word0 >> 20) & 0xF);

        /// <summary>The number of data bytes in a system exclusive packet, 0 to 6.</summary>
        public int SysExByteCount => Math.Min(6, (int)((Word0 >> 16) & 0xF));

        /// <summary>A data byte of a system exclusive packet, 0 to 5.</summary>
        public int SysExByte(int index) => index switch
        {
            0 => (int)((Word0 >> 8) & 0x7F),
            1 => (int)(Word0 & 0x7F),
            2 => (int)((Word1 >> 24) & 0x7F),
            3 => (int)((Word1 >> 16) & 0x7F),
            4 => (int)((Word1 >> 8) & 0x7F),
            5 => (int)(Word1 & 0x7F),
            _ => 0
        };

        public MidiMessageKind Kind
        {
            get
            {
                switch (MessageType)
                {
                    case MessageTypeUtility:
                        return MidiMessageKind.Utility;
                    case MessageTypeSystem:
                        return StatusByte >= 0xF8 ? MidiMessageKind.SystemRealTime : MidiMessageKind.SystemCommon;
                    case MessageTypeMidi1ChannelVoice:
                        return Status switch
                        {
                            StatusNoteOff => MidiMessageKind.NoteOff,
                            StatusNoteOn => MidiMessageKind.NoteOn,
                            StatusPolyPressure => MidiMessageKind.PolyPressure,
                            StatusControlChange => MidiMessageKind.ControlChange,
                            StatusProgramChange => MidiMessageKind.ProgramChange,
                            StatusChannelPressure => MidiMessageKind.ChannelPressure,
                            StatusPitchBend => MidiMessageKind.PitchBend,
                            _ => MidiMessageKind.Other
                        };
                    case MessageTypeSysEx7:
                        return MidiMessageKind.SysEx;
                    case MessageTypeMidi2ChannelVoice:
                        return MidiMessageKind.Midi2ChannelVoice;
                    default:
                        return MidiMessageKind.Other;
                }
            }
        }

        /// <summary>A note-on with a velocity above 0.</summary>
        public bool IsNoteStart => Kind == MidiMessageKind.NoteOn && Data2 > 0;

        /// <summary>A note-off, or a note-on with a velocity of 0.</summary>
        public bool IsNoteEnd
        {
            get
            {
                MidiMessageKind kind = Kind;
                return kind == MidiMessageKind.NoteOff || (kind == MidiMessageKind.NoteOn && Data2 == 0);
            }
        }

        /// <summary>A message of a channel: MIDI 1.0 or MIDI 2.0 channel voice.</summary>
        public bool HasChannel
        {
            get
            {
                int type = MessageType;
                return type == MessageTypeMidi1ChannelVoice || type == MessageTypeMidi2ChannelVoice;
            }
        }

        /// <summary>The number of words of each UMP message type (MIDI 2.0 UMP specification, table of message types).</summary>
        public static int WordCountOf(int messageType) => messageType switch
        {
            0 or 1 or 2 or 6 or 7 => 1,
            3 or 4 or 8 or 9 or 10 => 2,
            11 or 12 => 3,
            _ => 4
        };

        // ------------------------------------------------------------------ factories

        private static uint Voice(int status, int channel, int data1, int data2, int group) =>
            ((uint)MessageTypeMidi1ChannelVoice << 28) |
            ((uint)(group & 0xF) << 24) |
            ((uint)((status & 0xF0) | (channel & 0xF)) << 16) |
            ((uint)(data1 & 0x7F) << 8) |
            (uint)(data2 & 0x7F);

        /// <summary>A MIDI 1.0 channel voice message from its parts; data bytes are masked to seven bits.</summary>
        public static MidiMessage ChannelVoice(int status, int channel, int data1, int data2 = 0, int group = 0) =>
            new(Voice(status, channel, data1, data2, group));

        public static MidiMessage NoteOn(int channel, int key, int velocity, int group = 0) =>
            new(Voice(StatusNoteOn, channel, key, velocity, group));

        public static MidiMessage NoteOff(int channel, int key, int velocity = 0, int group = 0) =>
            new(Voice(StatusNoteOff, channel, key, velocity, group));

        public static MidiMessage PolyPressure(int channel, int key, int pressure, int group = 0) =>
            new(Voice(StatusPolyPressure, channel, key, pressure, group));

        public static MidiMessage ControlChange(int channel, int controller, int value, int group = 0) =>
            new(Voice(StatusControlChange, channel, controller, value, group));

        public static MidiMessage ProgramChange(int channel, int program, int group = 0) =>
            new(Voice(StatusProgramChange, channel, program, 0, group));

        public static MidiMessage ChannelPressureMessage(int channel, int pressure, int group = 0) =>
            new(Voice(StatusChannelPressure, channel, pressure, 0, group));

        /// <summary>A pitch bend of a 14-bit value, 0 to 16383, centre 8192.</summary>
        public static MidiMessage PitchBendMessage(int channel, int value, int group = 0)
        {
            value = Math.Clamp(value, 0, 16383);
            return new MidiMessage(Voice(StatusPitchBend, channel, value & 0x7F, value >> 7, group));
        }

        /// <summary>A system message (UMP type 1) from its status byte, F1 to FF, and data bytes.</summary>
        public static MidiMessage System(int status, int data1 = 0, int data2 = 0, int group = 0) =>
            new(((uint)MessageTypeSystem << 28) |
                ((uint)(group & 0xF) << 24) |
                ((uint)(status & 0xFF) << 16) |
                ((uint)(data1 & 0x7F) << 8) |
                (uint)(data2 & 0x7F));

        public static MidiMessage TimingClock(int group = 0) => System(0xF8, 0, 0, group);
        public static MidiMessage Start(int group = 0) => System(0xFA, 0, 0, group);
        public static MidiMessage Continue(int group = 0) => System(0xFB, 0, 0, group);
        public static MidiMessage Stop(int group = 0) => System(0xFC, 0, 0, group);

        public static MidiMessage SongPositionMessage(int sixteenths, int group = 0)
        {
            sixteenths = Math.Clamp(sixteenths, 0, 16383);
            return System(0xF2, sixteenths & 0x7F, sixteenths >> 7, group);
        }

        /// <summary>One packet of system exclusive data: up to six bytes, without F0 and F7.</summary>
        public static MidiMessage SysEx(MidiSysExPart part, ReadOnlySpan<byte> data, int group = 0)
        {
            int count = Math.Min(6, data.Length);
            Span<byte> b = stackalloc byte[6];
            b.Clear();
            for (int i = 0; i < count; i++) b[i] = (byte)(data[i] & 0x7F);
            uint word0 = ((uint)MessageTypeSysEx7 << 28) |
                         ((uint)(group & 0xF) << 24) |
                         ((uint)part << 20) |
                         ((uint)count << 16) |
                         ((uint)b[0] << 8) |
                         b[1];
            uint word1 = ((uint)b[2] << 24) | ((uint)b[3] << 16) | ((uint)b[4] << 8) | b[5];
            return new MidiMessage(word0, word1);
        }

        // ------------------------------------------------------------------ equality and text

        public bool Equals(MidiMessage other) => Word0 == other.Word0 && Word1 == other.Word1;
        public override bool Equals(object obj) => obj is MidiMessage other && Equals(other);
        public override int GetHashCode() => (int)(Word0 * 397) ^ (int)Word1;
        public static bool operator ==(MidiMessage a, MidiMessage b) => a.Equals(b);
        public static bool operator !=(MidiMessage a, MidiMessage b) => !a.Equals(b);

        /// <summary>"NoteOn ch1 60 100", channels counted from 1. Allocates: for logs and tests.</summary>
        public override string ToString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            switch (Kind)
            {
                case MidiMessageKind.NoteOn:
                case MidiMessageKind.NoteOff:
                case MidiMessageKind.PolyPressure:
                case MidiMessageKind.ControlChange:
                    return string.Format(c, "{0} ch{1} {2} {3}", Kind, Channel + 1, Data1, Data2);
                case MidiMessageKind.ProgramChange:
                case MidiMessageKind.ChannelPressure:
                    return string.Format(c, "{0} ch{1} {2}", Kind, Channel + 1, Data1);
                case MidiMessageKind.PitchBend:
                    return string.Format(c, "PitchBend ch{0} {1}", Channel + 1, PitchBend);
                case MidiMessageKind.SystemCommon:
                case MidiMessageKind.SystemRealTime:
                    return string.Format(c, "System {0:X2} {1} {2}", StatusByte, Data1, Data2);
                case MidiMessageKind.SysEx:
                    return string.Format(c, "SysEx {0} ({1} bytes)", SysExPart, SysExByteCount);
                default:
                    return string.Format(c, "UMP {0:X8} {1:X8}", Word0, Word1);
            }
        }
    }

    /// <summary>A message with the time it was captured or is meant for, in microseconds on the clock its input or output states (Design §4).</summary>
    public readonly struct TimedMidiMessage
    {
        public readonly long Time;
        public readonly MidiMessage Message;

        public TimedMidiMessage(long time, MidiMessage message)
        {
            Time = time;
            Message = message;
        }

        public override string ToString() => $"{Time.ToString(CultureInfo.InvariantCulture)} {Message}";
    }
}
