using UnityEngine;
using Sonosthesia.Json;

namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// A mapping graph a scene refers to (Graphs.md §2): the text of a graph file
    /// (<c>.linkgraph.json</c>, with its name and the schemas it was made for) or of a bare graph
    /// (its nodes and wires). Made by the editor's importer (M9), or by hand from a file the hub's
    /// window exported.
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Link/Mapping Graph (JSON)", fileName = "Mapping Graph")]
    public sealed class LinkGraphAsset : ScriptableObject
    {
        [Tooltip("A graph file (.linkgraph.json) or a graph's JSON: its nodes and wires.")]
        [TextArea(6, 30)] [SerializeField] private string text = "";

        [Tooltip("The errors the graph had against its own schemas when it was imported (Graphs.md §5): it runs, as the hub runs it, without what they stop.")]
        [SerializeField] private string[] errors = System.Array.Empty<string>();

        public string Text => text;

        /// <summary>The errors of the graph against its own schemas, as the editor's importer found them.</summary>
        public System.Collections.Generic.IReadOnlyList<string> Errors => errors ?? System.Array.Empty<string>();

        /// <summary>Sets the text; for builders, the importer and tests.</summary>
        public void SetText(string value) => text = value ?? "";

        /// <summary>Sets the errors; for the importer.</summary>
        public void SetErrors(System.Collections.Generic.IEnumerable<string> value) =>
            errors = value == null ? System.Array.Empty<string>() : new System.Collections.Generic.List<string>(value).ToArray();

        /// <summary>The graph, and the file's name and schemas when the text is a graph file (null otherwise).</summary>
        public bool TryRead(out LinkGraph graph, out LinkGraphFile file, out string problem) => TryRead(text, out graph, out file, out problem);

        public static bool TryRead(string text, out LinkGraph graph, out LinkGraphFile file, out string problem)
        {
            graph = null;
            file = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                problem = "The graph is empty.";
                return false;
            }
            if (!JsonText.TryParse(text, out object json, out problem)) return false;
            if (json is JsonObject o && o.Has("format"))
            {
                if (!LinkGraphFile.TryParse(text, LinkGraphChannelSchemas.Known, out file, out problem)) return false;
                graph = file.Graph;
                return true;
            }
            graph = LinkGraph.FromJson(json);
            problem = graph == null ? "The text is not a graph: an object with 'nodes' and 'wires'." : null;
            return graph != null;
        }
    }
}
