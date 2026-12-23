using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// A mapping graph in Graph Toolkit (Link plan §5.10), the <c>.linkgraph</c> asset: the same
    /// graph as a graph file (Graphs.md §2), its nodes those of the catalogue. Whenever it
    /// changes it is checked as the hub checks a graph, against the schemas its Source and
    /// Destination hold, and each error is put on its node or port. Its importer makes a
    /// <see cref="LinkGraphAsset"/> of it, which a scene's <see cref="LinkGraphMap"/> runs.
    /// </summary>
    [Unity.GraphToolkit.Editor.Graph(Extension)]
    [Serializable]
    public sealed class LinkMappingGraph : GtGraph
    {
        public const string Extension = "linkgraph";

        /// <summary>A mapping graph changed and was checked: what the views of its nodes show of the check.</summary>
        public static event Action<GtGraph, LinkGraphCheck> Checked;

        public override void OnGraphChanged(GraphLogger logger)
        {
            LinkGraphCheck check = LinkGraphCheck.Of(this);
            foreach (LinkGraphCheck.Message m in check.Messages)
                if (m.IsWarning) logger.LogWarning(m.Text, m.Context);
                else logger.LogError(m.Text, m.Context);
            Checked?.Invoke(this, check);
        }
    }

    /// <summary>A mapping graph checked as the hub checks it: its errors and warnings, each with the node or port it sits on (Graphs.md §5).</summary>
    public sealed class LinkGraphCheck
    {
        public readonly struct Message
        {
            public readonly string Text;
            public readonly string Code;
            /// <summary>The node or port, or null for the graph.</summary>
            public readonly object Context;
            /// <summary>True for what the graph had to assume (Graphs.md §5): it runs.</summary>
            public readonly bool IsWarning;

            public Message(string text, string code, object context, bool isWarning = false)
            {
                IsWarning = isWarning;
                Text = text;
                Code = code;
                Context = context;
            }

            public override string ToString() => Text;
        }

        public LinkGraphFile File { get; private set; }
        public LinkCompiledGraph Compiled { get; private set; }
        public IReadOnlyDictionary<string, INode> Nodes { get; private set; }
        public readonly List<Message> Messages = new();

        /// <summary>
        /// What an option set to <i>declared</i> takes (Graphs.md §3.3): the range declared by what
        /// feeds the node (<c>in</c>) or by the first field it writes (<c>out</c>), or null when
        /// none is; <paramref name="wired"/> says whether there is anything to ask.
        /// </summary>
        public LinkRange? DeclaredOf(string nodeId, string option, out bool wired)
        {
            wired = false;
            string port = nodeId + ".value";
            foreach (LinkGraphWire w in File.Graph.Wires)
            {
                if (option == "in" && w.To == port)
                {
                    wired = true;
                    foreach (LinkGraphPortSlot s in Compiled.Ports)
                        if (s.Name == w.From)
                            return s.Range;
                    return null;
                }
                if (option == "out" && w.From == port)
                {
                    wired = true;
                    int dot = w.To.IndexOf('.');
                    if (dot > 0 && Nodes.TryGetValue(w.To.Substring(0, dot), out INode to) && to is LinkCatalogueNode { NodeType: "destination" })
                        return File.To.Field(w.To.Substring(dot + 1))?.Range;
                }
            }
            return null;
        }

        /// <summary>The line both editors show beside a <i>declared</i> range: what was taken, and whether it was assumed.</summary>
        public string DeclaredText(string nodeId, string option, out bool assumed)
        {
            LinkRange? r = DeclaredOf(nodeId, option, out bool wired);
            assumed = r == null && wired;
            return r is LinkRange d ? $"declared {F(d.Least)} … {F(d.Most)}"
                : wired ? "declared: none, taken as 0 … 1" : "declared: nothing wired, 0 … 1";
            static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static LinkGraphCheck Of(GtGraph graph)
        {
            LinkGraphCheck check = new();
            List<(INode node, string text)> problems = new();
            check.File = LinkGraphConvert.ToFile(graph, out Dictionary<string, INode> byId, problems);
            check.Nodes = byId;
            foreach ((INode node, string text) in problems)
                check.Messages.Add(new Message(text, LinkGraphError.Invalid, node));
            check.Compiled = LinkCompiledGraph.Compile(check.File.Graph, check.File.From, check.File.To);
            List<LinkGraphError> found = new(check.Compiled.Errors);
            found.AddRange(check.Compiled.Warnings);
            foreach (LinkGraphError e in found)
            {
                object context = null;
                if (e.Node != null && byId.TryGetValue(e.Node, out INode node))
                {
                    context = node;
                    if (e.Port != null)
                        context = (object)node.GetInputPortByName(e.Port) ?? node.GetOutputPortByName(e.Port) ?? (object)node;
                }
                check.Messages.Add(new Message($"{e.Code}: {e.Line}", e.Code, context, e.IsWarning));
            }
            return check;
        }
    }
}
