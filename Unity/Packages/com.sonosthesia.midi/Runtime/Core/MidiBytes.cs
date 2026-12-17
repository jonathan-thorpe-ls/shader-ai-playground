using System;

namespace Sonosthesia.Midi
{
    /// <summary>Takes the messages a <see cref="MidiByteParser"/> makes, one at a time.</summary>
    public interface IMidiMessageSink
    {
        void Write(in MidiMessage message);
    }

    /// <summary>
    /// Messages to MIDI 1.0 bytes (Design §3). Every message is written with its status: running
    /// status is never written.
    /// </summary>
    public static class MidiBytes
    {
        /// <summary>The most bytes one message can take: a system exclusive packet with F0 and F7.</summary>
        public const int MaximumLength = 8;

        /// <summary>
        /// Writes the bytes of a message; returns how many, 0 for a message with no MIDI 1.0 form
        /// (utility, MIDI 2.0, an unknown type). A system exclusive packet writes its data, with F0
        /// before a start or complete packet and F7 after an end or complete packet.
        /// </summary>
        public static int Write(in MidiMessage message, Span<byte> destination)
        {
            switch (message.MessageType)
            {
                case MidiMessage.MessageTypeMidi1ChannelVoice:
                {
                    int status = message.Status;
                    int length = status == MidiMessage.StatusProgramChange || status == MidiMessage.StatusChannelPressure ? 2 : 3;
                    if (status < 0x80 || destination.Length < length) return 0;
                    destination[0] = (byte)message.StatusByte;
                    destination[1] = (byte)message.Data1;
                    if (length == 3) destination[2] = (byte)message.Data2;
                    return length;
                }
                case MidiMessage.MessageTypeSystem:
                {
                    int status = message.StatusByte;
                    int length = SystemLength(status);
                    if (length == 0 || destination.Length < length) return 0;
                    destination[0] = (byte)status;
                    if (length > 1) destination[1] = (byte)message.Data1;
                    if (length > 2) destination[2] = (byte)message.Data2;
                    return length;
                }
                case MidiMessage.MessageTypeSysEx7:
                {
                    MidiSysExPart part = message.SysExPart;
                    bool start = part == MidiSysExPart.Complete || part == MidiSysExPart.Start;
                    bool end = part == MidiSysExPart.Complete || part == MidiSysExPart.End;
                    int count = message.SysExByteCount;
                    int length = count + (start ? 1 : 0) + (end ? 1 : 0);
                    if (destination.Length < length) return 0;
                    int at = 0;
                    if (start) destination[at++] = 0xF0;
                    for (int i = 0; i < count; i++) destination[at++] = (byte)message.SysExByte(i);
                    if (end) destination[at++] = 0xF7;
                    return at;
                }
                default:
                    return 0;
            }
        }

        /// <summary>The length in bytes of a system message from its status byte, F1 to FF; 0 for F0, F7 and the undefined ones.</summary>
        public static int SystemLength(int status) => status switch
        {
            0xF1 => 2, // MIDI time code quarter frame
            0xF2 => 3, // song position
            0xF3 => 2, // song select
            0xF6 => 1, // tune request
            0xF8 or 0xFA or 0xFB or 0xFC or 0xFE or 0xFF => 1,
            _ => 0
        };

        /// <summary>The data bytes that follow a channel voice status, 0x80 to 0xEF.</summary>
        public static int ChannelDataLength(int status) =>
            (status & 0xF0) is MidiMessage.StatusProgramChange or MidiMessage.StatusChannelPressure ? 1 : 2;
    }

    /// <summary>
    /// MIDI 1.0 bytes to messages (Design §3), for one stream of bytes such as one port. Running
    /// status is understood; real-time bytes may come anywhere, inside a message or a system
    /// exclusive, without disturbing either; system exclusive is cut into packets of six bytes.
    /// A data byte with no status to apply it to is dropped and counted. Not thread-safe: one
    /// parser per stream, used by one thread at a time. Allocates nothing.
    /// </summary>
    public sealed class MidiByteParser
    {
        private readonly int _group;
        private int _status;          // the running status, or a system common status being collected; 0 for none
        private int _expected;        // data bytes the status needs
        private int _count;           // data bytes collected
        private int _data1;
        private bool _inSysEx;
        private bool _sysExStarted;   // a start packet has been written for the current message
        private readonly byte[] _sysEx = new byte[6];
        private int _sysExCount;

        public MidiByteParser(int group = 0) => _group = group & 0xF;

        /// <summary>Data bytes dropped because no status applied to them.</summary>
        public long Dropped { get; private set; }

        /// <summary>Messages written.</summary>
        public long Parsed { get; private set; }

        /// <summary>Forgets the running status and any partial message, as at a new connection.</summary>
        public void Reset()
        {
            _status = 0;
            _expected = 0;
            _count = 0;
            _inSysEx = false;
            _sysExStarted = false;
            _sysExCount = 0;
        }

        public void Parse(ReadOnlySpan<byte> bytes, IMidiMessageSink sink)
        {
            for (int i = 0; i < bytes.Length; i++)
                Parse(bytes[i], sink);
        }

        public void Parse(byte value, IMidiMessageSink sink)
        {
            if (value >= 0xF8)
            {
                // Real time: on its own, wherever it falls. F9 and FD are undefined and ignored.
                if (value != 0xF9 && value != 0xFD)
                    Emit(MidiMessage.System(value, 0, 0, _group), sink);
                return;
            }

            if (value >= 0x80)
            {
                if (_inSysEx)
                {
                    // F7 ends it; any other status ends it too, unterminated.
                    FlushSysEx(sink, end: true);
                    if (value == 0xF7)
                        return;
                }
                if (value == 0xF7)
                    return; // an end with no start
                if (value == 0xF0)
                {
                    _inSysEx = true;
                    _sysExStarted = false;
                    _sysExCount = 0;
                    _status = 0;
                    return;
                }
                if (value < 0xF0)
                {
                    _status = value;
                    _expected = MidiBytes.ChannelDataLength(value);
                    _count = 0;
                    return;
                }
                // System common clears the running status.
                int length = MidiBytes.SystemLength(value);
                if (length == 1)
                {
                    _status = 0;
                    Emit(MidiMessage.System(value, 0, 0, _group), sink);
                    return;
                }
                if (length == 0)
                {
                    _status = 0;
                    return; // F4, F5: undefined
                }
                _status = value;
                _expected = length - 1;
                _count = 0;
                return;
            }

            // A data byte.
            if (_inSysEx)
            {
                if (_sysExCount == 6)
                    FlushSysEx(sink, end: false);
                _sysEx[_sysExCount++] = value;
                return;
            }
            if (_status == 0)
            {
                Dropped++;
                return;
            }
            if (_count == 0)
            {
                _data1 = value;
                _count = 1;
                if (_expected > 1) return;
                Complete(value, 0, sink);
                return;
            }
            Complete(_data1, value, sink);
        }

        private void Complete(int data1, int data2, IMidiMessageSink sink)
        {
            int status = _status;
            _count = 0;
            if (status < 0xF0)
            {
                // The status stays: running status.
                Emit(MidiMessage.ChannelVoice(status & 0xF0, status & 0xF, data1, _expected > 1 ? data2 : 0, _group), sink);
                return;
            }
            _status = 0;
            Emit(MidiMessage.System(status, data1, _expected > 1 ? data2 : 0, _group), sink);
        }

        private void FlushSysEx(IMidiMessageSink sink, bool end)
        {
            MidiSysExPart part = end
                ? _sysExStarted ? MidiSysExPart.End : MidiSysExPart.Complete
                : _sysExStarted ? MidiSysExPart.Continue : MidiSysExPart.Start;
            Emit(MidiMessage.SysEx(part, new ReadOnlySpan<byte>(_sysEx, 0, _sysExCount), _group), sink);
            _sysExStarted = true;
            _sysExCount = 0;
            if (end)
            {
                _inSysEx = false;
                _sysExStarted = false;
            }
        }

        private void Emit(in MidiMessage message, IMidiMessageSink sink)
        {
            Parsed++;
            sink?.Write(in message);
        }
    }
}
