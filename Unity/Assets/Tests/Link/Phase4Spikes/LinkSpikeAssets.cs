using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// The temporary folder of the spikes' graph assets, made and deleted by each test, and the
    /// ways a graph is opened again: from its own path, and as a copy of its file made on disk and
    /// imported, so that nothing held in memory can answer for the file.
    /// </summary>
    public static class LinkSpikeAssets
    {
        public const string Parent = "Assets/Tests/Link/Phase4Spikes";
        public const string FolderName = "Temp";
        public const string Folder = Parent + "/" + FolderName;

        public static string PathOf(string name) => $"{Folder}/{name}.{LinkSpikeGraph.Extension}";

        public static void MakeFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(Parent, FolderName);
        }

        public static void DeleteFolder()
        {
            if (AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        /// <summary>Saves the graph, copies its file on disk to a new name, imports the copy and loads it.</summary>
        public static LinkSpikeGraph SaveAndReopenCopy(Graph graph, string copyName)
        {
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            string from = GraphDatabase.GetGraphAssetPath(graph);
            string to = PathOf(copyName);
            File.Copy(from, to, true);
            AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            LinkSpikeGraph copy = GraphDatabase.LoadGraph<LinkSpikeGraph>(to);
            Assert.That(copy, Is.Not.Null, $"the copy {to} loads");
            return copy;
        }

        public static T Only<T>(Graph graph) where T : class, INode
        {
            List<T> found = new();
            foreach (INode node in graph.GetNodes())
                if (node is T typed)
                    found.Add(typed);
            Assert.That(found.Count, Is.EqualTo(1), $"one {typeof(T).Name} in {graph.Name}");
            return found[0];
        }

        public static string OptionText(INode node, string option) =>
            node.GetNodeOptionByName(option) is INodeOption o && o.TryGetValue(out string text) ? text : null;
    }
}
