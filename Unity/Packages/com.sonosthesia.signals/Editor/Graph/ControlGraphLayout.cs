using System;
using System.Collections.Generic;
using System.Linq;
using Unity.GraphToolkit.Editor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Editor
{
    /// <summary>
    /// Automatic left-to-right layout for graphs built from code, and the
    /// readability check used by tests. Node sizes are estimated from option
    /// and port counts; the constants were measured in the Graph Toolkit
    /// window (Phase 6 spike L1).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlGraphLayout
    {
        /// <summary>Horizontal space between columns.</summary>
        public const float ColumnGap = 120f;
        /// <summary>Minimum vertical space between nodes of one column.</summary>
        public const float NodeGap = 40f;
        /// <summary>Vertical space between independent chains.</summary>
        public const float BandGap = 80f;

        // L1 measurements (Unity 6000.6, Graph Toolkit default theme), in graph units.
        private const float HeaderHeight = 69f;
        private const float PortRowHeight = 24f;
        private const float OptionsPadding = 12f;
        private const float OptionRowHeight = 22f;
        private const float BaseWidth = 200f;
        // Nodes styled with ControlNode.WideStylesheet render 368 units wide.
        private const float WideWidth = 2f * BaseWidth;
        private const float FieldPortWidth = 270f;
        // An object field grows with its text, "Name (Type Name)": about 11 units per character.
        private const float ObjectFieldCharacterWidth = 11.5f;
        // Rendered heights carry fractions (127.33); round the estimate up.
        private const float HeightAllowance = 2f;
        private const int MaxFixIterations = 200;

        private static readonly System.Reflection.MethodInfo OptionGetter =
            typeof(INodeOption).GetMethod(nameof(INodeOption.TryGetValue));

        private static readonly Dictionary<Type, bool> WideTypes = new();

        /// <summary>True for node types drawn with <see cref="ControlNode.WideStylesheet"/>.</summary>
        public static bool IsWide(Type nodeType)
        {
            if (nodeType == null)
                return false;
            if (!WideTypes.TryGetValue(nodeType, out bool wide))
            {
                wide = Attribute.GetCustomAttribute(nodeType, typeof(NodeAttribute), false) is NodeAttribute attribute
                       && attribute.Stylesheet == ControlNode.WideStylesheet;
                WideTypes[nodeType] = wide;
            }
            return wide;
        }

        /// <summary>Estimated rendered size of a node.</summary>
        public static Vector2 EstimateSize(INode node)
        {
            int rows = Math.Max(1, Math.Max(node.InputPortCount, node.OutputPortCount));
            float height = HeaderHeight + PortRowHeight * rows + OptionsHeight(node) + HeightAllowance;
            float width = IsWide(node.GetType()) ? WideWidth : BaseWidth;
            foreach (INodeOption option in node.NodeOptions)
            {
                if (option.DataType != null && typeof(UnityEngine.Object).IsAssignableFrom(option.DataType))
                    width = Math.Max(width, ObjectFieldWidth(option));
            }
            foreach (IPort port in node.GetInputPorts())
            {
                if (!port.IsConnected && HasValueField(port))
                    width = Math.Max(width, FieldPortWidth);
            }
            return new Vector2(width, height);
        }

        /// <summary>Estimated position of a port's wire anchor, relative to the node's top-left corner.</summary>
        public static Vector2 PortAnchor(INode node, Vector2 size, bool output, int index) =>
            new(output ? size.x : 0f, HeaderHeight + OptionsHeight(node) + PortRowHeight * (index + 0.5f));

        /// <summary>Positions every node of the graph. Deterministic for a given graph.</summary>
        public static void Apply(Graph graph)
        {
            Model model = Model.Build(graph);
            if (model.Count == 0)
                return;
            model.AssignColumns();
            model.Place();
            for (int index = 0; index < model.Count; index++)
                model.Nodes[index].Position = new Vector2(Snap(model.Rects[index].x), Snap(model.Rects[index].y));
        }

        // Halves always round up. Mathf.Round sends them to the nearest even number, so two nodes
        // exactly NodeGap apart at y = n + 0.5 could end up one unit closer (3799.5 -> 3800, 4012.5 -> 4012).
        // With one rule and whole heights, a gap that holds before snapping holds after it.
        private static float Snap(float value) => Mathf.Floor(value + 0.5f);

        /// <summary>Readability problems of the graph's current positions: overlaps, wires behind nodes, backward wires.</summary>
        public static List<string> Check(Graph graph)
        {
            Model model = Model.Build(graph);
            for (int index = 0; index < model.Count; index++)
                model.Rects[index] = new Rect(model.Nodes[index].Position, model.Sizes[index]);
            return model.Problems();
        }

        private static float OptionsHeight(INode node) =>
            node.NodeOptionCount > 0 ? OptionsPadding + OptionRowHeight * node.NodeOptionCount : 0f;

        private static float ObjectFieldWidth(INodeOption option)
        {
            string name = "None";
            // TryGetValue<T> needs the option's exact type.
            object[] arguments = { null };
            var found = (bool)OptionGetter.MakeGenericMethod(option.DataType).Invoke(option, arguments);
            if (found && arguments[0] is UnityEngine.Object value && value != null)
                name = value.name;
            string text = $"{name} ({UnityEditor.ObjectNames.NicifyVariableName(option.DataType.Name)})";
            return ObjectFieldCharacterWidth * text.Length;
        }

        private static bool HasValueField(IPort port)
        {
            Type type = port.DataType;
            return type != null && (type.IsPrimitive || type == typeof(Vector2) || type == typeof(Vector3)
                                    || type == typeof(Vector4) || type == typeof(Color) || type == typeof(Quaternion));
        }

        private readonly struct Wire
        {
            public readonly int From, FromPort, To, ToPort;

            public Wire(int from, int fromPort, int to, int toPort)
            {
                From = from;
                FromPort = fromPort;
                To = to;
                ToPort = toPort;
            }
        }

        private sealed class Model
        {
            public readonly List<INode> Nodes = new();
            public readonly List<Vector2> Sizes = new();
            public readonly List<Rect> Rects = new();
            private readonly List<Wire> _wires = new();
            private readonly List<List<int>> _preds = new();
            private readonly List<List<int>> _succs = new();
            private int[] _column;
            private int[] _band;

            public int Count => Nodes.Count;

            public static Model Build(Graph graph)
            {
                var model = new Model();
                var inputPorts = new Dictionary<IPort, (int node, int index)>();
                foreach (INode node in graph.GetNodes())
                {
                    if (node == null)
                        continue;
                    int id = model.Nodes.Count;
                    model.Nodes.Add(node);
                    model.Sizes.Add(EstimateSize(node));
                    model.Rects.Add(default);
                    model._preds.Add(new List<int>());
                    model._succs.Add(new List<int>());
                    int portIndex = 0;
                    foreach (IPort port in node.GetInputPorts())
                        inputPorts[port] = (id, portIndex++);
                }
                for (int id = 0; id < model.Count; id++)
                {
                    int portIndex = 0;
                    foreach (IPort output in model.Nodes[id].GetOutputPorts())
                    {
                        var connected = new List<IPort>();
                        output.GetConnectedPorts(connected);
                        foreach (IPort input in connected)
                        {
                            if (!inputPorts.TryGetValue(input, out (int node, int index) target))
                                continue;
                            model._wires.Add(new Wire(id, portIndex, target.node, target.index));
                            if (!model._succs[id].Contains(target.node))
                                model._succs[id].Add(target.node);
                            if (!model._preds[target.node].Contains(id))
                                model._preds[target.node].Add(id);
                        }
                        portIndex++;
                    }
                }
                return model;
            }

            public void AssignColumns()
            {
                int[] order = TopologicalOrder();
                _column = new int[Count];
                foreach (int id in order)
                {
                    if (IsSource(Nodes[id]))
                        continue;
                    foreach (int pred in _preds[id])
                        _column[id] = Math.Max(_column[id], _column[pred] + 1);
                }
                // Pull nodes without inputs (clocks, constants) next to their first consumer.
                for (int position = order.Length - 1; position >= 0; position--)
                {
                    int id = order[position];
                    if (IsSource(Nodes[id]) || _preds[id].Count > 0 || _succs[id].Count == 0)
                        continue;
                    int nearest = _succs[id].Min(succ => _column[succ]);
                    _column[id] = Math.Max(0, nearest - 1);
                }
                int last = 0;
                for (int id = 0; id < Count; id++)
                {
                    if (Nodes[id] is not ControlOutputNode)
                        last = Math.Max(last, _column[id] + 1);
                }
                for (int id = 0; id < Count; id++)
                {
                    if (Nodes[id] is ControlOutputNode)
                        _column[id] = last;
                }
                AssignBands();
            }

            public void Place()
            {
                int columns = _column.Max() + 1;
                var columnX = new float[columns];
                var columnWidth = new float[columns];
                for (int id = 0; id < Count; id++)
                    columnWidth[_column[id]] = Math.Max(columnWidth[_column[id]], Sizes[id].x);
                for (int column = 1; column < columns; column++)
                    columnX[column] = columnX[column - 1] + columnWidth[column - 1] + ColumnGap;

                float top = 0f;
                foreach (int band in _band.Distinct().OrderBy(b => b))
                {
                    List<int> members = Enumerable.Range(0, Count).Where(id => _band[id] == band).ToList();
                    PlaceBand(members, columns, columnX);
                    ResolveWireCrossings(members);
                    float bandTop = members.Min(id => Rects[id].yMin);
                    float bandBottom = float.MinValue;
                    foreach (int id in members)
                    {
                        Rect rect = Rects[id];
                        rect.y += top - bandTop;
                        Rects[id] = rect;
                        bandBottom = Math.Max(bandBottom, rect.yMax);
                    }
                    top = bandBottom + BandGap;
                }
            }

            public List<string> Problems()
            {
                var problems = new List<string>();
                for (int a = 0; a < Count; a++)
                {
                    Rect grown = Grow(Rects[a], NodeGap * 0.5f);
                    for (int b = a + 1; b < Count; b++)
                    {
                        if (grown.Overlaps(Grow(Rects[b], NodeGap * 0.5f)))
                            problems.Add($"'{Title(a)}' and '{Title(b)}' are closer than {NodeGap} units.");
                    }
                }
                foreach (Wire wire in _wires)
                {
                    if (Rects[wire.To].xMin < Rects[wire.From].xMax)
                        problems.Add($"Wire '{Title(wire.From)}' → '{Title(wire.To)}' runs right to left.");
                    int blocker = FirstBlocker(wire);
                    if (blocker >= 0)
                        problems.Add($"Wire '{Title(wire.From)}' → '{Title(wire.To)}' runs behind '{Title(blocker)}'.");
                }
                return problems;
            }

            private void PlaceBand(List<int> members, int columns, float[] columnX)
            {
                var desired = new Dictionary<int, float>();
                for (int column = 0; column < columns; column++)
                {
                    List<int> inColumn = members.Where(id => _column[id] == column).ToList();
                    foreach (int id in inColumn)
                    {
                        List<int> placedPreds = _preds[id].Where(pred => _column[pred] < column).ToList();
                        desired[id] = placedPreds.Count == 0
                            ? float.NegativeInfinity
                            : placedPreds.Average(pred => WireTargetY(pred, id));
                    }
                    // Stable sort: by the predecessors' height, then creation order.
                    inColumn = inColumn.OrderBy(id => desired[id]).ThenBy(id => id).ToList();
                    float next = 0f;
                    foreach (int id in inColumn)
                    {
                        float y = float.IsNegativeInfinity(desired[id])
                            ? next
                            : Math.Max(next, desired[id] - FirstInputAnchor(id));
                        Rects[id] = new Rect(columnX[column], y, Sizes[id].x, Sizes[id].y);
                        next = y + Sizes[id].y + NodeGap;
                    }
                }
            }

            /// <summary>Pushes nodes down until no wire passes behind them.</summary>
            private void ResolveWireCrossings(List<int> members)
            {
                var memberSet = new HashSet<int>(members);
                for (int iteration = 0; iteration < MaxFixIterations; iteration++)
                {
                    bool moved = false;
                    foreach (Wire wire in _wires)
                    {
                        if (!memberSet.Contains(wire.From))
                            continue;
                        // Only this band: the bands placed before it are already at their final height,
                        // which this band, still at its local height, can overlap by coincidence.
                        int blocker = FirstBlocker(wire, memberSet);
                        if (blocker < 0)
                            continue;
                        float wireBottom = WireBottomWithin(wire, Rects[blocker]);
                        float shift = wireBottom + NodeGap - Rects[blocker].yMin;
                        float from = Rects[blocker].yMin;
                        int column = _column[blocker];
                        foreach (int id in members)
                        {
                            if (_column[id] != column || Rects[id].yMin < from)
                                continue;
                            Rect rect = Rects[id];
                            rect.y += shift;
                            Rects[id] = rect;
                        }
                        moved = true;
                        break;
                    }
                    if (!moved)
                        return;
                }
            }

            private float WireTargetY(int from, int to)
            {
                foreach (Wire wire in _wires)
                {
                    if (wire.From == from && wire.To == to)
                        return Rects[from].y + PortAnchor(Nodes[from], Sizes[from], true, wire.FromPort).y;
                }
                return Rects[from].center.y;
            }

            private float FirstInputAnchor(int id)
            {
                int port = int.MaxValue;
                foreach (Wire wire in _wires)
                {
                    if (wire.To == id && _column[wire.From] < _column[id])
                        port = Math.Min(port, wire.ToPort);
                }
                return PortAnchor(Nodes[id], Sizes[id], false, port == int.MaxValue ? 0 : port).y;
            }

            private const int Samples = 24;

            private Vector2 WirePoint(Wire wire, float t)
            {
                Vector2 start = Rects[wire.From].position + PortAnchor(Nodes[wire.From], Sizes[wire.From], true, wire.FromPort);
                Vector2 end = Rects[wire.To].position + PortAnchor(Nodes[wire.To], Sizes[wire.To], false, wire.ToPort);
                float handle = Math.Max(Math.Abs(end.x - start.x) * 0.5f, 20f);
                Vector2 c1 = start + new Vector2(handle, 0f);
                Vector2 c2 = end - new Vector2(handle, 0f);
                float u = 1f - t;
                return u * u * u * start + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * end;
            }

            /// <summary>The first node a wire passes behind, among <paramref name="among"/> or among all nodes.</summary>
            private int FirstBlocker(Wire wire, HashSet<int> among = null)
            {
                for (int sample = 1; sample < Samples; sample++)
                {
                    Vector2 point = WirePoint(wire, sample / (float)Samples);
                    for (int id = 0; id < Count; id++)
                    {
                        if (id != wire.From && id != wire.To && (among == null || among.Contains(id)) && Rects[id].Contains(point))
                            return id;
                    }
                }
                return -1;
            }

            private float WireBottomWithin(Wire wire, Rect rect)
            {
                float bottom = rect.yMin;
                for (int sample = 0; sample <= Samples * 4; sample++)
                {
                    Vector2 point = WirePoint(wire, sample / (Samples * 4f));
                    if (point.x >= rect.xMin && point.x <= rect.xMax)
                        bottom = Math.Max(bottom, point.y);
                }
                return bottom;
            }

            private int[] TopologicalOrder()
            {
                var indegree = new int[Count];
                for (int id = 0; id < Count; id++)
                    indegree[id] = _preds[id].Count;
                var ready = new SortedSet<int>(Enumerable.Range(0, Count).Where(id => indegree[id] == 0));
                var order = new List<int>(Count);
                while (ready.Count > 0)
                {
                    int id = ready.Min;
                    ready.Remove(id);
                    order.Add(id);
                    foreach (int succ in _succs[id])
                    {
                        if (--indegree[succ] == 0)
                            ready.Add(succ);
                    }
                }
                // Cycles are rejected by the compiler; place any leftovers last so layout still terminates.
                for (int id = 0; id < Count; id++)
                {
                    if (!order.Contains(id))
                        order.Add(id);
                }
                return order.ToArray();
            }

            private void AssignBands()
            {
                var parent = Enumerable.Range(0, Count).ToArray();
                int Find(int x)
                {
                    while (parent[x] != x)
                        x = parent[x] = parent[parent[x]];
                    return x;
                }
                foreach (Wire wire in _wires)
                {
                    int a = Find(wire.From), b = Find(wire.To);
                    if (a != b)
                        parent[Math.Max(a, b)] = Math.Min(a, b);
                }
                _band = new int[Count];
                for (int id = 0; id < Count; id++)
                    _band[id] = Find(id);
            }

            private string Title(int id)
            {
                INode node = Nodes[id];
                string title = node is ControlInputNode input ? $"Input {input.SignalName}"
                    : node is ControlOutputNode output ? $"Output {output.SignalName}"
                    : node.GetType().Name.Replace("Node", string.Empty);
                return $"{title} #{id}";
            }

            /// <summary>Inputs and source nodes stay in the first column.</summary>
            private static bool IsSource(INode node) => node is ControlInputNode or ControlSourceNode;

            private static Rect Grow(Rect rect, float amount) =>
                new(rect.x - amount, rect.y - amount, rect.width + amount * 2f, rect.height + amount * 2f);
        }
    }
}
