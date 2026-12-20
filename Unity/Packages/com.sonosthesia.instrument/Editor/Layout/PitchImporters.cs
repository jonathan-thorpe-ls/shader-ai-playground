using System.IO;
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
}
