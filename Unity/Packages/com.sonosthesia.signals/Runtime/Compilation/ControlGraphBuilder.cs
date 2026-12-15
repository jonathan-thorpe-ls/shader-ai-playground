using System;
using System.Collections.Generic;

namespace Sonosthesia.Signals
{
    public readonly struct ControlGraphError
    {
        public readonly int Node;
        /// <summary>Port index on the node, or -1 for the node itself.</summary>
        public readonly int Port;
        public readonly bool IsOutputPort;
        public readonly string Message;
        public readonly object Context;

        public ControlGraphError(int node, int port, bool isOutputPort, string message, object context)
        {
            Node = node;
            Port = port;
            IsOutputPort = isOutputPort;
            Message = message;
            Context = context;
        }

        public override string ToString() => Message;
    }

    public sealed class ControlGraphBuildResult
    {
        private readonly int[][] _laneCounts;
        private readonly string[][][] _laneKeys;

        internal ControlGraphBuildResult(ControlGraphData data, List<ControlGraphError> errors,
            int[][] laneCounts = null, string[][][] laneKeys = null)
        {
            Data = data;
            Errors = errors;
            _laneCounts = laneCounts;
            _laneKeys = laneKeys;
        }

        public bool Succeeded => Errors.Count == 0 && Data != null;
        public ControlGraphData Data { get; }
        public IReadOnlyList<ControlGraphError> Errors { get; }

        /// <summary>Operations in the compiled graph, after lowering.</summary>
        public int OperationCount => Data?.Operations.Length ?? 0;

        /// <summary>
        /// How many lanes an output port of a node carries, for the node as
        /// it was added (before lowering). 1 for a graph without lanes.
        /// </summary>
        public int LaneCount(int node, int outputPort)
        {
            if (_laneCounts == null || (uint)node >= (uint)_laneCounts.Length || _laneCounts[node] == null
                || (uint)outputPort >= (uint)_laneCounts[node].Length)
                return 1;
            return _laneCounts[node][outputPort];
        }

        /// <summary>The keys of the lanes of an output port; empty for a port without keys.</summary>
        public IReadOnlyList<string> LaneKeys(int node, int outputPort)
        {
            if (_laneKeys == null || (uint)node >= (uint)_laneKeys.Length || _laneKeys[node] == null
                || (uint)outputPort >= (uint)_laneKeys[node].Length)
                return Array.Empty<string>();
            return _laneKeys[node][outputPort] ?? (IReadOnlyList<string>)Array.Empty<string>();
        }

        public CompiledControlGraph CreateAsset()
        {
            if (!Succeeded)
                throw new InvalidOperationException("The control graph has errors:\n" + string.Join("\n", Errors));
            return CompiledControlGraph.Create(Data);
        }
    }

    /// <summary>
    /// Graph intermediate representation, validation, scheduling, allocation
    /// and lowering. Has no editor dependency: tests and the Graph Toolkit
    /// adapter both build graphs through it. Lanes (several signals on one
    /// wire) are expanded first, in <c>ControlGraphBuilder.Lanes.cs</c>.
    /// </summary>
    public sealed partial class ControlGraphBuilder
    {
        public const int MaximumOperations = 4096;
        public const int MaximumRegisters = 1 << 20;
        public const int MaximumEventPorts = 1024;
        public const int MaximumState = 1 << 20;
        public const int MaximumConstants = 1 << 20;
        public const int MaximumEnvelopeVoicesPerGraph = 1024;

        private enum NodeKind
        {
            Input,
            Output,
            Operation,
            Lane
        }

        private sealed class Node
        {
            public NodeKind Kind;
            public string Name;
            /// <summary>Input with lanes: one name per lane. Null for an input added with <see cref="AddInput"/>.</summary>
            public string[] Names;
            /// <summary>The keys of an input's lanes, an output's own keys, or a lane node's keys.</summary>
            public string[] Keys;
            /// <summary>An output whose name holds the lane placeholder, or that has keys of its own.</summary>
            public bool LanedOutput;
            public ControlLaneOp LaneOp;
            public float[] Values;
            /// <summary>In a lowered builder: the node of the original builder this one comes from, and its lane.</summary>
            public int Origin = -1;
            public int Lane;
            public ControlSignalKind SignalKind;
            public int ValueType;
            public ControlCombine Combine;
            public ControlOpcode Opcode;
            public int Count;
            public float[] Parameters;
            public Dictionary<int, float[]> InputDefaults;
            public string Label;
            public object Context;
            public ControlOpSignature Signature;
            public int[] InputSources; // connection index per input port, -1 if none
            public int[] OutputLocations; // operand per output port
            public int State; // 0 unvisited, 1 visiting, 2 done
            public bool Valid;
        }

        private readonly struct Connection
        {
            public readonly int FromNode;
            public readonly int FromPort;
            public readonly int ToNode;
            public readonly int ToPort;

            public Connection(int fromNode, int fromPort, int toNode, int toPort)
            {
                FromNode = fromNode;
                FromPort = fromPort;
                ToNode = toNode;
                ToPort = toPort;
            }
        }

        private readonly List<Node> _nodes = new();
        private readonly List<Connection> _connections = new();

        public int EventCapacity { get; set; } = CompiledControlGraph.DefaultEventCapacity;
        public int NodeCount => _nodes.Count;

        public int AddInput(
            string name,
            ControlSignalKind kind,
            int valueType,
            ControlCombine combine = ControlCombine.Blend,
            string label = null,
            object context = null)
        {
            _nodes.Add(new Node
            {
                Kind = NodeKind.Input,
                Name = name,
                SignalKind = kind,
                ValueType = valueType,
                Combine = combine,
                Label = label ?? $"Input '{name}'",
                Context = context
            });
            return _nodes.Count - 1;
        }

        /// <summary>
        /// A graph output. A name that holds <c>{i}</c> makes one output per
        /// lane of its wire, as <see cref="AddOutputLanes"/> with no keys does.
        /// </summary>
        public int AddOutput(string name, ControlSignalKind kind, int valueType, string label = null, object context = null)
        {
            _nodes.Add(new Node
            {
                Kind = NodeKind.Output,
                Name = name,
                LanedOutput = ControlLaneSet.HasPlaceholder(name),
                SignalKind = kind,
                ValueType = valueType,
                Label = label ?? $"Output '{name}'",
                Context = context
            });
            return _nodes.Count - 1;
        }

        public int AddOperation(
            ControlOpcode opcode,
            int valueType,
            int count = 0,
            float[] parameters = null,
            string label = null,
            object context = null)
        {
            _nodes.Add(new Node
            {
                Kind = NodeKind.Operation,
                Opcode = opcode,
                ValueType = valueType,
                Count = count,
                Parameters = parameters,
                Label = label ?? opcode.ToString(),
                Context = context
            });
            return _nodes.Count - 1;
        }

        public int AddConstant(float value) =>
            AddOperation(ControlOpcode.Constant, ControlValueType.Float, 0, new[] { value });

        public void SetInputDefault(int node, int port, float[] value)
        {
            Node target = _nodes[node];
            target.InputDefaults ??= new Dictionary<int, float[]>();
            target.InputDefaults[port] = value;
        }

        public void SetInputDefault(int node, string port, params float[] value) =>
            SetInputDefault(node, InputPortIndex(node, port), value);

        public void Connect(int fromNode, int fromPort, int toNode, int toPort)
        {
            _connections.Add(new Connection(fromNode, fromPort, toNode, toPort));
        }

        /// <summary>Connects by port name. Input and output nodes have a single unnamed port.</summary>
        public void Connect(int fromNode, string fromPort, int toNode, string toPort)
        {
            Connect(fromNode, OutputPortIndex(fromNode, fromPort), toNode, InputPortIndex(toNode, toPort));
        }

        public void Connect(int fromNode, int toNode, string toPort) => Connect(fromNode, 0, toNode, InputPortIndex(toNode, toPort));

        public void Connect(int fromNode, string fromPort, int toNode) => Connect(fromNode, OutputPortIndex(fromNode, fromPort), toNode, 0);

        public int InputPortIndex(int node, string name)
        {
            Node target = _nodes[node];
            if (target.Kind == NodeKind.Lane)
                return LanePortIndex(target, name, input: true);
            if (target.Kind != NodeKind.Operation)
                return 0;
            ControlOpSignature signature = PortSignature(target);
            int index = signature?.InputIndexOf(name) ?? -1;
            if (index < 0)
                throw new ArgumentException($"{target.Label} has no input '{name}'.");
            return index;
        }

        public int OutputPortIndex(int node, string name)
        {
            Node target = _nodes[node];
            if (target.Kind == NodeKind.Lane)
                return LanePortIndex(target, name, input: false);
            if (target.Kind != NodeKind.Operation)
                return 0;
            ControlOpSignature signature = PortSignature(target);
            int index = signature?.OutputIndexOf(name) ?? -1;
            if (index < 0)
                throw new ArgumentException($"{target.Label} has no output '{name}'.");
            return index;
        }

        private static ControlOpSignature PortSignature(Node node)
        {
            ControlOpSignatures.TryCreate(node.Opcode, node.ValueType, node.Count, ReadOnlySpan<float>.Empty,
                out ControlOpSignature signature, out _);
            return signature;
        }

        public ControlGraphBuildResult Build()
        {
            // A graph without lanes compiles exactly as before lanes existed.
            return HasLanes() ? BuildWithLanes() : BuildCore();
        }

        private ControlGraphBuildResult BuildCore()
        {
            var errors = new List<ControlGraphError>();
            if (EventCapacity < 1 || EventCapacity > CompiledControlGraph.MaximumEventCapacity)
                errors.Add(new ControlGraphError(-1, -1, false,
                    $"Event capacity must be 1..{CompiledControlGraph.MaximumEventCapacity}; got {EventCapacity}.", null));

            ResolveNodes(errors);
            ResolveConnections(errors);
            var graphInputs = ResolveGraphInputs(errors);
            List<int> outputs = ResolveOutputs(errors);
            List<int> order = Schedule(outputs, errors);
            if (errors.Count > 0)
                return new ControlGraphBuildResult(null, errors);

            ControlGraphData data = Lower(graphInputs, outputs, order, errors);
            return new ControlGraphBuildResult(errors.Count == 0 ? data : null, errors);
        }

        private void ResolveNodes(List<ControlGraphError> errors)
        {
            int voices = 0;
            for (int index = 0; index < _nodes.Count; index++)
            {
                Node node = _nodes[index];
                node.Valid = true;
                node.State = 0;
                if (!ControlValueTypes.TryGet(node.ValueType, out _))
                {
                    errors.Add(Error(index, $"{node.Label}: unknown value type {node.ValueType}."));
                    node.Valid = false;
                    continue;
                }
                switch (node.Kind)
                {
                    case NodeKind.Input:
                    case NodeKind.Output:
                        if (string.IsNullOrWhiteSpace(node.Name))
                        {
                            errors.Add(Error(index, $"{node.Label}: the name is empty."));
                            node.Valid = false;
                        }
                        node.InputSources = new[] { -1 };
                        break;
                    case NodeKind.Operation:
                        {
                            float[] parameters = node.Parameters ?? DefaultParameters(node);
                            if (!ControlOpSignatures.TryCreate(node.Opcode, node.ValueType, node.Count, parameters,
                                    out ControlOpSignature signature, out string error))
                            {
                                errors.Add(Error(index, $"{node.Label}: {error}"));
                                node.Valid = false;
                                break;
                            }
                            node.Parameters = parameters;
                            node.Signature = signature;
                            node.InputSources = new int[signature.Inputs.Count];
                            for (int port = 0; port < node.InputSources.Length; port++)
                                node.InputSources[port] = -1;
                            if (node.Opcode == ControlOpcode.Envelope)
                                voices += (int)parameters[ControlOpSignatures.EnvelopeVoices];
                            if (node.InputDefaults != null)
                            {
                                foreach (KeyValuePair<int, float[]> pair in node.InputDefaults)
                                {
                                    if ((uint)pair.Key >= (uint)signature.Inputs.Count
                                        || pair.Value == null
                                        || pair.Value.Length != signature.Inputs[pair.Key].Width)
                                    {
                                        errors.Add(new ControlGraphError(index, pair.Key, false,
                                            $"{node.Label}: invalid default for input {pair.Key}.", node.Context));
                                        continue;
                                    }
                                    for (int component = 0; component < pair.Value.Length; component++)
                                    {
                                        if (!float.IsFinite(pair.Value[component]))
                                            errors.Add(new ControlGraphError(index, pair.Key, false,
                                                $"{node.Label}: input '{signature.Inputs[pair.Key].Name}' default is not finite.", node.Context));
                                    }
                                }
                            }
                            break;
                        }
                }
            }
            if (voices > MaximumEnvelopeVoicesPerGraph)
                errors.Add(new ControlGraphError(-1, -1, false,
                    $"The graph uses {voices} envelope voices; the budget is {MaximumEnvelopeVoicesPerGraph}.", null));
        }

        private static float[] DefaultParameters(Node node)
        {
            if (node.Opcode == ControlOpcode.Constant)
            {
                ControlValueTypeInfo info = ControlValueTypes.Get(node.ValueType);
                return info.Default.ToArray();
            }
            ControlOpSignature signature = PortSignature(node);
            return signature?.DefaultParameters() ?? Array.Empty<float>();
        }

        private void ResolveConnections(List<ControlGraphError> errors)
        {
            for (int index = 0; index < _connections.Count; index++)
            {
                Connection connection = _connections[index];
                if ((uint)connection.FromNode >= (uint)_nodes.Count || (uint)connection.ToNode >= (uint)_nodes.Count)
                {
                    errors.Add(new ControlGraphError(-1, -1, false, "A connection refers to a missing node.", null));
                    continue;
                }
                Node from = _nodes[connection.FromNode];
                Node to = _nodes[connection.ToNode];
                if (!from.Valid || !to.Valid)
                    continue;
                if (from.Kind == NodeKind.Output || to.Kind == NodeKind.Input)
                {
                    errors.Add(Error(connection.ToNode, "A connection has the wrong direction."));
                    continue;
                }
                if (!TryGetOutputSpec(from, connection.FromPort, out ControlSignalKind fromKind, out int fromType))
                {
                    errors.Add(new ControlGraphError(connection.FromNode, connection.FromPort, true,
                        $"{from.Label}: output port {connection.FromPort} does not exist.", from.Context));
                    continue;
                }
                if (!TryGetInputSpec(to, connection.ToPort, out ControlSignalKind toKind, out int toType))
                {
                    errors.Add(new ControlGraphError(connection.ToNode, connection.ToPort, false,
                        $"{to.Label}: input port {connection.ToPort} does not exist.", to.Context));
                    continue;
                }
                if (fromKind != toKind || fromType != toType)
                {
                    errors.Add(new ControlGraphError(connection.ToNode, connection.ToPort, false,
                        $"{to.Label}: expects {toKind} {ControlValueTypes.NameOf(toType)} but is connected to " +
                        $"{fromKind} {ControlValueTypes.NameOf(fromType)} from {from.Label}.", to.Context));
                    continue;
                }
                if (to.InputSources[connection.ToPort] >= 0)
                {
                    errors.Add(new ControlGraphError(connection.ToNode, connection.ToPort, false,
                        $"{to.Label}: an input port has more than one connection.", to.Context));
                    continue;
                }
                to.InputSources[connection.ToPort] = index;
            }

            for (int index = 0; index < _nodes.Count; index++)
            {
                Node node = _nodes[index];
                if (!node.Valid || node.Kind != NodeKind.Operation)
                    continue;
                for (int port = 0; port < node.Signature.Inputs.Count; port++)
                {
                    if (node.Signature.Inputs[port].Required && node.InputSources[port] < 0)
                        errors.Add(new ControlGraphError(index, port, false,
                            $"{node.Label}: input '{node.Signature.Inputs[port].Name}' must be connected.", node.Context));
                }
            }
        }

        private static bool TryGetOutputSpec(Node node, int port, out ControlSignalKind kind, out int valueType)
        {
            kind = default;
            valueType = 0;
            if (node.Kind == NodeKind.Input)
            {
                if (port != 0) return false;
                kind = node.SignalKind;
                valueType = node.ValueType;
                return true;
            }
            if ((uint)port >= (uint)node.Signature.Outputs.Count)
                return false;
            kind = node.Signature.Outputs[port].Kind;
            valueType = node.Signature.Outputs[port].ValueType;
            return true;
        }

        private static bool TryGetInputSpec(Node node, int port, out ControlSignalKind kind, out int valueType)
        {
            kind = default;
            valueType = 0;
            if (node.Kind == NodeKind.Output)
            {
                if (port != 0) return false;
                kind = node.SignalKind;
                valueType = node.ValueType;
                return true;
            }
            if ((uint)port >= (uint)node.Signature.Inputs.Count)
                return false;
            kind = node.Signature.Inputs[port].Kind;
            valueType = node.Signature.Inputs[port].ValueType;
            return true;
        }

        private List<(string Name, List<int> Nodes)> ResolveGraphInputs(List<ControlGraphError> errors)
        {
            var result = new List<(string, List<int>)>();
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < _nodes.Count; index++)
            {
                Node node = _nodes[index];
                if (node.Kind != NodeKind.Input || !node.Valid)
                    continue;
                if (byName.TryGetValue(node.Name, out int existing))
                {
                    Node first = _nodes[result[existing].Item2[0]];
                    if (first.SignalKind != node.SignalKind || first.ValueType != node.ValueType)
                    {
                        errors.Add(Error(index,
                            $"Input '{node.Name}' is declared as both {first.SignalKind} {ControlValueTypes.NameOf(first.ValueType)} " +
                            $"and {node.SignalKind} {ControlValueTypes.NameOf(node.ValueType)}."));
                        continue;
                    }
                    if (first.Combine != node.Combine)
                    {
                        errors.Add(Error(index, $"Input '{node.Name}' is declared with combine rules {first.Combine} and {node.Combine}."));
                        continue;
                    }
                    result[existing].Item2.Add(index);
                }
                else
                {
                    byName.Add(node.Name, result.Count);
                    result.Add((node.Name, new List<int> { index }));
                }
            }
            return result;
        }

        private List<int> ResolveOutputs(List<ControlGraphError> errors)
        {
            var outputs = new List<int>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < _nodes.Count; index++)
            {
                Node node = _nodes[index];
                if (node.Kind != NodeKind.Output || !node.Valid)
                    continue;
                if (!names.Add(node.Name))
                {
                    errors.Add(Error(index, $"Output name '{node.Name}' is used more than once."));
                    continue;
                }
                if (node.InputSources[0] < 0)
                {
                    errors.Add(new ControlGraphError(index, 0, false, $"Output '{node.Name}' is not connected.", node.Context));
                    continue;
                }
                outputs.Add(index);
            }
            if (outputs.Count == 0 && errors.Count == 0 && _nodes.Count > 0)
                errors.Add(new ControlGraphError(-1, -1, false, "The graph has no outputs.", null));
            return outputs;
        }

        private List<int> Schedule(List<int> outputs, List<ControlGraphError> errors)
        {
            var order = new List<int>();
            var stack = new Stack<(int Node, int Port)>();
            foreach (int output in outputs)
            {
                int source = _connections[_nodes[output].InputSources[0]].FromNode;
                Visit(source, order, stack, errors);
            }
            if (order.Count > MaximumOperations)
                errors.Add(new ControlGraphError(-1, -1, false,
                    $"The graph has {order.Count} operations; the budget is {MaximumOperations}.", null));
            return order;
        }

        private void Visit(int root, List<int> order, Stack<(int Node, int Port)> stack, List<ControlGraphError> errors)
        {
            // Iterative depth-first search; post-order gives a topological order.
            if (_nodes[root].State == 2 || _nodes[root].Kind != NodeKind.Operation)
                return;
            stack.Clear();
            stack.Push((root, 0));
            _nodes[root].State = 1;
            while (stack.Count > 0)
            {
                (int nodeIndex, int port) = stack.Pop();
                Node node = _nodes[nodeIndex];
                if (port >= node.InputSources.Length)
                {
                    node.State = 2;
                    order.Add(nodeIndex);
                    continue;
                }
                stack.Push((nodeIndex, port + 1));
                int connection = node.InputSources[port];
                if (connection < 0)
                    continue;
                int upstream = _connections[connection].FromNode;
                Node upstreamNode = _nodes[upstream];
                if (upstreamNode.Kind != NodeKind.Operation || upstreamNode.State == 2)
                    continue;
                if (upstreamNode.State == 1)
                {
                    errors.Add(Error(upstream, $"{upstreamNode.Label} is part of a cycle."));
                    continue;
                }
                upstreamNode.State = 1;
                stack.Push((upstream, 0));
            }
        }

        private ControlGraphData Lower(
            List<(string Name, List<int> Nodes)> graphInputs,
            List<int> outputs,
            List<int> order,
            List<ControlGraphError> errors)
        {
            var initialRegisters = new List<float>();
            var eventPorts = new List<ControlEventPort>();
            var constants = new List<float>();
            var operands = new List<int>();
            var results = new List<int>();
            int payloadCount = 0;
            int stateCount = 0;
            int doubleStateCount = 0;
            int intStateCount = 0;

            int AllocateRegisters(ReadOnlySpan<float> initial)
            {
                int location = initialRegisters.Count;
                for (int index = 0; index < initial.Length; index++)
                    initialRegisters.Add(initial[index]);
                return ControlOperand.Register(location);
            }

            int AllocateEventPort(int valueType)
            {
                int width = ControlValueTypes.Width(valueType);
                eventPorts.Add(new ControlEventPort
                {
                    ValueType = valueType,
                    Width = width,
                    PayloadOffset = payloadCount
                });
                payloadCount += width * EventCapacity;
                return ControlOperand.Event(eventPorts.Count - 1);
            }

            // Graph inputs.
            var inputs = new ControlGraphInput[graphInputs.Count];
            for (int index = 0; index < graphInputs.Count; index++)
            {
                Node first = _nodes[graphInputs[index].Nodes[0]];
                int location = first.SignalKind == ControlSignalKind.Continuous
                    ? AllocateRegisters(ControlValueTypes.Get(first.ValueType).Default)
                    : AllocateEventPort(first.ValueType);
                foreach (int node in graphInputs[index].Nodes)
                    _nodes[node].OutputLocations = new[] { location };
                inputs[index] = new ControlGraphInput
                {
                    Name = first.Name,
                    Id = ControlSignalId.FromString(first.Name).Value,
                    Kind = first.SignalKind,
                    ValueType = first.ValueType,
                    Combine = first.Combine,
                    Location = ControlOperand.IndexOf(location)
                };
            }

            // Operations, in topological order.
            var operations = new ControlOp[order.Count];
            var labels = new string[order.Count];
            for (int position = 0; position < order.Count; position++)
            {
                int nodeIndex = order[position];
                Node node = _nodes[nodeIndex];
                ControlOpSignature signature = node.Signature;

                var op = new ControlOp
                {
                    Opcode = (ushort)node.Opcode,
                    ValueType = (byte)node.ValueType,
                    Width = (byte)signature.Width,
                    Count = (ushort)signature.Count,
                    OperandOffset = operands.Count,
                    OperandCount = signature.Inputs.Count,
                    ConstantOffset = constants.Count,
                    ConstantCount = node.Parameters.Length,
                    StateOffset = stateCount,
                    StateCount = signature.StateCount,
                    DoubleStateOffset = doubleStateCount,
                    DoubleStateCount = signature.DoubleStateCount,
                    IntStateOffset = intStateCount,
                    IntStateCount = signature.IntStateCount
                };

                for (int port = 0; port < signature.Inputs.Count; port++)
                {
                    ControlPortSpec spec = signature.Inputs[port];
                    int connection = node.InputSources[port];
                    if (connection >= 0)
                    {
                        Connection c = _connections[connection];
                        operands.Add(_nodes[c.FromNode].OutputLocations[c.FromPort]);
                    }
                    else if (spec.Kind == ControlSignalKind.Event)
                    {
                        operands.Add(ControlOperand.None);
                    }
                    else
                    {
                        float[] value = node.InputDefaults != null && node.InputDefaults.TryGetValue(port, out float[] authored)
                            ? authored
                            : spec.Default ?? ControlValueTypes.Get(spec.ValueType).Default.ToArray();
                        operands.Add(AllocateRegisters(value));
                    }
                }

                node.OutputLocations = new int[signature.Outputs.Count];
                op.ResultOffset = results.Count;
                op.ResultCount = signature.Outputs.Count;
                for (int port = 0; port < signature.Outputs.Count; port++)
                {
                    ControlPortSpec spec = signature.Outputs[port];
                    int location = spec.Kind == ControlSignalKind.Continuous
                        ? AllocateRegisters(ControlValueTypes.Get(spec.ValueType).Default)
                        : AllocateEventPort(spec.ValueType);
                    node.OutputLocations[port] = location;
                    results.Add(location);
                }

                constants.AddRange(node.Parameters);
                stateCount += signature.StateCount;
                doubleStateCount += signature.DoubleStateCount;
                intStateCount += signature.IntStateCount;
                operations[position] = op;
                labels[position] = node.Label;
            }

            // Outputs.
            var graphOutputs = new ControlGraphOutput[outputs.Count];
            for (int index = 0; index < outputs.Count; index++)
            {
                Node node = _nodes[outputs[index]];
                Connection c = _connections[node.InputSources[0]];
                graphOutputs[index] = new ControlGraphOutput
                {
                    Name = node.Name,
                    Id = ControlSignalId.FromString(node.Name).Value,
                    Kind = node.SignalKind,
                    ValueType = node.ValueType,
                    Location = ControlOperand.IndexOf(_nodes[c.FromNode].OutputLocations[c.FromPort])
                };
            }

            if (initialRegisters.Count > MaximumRegisters)
                errors.Add(Budget("registers", initialRegisters.Count, MaximumRegisters));
            if (eventPorts.Count > MaximumEventPorts)
                errors.Add(Budget("event ports", eventPorts.Count, MaximumEventPorts));
            if (stateCount > MaximumState || doubleStateCount > MaximumState || intStateCount > MaximumState)
                errors.Add(Budget("state values", Math.Max(stateCount, Math.Max(doubleStateCount, intStateCount)), MaximumState));
            if (constants.Count > MaximumConstants)
                errors.Add(Budget("constants", constants.Count, MaximumConstants));

            return new ControlGraphData
            {
                Inputs = inputs,
                Outputs = graphOutputs,
                EventPorts = eventPorts.ToArray(),
                Operations = operations,
                OperationLabels = labels,
                Operands = operands.ToArray(),
                Results = results.ToArray(),
                Constants = constants.ToArray(),
                InitialRegisters = initialRegisters.ToArray(),
                EventCapacity = EventCapacity,
                EventPayloadCount = payloadCount,
                StateCount = stateCount,
                DoubleStateCount = doubleStateCount,
                IntStateCount = intStateCount
            };
        }

        private static ControlGraphError Budget(string what, int count, int budget) =>
            new(-1, -1, false, $"The graph needs {count} {what}; the budget is {budget}.", null);

        private ControlGraphError Error(int node, string message) =>
            new(node, -1, false, message, node >= 0 && node < _nodes.Count ? _nodes[node].Context : null);
    }
}
