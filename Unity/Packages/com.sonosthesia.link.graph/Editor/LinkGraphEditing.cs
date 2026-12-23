using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Channels;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// The importer of <c>.linkgraph</c> assets (plan §5.10): a <see cref="LinkGraphAsset"/> holding
    /// the graph as a graph file, which a scene's <see cref="LinkGraphMap"/> runs. A graph with
    /// errors is still made, as the hub still runs one, and says so.
    /// </summary>
    [ScriptedImporter(1, LinkMappingGraph.Extension)]
    public sealed class LinkMappingGraphImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            LinkMappingGraph graph = GraphDatabase.LoadGraphForImporter<LinkMappingGraph>(context.assetPath);
            if (graph == null) return;
            LinkGraphCheck check = LinkGraphCheck.Of(graph);
            check.File.Name = Path.GetFileNameWithoutExtension(context.assetPath);
            LinkGraphAsset asset = ScriptableObject.CreateInstance<LinkGraphAsset>();
            asset.name = check.File.Name;
            asset.SetText(check.File.ToText());
            List<string> errors = new();
            // A warning stops nothing, so it is not among the asset's errors: the map that runs the
            // graph works it out again against its own channels.
            foreach (LinkGraphCheck.Message m in check.Messages)
                if (!m.IsWarning)
                    errors.Add(m.Text);
            asset.SetErrors(errors);
            // A graph with no node at all is the one Graph Toolkit saves while a graph is made,
            // before its nodes are added: its errors are kept on the asset and not logged.
            if (graph.GetNodes().GetEnumerator().MoveNext())
                foreach (string e in errors)
                    context.LogImportWarning($"Mapping graph {asset.name}: {e}");
            context.AddObjectToAsset("Graph", asset);
            context.SetMainObject(asset);
        }
    }

    /// <summary>Mapping graphs made, exported and imported (plan §5.10), by script and by the menus.</summary>
    public static class LinkMappingGraphs
    {
        public const string FileExtension = ".linkgraph.json";

        /// <summary>The repository's folder of graphs, <c>Link/Graphs</c>, where an export goes by default.</summary>
        public static string GraphsFolder => Environment.GetEnvironmentVariable("LINK_GRAPHS") is { Length: > 0 } folder ? folder : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link", "Graphs"));

        /// <summary>A new graph for two schemas (Graphs.md §4): Source, Stream and Destination, and a wire between fields of one name and type.</summary>
        public static LinkMappingGraph Create(string assetPath, LinkGraphSchema from, LinkGraphSchema to)
        {
            LinkGraphFile file = new()
            {
                Name = Path.GetFileNameWithoutExtension(assetPath),
                From = from,
                To = to,
                Graph = LinkGraph.NewFor(from, to)
            };
            return LinkGraphConvert.Build(file, assetPath);
        }

        /// <summary>A new graph for two schemas registered with Control Channels, with the ranges Link knows.</summary>
        public static LinkMappingGraph Create(string assetPath, ChannelSchema from, ChannelSchema to) =>
            Create(assetPath, LinkGraphChannelSchemas.Of(from), LinkGraphChannelSchemas.Of(to));

        /// <summary>The graph as the text of a graph file, named after its asset.</summary>
        public static string Export(GtGraph graph)
        {
            LinkGraphFile file = LinkGraphConvert.ToFile(graph, out _);
            string path = GraphDatabase.GetGraphAssetPath(graph);
            if (!string.IsNullOrEmpty(path)) file.Name = Path.GetFileNameWithoutExtension(path);
            return file.ToText();
        }

        public static void Export(GtGraph graph, string filePath) => File.WriteAllText(filePath, Export(graph) + "\n");

        /// <summary>Makes a <c>.linkgraph</c> asset from a graph file; null, with the problem, when the file is not one.</summary>
        public static LinkMappingGraph Import(string filePath, string assetPath, out string problem)
        {
            if (!LinkGraphFile.TryParse(File.ReadAllText(filePath), LinkGraphChannelSchemas.Known, out LinkGraphFile file, out problem)) return null;
            return LinkGraphConvert.Build(file, assetPath);
        }

        /// <summary>
        /// Changes the graph of an asset to a file's, in place, so that its window goes on showing it and
        /// whatever refers to the asset keeps it. One step of Undo when a window shows the graph, and
        /// none otherwise: Graph Toolkit restores only a part of a graph that no window holds.
        /// </summary>
        public static void Rewrite(string assetPath, LinkGraphFile file, string undoName)
        {
            LinkMappingGraph graph = GraphDatabase.LoadGraph<LinkMappingGraph>(assetPath);
            if (graph == null) throw new InvalidOperationException($"'{assetPath}' is not a mapping graph.");
            bool shown = IsShown(graph);
            if (shown) graph.UndoBeginRecordGraph(undoName);
            try
            {
                foreach (INode n in new List<INode>(graph.GetNodes())) graph.RemoveNode(n);
                LinkGraphConvert.Fill(graph, file);
            }
            finally
            {
                if (shown) graph.UndoEndRecordGraph();
            }
            GraphDatabase.SaveGraph(graph);
        }

        private static bool IsShown(GtGraph graph)
        {
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (w is IGraphWindow g && ReferenceEquals(g.Graph, graph))
                    return true;
            return false;
        }

        /// <summary>Saves an asset's graph, with what was changed in its window, and imports it.</summary>
        public static void Save(string assetPath)
        {
            LinkMappingGraph graph = GraphDatabase.LoadGraph<LinkMappingGraph>(assetPath);
            if (graph == null) return;
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        }

        // ------------------------------------------------------------------ menus

        [MenuItem("Assets/Create/Sonosthesia/Link/Mapping Graph", false, 80)]
        private static void CreateMenu() => LinkNewGraphWindow.Open(SelectedFolder(), null);

        [MenuItem("Assets/Sonosthesia/Link/Export Mapping Graph...", true)]
        private static bool ExportMenuValid() => SelectedGraphPath() != null;

        [MenuItem("Assets/Sonosthesia/Link/Export Mapping Graph...", false, 81)]
        private static void ExportMenu()
        {
            string path = SelectedGraphPath();
            LinkMappingGraph graph = GraphDatabase.LoadGraph<LinkMappingGraph>(path);
            if (graph == null) return;
            Directory.CreateDirectory(GraphsFolder);
            string target = EditorUtility.SaveFilePanel("Export Mapping Graph", GraphsFolder, Path.GetFileNameWithoutExtension(path) + FileExtension, "json");
            if (string.IsNullOrEmpty(target)) return;
            Export(graph, target);
            Debug.Log($"Exported {path} to {target}");
        }

        [MenuItem("Assets/Sonosthesia/Link/Import Mapping Graph...", false, 82)]
        private static void ImportMenu()
        {
            string source = EditorUtility.OpenFilePanel("Import Mapping Graph", Directory.Exists(GraphsFolder) ? GraphsFolder : "", "json");
            if (string.IsNullOrEmpty(source)) return;
            string name = Path.GetFileName(source);
            if (name.EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - FileExtension.Length);
            else name = Path.GetFileNameWithoutExtension(name);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{SelectedFolder()}/{name}.{LinkMappingGraph.Extension}");
            LinkMappingGraph graph = Import(source, assetPath, out string problem);
            if (graph == null)
            {
                EditorUtility.DisplayDialog("Import Mapping Graph", $"{source} is not a graph file: {problem}", "OK");
                return;
            }
            AssetDatabase.ImportAsset(assetPath);
            Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(assetPath);
        }

        private static string SelectedGraphPath()
        {
            string path = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
            return path != null && path.EndsWith("." + LinkMappingGraph.Extension, StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        public static string SelectedFolder()
        {
            string path = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
            if (string.IsNullOrEmpty(path)) return "Assets";
            return AssetDatabase.IsValidFolder(path) ? path : Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "Assets";
        }
    }

    /// <summary>
    /// The small window that makes a new mapping graph (plan §5.10): the two schemas, from those
    /// registered with Control Channels, and a name. Graph Toolkit cannot fill a list inside a
    /// graph, so the schemas are chosen here.
    /// </summary>
    public sealed class LinkNewGraphWindow : EditorWindow
    {
        private string _folder = "Assets";
        private string _name = "Mapping Graph";
        private int _from, _to;
        private Action<string> _made;

        public static void Open(string folder, Action<string> made, string from = null, string to = null)
        {
            LinkNewGraphWindow w = CreateInstance<LinkNewGraphWindow>();
            w.titleContent = new GUIContent("New Mapping Graph");
            w._folder = string.IsNullOrEmpty(folder) ? "Assets" : folder;
            w._made = made;
            string[] names = ChannelSchemas.Names();
            w._from = Math.Max(0, Array.IndexOf(names, from));
            w._to = Math.Max(0, Array.IndexOf(names, to));
            w.minSize = w.maxSize = new Vector2(380, 130);
            w.ShowUtility();
        }

        private void OnGUI()
        {
            string[] names = ChannelSchemas.Names();
            _name = EditorGUILayout.TextField("Name", _name);
            _from = EditorGUILayout.Popup(new GUIContent("From", "The schema of the channel read: the Source's fields."), _from, names);
            _to = EditorGUILayout.Popup(new GUIContent("To", "The schema of the channel written: the Destination's fields."), _to, names);
            EditorGUILayout.LabelField("Folder", _folder);
            using (new EditorGUI.DisabledScope(names.Length == 0 || string.IsNullOrWhiteSpace(_name)))
                if (GUILayout.Button("Create"))
                {
                    ChannelSchemas.TryGet(names[_from], out ChannelSchema from);
                    ChannelSchemas.TryGet(names[_to], out ChannelSchema to);
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{_folder}/{_name.Trim()}.{LinkMappingGraph.Extension}");
                    LinkMappingGraphs.Create(path, from, to);
                    AssetDatabase.ImportAsset(path);
                    Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
                    _made?.Invoke(path);
                    Close();
                }
        }
    }
}
