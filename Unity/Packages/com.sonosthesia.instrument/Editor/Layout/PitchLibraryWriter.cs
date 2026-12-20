using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// Writes the package's <see cref="PitchLibrary"/> from the files of its <c>PitchLibrary</c>
    /// folder (plan §5.5): every tuning and every scale, sorted by family and name. Run it after
    /// adding a file; a test fails when the asset and the folder disagree.
    /// </summary>
    public static class PitchLibraryWriter
    {
        public const string Folder = "Packages/com.sonosthesia.instrument/PitchLibrary";
        public const string TuningFolder = Folder + "/Tunings";
        public const string ScaleFolder = Folder + "/Scales";
        public const string PresetFolder = Folder + "/Presets";

        [MenuItem("Sonosthesia/Virtual Instrument/Pitched Layouts/Write Pitch Library", priority = 100)]
        public static PitchLibrary Write()
        {
            List<TuningAsset> tunings = Find<TuningAsset>(TuningFolder)
                .OrderBy(t => t.Tuning == null ? 1 : 0).ThenBy(t => Order(t.Id)).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
            List<ScaleAsset> scales = Find<ScaleAsset>(ScaleFolder)
                .OrderBy(s => s.Scale?.Family ?? "~", StringComparer.Ordinal).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            PitchLibrary library = AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<PitchLibrary>();
                library.Set(tunings, scales);
                AssetDatabase.CreateAsset(library, PitchLibrary.DefaultPath);
            }
            else
            {
                library.Set(tunings, scales);
                EditorUtility.SetDirty(library);
            }
            AssetDatabase.SaveAssetIfDirty(library);
            return library;
        }

        /// <summary>The package's library, or null before it is written.</summary>
        public static PitchLibrary Default => AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);

        public static IEnumerable<T> Find<T>(string folder) where T : ScriptableObject =>
            AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<T>)
                .Where(a => a != null);

        private static int Order(string id) => id switch
        {
            "12-edo" => 0,
            _ when id.EndsWith("edo", StringComparison.Ordinal) || id.Contains("ed3") => 1,
            _ when id.StartsWith("slendro", StringComparison.Ordinal) || id.StartsWith("pelog", StringComparison.Ordinal) => 3,
            _ => 2,
        };
    }
}
