// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M8 and M11).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Reads a drawing as one flat model. A <b>part</b> (a subgraph, in a file of its own or inside
    /// the drawing) is replaced by the nodes it holds, each named after the part it is in
    /// (<c>Filter/Osc</c>), so the builder and the engine know nothing of parts. An input of a part
    /// that nothing feeds becomes a constant.
    /// </summary>
    public sealed class SoundGraphReader
    {
        const string ConstantType = "Constant";
        /// <summary>Between a part and a node in it; between a part and an input of it that holds a number.</summary>
        public const char Inside = '/', Held = ':';
        const int MostSteps = 64;

        /// <summary>A graph where it is used: the drawing itself, or a part under it.</summary>
        sealed class Level
        {
            public GtGraph graph;
            public string prefix = "", file;
            public Level parent;
            /// <summary>The node of the parent that stands for this graph.</summary>
            public ISubgraphNode at;
            /// <summary>The node of the drawing itself that this graph is under; null for the drawing.</summary>
            public INode Top => parent == null ? null : parent.Top ?? at;
            public readonly Dictionary<INode, Level> parts = new Dictionary<INode, Level>();
            public readonly Dictionary<INode, string> ids = new Dictionary<INode, string>();
            public readonly Dictionary<IPort, INode> outputs = new Dictionary<IPort, INode>();
            public readonly HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
        }

        /// <summary>What was wrong before it was a model, and with which node.</summary>
        public readonly struct Problem
        {
            public readonly INode node;
            /// <summary>The node of the drawing itself that holds it: itself, or a part.</summary>
            public readonly INode holder;
            public readonly string text;

            public Problem(INode node, INode holder, string text)
            {
                this.node = node;
                this.holder = holder;
                this.text = text;
            }
        }

        /// <summary>An output that is drawn somewhere, and the output of the model that gives what it gives.</summary>
        public readonly struct Shown
        {
            public readonly INode node;
            public readonly IPort port;
            public readonly string place;

            public Shown(INode node, IPort port, string place)
            {
                this.node = node;
                this.port = port;
                this.place = place;
            }
        }

        public SoundGraphModel Model { get; } = new SoundGraphModel();
        /// <summary>The node each id of the model stands for; for a constant made of a part's input, the part's.</summary>
        public Dictionary<string, INode> Nodes { get; } = new Dictionary<string, INode>(StringComparer.Ordinal);
        public List<Problem> Problems { get; } = new List<Problem>();
        /// <summary>Every output drawn, of the drawing and of its parts, that something of the model feeds.</summary>
        public List<Shown> Outputs { get; } = new List<Shown>();
        /// <summary>The files of the parts it uses, and of theirs.</summary>
        public List<string> Files { get; } = new List<string>();

        readonly bool _fromDisk;
        readonly List<Level> _levels = new List<Level>();
        /// <summary>The parts of the drawing itself, by id.</summary>
        readonly Dictionary<string, INode> _tops = new Dictionary<string, INode>(StringComparer.Ordinal);

        SoundGraphReader(bool fromDisk) => _fromDisk = fromDisk;

        /// <param name="file">Where the drawing is saved, when it does not know itself.</param>
        /// <param name="fromDisk">Parts are read as they are saved, for an importer, not as their windows have them.</param>
        public static SoundGraphReader Read(GtGraph graph, string file = null, bool fromDisk = false)
        {
            var r = new SoundGraphReader(fromDisk);
            r.Model.name = graph.Name ?? "";
            r.Enter(new Level { graph = graph, file = file ?? GraphDatabase.GetGraphAssetPath(graph) });
            foreach (Level l in r._levels) r.Wire(l);
            foreach (Level l in r._levels)
                foreach (KeyValuePair<IPort, INode> o in l.outputs)
                    if (r.Source(l, o.Key, false, 0) is SoundGraphPort from) r.Outputs.Add(new Shown(o.Value, o.Key, from.ToString()));
            return r;
        }

        /// <summary>The node of the drawing itself that shows what is about an id of the model: its own, or the part it is in.</summary>
        public INode Holder(string id)
        {
            if (id == null) return null;
            int wall = id.IndexOf(Inside);
            return wall >= 0 ? _tops[id.Substring(0, wall)] : Nodes.TryGetValue(id, out INode node) ? node : null;
        }

        void Tell(Level l, INode node, string text) => Problems.Add(new Problem(node, l.Top ?? node, text));

        // ------------------------------------------------------------------ nodes

        void Enter(Level l)
        {
            _levels.Add(l);
            var nodes = l.graph.GetNodes().Where(n => n != null).ToList();
            Name(l, nodes);
            foreach (INode node in nodes)
            {
                string id = l.prefix + l.ids[node];
                switch (node)
                {
                    case SoundCatalogueNode s when s.Info != null:
                        Model.nodes.Add(Values(s, id));
                        Nodes[id] = node;
                        break;
                    // The window offers a constant of its own for every type a port has.
                    case IConstantNode c when c.TryGetValue(out float value):
                        Model.nodes.Add(new SoundGraphNode { id = id, type = ConstantType }.Set("Value", value));
                        Nodes[id] = node;
                        break;
                    case IVariableNode v when v.Variable != null && v.Variable.VariableKind != VariableKind.Local:
                        break;
                    case IVariableNode:
                        Tell(l, node, "A variable of the graph itself does nothing here: use a Parameter node, or make it an input or an output of a part.");
                        continue;
                    case ISubgraphNode part:
                        if (!EnterPart(l, part, id)) continue;
                        break;
                    default:
                        Tell(l, node, "This node is not part of a sound graph.");
                        continue;
                }
                foreach (IPort port in node.GetOutputPorts()) l.outputs[port] = node;
            }
        }

        bool EnterPart(Level l, ISubgraphNode node, string id)
        {
            GtGraph graph = node.GetSubgraph();
            if (graph is not SoundGraphDrawing)
            {
                Tell(l, node, graph == null ? "The graph of this part is gone." : "Only a sound graph can be a part.");
                return false;
            }
            string file = GraphDatabase.GetGraphAssetPath(graph);
            if (string.IsNullOrEmpty(file) || file == l.file) file = l.file;
            else
            {
                if (!Files.Contains(file)) Files.Add(file);
                if (_fromDisk) graph = GraphDatabase.LoadGraphForImporter<SoundGraphDrawing>(file) ?? graph;
            }
            for (Level up = l; up != null; up = up.parent)
                if (up.graph.ID == graph.ID)
                {
                    Tell(l, node, "A part cannot hold itself.");
                    return false;
                }
            var inner = new Level { graph = graph, prefix = id + Inside, file = file, parent = l, at = node };
            l.parts[node] = inner;
            if (l.parent == null) _tops[id] = node;
            Enter(inner);
            return true;
        }

        /// <summary>Each node's id: its own when it is given one, else its type's or its part's name, numbered when taken, in the order they were added.</summary>
        void Name(Level l, List<INode> nodes)
        {
            foreach (INode n in nodes)
            {
                string own = n is SoundCatalogueNode or ISubgraphNode && n.GetNodeOptionByName(SoundCatalogueNode.IdOption) is INodeOption o && o.TryGetValue(out string given) ? (given ?? "").Trim() : "";
                if (own.IndexOfAny(new[] { '.', Inside, Held }) >= 0)
                {
                    Tell(l, n, SoundCatalogueNode.IdOption + ": an id has no full stop, slash or colon.");
                    own = "";
                }
                if (own.Length > 0 && !l.used.Add(own))
                {
                    Tell(l, n, SoundCatalogueNode.IdOption + ": another node is called \"" + own + "\".");
                    own = "";
                }
                l.ids[n] = own;
            }
            foreach (INode n in nodes)
                if (l.ids[n].Length == 0) l.ids[n] = Free(l.used, n is SoundCatalogueNode s ? s.NodeType : n is ISubgraphNode p ? Plain(p.GetSubgraph()?.Name) : ConstantType);
        }

        static string Free(HashSet<string> used, string stem)
        {
            string id = stem;
            for (int k = 2; !used.Add(id); k++) id = stem + k.ToString(CultureInfo.InvariantCulture);
            return id;
        }

        /// <summary>A name as part of an id.</summary>
        static string Plain(string name)
        {
            name = (name ?? "").Replace('.', ' ').Replace(Inside, ' ').Replace(Held, ' ').Trim();
            return name.Length == 0 ? "Part" : name;
        }

        static SoundGraphNode Values(SoundCatalogueNode s, string id)
        {
            SoundNodeInfo info = s.Info;
            var n = new SoundGraphNode { id = id, type = info.id };
            foreach (NodeOptionInfo o in info.options)
            {
                INodeOption option = s.GetNodeOptionByName(o.id);
                if (option == null) continue;
                if (o.IsText)
                {
                    if (option.TryGetValue(out string text) && (text ?? "") != (o.defaultText ?? "")) n.Set(o.id, text ?? "");
                }
                else if (SoundOptionValues.TryRead(option, out float value) && value != o.defaultValue) n.Set(o.id, value);
            }
            foreach (NodePortInfo p in info.inputs)
            {
                if (p.kind != PortKind.Control) continue;
                IPort port = s.GetInputPortByName(p.id);
                if (port != null && !port.IsConnected && port.TryGetValue(out float value) && value != p.spec.defaultValue) n.Set(p.id, value);
            }
            return n;
        }

        // ------------------------------------------------------------------ wires

        void Wire(Level l)
        {
            foreach (INode node in l.graph.GetNodes())
            {
                if (node is not SoundCatalogueNode s || s.Info == null) continue;
                foreach (IPort input in s.GetInputPorts())
                    foreach (IPort output in Connected(input))
                        if (Source(l, output, true, 0) is SoundGraphPort from)
                            Model.wires.Add(new SoundGraphWire { from = from, to = new SoundGraphPort { node = l.prefix + l.ids[node], port = input.Name } });
            }
        }

        static List<IPort> Connected(IPort port)
        {
            var list = new List<IPort>();
            port.GetConnectedPorts(list);
            return list;
        }

        /// <summary>The output of the model that gives what an output of a level gives, through the walls of parts; null for nothing.</summary>
        /// <param name="make">Whether a number held by a part's input may become a constant now.</param>
        SoundGraphPort? Source(Level l, IPort output, bool make, int step)
        {
            if (!l.outputs.TryGetValue(output, out INode node)) return null;
            if (step > MostSteps)
            {
                if (make) Tell(l, node, "It is in a loop with nothing in it.");
                return null;
            }
            switch (node)
            {
                case SoundCatalogueNode:
                    return new SoundGraphPort { node = l.prefix + l.ids[node], port = output.Name };
                case IConstantNode:
                    return new SoundGraphPort { node = l.prefix + l.ids[node], port = "Out" };
                case IVariableNode v:
                    // An input: what reaches the part from outside. On its own a part has nothing there.
                    return l.at?.GetInputPortByName(v.Variable.ID.ToString()) is IPort outside ? Outside(l, v.Variable, outside, make, step) : null;
                case ISubgraphNode:
                {
                    Level inner = l.parts[node];
                    foreach (IVariable v in inner.graph.GetVariables())
                    {
                        if (v.VariableKind != VariableKind.Output || v.ID.ToString() != output.Name) continue;
                        var ends = new List<IVariableNode>();
                        v.GetNodes(ends);
                        List<IPort> feeds = ends.SelectMany(e => e.GetInputPorts()).SelectMany(Connected).ToList();
                        if (feeds.Count > 1 && make && !Problems.Any(p => p.node == ends[1])) Tell(inner, ends[1], "Two wires reach the output \"" + v.Name + "\".");
                        return feeds.Count == 0 ? null : Source(inner, feeds[0], make, step + 1);
                    }
                    return null;
                }
                default:
                    return null;
            }
        }

        SoundGraphPort? Outside(Level l, IVariable v, IPort port, bool make, int step)
        {
            List<IPort> feeds = Connected(port);
            if (feeds.Count > 0) return Source(l.parent, feeds[0], make, step + 1);
            if (port.DataType != typeof(float) || !port.TryGetValue(out float value)) return null;
            string key = l.at.ID + "|" + port.Name + "|" + l.prefix;
            if (!_held.TryGetValue(key, out string id))
            {
                if (!make) return null;
                id = Free(l.parent.used, l.parent.ids[l.at] + Held + Plain(v.Name));
                _held.Add(key, id = l.parent.prefix + id);
                Model.nodes.Add(new SoundGraphNode { id = id, type = ConstantType }.Set("Value", value));
                Nodes[id] = l.at;
            }
            return new SoundGraphPort { node = id, port = "Out" };
        }

        readonly Dictionary<string, string> _held = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>Which drawings are parts of others.</summary>
    public static class SoundGraphParts
    {
        /// <summary>Whether a drawing cannot be played by itself: it has inputs or outputs of its own, or it is inside another.</summary>
        public static bool IsPart(GtGraph drawing) => HasEnds(drawing) || IsInside(drawing);

        /// <summary>Whether it has inputs or outputs of its own.</summary>
        public static bool HasEnds(GtGraph drawing) => drawing.GetVariables().Any(v => v.VariableKind != VariableKind.Local);

        /// <summary>Whether it is saved inside the file of another drawing.</summary>
        static bool IsInside(GtGraph drawing) => SoundGraphFiles.Load(GraphDatabase.GetGraphAssetPath(drawing)) is SoundGraphDrawing root && root.ID != drawing.ID;

        /// <summary>Whether a drawing holds a part, in any depth.</summary>
        public static bool Uses(GtGraph drawing, GtGraph part) => Uses(drawing, part, 0);

        static bool Uses(GtGraph drawing, GtGraph part, int depth)
        {
            if (depth > 16) return false;
            foreach (INode n in drawing.GetNodes())
                if (n is ISubgraphNode s && s.GetSubgraph() is GtGraph inner && (inner.ID == part.ID || Uses(inner, part, depth + 1))) return true;
            return false;
        }
    }
}
