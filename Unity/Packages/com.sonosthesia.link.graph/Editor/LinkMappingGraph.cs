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

        public override void OnGraphChanged(GraphLogger logger)
        {
            LinkGraphCheck check = LinkGraphCheck.Of(this);
            foreach (LinkGraphCheck.Message m in check.Messages)
                logger.LogError(m.Text, m.Context);
        }
    }

    /// <summary>A mapping graph checked as the hub checks it: its errors, each with the node or port it sits on (Graphs.md §5).</summary>
    public sealed class LinkGraphCheck
    {
        public readonly struct Message
        {
            public readonly string Text;
            public readonly string Code;
            /// <summary>The node or port, or null for the graph.</summary>
            public readonly object Context;

            public Message(string text, string code, object context)
            {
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

        public static LinkGraphCheck Of(GtGraph graph)
        {
            LinkGraphCheck check = new();
            List<(INode node, string text)> problems = new();
            check.File = LinkGraphConvert.ToFile(graph, out Dictionary<string, INode> byId, problems);
            check.Nodes = byId;
            foreach ((INode node, string text) in problems)
                check.Messages.Add(new Message(text, LinkGraphError.Invalid, node));
            check.Compiled = LinkCompiledGraph.Compile(check.File.Graph, check.File.From, check.File.To);
            foreach (LinkGraphError e in check.Compiled.Errors)
            {
                object context = null;
                if (e.Node != null && byId.TryGetValue(e.Node, out INode node))
                {
                    context = node;
                    if (e.Port != null)
                        context = (object)node.GetInputPortByName(e.Port) ?? node.GetOutputPortByName(e.Port) ?? (object)node;
                }
                check.Messages.Add(new Message($"{e.Code}: {e.Line}", e.Code, context));
            }
            return check;
        }
    }
}
