using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// Writes the eight presets of <see cref="LayoutPresets"/> as assets in the package's
    /// <c>PitchLibrary/Presets</c> (plan D20), and makes and saves layouts from and as presets:
    /// what the window's buttons call, each one undo step.
    /// </summary>
    public static class LayoutPresetWriter
    {
        [MenuItem("Sonosthesia/Virtual Instrument/Pitched Layouts/Write Presets", priority = 101)]
        public static void WriteAll()
        {
            if (!AssetDatabase.IsValidFolder(PitchLibraryWriter.PresetFolder))
                AssetDatabase.CreateFolder(PitchLibraryWriter.Folder, "Presets");
            foreach (string id in LayoutPresets.Ids)
            {
                string path = PathOf(id);
                LayoutPreset preset = AssetDatabase.LoadAssetAtPath<LayoutPreset>(path);
                bool made = preset == null;
                if (made) preset = ScriptableObject.CreateInstance<LayoutPreset>();
                preset.Set(LayoutPresets.Title(id), LayoutPresets.Description(id), LayoutPresets.MakeOrThrow(id));
                if (made) AssetDatabase.CreateAsset(preset, path);
                else EditorUtility.SetDirty(preset);
                AssetDatabase.SaveAssetIfDirty(preset);
            }
        }

        public static string PathOf(string id) => $"{PitchLibraryWriter.PresetFolder}/{id}.asset";

        /// <summary>Every preset in the project: the package's eight in their order, then the others by title.</summary>
        public static List<LayoutPreset> FindAll()
        {
            List<LayoutPreset> found = AssetDatabase.FindAssets("t:" + nameof(LayoutPreset))
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<LayoutPreset>)
                .Where(p => p != null).Distinct().ToList();
            int Rank(LayoutPreset p)
            {
                int i = System.Array.IndexOf(LayoutPresets.Ids, p.name);
                return i >= 0 && AssetDatabase.GetAssetPath(p).StartsWith(PitchLibraryWriter.PresetFolder) ? i : LayoutPresets.Ids.Length;
            }
            return found.OrderBy(Rank).ThenBy(p => p.Title, System.StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// A new layout from a preset, in the open scene: under <paramref name="parent"/> (or at
        /// the root), at a place in the world; its objects made and its channels added to its hub
        /// when there is one. One undo step.
        /// </summary>
        public static PitchedLayout Make(LayoutPreset preset, Transform parent, Vector3 worldPosition)
        {
            if (preset == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Make {preset.Title}");
            GameObject made = new(preset.Title);
            Undo.RegisterCreatedObjectUndo(made, $"Make {preset.Title}");
            if (parent != null) made.transform.SetParent(parent, false);
            made.transform.position = worldPosition;
            PitchedLayout layout = made.AddComponent<PitchedLayout>();
            layout.Configure(preset.NewDefinition(), AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath));
            layout.Rebuild(LayoutEditorHooks.Factory);
            if (layout.FindHub() != null) LayoutEditorHooks.AddMissingChannels(layout);
            Undo.CollapseUndoOperations(group);
            return layout;
        }

        /// <summary>Saves a layout's definition, without its overrides, as a preset asset at a path of the project.</summary>
        public static LayoutPreset Save(PitchedLayout layout, string path, string title, string description)
        {
            if (layout == null || string.IsNullOrEmpty(path)) return null;
            LayoutPreset preset = AssetDatabase.LoadAssetAtPath<LayoutPreset>(path);
            bool made = preset == null;
            if (made) preset = ScriptableObject.CreateInstance<LayoutPreset>();
            else Undo.RecordObject(preset, "Save Layout As Preset");
            preset.Set(title, description, layout.Definition);
            if (made) AssetDatabase.CreateAsset(preset, path);
            else EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssetIfDirty(preset);
            return preset;
        }
    }
}
