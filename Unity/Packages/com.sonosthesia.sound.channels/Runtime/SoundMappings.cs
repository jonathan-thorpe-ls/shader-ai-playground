using Sonosthesia.Sound.Engine;
using UnityEngine;
using V = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// The default mapping of this package (Virtual Instrument Design §15): a <c>note</c> channel, as
    /// MIDI writes it, to a voice channel. Made in memory; the asset beside this package's code is
    /// written from it. The names are those of the schema, which this package does not refer to.
    /// </summary>
    public static class SoundMappings
    {
        public const string NoteToVoicePath = "Packages/com.sonosthesia.sound.channels/Mappings/Note To Voice.asset";

        /// <summary>The semitones a note's bend is passed on for, either way.</summary>
        public const float BendRange = 96f;

        public static SoundMapping NoteToVoice()
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.name = "Note To Voice";
            mapping.Configure("note", SoundVoiceSchema.Name,
                "A played note: the velocity and the bend as they are; pressure makes it louder and brighter, slide makes it move, and a key let go faster than usual ends it sooner.",
                new SoundMappingRow("velocity", 0f, SoundVoiceSchema.DefaultVelocity, 1f, V.Velocity, -SoundVoiceSchema.DefaultVelocity, 1f - SoundVoiceSchema.DefaultVelocity),
                new SoundMappingRow("bend", -BendRange, 0f, BendRange, V.Bend, -BendRange, BendRange),
                new SoundMappingRow("pressure", V.Level, 0.3f),
                new SoundMappingRow("pressure", SoundWords.Brightness, 0.6f),
                new SoundMappingRow("slide", SoundWords.Motion, 0.7f),
                new SoundMappingRow("releaseVelocity", 0.5f, 0.5f, 1f, V.ReleaseTime, 0f, -1.5f));
            return mapping;
        }
    }
}
