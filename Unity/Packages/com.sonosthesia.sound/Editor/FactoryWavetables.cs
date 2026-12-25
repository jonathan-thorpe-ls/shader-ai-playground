// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2 and §5.10, M11).

using System.Collections.Generic;
using System.IO;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// The factory tables in the order of the plan's table (phase 5 plan §5.2), as a
    /// <see cref="WavetableSet"/>: the set the factory patches name their tables against. The asset
    /// (<see cref="AssetPath"/>) is written by the menu item; the bounce and the tests build the same
    /// set in memory.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class FactoryWavetables
    {
        public const string Folder = SoundFolders.Wavetables;
        public const string AssetPath = Folder + "/FactoryWavetables.asset";

        /// <summary>The recipe files, in the set's order.</summary>
        public static readonly string[] Files =
        {
            "Basics", "HarmonicSweep", "PulseWidth", "Vowels", "SyncSweep", "Bell", "Fold", "OddEven",
            "SpectralNoise", "Drawbars", "Glass", "Growl", "BitSteps", "CombSpectrum", "Polynomials", "Hollow",
        };

        /// <summary>The tables loaded from the recipes; a missing one is left null, and <paramref name="missing"/> names the first.</summary>
        public static WavetableAsset[] LoadTables(out string missing)
        {
            missing = null;
            var tables = new WavetableAsset[Files.Length];
            for (int i = 0; i < Files.Length; i++)
            {
                tables[i] = AssetDatabase.LoadAssetAtPath<WavetableAsset>($"{Folder}/{Files[i]}.wavetable");
                if (tables[i] == null) missing ??= Files[i];
            }
            return tables;
        }

        /// <summary>The factory set, made in memory (not saved).</summary>
        public static WavetableSet CreateInMemory()
        {
            var set = ScriptableObject.CreateInstance<WavetableSet>();
            set.name = "FactoryWavetables";
            set.hideFlags = HideFlags.DontSave;
            set.tables = LoadTables(out _);
            return set;
        }

        /// <summary>The saved factory set, written or updated at <see cref="AssetPath"/>.</summary>
        [MenuItem("Sonosthesia/Sound/Create Factory Wavetable Set")]
        public static WavetableSet CreateAsset()
        {
            WavetableAsset[] tables = LoadTables(out string missing);
            if (missing != null) Debug.LogWarning($"Factory wavetable set: the recipe {missing} did not load.");
            var set = AssetDatabase.LoadAssetAtPath<WavetableSet>(AssetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<WavetableSet>();
                set.tables = tables;
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            else
            {
                set.tables = tables;
                EditorUtility.SetDirty(set);
            }
            AssetDatabase.SaveAssets();
            return set;
        }

        /// <summary>The factory patch files of an instrument: <c>Packages/com.sonosthesia.sound/Factory/Patches/Wavetable</c> for the wavetable synth, <c>SemiModular</c> beside it for the semi-modular one, otherwise the files of <c>Packages/com.sonosthesia.sound/Factory/Patches</c> whose instrument matches.</summary>
        public static List<(string path, SynthPatch patch)> FactoryPatches(string instrument)
        {
            var list = new List<(string, SynthPatch)>();
            string folder = instrument == SynthPatch.WavetableInstrument ? SoundFolders.WavetablePatches : instrument == SynthPatch.SemiModularInstrument ? SoundFolders.SemiModularPatches : PatchFolder;
            if (!Directory.Exists(folder)) return list;
            var files = new List<string>(Directory.GetFiles(folder, "*.json"));
            files.Sort(System.StringComparer.Ordinal);
            foreach (string file in files)
            {
                SynthPatch patch = SynthPatch.FromJson(File.ReadAllText(file));
                if (patch == null || (patch.instrument ?? "") != instrument) continue;
                list.Add((file.Replace('\\', '/'), patch));
            }
            return list;
        }

        public const string PatchFolder = SoundFolders.Patches;
    }
}
