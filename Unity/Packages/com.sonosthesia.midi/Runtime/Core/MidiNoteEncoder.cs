using System;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// Notes to messages (Design §5.3, D8). A note is begun with its values and gets a handle; it
    /// is changed and ended by that handle. Plain C# with no Unity type; allocates at construction
    /// and never per note.
    /// <list type="bullet">
    /// <item>The key is the pitch rounded; the rest of the pitch is added to the bend.</item>
    /// <item>In MPE each note gets a member channel: the one with the fewest notes, and among
    /// those the one whose last note ended longest ago. A free channel is always taken first;
    /// beyond the member channels, notes share a channel and its expression, and
    /// <see cref="Shared"/> counts them.</item>
    /// <item>In plain MIDI every note is on one channel: the bend is the channel's (the last
    /// note changed sets it), the pressure is polyphonic pressure, the slide is the channel's.</item>
    /// <item>A change is sent only when the value moved by a step of the message's resolution.</item>
    /// <item><see cref="EndAll"/> ends every note it started.</item>
    /// </list>
    /// </summary>
    public sealed class MidiNoteEncoder
    {
        private struct Note
        {
            public int Handle;
            public int Channel;
            public int Key;
            public int Pressure; // the last poly pressure sent, plain MIDI
        }

        private struct ChannelState
        {
            public int Bend;      // the last 14-bit bend sent, or -1
            public int Pressure;  // the last channel pressure sent, or -1
            public int Slide;     // the last controller 74 sent, or -1
            public int Notes;     // notes sounding on it
            public long LastEnd;  // the order of its last end; 0 never
        }

        private MidiNoteEncoderSettings _settings;
        private Note[] _notes;
        private int _count;
        private readonly ChannelState[] _channels = new ChannelState[16];
        private int _nextHandle = 1;
        private long _endOrder;

        public MidiNoteEncoder() : this(MidiNoteEncoderSettings.Plain) { }

        public MidiNoteEncoder(MidiNoteEncoderSettings settings)
        {
            _settings = settings.Sanitised();
            _notes = new Note[_settings.maximumNotes];
            ResetChannels();
        }

        public MidiNoteEncoderSettings Settings => _settings;
        public int ActiveCount => _count;

        /// <summary>Notes that were given a member channel another note was sounding on.</summary>
        public long Shared { get; private set; }

        /// <summary>Notes refused because <see cref="MidiNoteEncoderSettings.maximumNotes"/> were sounding.</summary>
        public long Dropped { get; private set; }

        public bool ConfigurationSent { get; private set; }

        /// <summary>The master channel of the zone, in MPE.</summary>
        public int MasterChannel => _settings.upperZone ? 15 : 0;

        /// <summary>The member channel at a position of the zone, 0 to members - 1.</summary>
        public int MemberChannel(int index) =>
            _settings.upperZone ? 15 - _settings.zoneMembers + index : 1 + index;

        /// <summary>Changes the settings: every note ends and the configuration is sent again before the next note.</summary>
        public void Configure(MidiNoteEncoderSettings settings, long time = 0, IMidiOutput output = null)
        {
            EndAll(time, output);
            _settings = settings.Sanitised();
            if (_notes.Length != _settings.maximumNotes)
                _notes = new Note[_settings.maximumNotes];
            ResetChannels();
        }

        /// <summary>Forgets what was sent, the configuration included, without sending anything.</summary>
        public void Reset()
        {
            _count = 0;
            ResetChannels();
        }

        /// <summary>The channel a note is on, or -1.</summary>
        public int ChannelOf(int handle)
        {
            int index = IndexOf(handle);
            return index < 0 ? -1 : _notes[index].Channel;
        }

        /// <summary>The key a note was sent with, or -1.</summary>
        public int KeyOf(int handle)
        {
            int index = IndexOf(handle);
            return index < 0 ? -1 : _notes[index].Key;
        }

        /// <summary>Sends the configuration now: in MPE the configuration message, then the bend range if it is not 48; in plain MIDI the bend range if it is not 2.</summary>
        public void SendConfiguration(long time, IMidiOutput output)
        {
            ConfigurationSent = true;
            if (output == null) return;
            if (_settings.mode == MidiNoteMode.Mpe)
            {
                SendParameter(MasterChannel, 6, _settings.zoneMembers, 0, time, output, fine: false);
                if (Math.Abs(_settings.memberBendRange - 48f) > 0.001f)
                {
                    for (int i = 0; i < _settings.zoneMembers; i++)
                        SendBendRange(MemberChannel(i), _settings.memberBendRange, time, output);
                }
            }
            else if (Math.Abs(_settings.plainBendRange - 2f) > 0.001f)
            {
                SendBendRange(_settings.channel, _settings.plainBendRange, time, output);
            }
        }

        /// <summary>Begins a note: its expression, then its note-on. Returns its handle, or 0 if it was refused.</summary>
        public int Begin(in MidiNoteValues values, long time, IMidiOutput output)
        {
            if (_count == _notes.Length)
            {
                Dropped++;
                return 0;
            }
            if (!ConfigurationSent && _settings.sendConfiguration)
                SendConfiguration(time, output);
            ConfigurationSent = true;

            int key = KeyFor(values.Pitch);
            int channel = _settings.mode == MidiNoteMode.Mpe ? ChooseMember() : _settings.channel;
            ref ChannelState state = ref _channels[channel];
            if (state.Notes > 0 && _settings.mode == MidiNoteMode.Mpe)
                Shared++;
            state.Notes++;

            // A key's pressure starts at rest; in plain MIDI it is sent after the note-on, which it needs.
            Note note = new() { Handle = _nextHandle++, Channel = channel, Key = key, Pressure = 0 };
            if (_nextHandle == int.MaxValue) _nextHandle = 1;
            _notes[_count++] = note;

            SendExpression(ref _notes[_count - 1], values, time, output, polyPressure: false);
            int velocity = Math.Clamp((int)Math.Round(values.Velocity * 127f), 1, 127);
            Send(MidiMessage.NoteOn(channel, key, velocity), time, output);
            if (_settings.mode == MidiNoteMode.Plain)
                SendExpression(ref _notes[_count - 1], values, time, output, polyPressure: true);
            return note.Handle;
        }

        /// <summary>Sends what changed of a note's bend, pressure and slide.</summary>
        public void Change(int handle, in MidiNoteValues values, long time, IMidiOutput output)
        {
            int index = IndexOf(handle);
            if (index < 0) return;
            SendExpression(ref _notes[index], values, time, output, polyPressure: true);
        }

        /// <summary>Ends a note with its note-off.</summary>
        public void End(int handle, float releaseVelocity, long time, IMidiOutput output)
        {
            int index = IndexOf(handle);
            if (index < 0) return;
            EndAt(index, releaseVelocity, time, output);
        }

        /// <summary>Ends every note it started, oldest first.</summary>
        public void EndAll(long time, IMidiOutput output)
        {
            while (_count > 0)
                EndAt(0, 0f, time, output);
        }

        // ------------------------------------------------------------------

        private void EndAt(int index, float releaseVelocity, long time, IMidiOutput output)
        {
            Note note = _notes[index];
            for (int i = index + 1; i < _count; i++)
                _notes[i - 1] = _notes[i];
            _count--;
            ref ChannelState state = ref _channels[note.Channel];
            state.Notes = Math.Max(0, state.Notes - 1);
            state.LastEnd = ++_endOrder;
            Send(MidiMessage.NoteOff(note.Channel, note.Key, MidiValues.UnitToSevenBit(releaseVelocity)), time, output);
        }

        private void SendExpression(ref Note note, in MidiNoteValues values, long time, IMidiOutput output, bool polyPressure)
        {
            ref ChannelState state = ref _channels[note.Channel];
            float range = _settings.mode == MidiNoteMode.Mpe ? _settings.memberBendRange : _settings.plainBendRange;
            float bendSemitones = (Finite(values.Pitch) - note.Key) + Finite(values.Bend);
            int bend = MidiValues.UnitToBend(bendSemitones / range);
            if (bend != state.Bend)
            {
                state.Bend = bend;
                Send(MidiMessage.PitchBendMessage(note.Channel, bend), time, output);
            }
            int slide = MidiValues.UnitToSevenBit(values.Slide);
            if (slide != state.Slide)
            {
                state.Slide = slide;
                Send(MidiMessage.ControlChange(note.Channel, 74, slide), time, output);
            }
            int pressure = MidiValues.UnitToSevenBit(values.Pressure);
            if (_settings.mode == MidiNoteMode.Mpe)
            {
                if (pressure != state.Pressure)
                {
                    state.Pressure = pressure;
                    Send(MidiMessage.ChannelPressureMessage(note.Channel, pressure), time, output);
                }
            }
            else if (polyPressure && pressure != note.Pressure)
            {
                note.Pressure = pressure;
                Send(MidiMessage.PolyPressure(note.Channel, note.Key, pressure), time, output);
            }
        }

        private int ChooseMember()
        {
            int best = MemberChannel(0);
            for (int i = 1; i < _settings.zoneMembers; i++)
            {
                int channel = MemberChannel(i);
                ref ChannelState candidate = ref _channels[channel];
                ref ChannelState current = ref _channels[best];
                if (candidate.Notes < current.Notes ||
                    (candidate.Notes == current.Notes && candidate.LastEnd < current.LastEnd))
                    best = channel;
            }
            return best;
        }

        private void SendBendRange(int channel, float semitones, long time, IMidiOutput output)
        {
            int whole = Math.Clamp((int)Math.Floor(semitones), 0, 127);
            int cents = Math.Clamp((int)Math.Round((semitones - whole) * 100f), 0, 99);
            SendParameter(channel, 0, whole, cents, time, output, fine: true);
        }

        private void SendParameter(int channel, int parameter, int msb, int lsb, long time, IMidiOutput output, bool fine)
        {
            Send(MidiMessage.ControlChange(channel, 101, parameter >> 7), time, output);
            Send(MidiMessage.ControlChange(channel, 100, parameter & 0x7F), time, output);
            Send(MidiMessage.ControlChange(channel, 6, msb), time, output);
            if (fine) Send(MidiMessage.ControlChange(channel, 38, lsb), time, output);
            // Deselect, so later data entry does not change it by accident.
            Send(MidiMessage.ControlChange(channel, 101, 127), time, output);
            Send(MidiMessage.ControlChange(channel, 100, 127), time, output);
        }

        private static void Send(MidiMessage message, long time, IMidiOutput output) =>
            output?.Send(new TimedMidiMessage(time, message));

        private int IndexOf(int handle)
        {
            if (handle <= 0) return -1;
            for (int i = 0; i < _count; i++)
                if (_notes[i].Handle == handle)
                    return i;
            return -1;
        }

        private static int KeyFor(float pitch) =>
            Math.Clamp((int)Math.Round(Finite(pitch), MidpointRounding.AwayFromZero), 0, 127);

        private static float Finite(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        private void ResetChannels()
        {
            for (int c = 0; c < 16; c++)
                _channels[c] = new ChannelState { Bend = -1, Pressure = -1, Slide = -1 };
            ConfigurationSent = false;
        }
    }
}
