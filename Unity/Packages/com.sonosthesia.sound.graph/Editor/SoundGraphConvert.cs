// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.2 and §5.8, M8), after LinkGraphConvert.cs.

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Graph.Editor.Nodes;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// A drawing as a model, and a model drawn. The model holds what differs from the defaults, so a
    /// model drawn and read again is the same but for values that were the defaults anyway. Of a model
    /// read from a drawing with parts, the parts are not drawn again: their nodes are.
    /// </summary>
    public static class SoundGraphConvert
    {
        /// <summary>Reads a drawing, its parts taken apart. What it holds that no sound graph can is told in <paramref name="problems"/> and left out.</summary>
        public static SoundGraphModel ToModel(GtGraph graph, out Dictionary<string, INode> nodes, List<(INode, string)> problems = null)
        {
            SoundGraphReader read = SoundGraphReader.Read(graph);
            nodes = read.Nodes;
            if (problems != null) foreach (SoundGraphReader.Problem p in read.Problems) problems.Add((p.node, p.text));
            return read.Model;
        }

        /// <summary>
        /// Draws a model into an empty drawing, laid out from left to right. A node of an unknown
        /// type, a value of an unknown name and a wire between two kinds are told and left out.
        /// </summary>
        public static List<string> Fill(GtGraph graph, SoundGraphModel model)
        {
            var problems = new List<string>();
            var drawn = new Dictionary<string, SoundCatalogueNode>(StringComparer.Ordinal);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SoundGraphNode n in model.nodes)
            {
                if (n.id == null || drawn.ContainsKey(n.id) || n.type == null || !SoundNodeClasses.ByType.TryGetValue(n.type, out Type type))
                {
                    problems.Add(n.id + ": there is no node of the type \"" + n.type + "\", or two have this id");
                    continue;
                }
                var s = (SoundCatalogueNode)Activator.CreateInstance(type);
                graph.AddNode(s);
                drawn.Add(n.id, s);
                // An id that would be given anyway is not written: it stays free to follow the graph.
                counts.TryGetValue(n.type, out int count);
                counts[n.type] = ++count;
                if (n.id != (count == 1 ? n.type : n.type + count.ToString(CultureInfo.InvariantCulture))) s.GetNodeOptionByName(SoundCatalogueNode.IdOption).TrySetValue(n.id.Replace(SoundGraphReader.Inside, ' ').Replace(SoundGraphReader.Held, ' '));
                foreach (NodeText t in n.texts)
                    if (s.GetNodeOptionByName(t.name) is not INodeOption option || !option.TrySetValue(t.text)) problems.Add(n.id + "." + t.name + ": it has no text of this name");
                foreach (NodeValue v in n.values)
                {
                    bool written = s.GetNodeOptionByName(v.name) is INodeOption option ? SoundOptionValues.TryWrite(option, v.value)
                        : s.GetInputPortByName(v.name) is IPort port && port.DataType == typeof(float) && port.TrySetValue(v.value);
                    if (!written) problems.Add(n.id + "." + v.name + ": it cannot be " + v.value.ToString(CultureInfo.InvariantCulture));
                }
                s.DefineNode();
            }
            foreach (SoundGraphWire w in model.wires)
            {
                IPort from = w.from.node != null && drawn.TryGetValue(w.from.node, out SoundCatalogueNode a) ? a.GetOutputPortByName(w.from.port) : null;
                IPort to = w.to.node != null && drawn.TryGetValue(w.to.node, out SoundCatalogueNode b) ? b.GetInputPortByName(w.to.port) : null;
                if (from == null || to == null || from.DataType != to.DataType || !graph.IsConnectionAllowed(from, to) || !graph.Connect(from, to))
                    problems.Add("the wire from " + w.from + " to " + w.to + " cannot be drawn");
            }
            SoundGraphLayout.Apply(graph);
            return problems;
        }
    }
}
