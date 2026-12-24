using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// Imports a Scala file (<c>.scl</c>) as a <see cref="TuningAsset"/> (plan D8): a scene can
    /// refer to it, and a player has it. A file that does not read is imported all the same,
    /// with its problem as an import error and on the asset.
    /// </summary>
    [ScriptedImporter(1, "scl")]
    public sealed class TuningImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            TuningAsset asset = ScriptableObject.CreateInstance<TuningAsset>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            asset.SetText(File.ReadAllText(ctx.assetPath));
            if (asset.Problem != null) ctx.LogImportError($"{ctx.assetPath}: {asset.Problem}");
            ctx.AddObjectToAsset("tuning", asset);
            ctx.SetMainObject(asset);
        }
    }

    /// <summary>Imports a scale file (<c>.scale</c>, JSON) as a <see cref="ScaleAsset"/> (plan D8).</summary>
    [ScriptedImporter(1, "scale")]
    public sealed class ScaleImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            ScaleAsset asset = ScriptableObject.CreateInstance<ScaleAsset>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            asset.SetText(File.ReadAllText(ctx.assetPath));
            if (asset.Problem != null) ctx.LogImportError($"{ctx.assetPath}: {asset.Problem}");
            ctx.AddObjectToAsset("scale", asset);
            ctx.SetMainObject(asset);
        }
    }

    /// <summary>A tuning, a scale or a library that was imported, moved or deleted: the layouts of the open scenes that sound another way with it are made again.</summary>
    internal sealed class PitchLibraryWatch : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(deleted).Concat(moved).Any(IsOfALibrary)) return;
            // Once the import is over: the assets are read again then.
            EditorApplication.delayCall += LayoutEditorHooks.RequestLayoutsBehindTheirLibrary;
        }

        private static bool IsOfALibrary(string path) =>
            path.EndsWith(".scl", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".scale", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(PitchLibrary);
    }
}
