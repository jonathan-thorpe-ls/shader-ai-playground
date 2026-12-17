using System;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// Messages to notes (Design §5.2), plain or MPE. Plain C# with no Unity type; allocates at
    /// construction and never per message.
    /// <list type="bullet">
    /// <item>The same key pressed twice gives two notes; a note-off ends the oldest note of that
    /// channel and key (D5).</item>
    /// <item>A note takes its channel's bend, pressure and slide at the note-on, so MPE
    /// expression sent before the note-on applies, and follows them while it lasts.</item>
    /// <item>In MPE, a note on a member channel bends by its channel's bend plus the master
    /// channel's; zones are set by hand (<see cref="SetZones"/>) or by the MPE configuration
    /// message, and bend ranges follow registered parameter 0 (D6).</item>
    /// <item>Every controller is passed on, the sustain pedal included; no note is held for a
    /// pedal (D7).</item>
    /// <item>The group of a message is not read: one decoder decodes one group.</item>
    /// </list>
    /// </summary>
    public sealed class MidiNoteDecoder
    {
        private const int NullParameter = 0x3FFF;
        private const int BendRangeParameter = 0;
        private const int MpeConfigurationParameter = 6;

        private struct ChannelState
        {
            public float Bend;       // -1 to 1
            public float Range;      // semitones at full bend
            public float Pressure;
            public float Slide;
            public int Parameter;    // the registered parameter selected, or NullParameter
            public int ParameterMsb;
            public int ParameterLsb;
            public bool NonRegistered; // an NRPN is selected: data entry is not ours
            public int DataMsb;
        }

        private MidiNoteDecoderSettings _settings;
        private readonly ChannelState[] _channels = new ChannelState[16];
        private MidiNote[] _notes;
        private int _count;
        private int _nextId = 1;
        private int _lower;
        private int _upper;

        public MidiNoteDecoder() : this(MidiNoteDecoderSettings.Plain) { }

        public MidiNoteDecoder(MidiNoteDecoderSettings settings)
        {
            _settings = settings.Sanitised();
            _notes = new MidiNote[_settings.maximumNotes];
            ResetChannels();
        }

        public MidiNoteDecoderSettings Settings => _settings;
        public MidiNoteMode Mode => _settings.mode;

        /// <summary>The notes held now, oldest first.</summary>
        public ReadOnlySpan<MidiNote> Notes => new(_notes, 0, _count);
        public int Count => _count;

        /// <summary>Member channels of the lower and upper zones, as set by hand or by the configuration message.</summary>
        public int LowerZoneMembers => _lower;
        public int UpperZoneMembers => _upper;

        /// <summary>Notes dropped because <see cref="MidiNoteDecoderSettings.maximumNotes"/> were held.</summary>
        public long DroppedNotes { get; private set; }

        /// <summary>Note-offs that matched no note held.</summary>
        public long UnmatchedEnds { get; private set; }

        public long Begun { get; private set; }
        public long Ended { get; private set; }

        /// <summary>Changes the settings. Notes held end with <see cref="MidiNoteEndReason.Reset"/> when a listener is given.</summary>
        public void Configure(MidiNoteDecoderSettings settings, IMidiNoteListener listener = null, long time = 0)
        {
            EndAll(time, MidiNoteEndReason.Reset, listener);
            _settings = settings.Sanitised();
            if (_notes.Length != _settings.maximumNotes)
                _notes = new MidiNote[_settings.maximumNotes];
            ResetChannels();
        }

        /// <summary>The role of a channel in the zones as they are now; always <see cref="MpeChannelRole.None"/> in plain MIDI.</summary>
        public MpeChannelRole RoleOf(int channel)
        {
            if (_settings.mode != MidiNoteMode.Mpe || channel < 0 || channel > 15) return MpeChannelRole.None;
            if (_lower > 0)
            {
                if (channel == 0) return MpeChannelRole.LowerMaster;
                if (channel <= _lower) return MpeChannelRole.LowerMember;
            }
            if (_upper > 0)
            {
                if (channel == 15) return MpeChannelRole.UpperMaster;
                if (channel >= 15 - _upper) return MpeChannelRole.UpperMember;
            }
            return MpeChannelRole.None;
        }

        /// <summary>The bend range of a channel now, in semitones.</summary>
        public float BendRangeOf(int channel) => _channels[channel & 0xF].Range;

        /// <summary>Sets the zones by hand (MPE). Notes on channels whose role changes end with <see cref="MidiNoteEndReason.Reconfigured"/>.</summary>
        public void SetZones(int lowerMembers, int upperMembers, IMidiNoteListener listener = null, long time = 0)
        {
            Span<MpeChannelRole> before = stackalloc MpeChannelRole[16];
            for (int c = 0; c < 16; c++) before[c] = RoleOf(c);
            _lower = Math.Clamp(lowerMembers, 0, 15);
            _upper = Math.Clamp(upperMembers, 0, 15);
            if (_lower + _upper > 14) _upper = Math.Max(0, 14 - _lower);
            for (int c = 0; c < 16; c++)
            {
                MpeChannelRole role = RoleOf(c);
                if (role == before[c]) continue;
                EndChannel(c, time, MidiNoteEndReason.Reconfigured, listener);
                _channels[c].Range = DefaultRange(role);
                _channels[c].Bend = 0f;
            }
        }

        /// <summary>Ends every note and forgets the channels' state, as when the input was interrupted.</summary>
        public void Interrupt(long time, IMidiNoteListener listener)
        {
            EndAll(time, MidiNoteEndReason.Interrupted, listener);
            ResetChannels();
        }

        /// <summary>Ends every note held, oldest first.</summary>
        public void EndAll(long time, MidiNoteEndReason reason, IMidiNoteListener listener)
        {
            while (_count > 0)
                EndAt(0, time, 0f, reason, listener);
        }

        public void Process(in TimedMidiMessage timed, IMidiNoteListener listener)
        {
            MidiMessage message = timed.Message;
            if (message.MessageType != MidiMessage.MessageTypeMidi1ChannelVoice)
                return;
            long time = timed.Time;
            int channel = message.Channel;
            switch (message.Kind)
            {
                case MidiMessageKind.NoteOn:
                    if (message.Data2 == 0)
                        NoteEnd(channel, message.Key, 64, time, listener);
                    else
                        NoteBegin(channel, message.Key, message.Data2, time, listener);
                    break;
                case MidiMessageKind.NoteOff:
                    NoteEnd(channel, message.Key, message.Data2, time, listener);
                    break;
                case MidiMessageKind.PitchBend:
                    _channels[channel].Bend = MidiValues.BendToUnit(message.PitchBend);
                    BendChanged(channel, time, listener);
                    break;
                case MidiMessageKind.ChannelPressure:
                    _channels[channel].Pressure = MidiValues.SevenBitToUnit(message.ChannelPressure);
                    ApplyToChannel(channel, time, MidiNoteChange.Pressure, listener);
                    break;
                case MidiMessageKind.PolyPressure:
                    PolyPressure(channel, message.Key, MidiValues.SevenBitToUnit(message.Data2), time, listener);
                    break;
                case MidiMessageKind.ControlChange:
                    Control(channel, message.Controller, message.Value, time, listener);
                    break;
            }
        }

        // ------------------------------------------------------------------ notes

        private void NoteBegin(int channel, int key, int velocity, long time, IMidiNoteListener listener)
        {
            if (_count == _notes.Length)
            {
                DroppedNotes++;
                return;
            }
            MidiNote note = new()
            {
                Id = _nextId++,
                Channel = channel,
                Key = key,
                Velocity = MidiValues.SevenBitToUnit(velocity),
                Role = RoleOf(channel),
                BeginTime = time,
                Time = time,
            };
            note.Bend = BendOf(channel, note.Role);
            note.Pressure = _channels[channel].Pressure;
            note.Slide = _channels[channel].Slide;
            _notes[_count++] = note;
            Begun++;
            listener?.OnNoteBegin(in _notes[_count - 1]);
        }

        private void NoteEnd(int channel, int key, int velocity, long time, IMidiNoteListener listener)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_notes[i].Channel != channel || _notes[i].Key != key) continue;
                EndAt(i, time, MidiValues.SevenBitToUnit(velocity), MidiNoteEndReason.Released, listener);
                return;
            }
            UnmatchedEnds++;
        }

        private void EndAt(int index, long time, float releaseVelocity, MidiNoteEndReason reason, IMidiNoteListener listener)
        {
            MidiNote note = _notes[index];
            for (int i = index + 1; i < _count; i++)
                _notes[i - 1] = _notes[i];
            _count--;
            note.ReleaseVelocity = releaseVelocity;
            note.Time = time;
            Ended++;
            listener?.OnNoteEnd(in note, reason);
        }

        private void EndChannel(int channel, long time, MidiNoteEndReason reason, IMidiNoteListener listener)
        {
            for (int i = 0; i < _count;)
            {
                if (_notes[i].Channel == channel)
                    EndAt(i, time, 0f, reason, listener);
                else
                    i++;
            }
        }

        // ------------------------------------------------------------------ expression

        private float BendOf(int channel, MpeChannelRole role)
        {
            ref ChannelState state = ref _channels[channel];
            float bend = state.Bend * state.Range;
            if (role == MpeChannelRole.LowerMember)
                bend += _channels[0].Bend * _channels[0].Range;
            else if (role == MpeChannelRole.UpperMember)
                bend += _channels[15].Bend * _channels[15].Range;
            return bend;
        }

        private void BendChanged(int channel, long time, IMidiNoteListener listener)
        {
            MpeChannelRole role = RoleOf(channel);
            if (role == MpeChannelRole.LowerMaster || role == MpeChannelRole.UpperMaster)
            {
                // The master's bend moves every note of its zone, its own included.
                MpeChannelRole member = role == MpeChannelRole.LowerMaster ? MpeChannelRole.LowerMember : MpeChannelRole.UpperMember;
                for (int i = 0; i < _count; i++)
                {
                    ref MidiNote note = ref _notes[i];
                    if (note.Channel == channel || note.Role == member)
                        UpdateBend(ref note, time, listener);
                }
                return;
            }
            for (int i = 0; i < _count; i++)
            {
                if (_notes[i].Channel == channel)
                    UpdateBend(ref _notes[i], time, listener);
            }
        }

        private void UpdateBend(ref MidiNote note, long time, IMidiNoteListener listener)
        {
            float bend = BendOf(note.Channel, note.Role);
            if (bend == note.Bend) return;
            note.Bend = bend;
            note.Time = time;
            listener?.OnNoteChange(in note, MidiNoteChange.Bend);
        }

        private void ApplyToChannel(int channel, long time, MidiNoteChange change, IMidiNoteListener listener)
        {
            ref ChannelState state = ref _channels[channel];
            for (int i = 0; i < _count; i++)
            {
                ref MidiNote note = ref _notes[i];
                if (note.Channel != channel) continue;
                if (change == MidiNoteChange.Pressure)
                {
                    if (note.Pressure == state.Pressure) continue;
                    note.Pressure = state.Pressure;
                }
                else
                {
                    if (note.Slide == state.Slide) continue;
                    note.Slide = state.Slide;
                }
                note.Time = time;
                listener?.OnNoteChange(in note, change);
            }
        }

        private void PolyPressure(int channel, int key, float pressure, long time, IMidiNoteListener listener)
        {
            for (int i = 0; i < _count; i++)
            {
                ref MidiNote note = ref _notes[i];
                if (note.Channel != channel || note.Key != key || note.Pressure == pressure) continue;
                note.Pressure = pressure;
                note.Time = time;
                listener?.OnNoteChange(in note, MidiNoteChange.Pressure);
            }
        }

        // ------------------------------------------------------------------ controllers

        private void Control(int channel, int controller, int value, long time, IMidiNoteListener listener)
        {
            ref ChannelState state = ref _channels[channel];
            switch (controller)
            {
                case 74:
                    state.Slide = MidiValues.SevenBitToUnit(value);
                    ApplyToChannel(channel, time, MidiNoteChange.Slide, listener);
                    break;
                case 101:
                    state.ParameterMsb = value;
                    state.NonRegistered = false;
                    state.Parameter = (state.ParameterMsb << 7) | state.ParameterLsb;
                    break;
                case 100:
                    state.ParameterLsb = value;
                    state.NonRegistered = false;
                    state.Parameter = (state.ParameterMsb << 7) | state.ParameterLsb;
                    break;
                case 99:
                case 98:
                    state.NonRegistered = true;
                    break;
                case 6:
                    if (!state.NonRegistered)
                        DataEntry(channel, value, 0, coarse: true, time, listener);
                    break;
                case 38:
                    if (!state.NonRegistered)
                        DataEntry(channel, state.DataMsb, value, coarse: false, time, listener);
                    break;
                case 120:
                case 123:
                    AllNotesOff(channel, time, listener);
                    break;
                case 121:
                    // Reset all controllers: the bend and the pressure go back to rest.
                    state.Pressure = 0f;
                    ApplyToChannel(channel, time, MidiNoteChange.Pressure, listener);
                    state.Bend = 0f;
                    BendChanged(channel, time, listener);
                    break;
            }
            listener?.OnControl(channel, controller, value, time);
        }

        private void DataEntry(int channel, int msb, int lsb, bool coarse, long time, IMidiNoteListener listener)
        {
            ref ChannelState state = ref _channels[channel];
            state.DataMsb = msb;
            if (state.Parameter == BendRangeParameter)
            {
                float range = msb + lsb / 100f;
                if (range <= 0f) return;
                MpeChannelRole role = RoleOf(channel);
                if (role == MpeChannelRole.LowerMember || role == MpeChannelRole.UpperMember)
                {
                    // On a member channel it sets the range of every member of the zone.
                    for (int c = 0; c < 16; c++)
                        if (RoleOf(c) == role) _channels[c].Range = range;
                    for (int c = 0; c < 16; c++)
                        if (RoleOf(c) == role) BendChanged(c, time, listener);
                }
                else
                {
                    state.Range = range;
                    BendChanged(channel, time, listener);
                }
            }
            else if (state.Parameter == MpeConfigurationParameter && coarse &&
                     _settings.mode == MidiNoteMode.Mpe && _settings.followConfiguration)
            {
                if (channel == 0)
                    Reconfigure(msb, _upper, lowerChanged: true, time, listener);
                else if (channel == 15)
                    Reconfigure(_lower, msb, lowerChanged: false, time, listener);
            }
        }

        private void Reconfigure(int lower, int upper, bool lowerChanged, long time, IMidiNoteListener listener)
        {
            lower = Math.Clamp(lower, 0, 15);
            upper = Math.Clamp(upper, 0, 15);
            if (lower + upper > 14)
            {
                if (lowerChanged) upper = Math.Max(0, 14 - lower);
                else lower = Math.Max(0, 14 - upper);
            }
            SetZones(lower, upper, listener, time);
            // The configuration message sets the ranges of the zone it names to their defaults.
            for (int c = 0; c < 16; c++)
            {
                MpeChannelRole role = RoleOf(c);
                bool named = lowerChanged
                    ? role == MpeChannelRole.LowerMaster || role == MpeChannelRole.LowerMember
                    : role == MpeChannelRole.UpperMaster || role == MpeChannelRole.UpperMember;
                if (named) _channels[c].Range = DefaultRange(role);
            }
        }

        private void AllNotesOff(int channel, long time, IMidiNoteListener listener)
        {
            MpeChannelRole role = RoleOf(channel);
            if (role == MpeChannelRole.LowerMaster || role == MpeChannelRole.UpperMaster)
            {
                MpeChannelRole member = role == MpeChannelRole.LowerMaster ? MpeChannelRole.LowerMember : MpeChannelRole.UpperMember;
                for (int i = 0; i < _count;)
                {
                    if (_notes[i].Channel == channel || _notes[i].Role == member)
                        EndAt(i, time, 0f, MidiNoteEndReason.AllNotesOff, listener);
                    else
                        i++;
                }
                return;
            }
            EndChannel(channel, time, MidiNoteEndReason.AllNotesOff, listener);
        }

        // ------------------------------------------------------------------ state

        private void ResetChannels()
        {
            if (_settings.mode == MidiNoteMode.Mpe)
            {
                _lower = _settings.lowerZoneMembers;
                _upper = _settings.upperZoneMembers;
            }
            else
            {
                _lower = 0;
                _upper = 0;
            }
            for (int c = 0; c < 16; c++)
            {
                _channels[c] = new ChannelState
                {
                    Range = DefaultRange(RoleOf(c)),
                    Parameter = NullParameter,
                    ParameterMsb = 127,
                    ParameterLsb = 127,
                };
            }
        }

        private float DefaultRange(MpeChannelRole role) => role switch
        {
            MpeChannelRole.LowerMember or MpeChannelRole.UpperMember => _settings.memberBendRange,
            MpeChannelRole.LowerMaster or MpeChannelRole.UpperMaster => _settings.masterBendRange,
            _ => _settings.plainBendRange
        };
    }
}
