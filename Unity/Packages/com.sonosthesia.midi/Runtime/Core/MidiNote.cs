using System;
using System.Globalization;

namespace Sonosthesia.Midi
{
    /// <summary>How a decoder reads notes, or an encoder writes them (Design §5).</summary>
    public enum MidiNoteMode : byte
    {
        /// <summary>Bend, pressure and slide are the channel's, shared by every note on it.</summary>
        Plain,
        /// <summary>MPE: each note on a member channel of a zone has that channel's expression.</summary>
        Mpe
    }

    /// <summary>Why a note ended.</summary>
    public enum MidiNoteEndReason : byte
    {
        /// <summary>A note-off, or a note-on with a velocity of 0.</summary>
        Released,
        /// <summary>All Notes Off or All Sound Off on its channel, or on the master channel of its zone.</summary>
        AllNotesOff,
        /// <summary>The input was interrupted: a connection lost, a port unplugged.</summary>
        Interrupted,
        /// <summary>An MPE configuration message changed the role of its channel.</summary>
        Reconfigured,
        /// <summary>The decoder was reset or told to end its notes.</summary>
        Reset
    }

    /// <summary>The values of a note that changed.</summary>
    [Flags]
    public enum MidiNoteChange : byte
    {
        None = 0,
        Bend = 1,
        Pressure = 2,
        Slide = 4
    }

    /// <summary>The role of a channel in MPE (Design §5.2).</summary>
    public enum MpeChannelRole : byte
    {
        /// <summary>Not in a zone: read as plain MIDI.</summary>
        None,
        LowerMaster,
        LowerMember,
        UpperMaster,
        UpperMember
    }

    /// <summary>
    /// What lasts from a note-on to its note-off (Design §5.1). Values are held as floats, with
    /// more resolution than MIDI 1.0 gives, so MIDI 2.0 fits later.
    /// </summary>
    public struct MidiNote
    {
        /// <summary>Given by the decoder, from 1, never given again by that decoder.</summary>
        public int Id;
        /// <summary>The MIDI channel, 0 to 15 (channel 1 is 0).</summary>
        public int Channel;
        public int Key;
        /// <summary>The note-on velocity, 0 to 1.</summary>
        public float Velocity;
        /// <summary>Semitones: the member channel's bend plus the master's in MPE, the channel's in plain MIDI.</summary>
        public float Bend;
        /// <summary>0 to 1.</summary>
        public float Pressure;
        /// <summary>Controller 74, 0 to 1.</summary>
        public float Slide;
        /// <summary>The note-off velocity, 0 to 1; 0 while the note lasts.</summary>
        public float ReleaseVelocity;
        /// <summary>The time of the note-on, in microseconds on the input's clock.</summary>
        public long BeginTime;
        /// <summary>The time of the event being reported: the begin, a change, the end.</summary>
        public long Time;
        public MpeChannelRole Role;

        /// <summary>The key plus the bend, in semitones.</summary>
        public float Pitch => Key + Bend;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "note {0} ch{1} key {2} vel {3:0.###} bend {4:0.###} pressure {5:0.###} slide {6:0.###}",
            Id, Channel + 1, Key, Velocity, Bend, Pressure, Slide);
    }

    /// <summary>
    /// What a decoder tells (Design §5.2): notes that begin, change and end, and every controller
    /// as a controller, the sustain pedal included (D7).
    /// </summary>
    public interface IMidiNoteListener
    {
        void OnNoteBegin(in MidiNote note);
        void OnNoteChange(in MidiNote note, MidiNoteChange changed);
        void OnNoteEnd(in MidiNote note, MidiNoteEndReason reason);
        void OnControl(int channel, int controller, int value, long time);
    }

    /// <summary>Conversions between MIDI 1.0 values and a note's values.</summary>
    public static class MidiValues
    {
        public const int BendCentre = 8192;
        public const int BendMaximum = 16383;

        /// <summary>A 14-bit bend as -1 to 1, reaching both ends exactly.</summary>
        public static float BendToUnit(int value) =>
            value >= BendCentre ? (value - BendCentre) / 8191f : (value - BendCentre) / 8192f;

        /// <summary>-1 to 1 as a 14-bit bend, the inverse of <see cref="BendToUnit"/>.</summary>
        public static int UnitToBend(float unit)
        {
            if (float.IsNaN(unit)) return BendCentre;
            unit = Math.Clamp(unit, -1f, 1f);
            int value = BendCentre + (int)Math.Round(unit >= 0 ? unit * 8191f : unit * 8192f);
            return Math.Clamp(value, 0, BendMaximum);
        }

        public static float SevenBitToUnit(int value) => Math.Clamp(value, 0, 127) / 127f;

        public static int UnitToSevenBit(float unit) =>
            float.IsNaN(unit) ? 0 : Math.Clamp((int)Math.Round(unit * 127f), 0, 127);
    }

    /// <summary>How a <see cref="MidiNoteDecoder"/> reads (Design §5.2, D5 to D7).</summary>
    [Serializable]
    public struct MidiNoteDecoderSettings
    {
        public MidiNoteMode mode;

        /// <summary>Member channels of the lower zone (channel 1 is its master), 0 to 15, in MPE.</summary>
        public int lowerZoneMembers;

        /// <summary>Member channels of the upper zone (channel 16 is its master), 0 to 15, in MPE.</summary>
        public int upperZoneMembers;

        /// <summary>In MPE, let the MPE configuration message set the zones.</summary>
        public bool followConfiguration;

        /// <summary>Semitones at full bend on a member channel, until a registered parameter sets it.</summary>
        public float memberBendRange;

        /// <summary>Semitones at full bend on a master channel, until a registered parameter sets it.</summary>
        public float masterBendRange;

        /// <summary>Semitones at full bend on a channel in plain MIDI, or outside the zones.</summary>
        public float plainBendRange;

        /// <summary>The most notes held at once; a note beyond it is dropped and counted.</summary>
        public int maximumNotes;

        public const int DefaultMaximumNotes = 256;

        /// <summary>Plain MIDI, a bend range of 2.</summary>
        public static MidiNoteDecoderSettings Plain => new()
        {
            mode = MidiNoteMode.Plain,
            lowerZoneMembers = 15,
            upperZoneMembers = 0,
            followConfiguration = true,
            memberBendRange = 48f,
            masterBendRange = 2f,
            plainBendRange = 2f,
            maximumNotes = DefaultMaximumNotes,
        };

        /// <summary>MPE, one lower zone of fifteen member channels, ranges of 48 and 2 (D6).</summary>
        public static MidiNoteDecoderSettings Mpe
        {
            get
            {
                MidiNoteDecoderSettings settings = Plain;
                settings.mode = MidiNoteMode.Mpe;
                return settings;
            }
        }

        public MidiNoteDecoderSettings Sanitised()
        {
            MidiNoteDecoderSettings s = this;
            s.lowerZoneMembers = Math.Clamp(s.lowerZoneMembers, 0, 15);
            s.upperZoneMembers = Math.Clamp(s.upperZoneMembers, 0, 15);
            if (s.lowerZoneMembers + s.upperZoneMembers > 14)
                s.upperZoneMembers = Math.Max(0, 14 - s.lowerZoneMembers);
            s.memberBendRange = Valid(s.memberBendRange, 48f);
            s.masterBendRange = Valid(s.masterBendRange, 2f);
            s.plainBendRange = Valid(s.plainBendRange, 2f);
            s.maximumNotes = s.maximumNotes <= 0 ? DefaultMaximumNotes : Math.Min(s.maximumNotes, 4096);
            return s;
        }

        private static float Valid(float range, float fallback) =>
            float.IsNaN(range) || range <= 0f ? fallback : Math.Min(range, 96f);
    }

    /// <summary>How a <see cref="MidiNoteEncoder"/> writes (Design §5.3, D8).</summary>
    [Serializable]
    public struct MidiNoteEncoderSettings
    {
        public MidiNoteMode mode;

        /// <summary>In plain MIDI, the channel every note is sent on, 0 to 15.</summary>
        public int channel;

        /// <summary>In MPE, the member channels of the zone, 1 to 15.</summary>
        public int zoneMembers;

        /// <summary>In MPE, the upper zone (master channel 16) rather than the lower (master channel 1).</summary>
        public bool upperZone;

        /// <summary>Semitones at full bend on a member channel.</summary>
        public float memberBendRange;

        /// <summary>Semitones at full bend in plain MIDI.</summary>
        public float plainBendRange;

        /// <summary>Before the first note: the MPE configuration message, and the bend range when it is not the default.</summary>
        public bool sendConfiguration;

        public int maximumNotes;

        public static MidiNoteEncoderSettings Plain => new()
        {
            mode = MidiNoteMode.Plain,
            channel = 0,
            zoneMembers = 15,
            upperZone = false,
            memberBendRange = 48f,
            plainBendRange = 2f,
            sendConfiguration = true,
            maximumNotes = MidiNoteDecoderSettings.DefaultMaximumNotes,
        };

        public static MidiNoteEncoderSettings Mpe
        {
            get
            {
                MidiNoteEncoderSettings settings = Plain;
                settings.mode = MidiNoteMode.Mpe;
                return settings;
            }
        }

        public MidiNoteEncoderSettings Sanitised()
        {
            MidiNoteEncoderSettings s = this;
            s.channel = Math.Clamp(s.channel, 0, 15);
            s.zoneMembers = Math.Clamp(s.zoneMembers <= 0 ? 15 : s.zoneMembers, 1, 15);
            s.memberBendRange = float.IsNaN(s.memberBendRange) || s.memberBendRange <= 0f ? 48f : Math.Min(s.memberBendRange, 96f);
            s.plainBendRange = float.IsNaN(s.plainBendRange) || s.plainBendRange <= 0f ? 2f : Math.Min(s.plainBendRange, 96f);
            s.maximumNotes = s.maximumNotes <= 0 ? MidiNoteDecoderSettings.DefaultMaximumNotes : Math.Min(s.maximumNotes, 4096);
            return s;
        }
    }

    /// <summary>What an encoder is given for a note: the pitch as a note number with a fraction, and values from 0 to 1 except the bend, in semitones.</summary>
    public struct MidiNoteValues
    {
        public float Pitch;
        public float Velocity;
        public float Bend;
        public float Pressure;
        public float Slide;

        public MidiNoteValues(float pitch, float velocity, float bend = 0f, float pressure = 0f, float slide = 0f)
        {
            Pitch = pitch;
            Velocity = velocity;
            Bend = bend;
            Pressure = pressure;
            Slide = slide;
        }
    }
}
