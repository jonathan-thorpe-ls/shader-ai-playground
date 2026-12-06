using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlSourceTests
    {
        private sealed class TestSource : IControlSource
        {
            private readonly ControlInputDescriptor[] _schema;
            public TestSource(params ControlInputDescriptor[] schema) => _schema = schema;
            public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        }

        private sealed class FloatSlot : MonoBehaviour, IControlSlotTarget, IControlSlotWriter<float>
        {
            public float Value;
            public int Writes;

            public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info)
            {
                handle = 0;
                info = ControlSlotInfo.Continuous<float>();
                return id == ControlSignalId.FromString("value");
            }

            public void Write(int handle, in float value)
            {
                Value = value;
                Writes++;
            }
        }

        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        private ControlSignalTarget Target(ControlCombine combine, out FloatSlot slot)
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float, combine);
            int output = builder.AddOutput("value", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);
            CompiledControlGraph graph = _graphs.Build(builder);

            GameObject gameObject = _graphs.GameObject("Target");
            slot = gameObject.AddComponent<FloatSlot>();
            ControlSignalTarget target = gameObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(new ControlRoute("value", slot, "value"));
            return target;
        }

        // a = 1 (weight 1), b = 4 (weight 0.5)
        [TestCase(ControlCombine.Blend, 2f)]
        [TestCase(ControlCombine.Max, 4f)]
        [TestCase(ControlCombine.Sum, 3f)]
        [TestCase(ControlCombine.Last, 4f)]
        public void TwoSources_CombineByRule(ControlCombine combine, float expected)
        {
            ControlSignalTarget target = Target(combine, out FloatSlot slot);
            ControlSourceBinding a = target.Bind(new TestSource(ControlInputDescriptor.Continuous<float>("x")));
            ControlSourceBinding b = target.Bind(new TestSource(ControlInputDescriptor.Continuous<float>("x")));

            a.SetContinuous(a.GetHandle("x"), 1f);
            b.SetContinuous(b.GetHandle("x"), 4f, 0.5f);
            target.Evaluate(ControlTestGraphs.Initial());

            Assert.That(slot.Value, Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void BlendWeights_NormaliseWithinOneSource()
        {
            ControlSignalTarget target = Target(ControlCombine.Blend, out FloatSlot slot);
            ControlSourceBinding binding = target.Bind(new TestSource(ControlInputDescriptor.Continuous<float>("x")));
            ControlInputHandle handle = binding.GetHandle("x");

            binding.SetContinuous(handle, 2f, 0.25f);
            target.Evaluate(ControlTestGraphs.Initial());

            Assert.That(slot.Value, Is.EqualTo(2f).Within(1e-5f), "a lone weighted value is not attenuated");
        }

        [Test]
        public void UnsetInput_IsUnavailableAndUsesTypeDefault()
        {
            ControlSignalTarget target = Target(ControlCombine.Blend, out FloatSlot slot);
            ControlSourceBinding binding = target.Bind(new TestSource(ControlInputDescriptor.Continuous<float>("x")));

            binding.SetContinuous(binding.GetHandle("x"), 3f);
            target.Evaluate(ControlTestGraphs.Initial());
            Assert.That(target.IsInputAvailable(0), Is.True);

            binding.BeginFrame();
            target.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(target.IsInputAvailable(0), Is.False);
            Assert.That(slot.Value, Is.EqualTo(0f));
        }

        [Test]
        public void HandlesSurviveGraphChange()
        {
            ControlSignalTarget target = Target(ControlCombine.Blend, out FloatSlot slot);
            ControlSourceBinding binding = target.Bind(new TestSource(
                ControlInputDescriptor.Continuous<float>("unused"),
                ControlInputDescriptor.Continuous<float>("x")));
            ControlInputHandle handle = binding.GetHandle("x");

            var builder = new ControlGraphBuilder();
            int other = builder.AddInput("other", ControlSignalKind.Continuous, ControlValueType.Float);
            int input = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float);
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int output = builder.AddOutput("value", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(other, 0, add, 0);
            builder.Connect(input, 0, add, 1);
            builder.Connect(add, 0, output, 0);
            target.SetGraph(_graphs.Build(builder));

            binding.SetContinuous(handle, 7f);
            target.Evaluate(ControlTestGraphs.Initial());

            Assert.That(slot.Value, Is.EqualTo(7f));
        }

        [Test]
        public void TypeMismatchedSchemaEntry_IsReportedAndIgnored()
        {
            ControlSignalTarget target = Target(ControlCombine.Blend, out FloatSlot slot);
            ControlSourceBinding binding = target.Bind(new TestSource(ControlInputDescriptor.Continuous<Vector3>("x")));

            binding.SetContinuous(binding.GetHandle("x"), new Vector3(1, 2, 3));
            target.Evaluate(ControlTestGraphs.Initial());

            Assert.That(target.Problems, Has.Some.Contains("'x'"));
            Assert.That(target.IsInputAvailable(0), Is.False);
            Assert.That(slot.Value, Is.EqualTo(0f));
        }

        [Test]
        public void Events_AreDeliveredOnce()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("hit", ControlSignalKind.Event, ControlValueType.Float);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int output = builder.AddOutput("value", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, counter, 0);
            builder.Connect(counter, 0, output, 0);
            GameObject gameObject = _graphs.GameObject("Target");
            FloatSlot slot = gameObject.AddComponent<FloatSlot>();
            ControlSignalTarget target = gameObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(_graphs.Build(builder));
            target.SetRoutes(new ControlRoute("value", slot, "value"));
            ControlSourceBinding binding = target.Bind(new TestSource(ControlInputDescriptor.Event<float>("hit")));
            ControlInputHandle handle = binding.GetHandle("hit");

            binding.AddEvent(handle, 0f, 1f);
            binding.AddEvent(handle, 0f, 1f);
            target.Evaluate(ControlTestGraphs.Initial());
            target.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));

            Assert.That(slot.Value, Is.EqualTo(2f));
        }

        [Test]
        public void SteadyStateEvaluation_DoesNotAllocate()
        {
            var builder = new ControlGraphBuilder();
            int x = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float);
            int hit = builder.AddInput("hit", ControlSignalKind.Event, ControlValueType.Float);
            int smooth = builder.AddOperation(ControlOpcode.Smooth, ControlValueType.Float, 0, new[] { 0.2f });
            int envelope = builder.AddOperation(ControlOpcode.Envelope, ControlValueType.Float, 0,
                ControlTestGraphs.Adsr(0.01f, 0.1f, 0.5f, 0.1f, 0.2f));
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int output = builder.AddOutput("value", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(x, 0, smooth, 0);
            builder.Connect(hit, 0, envelope, 0);
            builder.Connect(smooth, 0, add, 0);
            builder.Connect(envelope, 0, add, 1);
            builder.Connect(add, 0, output, 0);
            GameObject gameObject = _graphs.GameObject("Target");
            FloatSlot slot = gameObject.AddComponent<FloatSlot>();
            ControlSignalTarget target = gameObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(_graphs.Build(builder));
            target.SetRoutes(new ControlRoute("value", slot, "value"));
            ControlSourceBinding binding = target.Bind(new TestSource(
                ControlInputDescriptor.Continuous<float>("x"),
                ControlInputDescriptor.Event<float>("hit")));
            ControlInputHandle xHandle = binding.GetHandle("x");
            ControlInputHandle hitHandle = binding.GetHandle("hit");

            void Frame(int frame)
            {
                binding.BeginFrame();
                binding.SetContinuous(xHandle, (float)(frame % 7));
                if (frame % 5 == 0)
                    binding.AddEvent(hitHandle, -0.001f, 1f);
                target.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
            }

            for (int frame = 0; frame < 10; frame++)
                Frame(frame);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 10; frame < 310; frame++)
                Frame(frame);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(slot.Writes, Is.EqualTo(310));
        }
    }
}
