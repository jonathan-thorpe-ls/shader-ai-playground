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

        [NonSerialized] private bool _showingLanes;

        /// <summary>
        /// Runs the same compiler as the importer and marks errors on nodes
        /// and ports. Output ports that carry several lanes show ×N after
        /// their name (Phase 10).
        /// </summary>
        public override void OnGraphChanged(GraphLogger logger)
        {
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(this);
            foreach (ControlSignalGraphMessage error in compilation.Errors)
                logger.LogError(error.Message, error.Context);
            ShowLanes(compilation);
        }

        /// <summary>Gives each node the lane counts of its output ports from a compilation of this graph.</summary>
        public void ShowLanes(ControlSignalGraphCompilation compilation)
        {
            // Redefining a node can raise OnGraphChanged again; the counts are already set then.
            if (_showingLanes || compilation?.Result == null)
                return;
            _showingLanes = true;
            try
            {
                foreach (INode node in GetNodes())
                {
                    if (node is not ControlNode control)
                        continue;
                    int[] lanes = compilation.OutputLanes(node);
                    if (lanes != null)
                        control.SetOutputLanes(lanes);
                }
            }
            finally
            {
                _showingLanes = false;
            }
        }
    }
}
