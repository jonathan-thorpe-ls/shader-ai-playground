using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlGraphExecutorTests
    {
        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        [Test]
        public void Remap_UsesUnconnectedInputDefaults()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int remap = builder.AddOperation(ControlOpcode.Remap, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, remap, "In");
            builder.SetInputDefault(remap, "In Min", -45f);
            builder.SetInputDefault(remap, "In Max", -15f);
            builder.SetInputDefault(remap, "Out Min", 1f);
            builder.SetInputDefault(remap, "Out Max", 4f);
            builder.Connect(remap, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, -30f);
            executor.Evaluate(ControlTestGraphs.Initial());

            Assert.That(executor.GetFloat(0), Is.EqualTo(2.5f).Within(1e-5f));
        }

        [Test]
        public void VectorAdd_AddsComponentWise()
        {
            var builder = new ControlGraphBuilder();
            int a = builder.AddInput("a", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int b = builder.AddInput("b", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Vector3);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Vector3);
            builder.Connect(a, 0, add, 0);
            builder.Connect(b, 0, add, 1);
            builder.Connect(add, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, new Vector3(1, 2, 3));
            executor.SetInput(1, new Vector3(10, 20, 30));
            executor.Evaluate(ControlTestGraphs.Initial());

            Assert.That(executor.GetOutput<Vector3>(0), Is.EqualTo(new Vector3(11, 22, 33)));
        }

        [Test]
        public void SplitThenCompose_RoundTripsColor()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("c", ControlSignalKind.Continuous, ControlValueType.Color);
            int split = builder.AddOperation(ControlOpcode.Split, ControlValueType.Color);
            int compose = builder.AddOperation(ControlOpcode.Compose, ControlValueType.Color);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Color);
            builder.Connect(input, 0, split, 0);
            for (int c = 0; c < 4; c++)
                builder.Connect(split, 3 - c, compose, c);
            builder.Connect(compose, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, new Color(0.1f, 0.2f, 0.3f, 0.4f));
            executor.Evaluate(ControlTestGraphs.Initial());

            Color result = executor.GetOutput<Color>(0);
            Assert.That(result.r, Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(result.a, Is.EqualTo(0.1f).Within(1e-6f));
        }

        [Test]
        public void FromEuler_MatchesUnity()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("euler", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int fromEuler = builder.AddOperation(ControlOpcode.FromEuler, ControlValueType.Quaternion);
            int output = builder.AddOutput("rotation", ControlSignalKind.Continuous, ControlValueType.Quaternion);
            builder.Connect(input, 0, fromEuler, 0);
            builder.Connect(fromEuler, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            var euler = new Vector3(30, 45, 60);
            executor.SetInput(0, euler);
            executor.Evaluate(ControlTestGraphs.Initial());

            Quaternion result = executor.GetOutput<Quaternion>(0);
            Assert.That(Quaternion.Angle(result, Quaternion.Euler(euler)), Is.LessThan(0.01f));
        }

        [Test]
        public void Smooth_IntegratesOnlyOnForwardFramesAndResetsOnSeek()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int smooth = builder.AddOperation(ControlOpcode.Smooth, ControlValueType.Float, 0, new[] { 0.5f });
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, smooth, 0);
            builder.Connect(smooth, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, 0f);
            executor.Evaluate(ControlTestGraphs.Initial());
            executor.SetInput(0, 1f);
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            float afterForward = executor.GetFloat(0);
            Assert.That(afterForward, Is.EqualTo(1f - Mathf.Exp(-0.1f / 0.5f)).Within(1e-5f));

            executor.Evaluate(ControlTestGraphs.Reverse(0.05, -0.05));
            Assert.That(executor.GetFloat(0), Is.EqualTo(afterForward), "reverse frames do not integrate");

            executor.Evaluate(ControlTestGraphs.Seek(3));
            Assert.That(executor.GetFloat(0), Is.EqualTo(1f), "a seek snaps to the input");
            Assert.That(executor.LastResetReason, Is.EqualTo(ControlDiscontinuity.Seek));
        }

        [Test]
        public void Delay_ReturnsValueFromDelayTimeAgo()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int delay = builder.AddOperation(ControlOpcode.Delay, ControlValueType.Float, 0, new[] { 0.25f, 120f });
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, delay, 0);
            builder.Connect(delay, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            const double dt = 1.0 / 60.0;
            executor.SetInput(0, 0f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int frame = 1; frame <= 60; frame++)
            {
                double time = frame * dt;
                executor.SetInput(0, (float)time);
                executor.Evaluate(ControlTestGraphs.Forward(time, dt));
            }

            Assert.That(executor.GetFloat(0), Is.EqualTo(0.75f).Within(0.02f));
        }

        [Test]
        public void SwitchN_RoutesToIndexedOutputAndHoldsOthers()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int index = builder.AddInput("index", ControlSignalKind.Continuous, ControlValueType.Float);
            int switchN = builder.AddOperation(ControlOpcode.SwitchN, ControlValueType.Float, 3);
            builder.Connect(input, switchN, "In");
            builder.Connect(index, switchN, "Index");
            for (int o = 0; o < 3; o++)
            {
                int output = builder.AddOutput($"out{o}", ControlSignalKind.Continuous, ControlValueType.Float);
                builder.Connect(switchN, o, output, 0);
            }
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, 5f);
            executor.SetInput(1, 1f);
            executor.Evaluate(ControlTestGraphs.Initial());
            executor.SetInput(0, 7f);
            executor.SetInput(1, 2f);
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));

            Assert.That(executor.GetFloat(0), Is.EqualTo(5f), "a reset seeds every held output with the input");
            Assert.That(executor.GetFloat(1), Is.EqualTo(5f), "deselected outputs hold");
            Assert.That(executor.GetFloat(2), Is.EqualTo(7f));
        }
    }
}
