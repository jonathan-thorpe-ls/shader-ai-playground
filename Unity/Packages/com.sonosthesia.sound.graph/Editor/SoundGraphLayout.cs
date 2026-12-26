// SPDX-License-Identifier: MIT
// Origin: ControlGraphLayout.cs of com.sonosthesia.signals (this project, MIT), copied since this section refers to no other; the sizes, the loops and the ends are this one's (phase 9, M8 and M9).

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Graph.Editor.Nodes;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Places a drawing's nodes from left to right, so that none covers another and no wire passes
    /// behind one, and tells where a drawing breaks that. The sizes were measured in the window.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SoundGraphLayout
    {
        /// <summary>Between columns, between the nodes of one, and between chains that do not meet.</summary>
        public const float ColumnGap = 120f, NodeGap = 40f, BandGap = 80f;

        private const float HeaderHeight = 69f, PortRowHeight = 24f, OptionsPadding = 12f, OptionRowHeight = 22f, HeightAllowance = 2f;
        private const float BaseWidth = 300f;
        /// <summary>An input or output of a part: one row, as wide as its name asks.</summary>
        private const float EndHeight = 34f, EndWidth = 80f, EndLetter = 8f;
        private const int MaxFixIterations = 200;

        /// <summary>The size a node is drawn with, about.</summary>
        public static Vector2 EstimateSize(INode node)
        {
            if (node is IVariableNode end)
                return new Vector2(EndWidth + EndLetter * (end.Variable?.Name?.Length ?? 0), EndHeight);
            int rows = Math.Max(1, Math.Max(node.InputPortCount, node.OutputPortCount));
            return new Vector2(BaseWidth, HeaderHeight + PortRowHeight * rows + OptionsHeight(node) + ViewHeight(node) + HeightAllowance);
        }

        /// <summary>Where a wire meets a port, from the node's top left corner.</summary>
        public static Vector2 PortAnchor(INode node, Vector2 size, bool output, int index) =>
            new Vector2(output ? size.x : 0f, node is IVariableNode ? size.y * 0.5f : HeaderHeight + OptionsHeight(node) + PortRowHeight * (index + 0.5f));

        /// <summary>Places every node. The same drawing gives the same places.</summary>
        public static void Apply(GtGraph graph)
        {
            Model model = Model.Build(graph);
            if (model.Count == 0)
                return;
            model.AssignColumns();
            model.Place();
            for (int index = 0; index < model.Count; index++)
                model.Nodes[index].Position = new Vector2(Snap(model.Rects[index].x), Snap(model.Rects[index].y));
        }

        private static float Snap(float value) => Mathf.Floor(value + 0.5f);

        /// <summary>What is hard to read in the places nodes have now: overlaps, wires behind nodes, wires that run back.</summary>
        public static List<string> Check(GtGraph graph)
        {
            Model model = Model.Build(graph);
            for (int index = 0; index < model.Count; index++)
                model.Rects[index] = new Rect(model.Nodes[index].Position, model.Sizes[index]);
            return model.Problems();
        }

        /// <summary>The options drawn on the node: those the Inspector alone has take no room.</summary>
        private static float OptionsHeight(INode node)
        {
            int shown = node is SoundCatalogueNode s && s.Info != null ? s.Info.options.Count(o => !SoundNodeViews.HasView(o.kind)) : 0;
            return shown > 0 ? OptionsPadding + OptionRowHeight * shown : 0f;
        }

        /// <summary>What a node's own view adds under its ports.</summary>
        private static float ViewHeight(INode node)
        {
            if (node is not SoundCatalogueNode s || s.Info == null)
                return 0f;
            float height = 0f;
            foreach (NodeOptionInfo o in s.Info.options)
            {
                if (o.kind == NodeOptionKind.Envelope)
                    height += SoundNodeViews.EnvelopeHeight + SoundNodeViews.Margins;
                else if (o.kind == NodeOptionKind.Steps && SoundNodeViews.PlaysSteps(s))
                    height += SoundNodeViews.StepsHeight + SoundNodeViews.CountHeight + SoundNodeViews.Margins;
                else if (o.kind == NodeOptionKind.Table || o.kind == NodeOptionKind.Sample)
                    height += SoundNodeViews.NameHeight + SoundNodeViews.Margins;
            }
            return height;
        }

        private readonly struct Wire
        {
            public readonly int From, FromPort, To, ToPort;
            /// <summary>It closes a loop through a Feedback, so it runs back, over what it goes round.</summary>
            public readonly bool Back;
            /// <summary>Where it leaves and arrives, from the corners of the two nodes.</summary>
            public readonly Vector2 Start, End;

            public Wire(int from, int fromPort, int to, int toPort, Vector2 start, Vector2 end, bool back = false)
            {
                Back = back;
                Start = start;
                End = end;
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

            public static Model Build(GtGraph graph)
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
                            model._wires.Add(new Wire(id, portIndex, target.node, target.index,
                                PortAnchor(model.Nodes[id], model.Sizes[id], true, portIndex), PortAnchor(model.Nodes[target.node], model.Sizes[target.node], false, target.index)));
                        }
                        portIndex++;
                    }
                }
                model.FindLoops();
                foreach (Wire wire in model._wires)
                {
                    if (wire.Back)
                        continue;
                    if (!model._succs[wire.From].Contains(wire.To))
                        model._succs[wire.From].Add(wire.To);
                    if (!model._preds[wire.To].Contains(wire.From))
                        model._preds[wire.To].Add(wire.From);
                }
                return model;
            }

            /// <summary>A wire into a Feedback runs back when what comes out of that Feedback leads to where it starts.</summary>
            private void FindLoops()
            {
                for (int index = 0; index < _wires.Count; index++)
                {
                    Wire wire = _wires[index];
                    if (Nodes[wire.To] is FeedbackNode && Leads(wire.To, wire.From))
                        _wires[index] = new Wire(wire.From, wire.FromPort, wire.To, wire.ToPort, wire.Start, wire.End, true);
                }
            }

            private bool Leads(int from, int to)
            {
                var seen = new HashSet<int>();
                var stack = new Stack<int>();
                stack.Push(from);
                while (stack.Count > 0)
                {
                    int id = stack.Pop();
                    if (id == to)
                        return true;
                    if (!seen.Add(id))
                        continue;
                    foreach (Wire wire in _wires)
                    {
                        if (wire.From == id)
                            stack.Push(wire.To);
                    }
                }
                return false;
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
                    if (!IsEnd(Nodes[id]))
                        last = Math.Max(last, _column[id] + 1);
                }
                for (int id = 0; id < Count; id++)
                {
                    if (IsEnd(Nodes[id]))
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
                    var first = members.ToDictionary(id => id, id => Rects[id]);
                    ResolveWireCrossings(members);
                    SearchWhereThatIsPoor(members, first);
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
                    if (wire.Back)
                        continue;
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
                        if (wire.Back || !memberSet.Contains(wire.From))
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

            // ---- a large graph: pushing nodes down stretches it until nobody can read it, so places are searched for

            /// <summary>How much longer than the searched places' the wires may be before those are taken.</summary>
            private const float Stretched = 1.25f;
            private const int Sweeps = 8, Passes = 24;
            private static readonly float[] Gaps = { NodeGap, 3f * NodeGap, 6f * NodeGap };
            private const float Hidden = 1000000f;

            private void SearchWhereThatIsPoor(List<int> members, Dictionary<int, Rect> first)
            {
                Wire[] wires = _wires.Where(w => !w.Back && _band[w.From] == _band[members[0]]).ToArray();
                var pushed = members.ToDictionary(id => id, id => Rects[id]);
                float pushedCost = Cost(wires, members);
                Dictionary<int, Rect> best = pushed;
                float bestCost = pushedCost / Stretched;
                // With more room between the nodes to begin with, a wire that was caught behind one finds a way.
                foreach (float gap in Gaps)
                {
                    foreach (int id in members)
                        Rects[id] = first[id];
                    Search(members, wires, gap);
                    float cost = Cost(wires, members);
                    if (cost >= bestCost)
                        continue;
                    best = members.ToDictionary(id => id, id => Rects[id]);
                    bestCost = cost;
                }
                foreach (int id in members)
                    Rects[id] = best[id];
            }

            /// <summary>How far wires go up and down, and far more for each that passes behind a node.</summary>
            private float Cost(IEnumerable<Wire> wires, List<int> among)
            {
                float cost = 0f;
                foreach (Wire wire in wires)
                {
                    cost += Climb(wire);
                    foreach (int id in among)
                    {
                        if (PassesBehind(wire, id))
                            cost += Hidden;
                    }
                }
                return cost;
            }

            private float Climb(in Wire wire) => Math.Abs(AnchorY(wire, true) - AnchorY(wire, false));

            private float AnchorY(in Wire wire, bool from) => from ? Rects[wire.From].y + wire.Start.y : Rects[wire.To].y + wire.End.y;

            private bool PassesBehind(in Wire wire, int id)
            {
                if (id == wire.From || id == wire.To || Rects[id].xMax <= Rects[wire.From].xMax || Rects[id].xMin >= Rects[wire.To].xMin)
                    return false;
                // A little more than the node, since places are rounded in the end. A wire stays between the heights of its ends.
                Rect rect = Grow(Rects[id], 6f);
                float start = AnchorY(wire, true), end = AnchorY(wire, false);
                if (rect.yMax < Math.Min(start, end) || rect.yMin > Math.Max(start, end))
                    return false;
                for (int sample = 1; sample < Samples; sample++)
                {
                    if (rect.Contains(WirePoint(wire, sample / (float)Samples)))
                        return true;
                }
                return false;
            }

            private void Search(List<int> members, Wire[] wires, float gap)
            {
                var of = members.ToDictionary(id => id, id => wires.Where(w => w.From == id || w.To == id).ToArray());
                List<List<int>> columns = members.GroupBy(id => _column[id]).OrderBy(c => c.Key).Select(c => c.ToList()).ToList();
                // Each column in the order of what its nodes are wired to, seen from the left, then from the right.
                for (int sweep = 0; sweep < Sweeps; sweep++)
                {
                    bool fromLeft = sweep % 2 == 0;
                    foreach (List<int> column in fromLeft ? columns : Enumerable.Reverse(columns))
                        Settle(column, id => Wanted(id, of[id].Where(w => fromLeft ? w.To == id : w.From == id)), gap);
                }
                foreach (List<int> column in columns)
                    Settle(column, id => Wanted(id, of[id]), gap);
                // Then each node by itself, wherever its column has room.
                for (int pass = 0; pass < Passes; pass++)
                {
                    bool moved = false;
                    foreach (List<int> column in columns)
                    {
                        foreach (int id in column)
                            moved |= Move(id, column, members, wires, of[id]);
                    }
                    if (!moved && !Part(columns, members, wires))
                        return;
                }
            }

            /// <summary>Where one node cannot get out of a wire's way for its neighbours, moves them along. False when no wire is hidden, or it does not help.</summary>
            private bool Part(List<List<int>> columns, List<int> members, Wire[] wires)
            {
                foreach (Wire wire in wires)
                {
                    foreach (List<int> column in columns)
                    {
                        foreach (int id in column)
                        {
                            if (!PassesBehind(wire, id))
                                continue;
                            float cost = Cost(wires, members), top = Rects[id].yMin, bottom = Rects[id].yMax;
                            (float from, float to) = SpanWithin(wire, Rects[id]);
                            foreach (bool down in new[] { true, false })
                            {
                                int[] along = column.Where(o => down ? Rects[o].yMin >= top : Rects[o].yMax <= bottom).ToArray();
                                float shift = down ? to + 0.5f * NodeGap - top : from - 0.5f * NodeGap - bottom;
                                foreach (int o in along)
                                    SetTop(o, Rects[o].y + shift);
                                if (Cost(wires, members) < cost - 1f)
                                    return true;
                                foreach (int o in along)
                                    SetTop(o, Rects[o].y - shift);
                            }
                        }
                    }
                }
                return false;
            }

            /// <summary>The top at which a node's wires are level, on average.</summary>
            private float Wanted(int id, IEnumerable<Wire> wires)
            {
                float sum = 0f;
                int count = 0;
                foreach (Wire wire in wires)
                {
                    sum += wire.To == id ? AnchorY(wire, true) - AnchorY(wire, false) : AnchorY(wire, false) - AnchorY(wire, true);
                    count++;
                }
                return Rects[id].y + (count > 0 ? sum / count : 0f);
            }

            /// <summary>Places a column's nodes as near as they can all be to where each wants to be, none over another.</summary>
            private void Settle(List<int> column, Func<int, float> wanted, float gap)
            {
                var wants = column.ToDictionary(id => id, wanted);
                List<int> order = column.OrderBy(id => wants[id] + 0.5f * Sizes[id].y).ThenBy(id => id).ToList();
                // Runs of nodes that touch move as one: each is where its members want it on average.
                var runs = new List<(float top, float height, int count)>();
                foreach (int id in order)
                {
                    (float top, float height, int count) run = (wants[id], Sizes[id].y + gap, 1);
                    while (runs.Count > 0 && runs[^1].top + runs[^1].height > run.top)
                    {
                        (float top, float height, int count) above = runs[^1];
                        runs.RemoveAt(runs.Count - 1);
                        run = ((above.top * above.count + (run.top - above.height) * run.count) / (above.count + run.count), above.height + run.height, above.count + run.count);
                    }
                    runs.Add(run);
                }
                int next = 0;
                foreach ((float top, float _, int count) in runs)
                {
                    float y = top;
                    for (int k = 0; k < count; k++)
                    {
                        int id = order[next++];
                        SetTop(id, y);
                        y += Sizes[id].y + gap;
                    }
                }
            }

            private void SetTop(int id, float y)
            {
                Rect rect = Rects[id];
                rect.y = y;
                Rects[id] = rect;
            }

            /// <summary>Tries the places a node could have between the others of its column and beside the wires that cross it, and takes the best.</summary>
            private bool Move(int id, List<int> column, List<int> members, Wire[] wires, Wire[] own)
            {
                float height = Sizes[id].y, was = Rects[id].y;
                Wire[] crossing = wires.Where(w => w.From != id && w.To != id && Rects[w.From].xMin < Rects[id].xMin && Rects[w.To].xMax > Rects[id].xMax).ToArray();
                var tops = new List<float> { was, Wanted(id, own) };
                foreach (Wire wire in own)
                    tops.Add(was + (wire.To == id ? 1f : -1f) * (AnchorY(wire, true) - AnchorY(wire, false)));
                foreach (int other in column)
                {
                    if (other == id)
                        continue;
                    tops.Add(Rects[other].yMin - NodeGap - height);
                    tops.Add(Rects[other].yMax + NodeGap);
                }
                foreach (Wire wire in crossing)
                {
                    (float top, float bottom) = SpanWithin(wire, Rects[id]);
                    tops.Add(top - 0.5f * NodeGap - height);
                    tops.Add(bottom + 0.5f * NodeGap);
                }
                float best = float.PositiveInfinity, at = was, now = 0f;
                for (int k = 0; k < tops.Count; k++)
                {
                    float top = tops[k];
                    if (column.Any(o => o != id && top < Rects[o].yMax + NodeGap && Rects[o].yMin < top + height + NodeGap))
                        continue;
                    SetTop(id, top);
                    float cost = Cost(own, members) + Hidden * crossing.Count(w => PassesBehind(w, id));
                    if (k == 0)
                        now = cost;
                    if (cost < best)
                        (best, at) = (cost, top);
                }
                bool better = best < now - 1f;
                SetTop(id, better ? at : was);
                return better;
            }

            private (float top, float bottom) SpanWithin(Wire wire, Rect rect)
            {
                float top = float.PositiveInfinity, bottom = float.NegativeInfinity;
                for (int sample = 0; sample <= Samples * 2; sample++)
                {
                    Vector2 point = WirePoint(wire, sample / (Samples * 2f));
                    if (point.x < rect.xMin - 20f || point.x > rect.xMax + 20f)
                        continue;
                    top = Math.Min(top, point.y);
                    bottom = Math.Max(bottom, point.y);
                }
                return float.IsInfinity(top) ? (rect.yMin, rect.yMin) : (top, bottom);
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

            private const int Samples = 48;
            private const float Level = 24f;

            /// <summary>A wire as the window draws it: a little way level out of either port, and straight between.</summary>
            private Vector2 WirePoint(in Wire wire, float t)
            {
                Vector2 start = Rects[wire.From].position + wire.Start;
                Vector2 end = Rects[wire.To].position + wire.End;
                float level = Math.Min(Level, 0.5f * Math.Abs(end.x - start.x)), x = Mathf.Lerp(start.x, end.x, t);
                return new Vector2(x, Mathf.Lerp(start.y, end.y, Mathf.InverseLerp(start.x + level, end.x - level, x)));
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
                string title = node.GetType().Name.Replace("Node", string.Empty);
                return $"{title} #{id}";
            }

            /// <summary>Where a graph starts stays in the first column.</summary>
            private static bool IsSource(INode node) => node is NoteNode or AudioInNode || Is(node, VariableKind.Input);

            private static bool IsEnd(INode node) => node is OutputNode || Is(node, VariableKind.Output);

            private static bool Is(INode node, VariableKind kind) => node is IVariableNode { Variable: not null } v && v.Variable.VariableKind == kind;

            private static Rect Grow(Rect rect, float amount) =>
                new(rect.x - amount, rect.y - amount, rect.width + amount * 2f, rect.height + amount * 2f);
        }
    }
}
