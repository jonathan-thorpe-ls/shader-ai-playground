using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    [ScriptedImporter(5, ControlSignalGraph.AssetExtension)]
    public sealed class ControlSignalGraphImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            var graph = GraphDatabase.LoadGraphForImporter<ControlSignalGraph>(context.assetPath);
            if (graph == null)
                return;

            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(graph);
            foreach (UnityEngine.Object dependency in compilation.Dependencies)
            {
                string path = AssetDatabase.GetAssetPath(dependency);
                if (!string.IsNullOrEmpty(path))
                    context.DependsOnArtifact(path);
            }

            if (!compilation.Succeeded)
            {
                // Review G2: no asset is produced from an invalid graph.
                foreach (ControlSignalGraphMessage error in compilation.Errors)
                    context.LogImportError($"Control signal graph: {error.Message}");
                return;
            }
            foreach (ControlSignalGraphMessage warning in compilation.Warnings)
                context.LogImportWarning($"Control signal graph: {warning.Message}");

            CompiledControlGraph runtime = compilation.Result.CreateAsset();
            runtime.name = "Runtime Control Graph";
            context.AddObjectToAsset("Runtime", runtime);
            context.SetMainObject(runtime);
        }
    }
}
