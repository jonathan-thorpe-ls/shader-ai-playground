using System;
using System.Linq;
using Sonosthesia.Instrument;
using Sonosthesia.ProcGeo.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using F = Sonosthesia.ProcGeo.Channels.SurfaceTouchSchema.Fields;
using V = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;
using W = Sonosthesia.Sound.Engine.WavetableDestination;

namespace Sonosthesia.ProcGeo
{
    /// <summary>The three percussive patches of the Phase 9 scenes that sound (plan D21).</summary>
    public enum TouchPatch
    {
        /// <summary>From the factory's Metal Hit: a short metallic note.</summary>
        Chime,
        /// <summary>From the factory's Wood Knock.</summary>
        Knock,
        /// <summary>From the factory's Deep Tom.</summary>
        Tom,
    }

    /// <summary>
    /// The mapping from <c>surfaceTouch</c> to a gesture and the sound mappings of the three patches
    /// (plan §5.7, D21), defined here so that the builder writes them as assets and the tests measure
    /// the same rows. The patches are JSON files in <c>Phase9/Patches</c>, adapted copies of factory
    /// percussion patches with no sustain and a ring of 0.4 s or less. Offsets are in the
    /// destination's units (octaves of time for a stage factor, octaves for a cutoff, the parameter's
    /// range otherwise), 0 at the field's neutral value.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class TouchScenePatches
    {
        public const string Folder = "Assets/Scenes/ReactiveGeometry/Phase9";
        public const string PatchFolder = Folder + "/Patches";
        public const string SoundMappingFolder = Folder + "/SoundMappings";
        public const string MappingPath = Folder + "/Mappings/SurfaceTouch.asset";

        public static readonly TouchPatch[] All = (TouchPatch[])Enum.GetValues(typeof(TouchPatch));

        public static string PatchPath(TouchPatch patch) => $"{PatchFolder}/Membrane{patch}.json";
        public static string SoundMappingPath(TouchPatch patch) => $"{SoundMappingFolder}/Membrane{patch}.asset";

        // The ranges the scenes' spheres and probes give (tuned at M11 against the scenes).
        public const float MomentumFrom = 0.2f, MomentumTo = 12f;
        public const float RadiusFrom = 0.04f, RadiusTo = 0.12f;
        public const float GrazeTo = 2f, DepthTo = 0.05f, SlideTo = 1f, PartTo = 4f;

        /// <summary>
        /// The mapping (§5.7): a heavy, fast sphere is loud; a small hard one that lands square is
        /// abrupt and bright; a large soft one dull and slow to speak; a glancing touch has more
        /// edge; where it lands pans it. The pitch is the stream's.
        /// </summary>
        public static GestureMapping MakeMapping()
        {
            GestureMapping mapping = ScriptableObject.CreateInstance<GestureMapping>();
            mapping.name = "SurfaceTouch";
            mapping.Configure(SurfaceTouchSchema.Name,
                "Reactive Geometry Phase 9: energy from momentum; hardness from the sphere's hardness, the incidence and its " +
                "smallness; brightness from its smallness raised by the graze; pressure from the depth; motion from the slide; " +
                "damping from softness and depth; position from where it lands on the rest shape; lift from the parting speed.",
                new GestureFieldMapping(GestureField.Energy, GestureCombine.Largest,
                    new GestureTerm(F.Momentum, MomentumFrom, MomentumTo, TermScale.Logarithmic)),
                // Mean is the instrument's geometric mean: a term at 0 gives 0. The softest sphere
                // keeps a floor, so that its size and the incidence still count.
                new GestureFieldMapping(GestureField.Hardness, GestureCombine.Mean,
                    new GestureTerm(F.Softness, 0f, 1f, inverted: true, shape: AnimationCurve.Linear(0f, 0.15f, 1f, 1f)),
                    new GestureTerm(F.Incidence, 0f, 1f),
                    new GestureTerm(F.Radius, RadiusFrom, RadiusTo, inverted: true, shape: AnimationCurve.Linear(0f, 0.2f, 1f, 1f))),
                new GestureFieldMapping(GestureField.Brightness, GestureCombine.Sum,
                    new GestureTerm(F.Radius, RadiusFrom, RadiusTo, inverted: true, shape: AnimationCurve.Linear(0f, 0.1f, 1f, 0.8f)),
                    new GestureTerm(F.GrazeSpeed, 0f, GrazeTo, shape: AnimationCurve.Linear(0f, 0f, 1f, 0.3f))),
                new GestureFieldMapping(GestureField.Pressure, GestureCombine.Largest,
                    new GestureTerm(F.Depth, 0f, DepthTo)),
                new GestureFieldMapping(GestureField.Motion, GestureCombine.Largest,
                    new GestureTerm(F.SlideSpeed, 0f, SlideTo)),
                new GestureFieldMapping(GestureField.Damping, GestureCombine.Mean,
                    new GestureTerm(F.Softness, 0f, 1f),
                    new GestureTerm(F.Depth, 0f, DepthTo)),
                new GestureFieldMapping(GestureField.PositionX, GestureCombine.Largest,
                    new GestureTerm(F.Place + ".x", -1f, 1f)),
                new GestureFieldMapping(GestureField.PositionY, GestureCombine.Largest,
                    new GestureTerm(F.Place + ".z", -1f, 1f)),
                new GestureFieldMapping(GestureField.Lift, GestureCombine.Largest,
                    new GestureTerm(F.PartSpeed, 0f, PartTo)));
            return mapping;
        }

        private static W Env1(StageFactor factor) => WavetableParameters.StageDestination(0, factor);
        private static string Name(W destination) => destination.ToString();

        /// <summary>
        /// The rows of a patch's sound mapping (VI Design §7's tendencies): hardness the onset, energy the
        /// length of the ring (held short, so a swarm does not smear), brightness the cutoff and the
        /// table's position, damping cuts the ring, position the pan, lift lets it ring a little.
        /// What no common field says goes to a field of the destination's own name, which the hub row
        /// of the voices adds.
        /// </summary>
        public static SoundMappingRow[] Rows(TouchPatch patch)
        {
            float brightPosition = patch == TouchPatch.Chime ? 0.25f : 0.15f;
            return new[]
            {
                GestureSoundMappings.Row(GestureField.Hardness, V.AttackTime, 4f, -2f),
                GestureSoundMappings.Row(GestureField.Hardness, Name(Env1(StageFactor.Attack)), 2f, -1.5f),
                GestureSoundMappings.Row(GestureField.Energy, V.DecayTime, -1f, 0.3f),
                GestureSoundMappings.Row(GestureField.Energy, Name(Env1(StageFactor.Peak)), -0.5f, 0.5f),
                GestureSoundMappings.Row(GestureField.Brightness, Name(W.Filter1Cutoff), -1.5f, 1.5f),
                GestureSoundMappings.Row(GestureField.Brightness, Name(W.Position), -0.1f, brightPosition),
                GestureSoundMappings.Row(GestureField.Damping, V.DecayTime, 0f, -2f),
                GestureSoundMappings.Row(GestureField.Damping, V.Level, 0f, -0.3f),
                GestureSoundMappings.Row(GestureField.PositionX, V.Pan, -0.6f, 0.6f),
                GestureSoundMappings.Row(GestureField.Lift, V.DecayTime, 0f, 0.3f),
            };
        }

        /// <summary>A patch's sound mapping, made in memory (the builder saves it; the tests use it as it is).</summary>
        public static SoundMapping MakeSoundMapping(TouchPatch patch)
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.name = $"Membrane{patch}";
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name, Notes(patch),
                Rows(patch).Prepend(GestureSoundMappings.Velocity(0.15f, 1f)).ToArray());
            return mapping;
        }

        public static string Notes(TouchPatch patch) => patch switch
        {
            TouchPatch.Chime => "Membrane chime (from Metal Hit): hardness the click, energy the ring, brightness the cutoff and the table, position the pan.",
            TouchPatch.Knock => "Membrane knock (from Wood Knock): hardness the click, energy the ring, brightness the cutoff, position the pan.",
            _ => "Membrane tom (from Deep Tom): hardness the onset, energy the ring, brightness the cutoff, position the pan.",
        };
    }
}
