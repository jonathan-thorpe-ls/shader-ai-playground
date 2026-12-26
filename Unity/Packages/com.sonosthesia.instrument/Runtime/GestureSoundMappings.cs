using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using UnityEngine;
using G = Sonosthesia.Instrument.GestureSchema.Fields;
using S = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// The two default sound mappings of a gesture (Design §15): to a voice, and to what all voices
    /// share. They use the common fields only, so they work on any synthesizer. Made in memory;
    /// the assets in this package's <c>Mappings</c> folder are written from them. The amounts
    /// are first guesses, to be judged by ear.
    /// </summary>
    public static class GestureSoundMappings
    {
        public const string ToVoicePath = "Packages/com.sonosthesia.instrument/Mappings/Gesture To Voice.asset";
        public const string ToSharedPath = "Packages/com.sonosthesia.instrument/Mappings/Gesture To Shared.asset";

        /// <summary>
        /// A row from a gesture field over its whole range: nothing at the field's neutral value,
        /// <paramref name="atMinimum"/> at its lowest and <paramref name="atMaximum"/> at its highest.
        /// </summary>
        public static SoundMappingRow Row(GestureField field, string output, float atMinimum, float atMaximum)
        {
            GestureSchema.RangeOf(field, out float minimum, out float maximum);
            string name = GestureSchema.FieldName(field, out int component);
            return new SoundMappingRow(component < 0 ? name : name + (component == 0 ? ".x" : ".y"),
                minimum, GestureSchema.NeutralOf(field), maximum, output, atMinimum, atMaximum);
        }

        /// <summary>
        /// A row that makes the velocity a straight line over the energy, from one value at energy 0 to
        /// another at 1, on either side of a voice's own (<see cref="SoundVoiceSchema.DefaultVelocity"/>).
        /// </summary>
        public static SoundMappingRow Velocity(float atZero, float atOne)
        {
            const float rest = SoundVoiceSchema.DefaultVelocity;
            if (atZero > rest || atOne < rest || atZero == atOne) throw new System.ArgumentException($"The velocity goes from at most {rest} to at least {rest}.");
            return new SoundMappingRow(G.Energy, 0f, (rest - atZero) / (atOne - atZero), 1f, S.Velocity, atZero - rest, atOne - rest);
        }

        /// <summary>A gesture as one voice. A neutral gesture plays the patch as it is, at a medium velocity.</summary>
        public static SoundMapping ToVoice()
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.name = "Gesture To Voice";
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name,
                "A touch as one voice: energy is how loud it starts, hardness how abrupt and how rough, brightness how bright; pressure swells it, sliding makes it move and breathe, " +
                "twisting bends it, a blunt hold damps it, and a fast lift lets it ring.",
                new SoundMappingRow(G.Energy, 0f, 0.5f, 1f, S.Velocity, -0.5f, 0.3f),
                new SoundMappingRow(G.Hardness, 0f, 0.5f, 1f, S.AttackTime, 1.5f, -2f),
                new SoundMappingRow(G.Hardness, 0f, 0.5f, 1f, SoundWords.Grit, 0f, 0.4f),
                new SoundMappingRow(G.Brightness, 0f, 0.5f, 1f, SoundWords.Brightness, -0.8f, 0.8f),
                new SoundMappingRow(G.Pressure, S.Level, 0.4f),
                new SoundMappingRow(G.Pressure, SoundWords.Body, 0.5f),
                new SoundMappingRow(G.Motion, SoundWords.Motion, 0.8f),
                new SoundMappingRow(G.Motion, SoundWords.Air, 0.4f),
                new SoundMappingRow(G.Twist, -1f, 0f, 1f, S.Bend, -2f, 2f),
                new SoundMappingRow(G.Damping, S.DecayTime, -2f),
                new SoundMappingRow(G.Damping, SoundWords.Ring, -0.8f),
                new SoundMappingRow(G.Position + ".x", -1f, 0f, 1f, S.Pan, -0.7f, 0.7f),
                new SoundMappingRow(G.Lift, S.ReleaseTime, 1.5f));
            return mapping;
        }

        /// <summary>A gesture as one of those that pull on what all voices share. At rest it pulls on nothing.</summary>
        public static SoundMapping ToShared()
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.name = "Gesture To Shared";
            mapping.Configure(GestureSchema.Name, SoundSharedSchema.Name,
                "A touch as a hand on the whole sound: pressure opens the room, the height on the object makes everything brighter or darker, twisting one way stirs it and the other way calms it.",
                new SoundMappingRow(G.Pressure, SoundWords.Space, 0.7f),
                new SoundMappingRow(G.Position + ".y", -1f, 0f, 1f, SoundWords.Brightness, -0.5f, 0.5f),
                new SoundMappingRow(G.Twist, -1f, 0f, 1f, SoundWords.Motion, -0.6f, 0.6f));
            return mapping;
        }
    }
}
