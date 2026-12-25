// SPDX-License-Identifier: MIT
// Origin: written for this project.

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// Where this project keeps what the sound section makes and what is not in the package: its
    /// scenes, factory patches and wavetable recipes. The builders and the tests take the folders
    /// from here.
    /// </summary>
    public static class SoundFolders
    {
        /// <summary>The section's scenes, in a folder for each phase; <c>Demos</c> beside them holds their scripts.</summary>
        public const string Scenes = "Assets/Scenes/Sound";
        public const string Patches = "Packages/com.sonosthesia.sound/Factory/Patches";
        public const string WavetablePatches = Patches + "/Wavetable";
        /// <summary>The factory patches of the chain of effects (phase 8, M7).</summary>
        public const string EffectPatches = Patches + "/Effects";
        /// <summary>The factory patches of the semi-modular instrument (phase 8, M15).</summary>
        public const string SemiModularPatches = Patches + "/SemiModular";
        public const string Wavetables = "Packages/com.sonosthesia.sound/Factory/Wavetables";

        /// <summary>The recipes of the factory samples (phase 8, M15).</summary>
        public const string Samples = "Packages/com.sonosthesia.sound/Factory/Samples";

        /// <summary>The phase that made a scene, which names its folder. A new scene is a line here.</summary>
        public static int ScenePhase(string scene)
        {
            switch (scene)
            {
                case "Probe": case "SubtractiveSynth": return 1;
                case "SynthPlay": case "SynthWorldSpace": case "ControlGallery": return 2;
                case "VoiceSwarm": case "TouchSurface": case "ScrapeTable": return 4;
                case "WavetablePlay": case "Drift": case "Orbits": case "Storm": return 5;
                case "ShapePlay": return 6;
                case "EffectBench": case "SemiModularPlay": return 8;
                default: throw new System.ArgumentException("No phase is given for the scene " + scene, nameof(scene));
            }
        }

        public static string Phase(int phase) => Scenes + "/Phase" + phase;

        /// <summary>The path of one of the section's scenes, by its name.</summary>
        public static string Scene(string scene) => Phase(ScenePhase(scene)) + "/" + scene + ".unity";
    }
}
