using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    [ScriptedImporter(5, ControlSignalGraph.AssetExtension)]
    public sealed class ControlSignalGraphImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            var graph = GraphDatabase.LoadGraphForImporter<ControlSignalGraph>(context.assetPath);
            if (graph == null)
                return;

            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(graph);
            foreach (UnityEngine.Object dependency in compilation.Dependencies)
            {
                string path = AssetDatabase.GetAssetPath(dependency);
                if (!string.IsNullOrEmpty(path))
                    context.DependsOnArtifact(path);
            }

            if (!compilation.Succeeded)
            {
                // Review G2: no asset is produced from an invalid graph.
                foreach (ControlSignalGraphMessage error in compilation.Errors)
                    context.LogImportError($"Control signal graph: {error.Message}");
                return;
            }
            foreach (ControlSignalGraphMessage warning in compilation.Warnings)
                context.LogImportWarning($"Control signal graph: {warning.Message}");

            CompiledControlGraph runtime = compilation.Result.CreateAsset();
            runtime.name = "Runtime Control Graph";
            context.AddObjectToAsset("Runtime", runtime);
            context.SetMainObject(runtime);
        }
    }

    public readonly struct ControlSignalGraphMessage
    {
        public readonly string Message;
        /// <summary>The node or port the message refers to, or null for the graph.</summary>
        public readonly object Context;

        public ControlSignalGraphMessage(string message, object context)
        {
            Message = message;
            Context = context;
        }

        public override string ToString() => Message;
    }

    public sealed class ControlSignalGraphCompilation
    {
        internal ControlSignalGraphCompilation()
        {
        }

        public ControlGraphBuildResult Result { get; internal set; }
        public List<ControlSignalGraphMessage> Errors { get; } = new();
        /// <summary>Notes that do not stop compilation.</summary>
        public List<ControlSignalGraphMessage> Warnings { get; } = new();
        public List<UnityEngine.Object> Dependencies { get; } = new();
        public bool Succeeded => Errors.Count == 0 && Result != null && Result.Succeeded;

        internal Dictionary<INode, int> NodeIds;
        internal Dictionary<IPort, int> SourcePorts;

        /// <summary>
        /// The lanes each output port of <paramref name="node"/> carries, or
        /// null when the graph did not reach the builder (Phase 10).
        /// </summary>
        public int[] OutputLanes(INode node)
        {
            if (Result == null || node == null)
                return null;
            var lanes = new int[node.OutputPortCount];
            bool known = false;
            if (NodeIds != null && NodeIds.TryGetValue(node, out int id))
            {
                known = true;
                for (int port = 0; port < lanes.Length; port++)
                    lanes[port] = Result.LaneCount(id, port);
            }
            else if (node is ControlSourceNode && SourcePorts != null)
            {
                known = true;
                for (int port = 0; port < lanes.Length; port++)
                    lanes[port] = SourcePorts.TryGetValue(node.GetOutputPort(port), out int input)
                        ? Result.LaneCount(input, 0)
                        : 1;
            }
            return known ? lanes : null;
        }

        /// <summary>The keys of the lanes an output port carries; empty for one lane without a key.</summary>
        public IReadOnlyList<string> OutputLaneKeys(INode node, int port)
        {
            if (Result == null || node == null)
                return Array.Empty<string>();
            if (NodeIds != null && NodeIds.TryGetValue(node, out int id))
                return Result.LaneKeys(id, port);
            if (SourcePorts != null && port < node.OutputPortCount
                && SourcePorts.TryGetValue(node.GetOutputPort(port), out int input))
                return Result.LaneKeys(input, 0);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Converts a Graph Toolkit graph into <see cref="ControlGraphBuilder"/>
    /// IR. All validation happens in the builder; this class only maps nodes,
    /// ports and options, and maps errors back to nodes and ports.
    /// </summary>
    public static class ControlSignalGraphCompiler
    {
        public static ControlSignalGraphCompilation Compile(Graph graph)
        {
            var compilation = new ControlSignalGraphCompilation();
            var builder = new ControlGraphBuilder();
            var nodeIds = new Dictionary<INode, int>();
            // Source nodes: one graph input per connected output port.
            var sourcePorts = new Dictionary<IPort, int>();
            var warnings = new List<string>();
            var irNodes = new List<INode>();
            var problems = new List<string>();
            int settingsCount = 0;

            foreach (INode node in graph.GetNodes())
            {
                int id = -1;
                switch (node)
                {
                    case ControlGraphSettingsNode settings:
                        if (++settingsCount > 1)
                            compilation.Errors.Add(new ControlSignalGraphMessage("A graph can have only one Graph Settings node.", node));
                        builder.EventCapacity = settings.EventCapacity;
                        continue;
                    case ControlInputNode input:
                        id = AddInput(builder, input, compilation);
                        break;
                    case ControlOutputNode output:
                        id = AddOutput(builder, output, compilation);
                        break;
                    case ControlOpNode op:
                        id = AddOperation(builder, op, compilation);
                        break;
                    case ControlLaneNode lane:
                        id = AddLane(builder, lane, compilation);
                        break;
                    case ControlSourceNode source:
                        AddSource(builder, graph, source, sourcePorts, warnings, compilation);
                        continue;
                    case IConstantNode constant:
                        id = AddConstant(builder, constant, compilation);
                        break;
                    case IVariableNode variable:
                        {
                            if (!ControlPortTypes.TryParse(variable.Variable.DataType, out ControlSignalKind kind, out int valueType))
                            {
                                compilation.Errors.Add(new ControlSignalGraphMessage(
                                    $"Variable '{variable.Variable.Name}' has an unsupported type.", node));
                                continue;
                            }
                            id = builder.AddInput(variable.Variable.Name, kind, valueType, ControlCombine.Blend,
                                $"Variable '{variable.Variable.Name}'", node);
                            break;
                        }
                    case null:
                        compilation.Errors.Add(new ControlSignalGraphMessage(
                            "The graph contains a node whose type no longer exists. Recreate or delete it.", null));
                        continue;
                    default:
                        if (node.IsConnected)
                            compilation.Errors.Add(new ControlSignalGraphMessage(
                                $"Node '{node.Title}' cannot be compiled as a control operation.", node));
                        continue;
                }
                if (id < 0)
                    continue;
                while (irNodes.Count <= id)
                    irNodes.Add(null);
                irNodes[id] = node;
                nodeIds[node] = id;
            }

            // Connections: one per connected input port.
            foreach (KeyValuePair<INode, int> pair in nodeIds)
            {
                INode node = pair.Key;
                for (int port = 0; port < node.InputPortCount; port++)
                {
                    IPort input = node.GetInputPort(port);
                    if (input == null || !input.IsConnected)
                        continue;
                    IPort upstreamPort = input.FirstConnectedPort;
                    if (sourcePorts.TryGetValue(upstreamPort, out int sourceInput))
                    {
                        builder.Connect(sourceInput, 0, pair.Value, port);
                        continue;
                    }
                    INode upstream = upstreamPort.GetNode();
                    if (upstream == null || !nodeIds.TryGetValue(upstream, out int upstreamId))
                    {
                        if (upstream != null && !(upstream is ControlNode) && !(upstream is IConstantNode) && !(upstream is IVariableNode))
                            continue; // already reported as an unsupported node
                        compilation.Errors.Add(new ControlSignalGraphMessage(
                            $"Input '{input.DisplayName}' on '{node.Title}' is connected to a node that failed to compile.", input));
                        continue;
                    }
                    int upstreamIndex = OutputIndex(upstream, upstreamPort);
                    builder.Connect(upstreamId, upstreamIndex, pair.Value, port);
                }
            }

            if (compilation.Errors.Count > 0)
                return compilation;

            ControlGraphBuildResult result = builder.Build();
            compilation.Result = result;
            compilation.NodeIds = nodeIds;
            compilation.SourcePorts = sourcePorts;
            foreach (ControlGraphError error in result.Errors)
            {
                object context = error.Context;
                if (context is INode node && error.Port >= 0)
                {
                    IPort port = error.IsOutputPort
                        ? (error.Port < node.OutputPortCount ? node.GetOutputPort(error.Port) : null)
                        : (error.Port < node.InputPortCount ? node.GetInputPort(error.Port) : null);
                    if (port != null)
                        context = port;
                }
                compilation.Errors.Add(new ControlSignalGraphMessage(error.Message, context));
            }
            return compilation;
        }

        private static void AddSource(
            ControlGraphBuilder builder,
            Graph graph,
            ControlSourceNode source,
            Dictionary<IPort, int> sourcePorts,
            List<string> warnings,
            ControlSignalGraphCompilation compilation)
        {
            bool used = false;
            IReadOnlyList<string> laneKeys = source.LaneKeys;
            for (int port = 0; port < source.OutputPortCount; port++)
            {
                IPort output = source.GetOutputPort(port);
                if (output == null || !output.IsConnected)
                    continue;
                used = true;
                if (laneKeys != null)
                {
                    AddSourceLanes(builder, source, port, output, laneKeys, sourcePorts, compilation);
                    continue;
                }
                if (!source.TryDescribeOutput(port, out ControlSourceOutput described, out string error))
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage($"{source.Title}: {error}", output));
                    continue;
                }
                // The port is the error context, so builder errors point at it.
                sourcePorts[output] = builder.AddInput(described.Name, described.Kind, described.ValueType,
                    described.Combine, $"{source.Title} '{output.Name}'", output);
            }
            if (!used)
                return;
            warnings.Clear();
            source.CollectWarnings(graph, warnings);
            foreach (string warning in warnings)
                compilation.Warnings.Add(new ControlSignalGraphMessage($"{source.Title}: {warning}", source));
            // After the warnings: validation decides which assets the node read.
            foreach (UnityEngine.Object dependency in source.Dependencies)
            {
                if (!compilation.Dependencies.Contains(dependency))
                    compilation.Dependencies.Add(dependency);
            }
        }

        /// <summary>One port of a source node with lanes: one graph input per key, on one wire.</summary>
        private static void AddSourceLanes(
            ControlGraphBuilder builder,
            ControlSourceNode source,
            int port,
            IPort output,
            IReadOnlyList<string> keys,
            Dictionary<IPort, int> sourcePorts,
            ControlSignalGraphCompilation compilation)
        {
            var names = new string[keys.Count];
            ControlSourceOutput first = default;
            for (int lane = 0; lane < keys.Count; lane++)
            {
                if (!source.TryDescribeOutput(port, lane, out ControlSourceOutput described, out string error))
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage($"{source.Title} [{keys[lane]}]: {error}", output));
                    return;
                }
                if (lane == 0)
                    first = described;
                else if (described.Kind != first.Kind || described.ValueType != first.ValueType)
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage(
                        $"{source.Title}: lane '{keys[lane]}' gives {described.Kind} {ControlValueTypes.NameOf(described.ValueType)}, " +
                        $"but lane '{keys[0]}' gives {first.Kind} {ControlValueTypes.NameOf(first.ValueType)}. " +
                        "Every lane of a wire has the same kind and type.", output));
                    return;
                }
                names[lane] = described.Name;
            }
            var keyArray = new string[keys.Count];
            for (int lane = 0; lane < keys.Count; lane++)
                keyArray[lane] = keys[lane];
            sourcePorts[output] = builder.AddInputLanes(names, keyArray, first.Kind, first.ValueType, first.Combine,
                $"{source.Title} '{output.Name}'", output);
        }

        private static int AddInput(ControlGraphBuilder builder, ControlInputNode input, ControlSignalGraphCompilation compilation)
        {
            string name = input.SignalName;
            string lanes = input.Lanes;
            string label = $"Input '{name}'";
            bool placeholder = ControlLaneSet.HasPlaceholder(name);
            if (string.IsNullOrWhiteSpace(lanes))
            {
                if (placeholder)
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage(
                        $"{label}: {{i}} in the name needs a lane set in Lanes, such as 0..7 or kick, snare, hat.", input));
                    return -1;
                }
                return builder.AddInput(name, input.SignalKind, input.ValueType, input.Combine, label, input);
            }
            if (!placeholder)
            {
                compilation.Errors.Add(new ControlSignalGraphMessage(
                    $"{label}: Lanes is filled but the name has no {{i}}. Put {{i}} where each lane's key goes, such as band.{{i}}.", input));
                return -1;
            }
            if (!TryNames(name, lanes, label, input, compilation, out string[] keys, out string[] names))
                return -1;
            return builder.AddInputLanes(names, keys, input.SignalKind, input.ValueType, input.Combine, label, input);
        }

        private static int AddOutput(ControlGraphBuilder builder, ControlOutputNode output, ControlSignalGraphCompilation compilation)
        {
            string name = output.SignalName;
            string lanes = output.Lanes;
            string label = $"Output '{name}'";
            if (string.IsNullOrWhiteSpace(lanes))
                return builder.AddOutput(name, output.SignalKind, output.ValueType, label, output);
            if (!ControlLaneSet.HasPlaceholder(name))
            {
                compilation.Errors.Add(new ControlSignalGraphMessage(
                    $"{label}: Lanes is filled but the name has no {{i}}. Put {{i}} where each lane's key goes, such as bar.{{i}}.", output));
                return -1;
            }
            if (!TryNames(name, lanes, label, output, compilation, out string[] keys, out _))
                return -1;
            return builder.AddOutputLanes(name, keys, output.SignalKind, output.ValueType, label, output);
        }

        /// <summary>Parses a lane set and formats one name per key, or reports why not.</summary>
        private static bool TryNames(string pattern, string lanes, string label, INode node,
            ControlSignalGraphCompilation compilation, out string[] keys, out string[] names)
        {
            names = null;
            if (!ControlLaneSet.TryParse(lanes, out keys, out string error))
            {
                compilation.Errors.Add(new ControlSignalGraphMessage($"{label}: {error}", node));
                return false;
            }
            names = new string[keys.Length];
            for (int lane = 0; lane < keys.Length; lane++)
            {
                if (!ControlLaneSet.TryFormat(pattern, keys[lane], out names[lane], out error))
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage($"{label}: {error}", node));
                    return false;
                }
            }
            return true;
        }

        private static int AddLane(ControlGraphBuilder builder, ControlLaneNode lane, ControlSignalGraphCompilation compilation)
        {
            if (!lane.TryDescribe(out int count, out string[] keys, out float[] values, out string error))
            {
                compilation.Errors.Add(new ControlSignalGraphMessage($"{lane.Title}: {error}", lane));
                return -1;
            }
            int inputs = lane.LaneOp switch
            {
                ControlLaneOp.Pack => count,
                ControlLaneOp.Numbers => 0,
                ControlLaneOp.Switch or ControlLaneOp.Select => 2,
                _ => 1
            };
            int outputs = lane.LaneOp == ControlLaneOp.Unpack ? count : 1;
            if (lane.InputPortCount != inputs || lane.OutputPortCount != outputs)
            {
                compilation.Errors.Add(new ControlSignalGraphMessage(
                    $"{lane.Title}: ports are out of date with the node's options. Change an option to refresh them.", lane));
                return -1;
            }
            int id = builder.AddLaneNode(lane.LaneOp, lane.SignalKind, lane.ValueType, count, keys, values, lane.Title, lane);
            if (lane.LaneOp is ControlLaneOp.Switch or ControlLaneOp.Select)
            {
                IPort index = lane.GetInputPort(1);
                if (index != null && !index.IsConnected
                    && ControlPortTypes.TryReadPortValue(index, ControlValueType.Float, out float[] value))
                    builder.SetInputDefault(id, 1, value);
            }
            return id;
        }

        private static int AddOperation(ControlGraphBuilder builder, ControlOpNode op, ControlSignalGraphCompilation compilation)
        {
            if (!op.TryGetSignature(out ControlOpSignature signature, out string error))
            {
                compilation.Errors.Add(new ControlSignalGraphMessage($"{op.Title}: {error}", op));
                return -1;
            }
            if (op.InputPortCount != signature.Inputs.Count || op.OutputPortCount != signature.Outputs.Count)
            {
                compilation.Errors.Add(new ControlSignalGraphMessage(
                    $"{op.Title}: ports are out of date with the node's options. Change an option to refresh them.", op));
                return -1;
            }
            var errors = new List<string>();
            if (!op.BuildParameters(signature, errors, out float[] parameters))
            {
                foreach (string message in errors)
                    compilation.Errors.Add(new ControlSignalGraphMessage($"{op.Title}: {message}", op));
                return -1;
            }
            foreach (UnityEngine.Object dependency in op.Dependencies)
                compilation.Dependencies.Add(dependency);

            int id = builder.AddOperation(op.Opcode, op.ValueType, op.Count, parameters, op.Title, op);
            for (int port = 0; port < signature.Inputs.Count; port++)
            {
                ControlPortSpec spec = signature.Inputs[port];
                IPort input = op.GetInputPort(port);
                if (spec.Kind != ControlSignalKind.Continuous || input == null || input.IsConnected)
                    continue;
                if (ControlPortTypes.TryReadPortValue(input, spec.ValueType, out float[] value))
                    builder.SetInputDefault(id, port, value);
            }
            return id;
        }

        private static int AddConstant(ControlGraphBuilder builder, IConstantNode constant, ControlSignalGraphCompilation compilation)
        {
            float[] value = null;
            int valueType = ControlValueTypes.IdOf(constant.DataType);
            switch (valueType)
            {
                case ControlValueType.Float:
                    if (constant.TryGetValue(out float f)) value = new[] { f };
                    break;
                case ControlValueType.Vector2:
                    if (constant.TryGetValue(out Vector2 v2)) value = new[] { v2.x, v2.y };
                    break;
                case ControlValueType.Vector3:
                    if (constant.TryGetValue(out Vector3 v3)) value = new[] { v3.x, v3.y, v3.z };
                    break;
                case ControlValueType.Quaternion:
                    if (constant.TryGetValue(out Quaternion q)) value = new[] { q.x, q.y, q.z, q.w };
                    break;
                case ControlValueType.Color:
                    if (constant.TryGetValue(out Color c)) value = new[] { c.r, c.g, c.b, c.a };
                    break;
            }
            if (value == null)
            {
                compilation.Errors.Add(new ControlSignalGraphMessage(
                    $"Constant of type {constant.DataType?.Name ?? "<none>"} is not supported.", constant));
                return -1;
            }
            return builder.AddOperation(ControlOpcode.Constant, valueType, 0, value, "Constant", constant);
        }

        private static int OutputIndex(INode node, IPort port)
        {
            for (int index = 0; index < node.OutputPortCount; index++)
            {
                if (node.GetOutputPort(index) == port)
                    return index;
            }
            return -1;
        }
    }
}
