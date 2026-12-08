using System;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Regenerates hosts in open scenes when the model they use is reimported, so
    /// exporting from Blender updates the scene without a manual step. A host's
    /// settings do not change on reimport, so it would not notice by itself.
    /// </summary>
    internal sealed class ReactiveModelReimportHook : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            ProceduralMeshRenderer[] hosts = null;
            foreach (string path in importedAssets)
            {
                if (!path.EndsWith("." + ReactiveModelImporter.Extension, StringComparison.OrdinalIgnoreCase))
                    continue;
                ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
                if (model == null)
                    continue;
                hosts ??= UnityEngine.Object.FindObjectsByType<ProceduralMeshRenderer>(FindObjectsInactive.Exclude);
                foreach (ProceduralMeshRenderer host in hosts)
                {
                    if (!host.isActiveAndEnabled ||
                        host.GeneratorSettings is not ImportedModelGeneratorSettings settings ||
                        settings.model != model)
                        continue;
                    try
                    {
                        host.Generate();
                    }
                    catch (Exception exception)
                    {
                        // One host failing must not stop the others, or the import.
                        Debug.LogException(exception, host);
                    }
                }
            }
        }
    }
}
