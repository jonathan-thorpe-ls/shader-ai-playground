using System.IO;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Writes the three default sound mappings as assets of their packages, from the code that defines
    /// them (Phase 4 plan §5.8). Run it after changing one there: a test fails when an asset and its
    /// code disagree. An asset keeps its identifier.
    /// </summary>
    public static class VirtualInstrumentSoundMappings
    {
        [MenuItem("Sonosthesia/Virtual Instrument/Phase 4/Write Default Sound Mappings", priority = 40)]
        public static void Write()
        {
            Write(SoundMappings.NoteToVoice(), SoundMappings.NoteToVoicePath);
            Write(GestureSoundMappings.ToVoice(), GestureSoundMappings.ToVoicePath);
            Write(GestureSoundMappings.ToShared(), GestureSoundMappings.ToSharedPath);
            AssetDatabase.SaveAssets();
        }

        private static void Write(SoundMapping made, string path)
        {
            string folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(folder)?.Replace('\\', '/'), Path.GetFileName(folder));
            SoundMapping asset = AssetDatabase.LoadAssetAtPath<SoundMapping>(path);
            if (asset == null)
            {
                AssetDatabase.CreateAsset(made, path);
                return;
            }
            EditorUtility.CopySerialized(made, asset);
            EditorUtility.SetDirty(asset);
            Object.DestroyImmediate(made);
        }
    }
}
