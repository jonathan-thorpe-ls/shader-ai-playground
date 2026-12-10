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
                        id = builder.AddInput(input.SignalName, input.SignalKind, input.ValueType, input.Combine,
                            $"Input '{input.SignalName}'", node);
                        break;
                    case ControlOutputNode output:
                        id = builder.AddOutput(output.SignalName, output.SignalKind, output.ValueType,
                            $"Output '{output.SignalName}'", node);
                        break;
                    case ControlOpNode op:
                        id = AddOperation(builder, op, compilation);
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
            for (int port = 0; port < source.OutputPortCount; port++)
            {
                IPort output = source.GetOutputPort(port);
                if (output == null || !output.IsConnected)
                    continue;
                used = true;
                if (!source.TryDescribeOutput(port, out ControlSourceOutput described, out string error))
                {
                    compilation.Errors.Add(new ControlSignalGraphMessage($"{source.Title}: {error}", output));
                    continue;
                }
                // The port is the error context, so builder errors point at it.
                sourcePorts[output] = builder.AddInput(described.Name, described.Kind, described.ValueType,
                    described.Combine, $"{source.Title} '{output.DisplayName}'", output);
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
