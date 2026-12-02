using System.IO;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlSignalGraphCompilerTests
    {
        private const string Root = "Assets/Phase7TestOutput";
        private const string AssetPath = Root + "/Test.controlgraph";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "Phase7TestOutput");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(AssetPath);
            if (AssetDatabase.IsValidFolder(Root))
                AssetDatabase.DeleteAsset(Root);
        }

        [Test]
        public void Importer_ProducesFlatRuntimeGraph()
        {
            ControlSignalGraph graph = GraphDatabase.CreateGraph<ControlSignalGraph>(AssetPath);
            graph.UndoBeginRecordGraph("Build Phase 7 test graph");

            var source = new ContinuousSignalInputNode { Position = new Vector2(0, 0) };
            var remap = new RemapNode { Position = new Vector2(250, 0) };
            var output = new FloatControlOutputNode { Position = new Vector2(500, 0) };
            graph.AddNode(source);
            graph.AddNode(remap);
            graph.AddNode(output);

            source.GetNodeOptionByName("Signal").TrySetValue("provider.test");
            output.GetNodeOptionByName("Name").TrySetValue("consumer.test");
            graph.Connect(
                source.GetOutputPortByName("Value"),
                remap.GetInputPortByName("A"));
            graph.Connect(
                remap.GetOutputPortByName("Value"),
                output.GetInputPortByName("Value"));

            GraphDatabase.SaveGraph(graph);
            graph.UndoEndRecordGraph();
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);

            var runtime = AssetDatabase.LoadMainAssetAtPath(AssetPath)
                as CompiledControlGraph;

            Assert.That(runtime, Is.Not.Null);
            Assert.That(runtime.OperationCount, Is.EqualTo(2));
            Assert.That(runtime.OutputCount, Is.EqualTo(1));
            Assert.That(runtime.Profile.ContinuousCount, Is.EqualTo(1));
            Assert.That(runtime.GetOutput(0).Name, Is.EqualTo("consumer.test"));
            Assert.That(
                runtime.Profile.GetContinuous(0).Name,
                Is.EqualTo("provider.test"));
        }

        [Test]
        public void Importer_CompilesMixedScalarToColorGraph()
        {
            string path = Root + "/Typed.controlgraph";
            ControlSignalGraph graph = GraphDatabase.CreateGraph<ControlSignalGraph>(path);
            graph.UndoBeginRecordGraph("Build typed Phase 8 graph");

            var hue = new ConstantNode { Position = new Vector2(0, 0) };
            var saturation = new ConstantNode { Position = new Vector2(0, 80) };
            var value = new ConstantNode { Position = new Vector2(0, 160) };
            var hsv = new HsvNode { Position = new Vector2(300, 80) };
            var output = new ColorControlOutputNode { Position = new Vector2(600, 80) };
            graph.AddNode(hue);
            graph.AddNode(saturation);
            graph.AddNode(value);
            graph.AddNode(hsv);
            graph.AddNode(output);
            hue.GetNodeOptionByName("Value").TrySetValue(0f);
            saturation.GetNodeOptionByName("Value").TrySetValue(1f);
            value.GetNodeOptionByName("Value").TrySetValue(1f);
            output.GetNodeOptionByName("Name").TrySetValue("typed.color");
            graph.Connect(hue.GetOutputPortByName("Value"), hsv.GetInputPortByName("Hue"));
            graph.Connect(saturation.GetOutputPortByName("Value"), hsv.GetInputPortByName("Saturation"));
            graph.Connect(value.GetOutputPortByName("Value"), hsv.GetInputPortByName("Value"));
            graph.Connect(hsv.GetOutputPortByName("Value"), output.GetInputPortByName("Value"));

            GraphDatabase.SaveGraph(graph);
            graph.UndoEndRecordGraph();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var runtime = AssetDatabase.LoadMainAssetAtPath(path) as CompiledControlGraph;
            Assert.That(runtime, Is.Not.Null);
            Assert.That(runtime.OutputCount, Is.EqualTo(1));
            Assert.That(runtime.GetOutput(0).Type, Is.EqualTo(ControlSignalType.Color));
            Assert.That(runtime.GetOperation(runtime.OperationCount - 1).OutputType,
                Is.EqualTo(ControlSignalType.Color));
            AssetDatabase.DeleteAsset(path);
        }

        [Test]
        public void Importer_CompilesPulseEnvelopeCurveAndVoiceState()
        {
            string path = Root + "/PulseEnvelope.controlgraph";
            string shapePath = Root + "/PulseEnvelopeShape.asset";
            var shape = ScriptableObject.CreateInstance<PulseEnvelopeShape>();
            shape.Configure(new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.5f, 1f),
                new Keyframe(1f, 0f)));
            AssetDatabase.CreateAsset(shape, shapePath);
            ControlSignalGraph graph =
                GraphDatabase.CreateGraph<ControlSignalGraph>(path);
            graph.UndoBeginRecordGraph("Build pulse envelope test graph");

            var source = new PulseStrengthInputNode
            {
                Position = new Vector2(0, 0)
            };
            var envelope = new PulseEnvelopeNode
            {
                Position = new Vector2(280, 0)
            };
            var output = new FloatControlOutputNode
            {
                Position = new Vector2(560, 0)
            };
            graph.AddNode(source);
            graph.AddNode(envelope);
            graph.AddNode(output);

            source.GetNodeOptionByName("Signal").TrySetValue("provider.pulse");
            envelope.GetNodeOptionByName("Mode")
                .TrySetValue(PulseEnvelopeMode.CustomCurve);
            envelope.GetNodeOptionByName("Shape").TrySetValue(shape);
            envelope.GetNodeOptionByName("Duration").TrySetValue(0.75f);
            envelope.GetNodeOptionByName("Overlap")
                .TrySetValue(PulseEnvelopeOverlap.Add);
            envelope.GetNodeOptionByName("Scale")
                .TrySetValue(PulseEnvelopeScale.Magnitude);
            envelope.GetNodeOptionByName("Maximum Voices").TrySetValue(8);
            output.GetNodeOptionByName("Name").TrySetValue("consumer.envelope");

            graph.Connect(
                source.GetOutputPortByName("Value"),
                envelope.GetInputPortByName("A"));
            graph.Connect(
                envelope.GetOutputPortByName("Value"),
                output.GetInputPortByName("Value"));

            GraphDatabase.SaveGraph(graph);
            graph.UndoEndRecordGraph();
            AssetDatabase.ImportAsset(
                path,
                ImportAssetOptions.ForceSynchronousImport);

            var runtime = AssetDatabase.LoadMainAssetAtPath(path)
                as CompiledControlGraph;
            Assert.That(runtime, Is.Not.Null);
            Assert.That(runtime.OperationCount, Is.EqualTo(2));
            Assert.That(runtime.FloatStateCount, Is.EqualTo(16));
            Assert.That(runtime.TotalStateComponentCount, Is.EqualTo(16));

            ControlOperation operation = runtime.GetOperation(1);
            Assert.That(operation.Kind, Is.EqualTo(ControlOperationKind.PulseEnvelope));
            Assert.That(operation.PulseEnvelope, Is.Not.Null);
            Assert.That(operation.PulseEnvelope.Mode,
                Is.EqualTo(PulseEnvelopeMode.CustomCurve));
            Assert.That(operation.PulseEnvelope.Overlap,
                Is.EqualTo(PulseEnvelopeOverlap.Add));
            Assert.That(operation.PulseEnvelope.Scale,
                Is.EqualTo(PulseEnvelopeScale.Magnitude));
            Assert.That(operation.PulseEnvelope.CurveSamples,
                Has.Length.EqualTo(PulseEnvelopeNode.CurveSampleCount));
            Assert.That(operation.PulseEnvelope.CurveSamples[0], Is.Zero.Within(0.0001f));
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.DeleteAsset(shapePath);
        }
    }
}
