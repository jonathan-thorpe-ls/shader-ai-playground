// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.7 and D8, M15), on the pattern of FactoryWavetables.cs.

using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// The eight factory samples (recipes in <see cref="Folder"/>, each made by a generator when it is
    /// imported) as a <see cref="SampleSet"/>: the set the factory patches of the semi-modular
    /// instrument name their samples against. The asset (<see cref="AssetPath"/>) is written by the
    /// menu item and the scene builders; the bounce and the tests build the same set in memory.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class FactorySamples
    {
        public const string Folder = SoundFolders.Samples;
        public const string AssetPath = Folder + "/FactorySamples.asset";

        /// <summary>The recipe files, in the set's order.</summary>
        public static readonly string[] Files = { "BowedGlass", "StruckBell", "PluckedWire", "SungVowels", "Breath", "Gravel", "FallingWood", "DeepMetal" };

        /// <summary>The samples of the recipes; a missing one is left null, and <paramref name="missing"/> names the first.</summary>
        public static SampleAsset[] Load(out string missing)
        {
            missing = null;
            var samples = new SampleAsset[Files.Length];
            for (int i = 0; i < Files.Length; i++)
            {
                samples[i] = AssetDatabase.LoadAssetAtPath<SampleAsset>($"{Folder}/{Files[i]}.soundsample");
                if (samples[i] == null) missing ??= Files[i];
            }
            return samples;
        }

        /// <summary>The factory set, made in memory (not saved).</summary>
        public static SampleSet CreateInMemory()
        {
            var set = ScriptableObject.CreateInstance<SampleSet>();
            set.name = "FactorySamples";
            set.hideFlags = HideFlags.DontSave;
            set.samples = Load(out _);
            return set;
        }

        /// <summary>The saved factory set, written or updated at <see cref="AssetPath"/>.</summary>
        [MenuItem("Sonosthesia/Sound/Create Factory Sample Set")]
        public static SampleSet CreateAsset()
        {
            SampleAsset[] samples = Load(out string missing);
            if (missing != null) Debug.LogWarning($"Factory sample set: the recipe {missing} did not load.");
            var set = AssetDatabase.LoadAssetAtPath<SampleSet>(AssetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<SampleSet>();
                set.samples = samples;
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            else
            {
                set.samples = samples;
                EditorUtility.SetDirty(set);
            }
            AssetDatabase.SaveAssets();
            return set;
        }
    }
}
