using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// The lane nodes. None is an opcode: each disappears when the builder
    /// lowers the graph, or becomes existing operations.
    /// </summary>
    public enum ControlLaneOp : byte
    {
        /// <summary>Several single wires into one wire of lanes (In 0 .. In N−1 → Out). Wiring only.</summary>
        Pack = 0,
        /// <summary>One wire of lanes into single wires (In → Out 0 .. Out N−1). Wiring only.</summary>
        Unpack = 1,
        /// <summary>One lane of a wire (In → Out), the lane at <c>values[0]</c>. Wiring only.</summary>
        Pick = 2,
        /// <summary>A float per lane, <c>values[k]</c> (→ Out). Becomes the default of the inputs it feeds.</summary>
        Numbers = 3,
        /// <summary>All lanes into one value (In → Out); <c>values[0]</c> is a <see cref="ControlLaneReduce"/>.</summary>
        Reduce = 4,
        /// <summary>Switch N with its outputs on one wire (In, Index → Out); <c>values</c> are Switch N's parameters.</summary>
        Switch = 5,
        /// <summary>Select N with its inputs on one wire (In, Index → Out).</summary>
        Select = 6,
        /// <summary>The events of every lane on one wire (In → Out).</summary>
        Merge = 7,
        /// <summary>Dispatch with its outputs on one wire (In → Out); <c>values</c> are Dispatch's parameters.</summary>
        Dispatch = 8
    }

    public enum ControlLaneReduce : byte
    {
        Sum = 0,
        Mean = 1,
        Min = 2,
        Max = 3
    }

    public sealed partial class ControlGraphBuilder
    {
        /// <summary>
        /// One input node whose wire carries <paramref name="names"/>.Length
        /// lanes: lane k reads the graph input <c>names[k]</c>.
        /// <paramref name="keys"/> names the lanes (null: 0 .. N−1).
        /// </summary>
        public int AddInputLanes(string[] names, string[] keys, ControlSignalKind kind, int valueType,
            ControlCombine combine = ControlCombine.Blend, string label = null, object context = null)
        {
            names ??= Array.Empty<string>();
            string first = names.Length > 0 ? names[0] : null;
            _nodes.Add(new Node
            {
                Kind = NodeKind.Input,
                Name = first,
                Names = names,
                Keys = keys,
                SignalKind = kind,
                ValueType = valueType,
                Combine = combine,
                Label = label ?? $"Input '{first}'",
                Context = context
            });
            return _nodes.Count - 1;
        }

        /// <summary>
        /// One output node that publishes every lane of its wire. Lane k is
        /// published as <paramref name="name"/> with <c>{i}</c> replaced by
        /// its key: <paramref name="keys"/>[k] when given, otherwise the key
        /// the wire carries.
        /// </summary>
        public int AddOutputLanes(string name, string[] keys, ControlSignalKind kind, int valueType,
            string label = null, object context = null)
        {
            _nodes.Add(new Node
            {
                Kind = NodeKind.Output,
                Name = name,
                Keys = keys,
                LanedOutput = true,
                SignalKind = kind,
                ValueType = valueType,
                Label = label ?? $"Output '{name}'",
                Context = context
            });
            return _nodes.Count - 1;
        }

        /// <summary>
        /// A lane node (<see cref="ControlLaneOp"/>). <paramref name="count"/>
        /// is the lane count of Pack, Unpack, Switch and Dispatch; Numbers
        /// takes it from <paramref name="values"/>; the others read it from
        /// their wire. <paramref name="keys"/> names the lanes a node makes
        /// (null: 0 .. N−1).
        /// </summary>
        public int AddLaneNode(ControlLaneOp op, ControlSignalKind kind, int valueType, int count,
            string[] keys, float[] values, string label = null, object context = null)
        {
            _nodes.Add(new Node
            {
                Kind = NodeKind.Lane,
                LaneOp = op,
                SignalKind = kind,
                ValueType = valueType,
                Count = count,
                Keys = keys,
                Values = values ?? Array.Empty<float>(),
                Label = label ?? op.ToString(),
                Context = context
            });
            return _nodes.Count - 1;
        }

        private bool HasLanes()
        {
            foreach (Node node in _nodes)
            {
                if (node.Kind == NodeKind.Lane
                    || (node.Kind == NodeKind.Input && node.Names != null)
                    || (node.Kind == NodeKind.Output && node.LanedOutput))
                    return true;
            }
            return false;
        }

        // ---- Lane node ports ----------------------------------------------------

        private static int LaneInputCount(Node node) => node.LaneOp switch
        {
            ControlLaneOp.Pack => Math.Max(0, node.Count),
            ControlLaneOp.Numbers => 0,
            ControlLaneOp.Switch or ControlLaneOp.Select => 2,
            _ => 1
        };

        private static int LaneOutputCount(Node node) =>
            node.LaneOp == ControlLaneOp.Unpack ? Math.Max(0, node.Count) : 1;

        private static string LaneInputName(Node node, int port) => node.LaneOp switch
        {
            ControlLaneOp.Pack => "In " + port.ToString(CultureInfo.InvariantCulture),
            ControlLaneOp.Switch or ControlLaneOp.Select => port == 0 ? "In" : "Index",
            _ => "In"
        };

        private static string LaneOutputName(Node node, int port) =>
            node.LaneOp == ControlLaneOp.Unpack ? "Out " + port.ToString(CultureInfo.InvariantCulture) : "Out";

        private static int LanePortIndex(Node node, string name, bool input)
        {
            int count = input ? LaneInputCount(node) : LaneOutputCount(node);
            for (int port = 0; port < count; port++)
            {
                if ((input ? LaneInputName(node, port) : LaneOutputName(node, port)) == name)
                    return port;
            }
            throw new ArgumentException($"{node.Label} has no {(input ? "input" : "output")} '{name}'.");
        }

        private static void LaneInputSpec(Node node, int port, out ControlSignalKind kind, out int valueType)
        {
            bool index = (node.LaneOp == ControlLaneOp.Switch || node.LaneOp == ControlLaneOp.Select) && port == 1;
            kind = index ? ControlSignalKind.Continuous : node.SignalKind;
            valueType = index ? ControlValueType.Float : node.ValueType;
        }

        private static void LaneOutputSpec(Node node, out ControlSignalKind kind, out int valueType)
        {
            bool numbers = node.LaneOp == ControlLaneOp.Numbers;
            kind = numbers ? ControlSignalKind.Continuous : node.SignalKind;
            valueType = numbers ? ControlValueType.Float : node.ValueType;
        }

        private ControlGraphBuildResult BuildWithLanes() => new LaneExpansion(this).Run();

        /// <summary>
        /// Infers the lanes of every wire, checks them, then lowers the graph
        /// into a second builder that holds only what a graph without lanes
        /// holds, and builds that. Errors of the lowered graph are mapped back
        /// to the nodes as added, once per node.
        /// </summary>
        private sealed class LaneExpansion
        {
            private readonly struct LaneRef
            {
                public readonly int Node;
                public readonly int Port;
                public readonly bool IsConstant;
                public readonly float Value;
                public readonly int Origin;
                public readonly int Lane;

                private LaneRef(int node, int port, bool isConstant, float value, int origin, int lane)
                {
                    Node = node;
                    Port = port;
                    IsConstant = isConstant;
                    Value = value;
                    Origin = origin;
                    Lane = lane;
                }

                public static LaneRef None => new(-1, 0, false, 0f, -1, 0);
                public static LaneRef At(int node, int port) => new(node, port, false, 0f, -1, 0);
                public static LaneRef Constant(float value, int origin, int lane) => new(-1, 0, true, value, origin, lane);
                public bool IsNone => Node < 0 && !IsConstant;
            }

            private const int MaximumWiringDepth = 512;

            private readonly ControlGraphBuilder _builder;
            private readonly List<Node> _nodes;
            private readonly List<Connection> _connections;
            private readonly List<ControlGraphError> _errors = new();
            private readonly ControlOpSignature[] _signatures;
            private readonly int[][] _incoming; // first connection per input port, -1 if none
            private readonly bool[] _validConnection;
            private readonly int[] _lanes;
            private readonly string[][] _keys;
            private readonly Dictionary<int, string[]> _ranges = new();
            private readonly HashSet<long> _attempted = new();

            private bool Attempted(int index, int port) => _attempted.Contains(((long)index << 32) | (uint)port);
            private readonly string[][] _outputNames;
            private readonly int[][] _outputLanes;

            // Lowering.
            private ControlGraphBuilder _lowered;
            private int[][] _copies;
            private int[] _single;
            private int[][] _chain;
            private readonly Dictionary<long, int> _constants = new();
            private int _depth;

            public LaneExpansion(ControlGraphBuilder builder)
            {
                _builder = builder;
                _nodes = builder._nodes;
                _connections = builder._connections;
                int count = _nodes.Count;
                _signatures = new ControlOpSignature[count];
                _incoming = new int[count][];
                _lanes = new int[count];
                _keys = new string[count][];
                _outputNames = new string[count][];
                _outputLanes = new int[count][];
                _validConnection = new bool[_connections.Count];
                for (int index = 0; index < count; index++)
                {
                    Node node = _nodes[index];
                    _lanes[index] = 1;
                    if (node.Kind == NodeKind.Operation)
                        _signatures[index] = PortSignature(node);
                    _incoming[index] = new int[InputCount(index)];
                    Array.Fill(_incoming[index], -1);
                }
            }

            private int InputCount(int index)
            {
                Node node = _nodes[index];
                return node.Kind switch
                {
                    NodeKind.Output => 1,
                    NodeKind.Operation => _signatures[index]?.Inputs.Count ?? 0,
                    NodeKind.Lane => LaneInputCount(node),
                    _ => 0
                };
            }

            private int OutputCount(int index)
            {
                Node node = _nodes[index];
                return node.Kind switch
                {
                    NodeKind.Input => 1,
                    NodeKind.Operation => _signatures[index]?.Outputs.Count ?? 0,
                    NodeKind.Lane => LaneOutputCount(node),
                    _ => 0
                };
            }

            private string InputName(int index, int port)
            {
                Node node = _nodes[index];
                return node.Kind switch
                {
                    NodeKind.Operation => _signatures[index]?.Inputs[port].Name ?? port.ToString(CultureInfo.InvariantCulture),
                    NodeKind.Lane => LaneInputName(node, port),
                    _ => "Value"
                };
            }

            private bool TryOutputSpec(int index, int port, out ControlSignalKind kind, out int valueType)
            {
                Node node = _nodes[index];
                kind = node.SignalKind;
                valueType = node.ValueType;
                switch (node.Kind)
                {
                    case NodeKind.Input:
                        return port == 0;
                    case NodeKind.Lane:
                        LaneOutputSpec(node, out kind, out valueType);
                        return port < LaneOutputCount(node);
                    case NodeKind.Operation:
                        ControlOpSignature signature = _signatures[index];
                        if (signature == null || (uint)port >= (uint)signature.Outputs.Count)
                            return false;
                        kind = signature.Outputs[port].Kind;
                        valueType = signature.Outputs[port].ValueType;
                        return true;
                }
                return false;
            }

            private bool TryInputSpec(int index, int port, out ControlSignalKind kind, out int valueType)
            {
                Node node = _nodes[index];
                kind = node.SignalKind;
                valueType = node.ValueType;
                switch (node.Kind)
                {
                    case NodeKind.Output:
                        return port == 0;
                    case NodeKind.Lane:
                        LaneInputSpec(node, port, out kind, out valueType);
                        return port < LaneInputCount(node);
                    case NodeKind.Operation:
                        ControlOpSignature signature = _signatures[index];
                        if (signature == null || (uint)port >= (uint)signature.Inputs.Count)
                            return false;
                        kind = signature.Inputs[port].Kind;
                        valueType = signature.Inputs[port].ValueType;
                        return true;
                }
                return false;
            }

            private void Report(int node, int port, bool isOutput, string message) =>
                _errors.Add(new ControlGraphError(node, port, isOutput, message, node >= 0 ? _nodes[node].Context : null));

            // ---- Run -------------------------------------------------------------

            public ControlGraphBuildResult Run()
            {
                if (_builder.EventCapacity < 1 || _builder.EventCapacity > CompiledControlGraph.MaximumEventCapacity)
                    _errors.Add(new ControlGraphError(-1, -1, false,
                        $"Event capacity must be 1..{CompiledControlGraph.MaximumEventCapacity}; got {_builder.EventCapacity}.", null));
                ResolveConnections();
                Infer();
                for (int index = 0; index < _nodes.Count; index++)
                    Check(index);

                (int[][] counts, string[][][] keys) = LaneInfo();
                if (_errors.Count > 0)
                    return new ControlGraphBuildResult(null, _errors, counts, keys);

                Lower();
                ControlGraphBuildResult lowered = _lowered.BuildCore();
                return new ControlGraphBuildResult(lowered.Data, MapErrors(lowered.Errors), counts, keys);
            }

            private void ResolveConnections()
            {
                for (int index = 0; index < _connections.Count; index++)
                {
                    Connection connection = _connections[index];
                    if ((uint)connection.FromNode >= (uint)_nodes.Count || (uint)connection.ToNode >= (uint)_nodes.Count)
                    {
                        _errors.Add(new ControlGraphError(-1, -1, false, "A connection refers to a missing node.", null));
                        continue;
                    }
                    Node from = _nodes[connection.FromNode];
                    Node to = _nodes[connection.ToNode];
                    if (from.Kind == NodeKind.Output || to.Kind == NodeKind.Input)
                    {
                        Report(connection.ToNode, -1, false, "A connection has the wrong direction.");
                        continue;
                    }
                    if ((uint)connection.FromPort >= (uint)OutputCount(connection.FromNode))
                    {
                        // An operation whose signature fails is reported by the lowered build.
                        if (from.Kind != NodeKind.Operation || _signatures[connection.FromNode] != null)
                            Report(connection.FromNode, connection.FromPort, true,
                                $"{from.Label}: output port {connection.FromPort} does not exist.");
                        continue;
                    }
                    if ((uint)connection.ToPort >= (uint)InputCount(connection.ToNode))
                    {
                        if (to.Kind != NodeKind.Operation || _signatures[connection.ToNode] != null)
                            Report(connection.ToNode, connection.ToPort, false,
                                $"{to.Label}: input port {connection.ToPort} does not exist.");
                        continue;
                    }
                    // A connection that fails a check below still counts as made: no "must be connected" error on top.
                    _attempted.Add(((long)connection.ToNode << 32) | (uint)connection.ToPort);
                    // Types are checked here where a lane node is at either end; the lowered build checks the rest.
                    if ((from.Kind == NodeKind.Lane || to.Kind == NodeKind.Lane)
                        && TryOutputSpec(connection.FromNode, connection.FromPort, out ControlSignalKind fromKind, out int fromType)
                        && TryInputSpec(connection.ToNode, connection.ToPort, out ControlSignalKind toKind, out int toType)
                        && (fromKind != toKind || fromType != toType))
                    {
                        Report(connection.ToNode, connection.ToPort, false,
                            $"{to.Label}: expects {toKind} {ControlValueTypes.NameOf(toType)} but is connected to " +
                            $"{fromKind} {ControlValueTypes.NameOf(fromType)} from {from.Label}.");
                        continue;
                    }
                    _validConnection[index] = true;
                    if (_incoming[connection.ToNode][connection.ToPort] < 0)
                        _incoming[connection.ToNode][connection.ToPort] = index;
                }
            }

            // ---- Inference ---------------------------------------------------------

            private (int Count, string[] Keys) Out(int index, int port)
            {
                Node node = _nodes[index];
                switch (node.Kind)
                {
                    case NodeKind.Input:
                        {
                            int count = node.Names?.Length ?? 1;
                            if (count < 1)
                                return (1, null);
                            // Lanes asked for (AddInputLanes) are keyed 0 .. N−1 by default, even a single one.
                            return (count, node.Keys ?? (node.Names != null ? RangeOf(index, count) : null));
                        }
                    case NodeKind.Operation:
                        return (_lanes[index], _keys[index]);
                    case NodeKind.Lane:
                        switch (node.LaneOp)
                        {
                            case ControlLaneOp.Pack:
                            case ControlLaneOp.Switch:
                            case ControlLaneOp.Dispatch:
                                {
                                    int count = Math.Max(1, node.Count);
                                    return (count, node.Keys ?? RangeOf(index, count));
                                }
                            case ControlLaneOp.Numbers:
                                {
                                    int count = Math.Max(1, node.Values.Length);
                                    return (count, node.Keys ?? RangeOf(index, count));
                                }
                            default:
                                return (1, null);
                        }
                }
                return (1, null);
            }

            /// <summary>The keys 0 .. N−1 of a node, made once so that inference sees the same array each time.</summary>
            private string[] RangeOf(int index, int count)
            {
                if (!_ranges.TryGetValue(index, out string[] keys) || keys.Length != count)
                {
                    keys = ControlLaneSet.Range(count);
                    _ranges[index] = keys;
                }
                return keys;
            }

            /// <summary>The lanes arriving at an input port: 1 when nothing is connected.</summary>
            private (int Count, string[] Keys) In(int index, int port)
            {
                int connection = (uint)port < (uint)_incoming[index].Length ? _incoming[index][port] : -1;
                if (connection < 0)
                    return (1, null);
                Connection c = _connections[connection];
                return Out(c.FromNode, c.FromPort);
            }

            /// <summary>
            /// An operation runs as many lanes as the most its connected inputs
            /// carry, with the keys of the first of them in port order. Worked
            /// out to a fixed point, so that the result does not depend on the
            /// order of the nodes and a cycle still settles (counts only grow,
            /// and are bounded); the cycle is reported by the lowered build.
            /// </summary>
            private void Infer()
            {
                bool changed = true;
                for (int pass = 0; changed && pass <= _nodes.Count + 1; pass++)
                {
                    changed = false;
                    for (int index = 0; index < _nodes.Count; index++)
                    {
                        if (_nodes[index].Kind != NodeKind.Operation)
                            continue;
                        int[] incoming = _incoming[index];
                        int best = 1;
                        for (int port = 0; port < incoming.Length; port++)
                        {
                            if (incoming[port] >= 0)
                                best = Math.Max(best, In(index, port).Count);
                        }
                        string[] keys = null;
                        for (int port = 0; port < incoming.Length; port++)
                        {
                            if (incoming[port] < 0)
                                continue;
                            (int count, string[] portKeys) = In(index, port);
                            if (count == best)
                            {
                                keys = portKeys;
                                break;
                            }
                        }
                        if (best != _lanes[index] || !ReferenceEquals(keys, _keys[index]))
                        {
                            _lanes[index] = best;
                            _keys[index] = keys;
                            changed = true;
                        }
                    }
                }
            }

            // ---- Checks ------------------------------------------------------------

            private void Check(int index)
            {
                Node node = _nodes[index];
                switch (node.Kind)
                {
                    case NodeKind.Input:
                        if (node.Names != null)
                        {
                            if (node.Names.Length > ControlLaneSet.MaximumLanes)
                                Report(index, -1, false,
                                    $"{node.Label}: {node.Names.Length} lanes; a wire carries at most {ControlLaneSet.MaximumLanes}.");
                            if (node.Keys != null && node.Keys.Length != node.Names.Length)
                                Report(index, -1, false, $"{node.Label}: {node.Keys.Length} keys for {node.Names.Length} names.");
                        }
                        break;
                    case NodeKind.Operation:
                        CheckOperation(index);
                        break;
                    case NodeKind.Output:
                        PlanOutput(index);
                        break;
                    case NodeKind.Lane:
                        CheckLaneNode(index);
                        break;
                }
            }

            private void CheckOperation(int index)
            {
                Node node = _nodes[index];
                int run = _lanes[index];
                if (run <= 1)
                    return;
                int[] incoming = _incoming[index];
                string from = null;
                for (int port = 0; port < incoming.Length && from == null; port++)
                {
                    if (incoming[port] >= 0 && In(index, port).Count == run)
                        from = InputName(index, port);
                }
                for (int port = 0; port < incoming.Length; port++)
                {
                    if (incoming[port] < 0)
                        continue;
                    int count = In(index, port).Count;
                    if (count != 1 && count != run)
                        Report(index, port, false,
                            $"{node.Label}: input '{InputName(index, port)}' carries {count} lanes, but the node runs {run} (from '{from}').");
                }
            }

            private void PlanOutput(int index)
            {
                Node node = _nodes[index];
                (int count, string[] wireKeys) = In(index, 0);
                if (!node.LanedOutput)
                {
                    if (count > 1)
                        Report(index, 0, false,
                            $"Output '{node.Name}' receives {count} lanes. Put {{i}} in its name, or reduce the lanes to one.");
                    _outputNames[index] = new[] { node.Name };
                    _outputLanes[index] = new[] { 0 };
                    return;
                }
                if (!ControlLaneSet.HasPlaceholder(node.Name))
                {
                    Report(index, -1, false,
                        $"Output '{node.Name}': it has lanes of its own but no {{i}} in its name. Put {{i}} where each lane's key goes.");
                    return;
                }
                string[] keys = node.Keys ?? wireKeys;
                if (keys == null && _incoming[index][0] < 0)
                {
                    // A connection that failed its own check has been reported already.
                    if (!Attempted(index, 0))
                        Report(index, 0, false, $"Output '{node.Name}' is not connected.");
                    return;
                }
                if (keys == null)
                {
                    Report(index, 0, false,
                        $"Output '{node.Name}' has {{i}} in its name, but its wire carries one lane with no key. Feed it lanes, or give it lanes of its own.");
                    return;
                }
                if (keys.Length > ControlLaneSet.MaximumLanes)
                {
                    Report(index, -1, false, $"Output '{node.Name}': {keys.Length} lanes; a wire carries at most {ControlLaneSet.MaximumLanes}.");
                    return;
                }
                if (node.Keys != null && count > 1 && count != node.Keys.Length)
                {
                    Report(index, 0, false,
                        $"Output '{node.Name}' has {node.Keys.Length} keys of its own, but its wire carries {count} lanes. " +
                        "Give it as many keys as lanes, or feed it one lane.");
                    return;
                }
                var names = new string[keys.Length];
                var lanes = new int[keys.Length];
                for (int lane = 0; lane < keys.Length; lane++)
                {
                    if (!ControlLaneSet.TryFormat(node.Name, keys[lane], out names[lane], out string error))
                    {
                        Report(index, -1, false, $"Output {error}");
                        return;
                    }
                    lanes[lane] = count == 1 ? 0 : lane;
                }
                _outputNames[index] = names;
                _outputLanes[index] = lanes;
            }

            private void CheckLaneNode(int index)
            {
                Node node = _nodes[index];
                string label = node.Label;
                bool connected = _incoming[index].Length > 0 && _incoming[index][0] >= 0;
                int arriving = In(index, 0).Count;

                bool continuousOnly = node.LaneOp is ControlLaneOp.Reduce or ControlLaneOp.Switch or ControlLaneOp.Select;
                bool eventOnly = node.LaneOp is ControlLaneOp.Merge or ControlLaneOp.Dispatch;
                if (!ControlValueTypes.TryGet(node.ValueType, out ControlValueTypeInfo info))
                {
                    Report(index, -1, false, $"{label}: unknown value type {node.ValueType}.");
                    return;
                }
                if (continuousOnly && node.SignalKind != ControlSignalKind.Continuous)
                    Report(index, -1, false, $"{label}: works on continuous signals only.");
                if (eventOnly && node.SignalKind != ControlSignalKind.Event)
                    Report(index, -1, false, $"{label}: works on events only.");
                if (node.LaneOp == ControlLaneOp.Reduce && !info.Arithmetic)
                    Report(index, -1, false, $"{label}: cannot add or compare {ControlValueTypes.NameOf(node.ValueType)} values.");

                int expectedKeys = -1;
                switch (node.LaneOp)
                {
                    case ControlLaneOp.Pack:
                        if (node.Count < 1 || node.Count > ControlLaneSet.MaximumLanes)
                            Report(index, -1, false, $"{label}: the count must be 1..{ControlLaneSet.MaximumLanes}; got {node.Count}.");
                        for (int port = 0; port < _incoming[index].Length; port++)
                        {
                            int count = In(index, port).Count;
                            if (_incoming[index][port] >= 0 && count != 1)
                                Report(index, port, false,
                                    $"{label}: input '{LaneInputName(node, port)}' carries {count} lanes; it takes one lane per input.");
                        }
                        expectedKeys = node.Count;
                        break;
                    case ControlLaneOp.Unpack:
                        if (node.Count < 1 || node.Count > ControlLaneSet.MaximumLanes)
                            Report(index, -1, false, $"{label}: the count must be 1..{ControlLaneSet.MaximumLanes}; got {node.Count}.");
                        else if (connected && arriving != node.Count)
                            Report(index, 0, false, $"{label}: expects {node.Count} lanes but receives {arriving}.");
                        break;
                    case ControlLaneOp.Pick:
                        {
                            int pick = PickIndex(node);
                            if (pick < 0 || (connected && pick >= arriving))
                                Report(index, 0, false, $"{label}: lane {pick} is outside the {arriving} lanes of its wire.");
                            break;
                        }
                    case ControlLaneOp.Numbers:
                        if (node.Values.Length < 1 || node.Values.Length > ControlLaneSet.MaximumLanes)
                            Report(index, -1, false, $"{label}: needs 1..{ControlLaneSet.MaximumLanes} lanes; got {node.Values.Length}.");
                        for (int lane = 0; lane < node.Values.Length; lane++)
                        {
                            if (!float.IsFinite(node.Values[lane]))
                            {
                                Report(index, -1, false, $"{label}: the value of lane {lane} is not finite.");
                                break;
                            }
                        }
                        expectedKeys = node.Values.Length;
                        break;
                    case ControlLaneOp.Reduce:
                    case ControlLaneOp.Select:
                    case ControlLaneOp.Merge:
                        if (!connected && !Attempted(index, 0))
                            Report(index, 0, false, $"{label}: input 'In' must be connected.");
                        else if (node.LaneOp != ControlLaneOp.Reduce && arriving > ControlOpSignatures.MaximumPortCount)
                            Report(index, 0, false,
                                $"{label}: receives {arriving} lanes; it takes at most {ControlOpSignatures.MaximumPortCount}.");
                        if (node.LaneOp == ControlLaneOp.Select)
                            RequireSingle(index, 1);
                        break;
                    case ControlLaneOp.Switch:
                    case ControlLaneOp.Dispatch:
                        if (node.Count < 1 || node.Count > ControlOpSignatures.MaximumPortCount)
                            Report(index, -1, false,
                                $"{label}: the count must be 1..{ControlOpSignatures.MaximumPortCount}; got {node.Count}.");
                        RequireSingle(index, 0);
                        if (node.LaneOp == ControlLaneOp.Switch)
                            RequireSingle(index, 1);
                        expectedKeys = node.Count;
                        break;
                }
                if (node.Keys != null && expectedKeys >= 0 && node.Keys.Length != expectedKeys)
                    Report(index, -1, false, $"{label}: {node.Keys.Length} keys for {expectedKeys} lanes.");
            }

            private void RequireSingle(int index, int port)
            {
                if (port >= _incoming[index].Length || _incoming[index][port] < 0)
                    return;
                int count = In(index, port).Count;
                if (count != 1)
                    Report(index, port, false,
                        $"{_nodes[index].Label}: input '{LaneInputName(_nodes[index], port)}' carries {count} lanes; it takes one.");
            }

            private static int PickIndex(Node node) => node.Values.Length > 0 ? (int)node.Values[0] : 0;

            private (int[][], string[][][]) LaneInfo()
            {
                var counts = new int[_nodes.Count][];
                var keys = new string[_nodes.Count][][];
                for (int index = 0; index < _nodes.Count; index++)
                {
                    int outputs = OutputCount(index);
                    if (_nodes[index].Kind == NodeKind.Operation && _signatures[index] == null)
                        outputs = 1;
                    counts[index] = new int[outputs];
                    keys[index] = new string[outputs][];
                    for (int port = 0; port < outputs; port++)
                        (counts[index][port], keys[index][port]) = Out(index, port);
                }
                return (counts, keys);
            }

            // ---- Lowering ----------------------------------------------------------

            private static string KeyOf(string[] keys, int lane) =>
                keys != null && lane < keys.Length ? keys[lane] : lane.ToString(CultureInfo.InvariantCulture);

            private int Mark(int id, int origin, int lane)
            {
                Node node = _lowered._nodes[id];
                node.Origin = origin;
                node.Lane = lane;
                return id;
            }

            private void Lower()
            {
                _lowered = new ControlGraphBuilder { EventCapacity = _builder.EventCapacity };
                _copies = new int[_nodes.Count][];
                _single = new int[_nodes.Count];
                _chain = new int[_nodes.Count][];
                Array.Fill(_single, -1);

                // Nodes, in the order they were added, each node's lanes in lane order.
                for (int index = 0; index < _nodes.Count; index++)
                {
                    Node node = _nodes[index];
                    switch (node.Kind)
                    {
                        case NodeKind.Input:
                            {
                                string[] names = node.Names ?? new[] { node.Name };
                                bool laned = node.Names != null && names.Length > 1;
                                string[] keys = Out(index, 0).Keys;
                                _copies[index] = new int[names.Length];
                                for (int lane = 0; lane < names.Length; lane++)
                                {
                                    string label = laned ? $"{node.Label} [{KeyOf(keys, lane)}]" : node.Label;
                                    _copies[index][lane] = Mark(_lowered.AddInput(names[lane], node.SignalKind, node.ValueType,
                                        node.Combine, label, node.Context), index, lane);
                                }
                                break;
                            }
                        case NodeKind.Operation:
                            LowerOperation(index);
                            break;
                        case NodeKind.Output:
                            {
                                string[] names = _outputNames[index];
                                _copies[index] = new int[names.Length];
                                for (int lane = 0; lane < names.Length; lane++)
                                {
                                    string label = node.LanedOutput ? $"Output '{names[lane]}'" : node.Label;
                                    _copies[index][lane] = Mark(_lowered.AddOutput(names[lane], node.SignalKind, node.ValueType,
                                        label, node.Context), index, lane);
                                }
                                break;
                            }
                        case NodeKind.Lane:
                            LowerLaneNode(index);
                            break;
                    }
                }

                // Connections, lane by lane.
                for (int index = 0; index < _connections.Count; index++)
                {
                    if (_validConnection[index])
                        LowerConnection(_connections[index]);
                }
            }

            private void LowerOperation(int index)
            {
                Node node = _nodes[index];
                int run = _lanes[index];
                ControlOpSignature signature = _signatures[index];
                int seed = signature?.ParameterIndexOf("Seed") ?? -1;
                _copies[index] = new int[run];
                for (int lane = 0; lane < run; lane++)
                {
                    float[] parameters = node.Parameters != null ? (float[])node.Parameters.Clone() : null;
                    if (seed >= 0 && lane > 0)
                    {
                        // Random lanes must not move together.
                        parameters ??= signature.DefaultParameters();
                        if (seed < parameters.Length)
                            parameters[seed] += lane;
                    }
                    string label = run > 1 ? $"{node.Label} [{KeyOf(_keys[index], lane)}]" : node.Label;
                    int id = Mark(_lowered.AddOperation(node.Opcode, node.ValueType, node.Count, parameters, label, node.Context),
                        index, lane);
                    if (node.InputDefaults != null)
                    {
                        foreach (KeyValuePair<int, float[]> pair in node.InputDefaults)
                            _lowered.SetInputDefault(id, pair.Key, pair.Value);
                    }
                    _copies[index][lane] = id;
                }
            }

            private void LowerLaneNode(int index)
            {
                Node node = _nodes[index];
                int arriving = In(index, 0).Count;
                switch (node.LaneOp)
                {
                    case ControlLaneOp.Reduce:
                        {
                            if (arriving <= 1)
                                return;
                            var mode = (ControlLaneReduce)(node.Values.Length > 0 ? (int)node.Values[0] : 0);
                            ControlOpcode opcode = mode switch
                            {
                                ControlLaneReduce.Min => ControlOpcode.Min,
                                ControlLaneReduce.Max => ControlOpcode.Max,
                                _ => ControlOpcode.Add
                            };
                            var chain = new int[arriving - 1];
                            for (int step = 0; step < chain.Length; step++)
                            {
                                chain[step] = Mark(_lowered.AddOperation(opcode, node.ValueType, 0, null,
                                    $"{node.Label} [{step + 1}]", node.Context), index, 0);
                                if (step > 0)
                                    _lowered.Connect(chain[step - 1], 0, chain[step], 0);
                            }
                            _chain[index] = chain;
                            int last = chain[chain.Length - 1];
                            if (mode == ControlLaneReduce.Mean)
                            {
                                int scale = Mark(_lowered.AddOperation(ControlOpcode.Scale, node.ValueType, 0, null,
                                    $"{node.Label} [mean]", node.Context), index, 0);
                                _lowered.Connect(last, 0, scale, 0);
                                _lowered.SetInputDefault(scale, 1, new[] { 1f / arriving });
                                last = scale;
                            }
                            _single[index] = last;
                            break;
                        }
                    case ControlLaneOp.Switch:
                        _single[index] = Mark(_lowered.AddOperation(ControlOpcode.SwitchN, node.ValueType, node.Count,
                            Parameters(node), node.Label, node.Context), index, 0);
                        CopyIndexDefault(node, _single[index], 1);
                        break;
                    case ControlLaneOp.Dispatch:
                        _single[index] = Mark(_lowered.AddOperation(ControlOpcode.Dispatch, node.ValueType, node.Count,
                            Parameters(node), node.Label, node.Context), index, 0);
                        break;
                    case ControlLaneOp.Select:
                        if (arriving > 1)
                        {
                            _single[index] = Mark(_lowered.AddOperation(ControlOpcode.SelectN, node.ValueType, arriving,
                                Parameters(node), node.Label, node.Context), index, 0);
                            CopyIndexDefault(node, _single[index], arriving);
                        }
                        break;
                    case ControlLaneOp.Merge:
                        if (arriving > 1)
                            _single[index] = Mark(_lowered.AddOperation(ControlOpcode.Merge, node.ValueType, arriving,
                                Parameters(node), node.Label, node.Context), index, 0);
                        break;
                }
            }

            /// <summary>The value of an unconnected Index port (input 1 of Switch and Select) on the operation it becomes.</summary>
            private void CopyIndexDefault(Node node, int op, int port)
            {
                if (node.InputDefaults != null && node.InputDefaults.TryGetValue(1, out float[] value))
                    _lowered.SetInputDefault(op, port, value);
            }

            private static float[] Parameters(Node node) => node.Values.Length > 0 ? (float[])node.Values.Clone() : null;

            private void LowerConnection(Connection connection)
            {
                int to = connection.ToNode;
                Node target = _nodes[to];
                int arriving = Out(connection.FromNode, connection.FromPort).Count;
                LaneRef Source(int lane) => Ref(connection.FromNode, connection.FromPort, arriving == 1 ? 0 : lane);

                switch (target.Kind)
                {
                    case NodeKind.Operation:
                        for (int lane = 0; lane < _copies[to].Length; lane++)
                            Link(Source(lane), _copies[to][lane], connection.ToPort, constantAsDefault: true);
                        break;
                    case NodeKind.Output:
                        {
                            int[] lanes = _outputLanes[to];
                            for (int copy = 0; copy < _copies[to].Length; copy++)
                                Link(Source(lanes[copy]), _copies[to][copy], 0, constantAsDefault: false);
                            break;
                        }
                    case NodeKind.Lane:
                        switch (target.LaneOp)
                        {
                            case ControlLaneOp.Reduce:
                                {
                                    int[] chain = _chain[to];
                                    if (chain == null)
                                        break;
                                    for (int lane = 0; lane < arriving; lane++)
                                    {
                                        int op = lane == 0 ? chain[0] : chain[lane - 1];
                                        Link(Source(lane), op, lane == 0 ? 0 : 1, constantAsDefault: false);
                                    }
                                    break;
                                }
                            case ControlLaneOp.Switch:
                            case ControlLaneOp.Dispatch:
                                Link(Source(0), _single[to], connection.ToPort, constantAsDefault: false);
                                break;
                            case ControlLaneOp.Select:
                                if (_single[to] < 0)
                                    break;
                                if (connection.ToPort == 0)
                                {
                                    for (int lane = 0; lane < arriving; lane++)
                                        Link(Source(lane), _single[to], lane, constantAsDefault: false);
                                }
                                else
                                {
                                    Link(Source(0), _single[to], In(to, 0).Count, constantAsDefault: false);
                                }
                                break;
                            case ControlLaneOp.Merge:
                                if (_single[to] < 0)
                                    break;
                                for (int lane = 0; lane < arriving; lane++)
                                    Link(Source(lane), _single[to], lane, constantAsDefault: false);
                                break;
                        }
                        break;
                }
            }

            /// <summary>Where lane <paramref name="lane"/> of an output port comes from in the lowered graph.</summary>
            private LaneRef Ref(int index, int port, int lane)
            {
                if (++_depth > MaximumWiringDepth)
                {
                    _depth--;
                    return LaneRef.None;
                }
                try
                {
                    Node node = _nodes[index];
                    switch (node.Kind)
                    {
                        case NodeKind.Input:
                            return LaneRef.At(_copies[index][Math.Min(lane, _copies[index].Length - 1)], 0);
                        case NodeKind.Operation:
                            return LaneRef.At(_copies[index][_lanes[index] == 1 ? 0 : lane], port);
                        case NodeKind.Lane:
                            switch (node.LaneOp)
                            {
                                case ControlLaneOp.Pack:
                                    return Upstream(index, lane, 0);
                                case ControlLaneOp.Unpack:
                                    return Upstream(index, 0, port);
                                case ControlLaneOp.Pick:
                                    return Upstream(index, 0, PickIndex(node));
                                case ControlLaneOp.Numbers:
                                    return lane < node.Values.Length ? LaneRef.Constant(node.Values[lane], index, lane) : LaneRef.None;
                                case ControlLaneOp.Reduce:
                                case ControlLaneOp.Select:
                                case ControlLaneOp.Merge:
                                    return _single[index] >= 0 ? LaneRef.At(_single[index], 0) : Upstream(index, 0, 0);
                                case ControlLaneOp.Switch:
                                case ControlLaneOp.Dispatch:
                                    return LaneRef.At(_single[index], lane);
                            }
                            break;
                    }
                    return LaneRef.None;
                }
                finally
                {
                    _depth--;
                }
            }

            private LaneRef Upstream(int index, int port, int lane)
            {
                int connection = (uint)port < (uint)_incoming[index].Length ? _incoming[index][port] : -1;
                if (connection < 0)
                    return LaneRef.None;
                Connection c = _connections[connection];
                int count = Out(c.FromNode, c.FromPort).Count;
                return Ref(c.FromNode, c.FromPort, count == 1 ? 0 : lane);
            }

            private void Link(LaneRef source, int to, int port, bool constantAsDefault)
            {
                if (source.IsNone || to < 0)
                    return;
                if (!source.IsConstant)
                {
                    _lowered.Connect(source.Node, source.Port, to, port);
                    return;
                }
                if (constantAsDefault)
                {
                    // Lane Numbers into an operation: a default value, no operation.
                    _lowered.SetInputDefault(to, port, new[] { source.Value });
                    return;
                }
                long key = ((long)source.Origin << 32) | (uint)source.Lane;
                if (!_constants.TryGetValue(key, out int constant))
                {
                    Node origin = _nodes[source.Origin];
                    constant = Mark(_lowered.AddOperation(ControlOpcode.Constant, ControlValueType.Float, 0, new[] { source.Value },
                        $"{origin.Label} [{KeyOf(Out(source.Origin, 0).Keys, source.Lane)}]", origin.Context), source.Origin, source.Lane);
                    _constants.Add(key, constant);
                }
                _lowered.Connect(constant, 0, to, port);
            }

            // ---- Errors ------------------------------------------------------------

            /// <summary>
            /// Errors of the lowered graph, on the nodes as added. A node's
            /// copies make the same mistake N times: only the errors of its
            /// first lane that has any are kept.
            /// </summary>
            private List<ControlGraphError> MapErrors(IReadOnlyList<ControlGraphError> errors)
            {
                var first = new Dictionary<int, int>();
                foreach (ControlGraphError error in errors)
                {
                    if (error.Node < 0)
                        continue;
                    Node lowered = _lowered._nodes[error.Node];
                    if (!first.TryGetValue(lowered.Origin, out int lane) || lowered.Lane < lane)
                        first[lowered.Origin] = lowered.Lane;
                }
                var result = new List<ControlGraphError>();
                var graphMessages = new HashSet<string>(StringComparer.Ordinal);
                foreach (ControlGraphError error in errors)
                {
                    if (error.Node < 0)
                    {
                        if (graphMessages.Add(error.Message))
                            result.Add(error);
                        continue;
                    }
                    Node lowered = _lowered._nodes[error.Node];
                    int origin = lowered.Origin;
                    if (origin < 0 || lowered.Lane != first[origin])
                        continue;
                    result.Add(new ControlGraphError(origin, MapPort(origin, error.Port, error.IsOutputPort), error.IsOutputPort,
                        error.Message, error.Context));
                }
                return result;
            }

            private int MapPort(int origin, int port, bool isOutput)
            {
                Node node = _nodes[origin];
                if (node.Kind != NodeKind.Lane || port < 0)
                    return port;
                switch (node.LaneOp)
                {
                    case ControlLaneOp.Switch:
                        return isOutput ? 0 : port;
                    case ControlLaneOp.Select:
                        return isOutput ? 0 : port < In(origin, 0).Count ? 0 : 1;
                    case ControlLaneOp.Merge:
                    case ControlLaneOp.Dispatch:
                        return 0;
                    default:
                        return -1;
                }
            }
        }
    }
}
