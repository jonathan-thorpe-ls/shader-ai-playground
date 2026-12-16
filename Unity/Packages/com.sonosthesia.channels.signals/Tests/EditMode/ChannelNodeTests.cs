using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Signals.Editor;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Channels.Signals.Tests
{
    /// <summary>
    /// The nodes for a channel (plan M8, Design §12.2): graph assets made in code compile to the
    /// inputs Channel Signals reads (names, kinds, types, lane order), port types follow the
    /// schema, option errors are node errors, and a compiled graph runs through Channel Signals.
    /// </summary>
    public sealed class ChannelNodeTests : BridgeFixture
    {
        private const string FixturePath = "Assets/Scenes/ControlChannels/ChannelNodeFixture.controlgraph";
        private ControlSignalGraph _graph;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(FixturePath);
            _graph = GraphDatabase.CreateGraph<ControlSignalGraph>(FixturePath);
        }

        [TearDown]
        public void TearDown()
        {
            _graph = null;
            AssetDatabase.DeleteAsset(FixturePath);
        }

        private static void Set<T>(INode node, string option, T value)
        {
            INodeOption target = node.GetNodeOptionByName(option);
            Assert.That(target, Is.Not.Null, option);
            Assert.That(target.TrySetValue(value), Is.True, option);
        }

        private T Node<T>(string channel, string fields, string schema = ChannelSchemas.EmptyName) where T : ChannelNodeBase, new()
        {
            T node = new();
            _graph.AddNode(node);
            Set(node, ChannelNodeBase.ChannelOption, channel);
            Set(node, ChannelNodeBase.SchemaOption, schema);
            Set(node, ChannelNodeBase.FieldsOption, fields);
            node.DefineNode();
            return node;
        }

        private void Output(INode source, string port, string name, ControlSignalKind kind, ControlValueTypeOption type)
        {
            IPort output = source.GetOutputPortByName(port);
            Assert.That(output, Is.Not.Null, $"port '{port}'");
            ControlOutputNode node = new();
            _graph.AddNode(node);
            Set(node, ControlOutputNode.NameOption, name);
            Set(node, ControlOutputNode.KindOption, kind);
            Set(node, ControlOutputNode.TypeOption, type);
            node.DefineNode();
            _graph.Connect(output, node.GetInputPortByName(ControlOutputNode.ValuePort));
        }

        private ControlSignalGraphCompilation Compile()
        {
            ControlGraphLayout.Apply(_graph);
            // The rule of ControlGraphLayoutTests, which reads only the Control Signals scenes' graphs:
            // no overlap and no wire behind a node, with this package's nodes in the graph.
            List<string> layout = ControlGraphLayout.Check(_graph).ToList();
            Assert.That(layout, Is.Empty, string.Join("\n", layout));
            return ControlSignalGraphCompiler.Compile(_graph);
        }

        private CompiledControlGraph CompileOk()
        {
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.True, () => string.Join("\n", compilation.Errors.Select(e => e.Message)));
            CompiledControlGraph compiled = compilation.Result.CreateAsset();
            return compiled;
        }

        private static Dictionary<string, ControlGraphInput> Inputs(CompiledControlGraph compiled) =>
            Enumerable.Range(0, compiled.InputCount).Select(compiled.GetInput).ToDictionary(i => i.Name);

        private static string[] PortNames(INode node) =>
            Enumerable.Range(0, node.OutputPortCount).Select(p => node.GetOutputPort(p).Name).ToArray();

        // ---------------------------------------------------------------- Channel Summary

        [Test]
        public void ChannelSummary_CompilesToTheRequestsOfChannelSignals()
        {
            ChannelSummaryNode node = Node<ChannelSummaryNode>("pads", "level, pos:vector2, rot:quaternion, key:id");
            Set(node, ChannelSummaryNode.ReduceOption, ChannelReduce.Max);
            Set(node, ChannelSummaryNode.PayloadOption, "level");
            node.DefineNode();
            Assert.That(PortNames(node), Is.EqualTo(new[] { "Count", "Begun", "Ended", "level", "pos", "key" }),
                "max does not fit a rotation: no port for rot");
            Assert.That(node.GetOutputPortByName("pos").DataType, Is.EqualTo(typeof(Vector2)), "the port type follows the schema");

            Output(node, "Count", "count", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "Begun", "begun", ControlSignalKind.Event, ControlValueTypeOption.Float);
            Output(node, "Ended", "ended", ControlSignalKind.Event, ControlValueTypeOption.Float);
            Output(node, "level", "level", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "pos", "pos", ControlSignalKind.Continuous, ControlValueTypeOption.Vector2);
            CompiledControlGraph compiled = CompileOk();
            Dictionary<string, ControlGraphInput> inputs = Inputs(compiled);
            Assert.That(inputs.Keys.OrderBy(k => k), Is.EqualTo(new[]
            {
                ChannelRequestNames.Begun("pads", "level"),
                ChannelRequestNames.Count("pads"),
                ChannelRequestNames.Ended("pads", "level"),
                ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Max),
                ChannelRequestNames.Reduced("pads", "pos", ChannelReduce.Max),
            }.OrderBy(k => k)), "an unconnected port (key) makes no request");
            Assert.That(inputs[ChannelRequestNames.Begun("pads", "level")].Kind, Is.EqualTo(ControlSignalKind.Event));
            Assert.That(inputs[ChannelRequestNames.Reduced("pads", "pos", ChannelReduce.Max)].ValueType, Is.EqualTo(ControlValueType.Vector2));
            Object.DestroyImmediate(compiled);
        }

        [Test]
        public void ChannelSummary_WithLatest_HasARotationPort()
        {
            ChannelSummaryNode node = Node<ChannelSummaryNode>("pads", "rot:quaternion");
            Set(node, ChannelSummaryNode.ReduceOption, ChannelReduce.Latest);
            node.DefineNode();
            Assert.That(node.GetOutputPortByName("rot").DataType, Is.EqualTo(typeof(Quaternion)));
            Output(node, "rot", "rot", ControlSignalKind.Continuous, ControlValueTypeOption.Quaternion);
            CompiledControlGraph compiled = CompileOk();
            Assert.That(Inputs(compiled).Keys, Is.EqualTo(new[] { ChannelRequestNames.Reduced("pads", "rot", ChannelReduce.Latest) }));
            Object.DestroyImmediate(compiled);
        }

        [Test]
        public void ARegisteredSchema_GivesItsFieldsAsPorts()
        {
            ChannelSummaryNode node = Node<ChannelSummaryNode>("touch", "", ChannelSchemas.PointerName);
            Set(node, ChannelSummaryNode.ReduceOption, ChannelReduce.Latest);
            node.DefineNode();
            string[] fields = ChannelSchemas.Pointer.Fields.ToArray().Select(f => f.Name).ToArray();
            Assert.That(PortNames(node).Skip(3), Is.EqualTo(fields));
        }

        [TestCase("nope", "", "", "Schema 'nope' is not registered")]
        [TestCase(ChannelSchemas.EmptyName, "level, level", "", "level")]
        [TestCase(ChannelSchemas.EmptyName, "level, pos:vector2", "pos", "an event carries a float or an id")]
        [TestCase(ChannelSchemas.EmptyName, "level", "nothing", "no field 'nothing'")]
        public void ChannelSummary_WithWrongOptions_IsANodeError(string schema, string fields, string payload, string error)
        {
            ChannelSummaryNode node = Node<ChannelSummaryNode>("pads", fields, schema);
            Set(node, ChannelSummaryNode.PayloadOption, payload);
            node.DefineNode();
            Output(node, "Begun", "begun", ControlSignalKind.Event, ControlValueTypeOption.Float);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.False);
            Assert.That(string.Join("\n", compilation.Errors.Select(e => e.Message)), Does.Contain(error));
            Assert.That(compilation.Errors[0].Message, Does.StartWith("Channel Summary: "), "on the node; the output it feeds is reported after it");
        }

        [Test]
        public void AnEmptyChannelName_IsANodeError()
        {
            ChannelSummaryNode node = Node<ChannelSummaryNode>(" ", "");
            Output(node, "Count", "count", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.False);
            Assert.That(compilation.Errors[0].Message, Does.Contain("Channel is empty"));
        }

        // ---------------------------------------------------------------- Channel Strands

        [Test]
        public void ChannelStrands_CompilesOneRequestPerStrand_InLaneOrder()
        {
            ChannelStrandsNode node = Node<ChannelStrandsNode>("pads", "level, tint:color");
            Set(node, ChannelStrandsNode.StrandsOption, 3);
            Set(node, ChannelStrandsNode.PayloadOption, "level");
            node.DefineNode();
            Assert.That(PortNames(node), Is.EqualTo(new[] { "level", "tint", "Gate", "Active", "Age", "Release", "Begin", "End" }));
            Assert.That(node.GetOutputPortByName("tint").DataType, Is.EqualTo(typeof(Color)));
            Assert.That(node.LaneKeys, Is.EqualTo(new[] { "0", "1", "2" }));

            Output(node, "level", "level.{i}", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "tint", "tint.{i}", ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            Output(node, "Gate", "gate.{i}", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "Begin", "begin.{i}", ControlSignalKind.Event, ControlValueTypeOption.Float);
            CompiledControlGraph compiled = CompileOk();
            Dictionary<string, ControlGraphInput> inputs = Inputs(compiled);
            List<string> expected = new();
            for (int k = 0; k < 3; k++)
            {
                expected.Add(ChannelRequestNames.Strand("pads", "level", k));
                expected.Add(ChannelRequestNames.Strand("pads", "tint", k));
                expected.Add(ChannelRequestNames.Strand("pads", "gate", k));
                expected.Add(ChannelRequestNames.StrandBegin("pads", k, "level"));
            }
            Assert.That(inputs.Keys.OrderBy(k => k), Is.EqualTo(expected.OrderBy(k => k)));
            Assert.That(inputs[ChannelRequestNames.Strand("pads", "tint", 2)].ValueType, Is.EqualTo(ControlValueType.Color));
            Assert.That(inputs[ChannelRequestNames.StrandBegin("pads", 1, "level")].Kind, Is.EqualTo(ControlSignalKind.Event));

            // Lane order: lane k reads strand k, end to end through Channel Signals.
            MakeHub(Row("pads", "level, tint:color", initial: 4, maximum: 8));
            Reader(compiled);
            ChannelWriter writer = Writer("pads");
            Next(_ =>
            {
                for (int k = 0; k < 3; k++)
                    writer.Set(writer.Begin(), Field("pads", "level"), 0.1f * (k + 1));
            });
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));
            for (int k = 0; k < 3; k++)
            {
                Assert.That(Target.TryGetOutput($"level.{k}", out float level), Is.True);
                Assert.That(level, Is.EqualTo(0.1f * (k + 1)).Within(1e-6f), $"lane {k}");
                Assert.That(Target.TryGetOutput($"gate.{k}", out float gate), Is.True);
                Assert.That(gate, Is.EqualTo(1f));
            }
            Object.DestroyImmediate(compiled);
        }

        [Test]
        public void ChannelStrands_AStreamBeyondK_IsReportedOnTheTarget()
        {
            ChannelStrandsNode node = Node<ChannelStrandsNode>("pads", "level");
            Set(node, ChannelStrandsNode.StrandsOption, 2);
            node.DefineNode();
            Output(node, "level", "level.{i}", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            CompiledControlGraph compiled = CompileOk();
            MakeHub(Row("pads", "level", initial: 4, maximum: 8));
            Reader(compiled);
            ChannelWriter writer = Writer("pads");
            Next(_ =>
            {
                writer.Begin();
                writer.Begin();
            });
            Assert.That(Target.Problems, Is.Empty);
            Next(_ => writer.Begin());
            Assert.That(CountOf("beyond the 2 strands"), Is.EqualTo(1), string.Join("\n", Target.Problems));
            Object.DestroyImmediate(compiled);
        }

        [TestCase(0)]
        [TestCase(65)]
        public void ChannelStrands_OutOfRange_IsANodeError(int strands)
        {
            ChannelStrandsNode node = Node<ChannelStrandsNode>("pads", "level");
            Set(node, ChannelStrandsNode.StrandsOption, strands);
            node.DefineNode();
            Output(node, "Gate", "gate.{i}", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.False);
            Assert.That(string.Join("\n", compilation.Errors.Select(e => e.Message)), Does.Contain("read 1 to 64 strands"));
        }

        // ---------------------------------------------------------------- Stream

        [Test]
        public void Stream_CompilesToTheRequestsOfStreamSignals()
        {
            StreamNode node = new();
            _graph.AddNode(node);
            Set(node, ChannelSchemaNode.SchemaOption, ChannelSchemas.EmptyName);
            Set(node, ChannelSchemaNode.FieldsOption, "level, tint:color");
            Set(node, StreamNode.PayloadOption, "level");
            node.DefineNode();
            Assert.That(PortNames(node), Is.EqualTo(new[] { "level", "tint", "Gate", "Active", "Age", "Release", "Begin", "End" }));
            Assert.That(node.GetOutputPortByName("tint").DataType, Is.EqualTo(typeof(Color)));
            Assert.That(node.LaneKeys, Is.Null, "one lane: every pooled object runs the graph for its own stream");

            Output(node, "level", "level", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "tint", "tint", ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            Output(node, "Release", "release", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            Output(node, "Begin", "begin", ControlSignalKind.Event, ControlValueTypeOption.Float);
            Output(node, "End", "end", ControlSignalKind.Event, ControlValueTypeOption.Float);
            CompiledControlGraph compiled = CompileOk();
            Assert.That(Inputs(compiled).Keys.OrderBy(k => k), Is.EqualTo(new[]
            {
                ChannelRequestNames.Stream("begin", "level"),
                ChannelRequestNames.Stream("end"),
                ChannelRequestNames.Stream("level"),
                ChannelRequestNames.Stream("release"),
                ChannelRequestNames.Stream("tint"),
            }.OrderBy(k => k)));
            Assert.That(Inputs(compiled)[ChannelRequestNames.Stream("tint")].ValueType, Is.EqualTo(ControlValueType.Color));
            Object.DestroyImmediate(compiled);
        }

        [Test]
        public void TheNodes_AreFoundByTheGraphTools()
        {
            foreach (System.Type type in new[] { typeof(ChannelSummaryNode), typeof(ChannelStrandsNode), typeof(StreamNode) })
            {
                Assert.That(TypeCache.GetTypesDerivedFrom<ControlSourceNode>(), Does.Contain(type));
                Assert.That(TypeCache.GetTypesWithAttribute<UseWithGraphAttribute>(), Does.Contain(type));
            }
        }
    }
}
