using System;
using Unity.GraphToolkit.Editor;
using UnityEditor;

namespace Sonosthesia.Signals.Editor
{
    [Graph(AssetExtension)]
    [Serializable]
    public sealed class ControlSignalGraph : Graph
    {
        public const string AssetExtension = "controlgraph";

        [MenuItem("Assets/Create/Sonosthesia/Control Signal Graph")]
        private static void CreateAsset()
        {
            GraphDatabase.PromptInProjectBrowserToCreateNewAsset<ControlSignalGraph>();
        }

        /// <summary>Runs the same compiler as the importer and marks errors on nodes and ports.</summary>
        public override void OnGraphChanged(GraphLogger logger)
        {
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(this);
            foreach (ControlSignalGraphMessage error in compilation.Errors)
                logger.LogError(error.Message, error.Context);
        }
    }
}
