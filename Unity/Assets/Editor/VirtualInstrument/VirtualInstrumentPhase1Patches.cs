using System;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Engine;
using UnityEditor;
using UnityEngine;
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
    /// The patches of Virtual Instrument Phase 1 and their responses (plan M6). The patches are
    /// JSON files beside the scenes, adapted copies of factory patches (no factory patch is
    /// changed); the responses are defined here, so that the builder writes them as assets and the
    /// tests measure the same rows. Offsets are in the destination's units: octaves of time for a
    /// stage factor, octaves for a cutoff, semitones for a pitch, the parameter's range otherwise;
    /// each is 0 at its field's neutral value, <c>low</c> at its minimum and <c>high</c> at its
    /// maximum.
    /// </summary>
    public static class VirtualInstrumentPhase1Patches
    {
        public const string PatchFolder = VirtualInstrumentDemoUtility.Phase1Root + "/Patches";
        public const string ResponseFolder = VirtualInstrumentDemoUtility.Phase1Root + "/Responses";

        public static readonly Phase1Patch[] All = (Phase1Patch[])Enum.GetValues(typeof(Phase1Patch));

        /// <summary>Whether a patch's note is held (it has a sustain point) or rings out after a strike.</summary>
        public static bool IsHeld(Phase1Patch patch) => patch is Phase1Patch.BowedGlass or Phase1Patch.Breath;

        public static string PatchPath(Phase1Patch patch) => $"{PatchFolder}/{patch}.json";
        public static string ResponsePath(Phase1Patch patch) => $"{ResponseFolder}/{patch}.asset";

        public static TextAsset LoadPatch(Phase1Patch patch)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(PatchPath(patch));
            if (asset == null) throw new InvalidOperationException($"No patch at {PatchPath(patch)}.");
            return asset;
        }

        private static W Stage(int envelope, StageFactor factor) => WavetableParameters.StageDestination(envelope, factor);

        /// <summary>The amplitude envelope (the fourth).</summary>
        private static W Amp(StageFactor factor) => Stage(3, factor);

        /// <summary>The first envelope, which these patches route to the filter or the click.</summary>
        private static W Env1(StageFactor factor) => Stage(0, factor);

        private static GestureResponseRow Row(GestureField field, W destination, float low, float high) => new(field, destination, low, high);

        /// <summary>The rows of a patch's response.</summary>
        public static GestureResponseRow[] Rows(Phase1Patch patch) => patch switch
        {
            // A percussive note: hardness is the click of the onset, energy the level and the
            // length of the ring, damping cuts it. No sustain: the decay is the ring.
            Phase1Patch.StruckBar => new[]
            {
                Row(GestureField.Hardness, Amp(StageFactor.Attack), 2.5f, -2f),
                Row(GestureField.Hardness, Env1(StageFactor.Attack), 2f, -1.5f),
                Row(GestureField.Energy, Amp(StageFactor.Decay), -1f, 1f),
                Row(GestureField.Energy, Env1(StageFactor.Peak), -0.5f, 0.5f),
                Row(GestureField.Brightness, W.Filter1Cutoff, -1.5f, 1.5f),
                Row(GestureField.Brightness, W.Position, -0.1f, 0.2f),
                Row(GestureField.Damping, Amp(StageFactor.Decay), 0f, -3f),
                Row(GestureField.Damping, W.Level, 0f, -0.3f),
                Row(GestureField.PositionX, W.Pan, -0.5f, 0.5f),
                Row(GestureField.PositionY, W.Position, -0.15f, 0.15f),
                Row(GestureField.Lift, Amp(StageFactor.Decay), 0f, 0.5f),
            },
            // Hardness and brightness set the pluck; position moves the timbre; lift lets it
            // ring, damping stops it; twist bends it.
            Phase1Patch.PluckedString => new[]
            {
                Row(GestureField.Hardness, Amp(StageFactor.Attack), 2f, -1.5f),
                Row(GestureField.Hardness, Env1(StageFactor.Attack), 1.5f, -1.5f),
                Row(GestureField.Brightness, W.Filter1Cutoff, -1.5f, 2f),
                Row(GestureField.Brightness, Env1(StageFactor.Peak), -0.5f, 0.5f),
                Row(GestureField.Energy, Amp(StageFactor.Decay), -0.5f, 0.7f),
                Row(GestureField.PositionX, W.Position, -0.25f, 0.25f),
                Row(GestureField.PositionY, W.Pan, -0.4f, 0.4f),
                Row(GestureField.Damping, Amp(StageFactor.Decay), 0f, -3f),
                Row(GestureField.Damping, W.Filter1Cutoff, 0f, -1f),
                Row(GestureField.Twist, W.Pitch, -0.5f, 0.5f),
                Row(GestureField.Lift, Amp(StageFactor.Decay), 0f, 1f),
            },
            // A held note: pressure and motion are the sound; twist bends it; hardness only
            // colours the start. The patch sits at a third of its level, and pressure brings the
            // rest: the instrument multiplies the level by 1 + its Level offset (at most 2) plus the
            // amplitude envelope's peak factor (at most 1 more), so full pressure triples it.
            Phase1Patch.BowedGlass => new[]
            {
                Row(GestureField.Pressure, W.Level, 0f, 1f),
                Row(GestureField.Pressure, Amp(StageFactor.Peak), 0f, 1f),
                Row(GestureField.Motion, W.Level, 0f, 0.3f),
                Row(GestureField.Motion, W.Position, 0f, 0.3f),
                Row(GestureField.Motion, W.NoiseLevel, 0f, 0.08f),
                Row(GestureField.Twist, W.Pitch, -1f, 1f),
                Row(GestureField.Hardness, Amp(StageFactor.Attack), 1f, -2f),
                Row(GestureField.Energy, Amp(StageFactor.Peak), -0.3f, 0.2f),
                Row(GestureField.Brightness, W.Filter1Cutoff, -1f, 1.5f),
                Row(GestureField.PositionX, W.Pan, -0.5f, 0.5f),
                Row(GestureField.Damping, Amp(StageFactor.Release), 0f, -2f),
                Row(GestureField.Damping, W.Level, 0f, -0.2f),
                Row(GestureField.Lift, Amp(StageFactor.Release), 0f, 1.5f),
            },
            // Noise and air: energy and pressure open it; brightness and motion move it.
            Phase1Patch.Breath => new[]
            {
                Row(GestureField.Energy, W.Filter1Cutoff, -1f, 1f),
                Row(GestureField.Pressure, W.Level, 0f, 1f),
                Row(GestureField.Pressure, Amp(StageFactor.Peak), 0f, 1f),
                Row(GestureField.Pressure, W.Filter1Cutoff, 0f, 1.5f),
                Row(GestureField.Pressure, W.NoiseLevel, 0f, 0.2f),
                Row(GestureField.Brightness, W.Filter1Cutoff, -1f, 1.5f),
                Row(GestureField.Brightness, W.NoiseColour, -0.5f, 0.8f),
                Row(GestureField.Motion, W.Position, 0f, 0.3f),
                Row(GestureField.Motion, W.NoiseLevel, 0f, 0.15f),
                Row(GestureField.Hardness, Amp(StageFactor.Attack), 1.5f, -2f),
                Row(GestureField.Twist, W.Position, -0.2f, 0.2f),
                Row(GestureField.PositionX, W.Pan, -0.5f, 0.5f),
                Row(GestureField.Damping, W.Level, 0f, -0.3f),
                Row(GestureField.Lift, Amp(StageFactor.Release), 0f, 1.5f),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(patch)),
        };

        /// <summary>What each response is for, shown on the asset.</summary>
        public static string Notes(Phase1Patch patch) => patch switch
        {
            Phase1Patch.StruckBar => "Struck bar: hardness is the click of the onset, energy the level and the length of the ring, damping cuts it.",
            Phase1Patch.PluckedString => "Plucked string: hardness and brightness set the pluck, position moves the timbre, lift lets it ring, damping stops it, twist bends it.",
            Phase1Patch.BowedGlass => "Bowed glass: pressure and motion are the sound, twist bends it, hardness colours the start, lift sets the release.",
            Phase1Patch.Breath => "Breath: energy and pressure open it, brightness and motion move it, lift sets the release.",
            _ => "",
        };

        /// <summary>A patch's response, made in memory (the builder saves it; the tests use it as it is).</summary>
        public static GestureResponse MakeResponse(Phase1Patch patch, TextAsset patchFile = null)
        {
            GestureResponse response = ScriptableObject.CreateInstance<GestureResponse>();
            response.name = patch.ToString();
            response.Configure(patchFile != null ? patchFile : LoadPatch(patch), Notes(patch), new Vector2(0.15f, 1f), Rows(patch));
            return response;
        }
    }
}
