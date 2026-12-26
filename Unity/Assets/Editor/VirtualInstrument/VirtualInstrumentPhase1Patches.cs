using System;
using System.Linq;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using V = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;
using W = Sonosthesia.Sound.Engine.WavetableDestination;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>The four patches of Phase 1 (plan §5.4, D12).</summary>
    public enum Phase1Patch
    {
        StruckBar,
        PluckedString,
        BowedGlass,
        Breath,
    }

    /// <summary>
    /// The patches of Virtual Instrument Phase 1 and the sound mapping of each: how a gesture shapes its voices. The patches are
    /// JSON files beside the scenes, adapted copies of factory patches (no factory patch is
    /// changed); the mappings are defined here, so that the builder writes them as assets and the
    /// tests measure the same rows. Offsets are in the destination's units: octaves of time for a
    /// stage factor, octaves for a cutoff, semitones for a pitch, the parameter's range otherwise;
    /// each is 0 at its field's neutral value, <c>low</c> at its minimum and <c>high</c> at its
    /// maximum.
    /// </summary>
    public static class VirtualInstrumentPhase1Patches
    {
        public const string PatchFolder = VirtualInstrumentDemoUtility.Phase1Root + "/Patches";
        public const string MappingFolder = VirtualInstrumentDemoUtility.Phase1Root + "/SoundMappings";

        public static readonly Phase1Patch[] All = (Phase1Patch[])Enum.GetValues(typeof(Phase1Patch));

        /// <summary>Whether a patch's note is held (it has a sustain point) or rings out after a strike.</summary>
        public static bool IsHeld(Phase1Patch patch) => patch is Phase1Patch.BowedGlass or Phase1Patch.Breath;

        public static string PatchPath(Phase1Patch patch) => $"{PatchFolder}/{patch}.json";
        public static string MappingPath(Phase1Patch patch) => $"{MappingFolder}/{patch}.asset";

        public static TextAsset LoadPatch(Phase1Patch patch)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(PatchPath(patch));
            if (asset == null) throw new InvalidOperationException($"No patch at {PatchPath(patch)}.");
            return asset;
        }

        /// <summary>A patch read from its file.</summary>
        public static SynthPatch ReadPatch(Phase1Patch patch) => SynthPatch.FromJson(LoadPatch(patch).text);

        private static string Name(W destination) => destination.ToString();

        /// <summary>The first envelope, which these patches route to the filter or the click.</summary>
        private static string Env1(StageFactor factor) => Name(WavetableParameters.StageDestination(0, factor));

        /// <summary>The peak of the amplitude envelope (the fourth): no common field moves it.</summary>
        private static readonly string AmpPeak = Name(WavetableParameters.StageDestination(3, StageFactor.Peak));

        private static SoundMappingRow Row(GestureField field, string output, float low, float high) => GestureSoundMappings.Row(field, output, low, high);

        /// <summary>
        /// The rows of a patch's sound mapping. What a common field says goes to that field; what
        /// only this instrument has (its first envelope, a cutoff, a table's position) goes to a field
        /// of the destination's own name, which the hub row of the voices adds.
        /// </summary>
        public static SoundMappingRow[] Rows(Phase1Patch patch) => patch switch
        {
            // A percussive note: hardness is the click of the onset, energy the level and the
            // length of the ring, damping cuts it. No sustain: the decay is the ring.
            Phase1Patch.StruckBar => new[]
            {
                Row(GestureField.Hardness, V.AttackTime, 2.5f, -2f),
                Row(GestureField.Hardness, Env1(StageFactor.Attack), 2f, -1.5f),
                Row(GestureField.Energy, V.DecayTime, -1f, 1f),
                Row(GestureField.Energy, Env1(StageFactor.Peak), -0.5f, 0.5f),
                Row(GestureField.Brightness, Name(W.Filter1Cutoff), -1.5f, 1.5f),
                Row(GestureField.Brightness, Name(W.Position), -0.1f, 0.2f),
                Row(GestureField.Damping, V.DecayTime, 0f, -3f),
                Row(GestureField.Damping, V.Level, 0f, -0.3f),
                Row(GestureField.PositionX, V.Pan, -0.5f, 0.5f),
                Row(GestureField.PositionY, Name(W.Position), -0.15f, 0.15f),
                Row(GestureField.Lift, V.DecayTime, 0f, 0.5f),
            },
            // Hardness and brightness set the pluck; position moves the timbre; lift lets it
            // ring, damping stops it; twist bends it.
            Phase1Patch.PluckedString => new[]
            {
                Row(GestureField.Hardness, V.AttackTime, 2f, -1.5f),
                Row(GestureField.Hardness, Env1(StageFactor.Attack), 1.5f, -1.5f),
                Row(GestureField.Brightness, Name(W.Filter1Cutoff), -1.5f, 2f),
                Row(GestureField.Brightness, Env1(StageFactor.Peak), -0.5f, 0.5f),
                Row(GestureField.Energy, V.DecayTime, -0.5f, 0.7f),
                Row(GestureField.PositionX, Name(W.Position), -0.25f, 0.25f),
                Row(GestureField.PositionY, V.Pan, -0.4f, 0.4f),
                Row(GestureField.Damping, V.DecayTime, 0f, -3f),
                Row(GestureField.Damping, Name(W.Filter1Cutoff), 0f, -1f),
                Row(GestureField.Twist, V.Bend, -0.5f, 0.5f),
                Row(GestureField.Lift, V.DecayTime, 0f, 1f),
            },
            // A held note: pressure and motion are the sound; twist bends it; hardness only
            // colours the start. The patch sits at a third of its level, and pressure brings the
            // rest: the instrument multiplies the level by 1 + its Level offset (at most 2) plus the
            // amplitude envelope's peak factor (at most 1 more), so full pressure triples it.
            Phase1Patch.BowedGlass => new[]
            {
                Row(GestureField.Pressure, V.Level, 0f, 1f),
                Row(GestureField.Pressure, AmpPeak, 0f, 1f),
                Row(GestureField.Motion, V.Level, 0f, 0.3f),
                Row(GestureField.Motion, Name(W.Position), 0f, 0.3f),
                Row(GestureField.Motion, Name(W.NoiseLevel), 0f, 0.08f),
                Row(GestureField.Twist, V.Bend, -1f, 1f),
                Row(GestureField.Hardness, V.AttackTime, 1f, -2f),
                Row(GestureField.Energy, AmpPeak, -0.3f, 0.2f),
                Row(GestureField.Brightness, Name(W.Filter1Cutoff), -1f, 1.5f),
                Row(GestureField.PositionX, V.Pan, -0.5f, 0.5f),
                Row(GestureField.Damping, V.ReleaseTime, 0f, -2f),
                Row(GestureField.Damping, V.Level, 0f, -0.2f),
                Row(GestureField.Lift, V.ReleaseTime, 0f, 1.5f),
            },
            // Noise and air: energy and pressure open it; brightness and motion move it.
            Phase1Patch.Breath => new[]
            {
                Row(GestureField.Energy, Name(W.Filter1Cutoff), -1f, 1f),
                Row(GestureField.Pressure, V.Level, 0f, 1f),
                Row(GestureField.Pressure, AmpPeak, 0f, 1f),
                Row(GestureField.Pressure, Name(W.Filter1Cutoff), 0f, 1.5f),
                Row(GestureField.Pressure, Name(W.NoiseLevel), 0f, 0.2f),
                Row(GestureField.Brightness, Name(W.Filter1Cutoff), -1f, 1.5f),
                Row(GestureField.Brightness, Name(W.NoiseColour), -0.5f, 0.8f),
                Row(GestureField.Motion, Name(W.Position), 0f, 0.3f),
                Row(GestureField.Motion, Name(W.NoiseLevel), 0f, 0.15f),
                Row(GestureField.Hardness, V.AttackTime, 1.5f, -2f),
                Row(GestureField.Twist, Name(W.Position), -0.2f, 0.2f),
                Row(GestureField.PositionX, V.Pan, -0.5f, 0.5f),
                Row(GestureField.Damping, V.Level, 0f, -0.3f),
                Row(GestureField.Lift, V.ReleaseTime, 0f, 1.5f),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(patch)),
        };

        /// <summary>A patch's sound mapping, made in memory (the builder saves it; the tests use it as it is).</summary>
        public static SoundMapping MakeMapping(Phase1Patch patch)
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.name = patch.ToString();
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name, Notes(patch),
                Rows(patch).Prepend(GestureSoundMappings.Velocity(0.15f, 1f)).ToArray());
            return mapping;
        }

        /// <summary>What each mapping is for, shown on the asset.</summary>
        public static string Notes(Phase1Patch patch) => patch switch
        {
            Phase1Patch.StruckBar => "Struck bar: hardness is the click of the onset, energy the level and the length of the ring, damping cuts it.",
            Phase1Patch.PluckedString => "Plucked string: hardness and brightness set the pluck, position moves the timbre, lift lets it ring, damping stops it, twist bends it.",
            Phase1Patch.BowedGlass => "Bowed glass: pressure and motion are the sound, twist bends it, hardness colours the start, lift sets the release.",
            Phase1Patch.Breath => "Breath: energy and pressure open it, brightness and motion move it, lift sets the release.",
            _ => "",
        };
    }
}
