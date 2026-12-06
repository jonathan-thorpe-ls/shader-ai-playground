using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlEventTests
    {
        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        private static ControlGraphBuilder EventPassThrough(int capacity)
        {
            var builder = new ControlGraphBuilder { EventCapacity = capacity };
            int input = builder.AddInput("in", ControlSignalKind.Event, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Event, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);
            return builder;
        }

        [Test]
        public void EventBuffer_KeepsEarliestEventsSortedAndCountsDrops()
        {
            ControlGraphExecutor executor = _graphs.Executor(EventPassThrough(4));

            for (int e = 0; e < 6; e++)
                executor.AddInputEvent(0, -0.01f * e, (float)e);
            executor.Evaluate(ControlTestGraphs.Initial());

            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(4));
            Assert.That(executor.TotalDroppedEvents, Is.EqualTo(2));
            float previous = float.NegativeInfinity;
            for (int e = 0; e < 4; e++)
            {
                ReadOnlySpan<float> payload = executor.GetOutputEvent(0, e, out float offset);
                Assert.That(offset, Is.GreaterThanOrEqualTo(previous), "events are time-sorted");
                previous = offset;
                Assert.That(payload[0], Is.EqualTo(5 - e), "the earliest events are kept");
            }
        }

        [Test]
        public void InputEvents_AreConsumedOncePerEvaluation()
        {
            ControlGraphExecutor executor = _graphs.Executor(EventPassThrough(8));

            executor.AddInputEvent(0, 0f, 1f);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(1));

            executor.ClearInputEvents();
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0));
        }

        private float[] RunEnvelope(int frameRate, double[] triggers, double[] sampleTimes)
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("trigger", ControlSignalKind.Event, ControlValueType.Float);
            int envelope = builder.AddOperation(ControlOpcode.Envelope, ControlValueType.Float, 0,
                ControlTestGraphs.Adsr(0.05f, 0.1f, 0.5f, 0.2f, 0.3f, ControlEnvelopeOverlap.Add));
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, envelope, 0);
            builder.Connect(envelope, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            var samples = new float[sampleTimes.Length];
            double dt = 1.0 / frameRate;
            int frames = (int)Math.Round(sampleTimes[sampleTimes.Length - 1] * frameRate);
            int next = 0;
            int delivered = 0;
            for (int frame = 0; frame <= frames; frame++)
            {
                double time = frame * dt;
                executor.ClearInputEvents();
                while (delivered < triggers.Length && triggers[delivered] <= time + 1e-9)
                    executor.AddInputEvent(0, (float)(triggers[delivered++] - time), 1f);
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(time, dt));
                while (next < sampleTimes.Length && Math.Abs(sampleTimes[next] - time) < 1e-9)
                    samples[next++] = executor.GetFloat(0);
            }
            Assert.That(next, Is.EqualTo(sampleTimes.Length), "every sample time is a frame time");
            return samples;
        }

        [Test]
        public void Envelope_IsFrameRateIndependent()
        {
            double[] triggers = { 0.0, 0.013, 0.4, 0.43 };
            double[] samples = { 0.1, 0.2, 0.5, 0.6, 1.0 };

            float[] slow = RunEnvelope(30, triggers, samples);
            float[] fast = RunEnvelope(120, triggers, samples);

            for (int index = 0; index < samples.Length; index++)
                Assert.That(fast[index], Is.EqualTo(slow[index]).Within(1e-4f), $"t = {samples[index]}");
            Assert.That(slow[3], Is.GreaterThan(0.5f), "overlapping voices add");
        }

        [Test]
        public void Envelope_StealsOldestVoiceWhenFull()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("trigger", ControlSignalKind.Event, ControlValueType.Float);
            int envelope = builder.AddOperation(ControlOpcode.Envelope, ControlValueType.Float, 0,
                ControlTestGraphs.Adsr(0f, 0f, 1f, 10f, 0f, voices: 2));
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, envelope, 0);
            builder.Connect(envelope, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.AddInputEvent(0, 0f, 1f);
            executor.AddInputEvent(0, 0f, 1f);
            executor.AddInputEvent(0, 0f, 1f);
            executor.Evaluate(ControlTestGraphs.Initial());

            int operation = executor.FindOperation(ControlOpcode.Envelope);
            Assert.That(executor.GetOperationActivity(operation), Is.EqualTo(2));
            Assert.That(executor.GetOperationCounter(operation), Is.EqualTo(1));
        }

        private int CountClockTicks(int frameRate, double duration, out float lastPayload)
        {
            var builder = new ControlGraphBuilder();
            int clock = builder.AddOperation(ControlOpcode.Clock, ControlValueType.Float, 0, new[] { 0f });
            builder.SetInputDefault(clock, "Interval", 0.25f);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            builder.Connect(clock, 0, counter, 0);
            int ticks = builder.AddOutput("ticks", ControlSignalKind.Event, ControlValueType.Float);
            int count = builder.AddOutput("count", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(clock, 0, ticks, 0);
            builder.Connect(counter, 0, count, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            lastPayload = -1f;
            double dt = 1.0 / frameRate;
            int frames = (int)Math.Round(duration * frameRate);
            for (int frame = 0; frame <= frames; frame++)
            {
                double time = frame * dt;
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(time, dt));
                int events = executor.GetOutputEventCount(0);
                if (events > 0)
                    lastPayload = executor.GetOutputEvent(0, events - 1, out _)[0];
            }
            return (int)executor.GetFloat(1);
        }

        [Test]
        public void Clock_TicksOnAbsoluteTimeAtAnyFrameRate()
        {
            int slow = CountClockTicks(24, 2.0, out float slowLast);
            int fast = CountClockTicks(144, 2.0, out float fastLast);

            Assert.That(slow, Is.EqualTo(9), "ticks at 0, 0.25, ... 2.0");
            Assert.That(fast, Is.EqualTo(slow));
            Assert.That(slowLast, Is.EqualTo(8f));
            Assert.That(fastLast, Is.EqualTo(8f));
        }

        [Test]
        public void Dispatch_RoundRobinSpreadsEvents()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Event, ControlValueType.Float);
            int dispatch = builder.AddOperation(ControlOpcode.Dispatch, ControlValueType.Float, 3,
                new[] { (float)ControlDispatchMode.RoundRobin, 0f });
            builder.Connect(input, 0, dispatch, 0);
            for (int o = 0; o < 3; o++)
            {
                int output = builder.AddOutput($"out{o}", ControlSignalKind.Event, ControlValueType.Float);
                builder.Connect(dispatch, o, output, 0);
            }
            ControlGraphExecutor executor = _graphs.Executor(builder);

            for (int e = 0; e < 5; e++)
                executor.AddInputEvent(0, -0.001f * (5 - e), (float)e);
            executor.Evaluate(ControlTestGraphs.Initial());

            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(2));
            Assert.That(executor.GetOutputEventCount(1), Is.EqualTo(2));
            Assert.That(executor.GetOutputEventCount(2), Is.EqualTo(1));
            Assert.That(executor.GetOutputEvent(1, 1, out _)[0], Is.EqualTo(4f));
        }

        [Test]
        public void ThresholdCrossing_FiresOnRisingEdgesWithValuePayload()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int crossing = builder.AddOperation(ControlOpcode.ThresholdCrossing, ControlValueType.Float, 0,
                new[] { 0.5f, 0f, (float)ControlEdge.Rising, (float)ControlCrossingPayload.Value, 1f });
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int output = builder.AddOutput("count", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, crossing, 0);
            builder.Connect(crossing, 0, counter, 0);
            builder.Connect(counter, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            float[] values = { 0f, 0.6f, 0.4f, 0.7f, 0.8f, 0.2f };
            for (int frame = 0; frame < values.Length; frame++)
            {
                executor.SetInput(0, values[frame]);
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame * 0.1, 0.1));
            }

            Assert.That(executor.GetFloat(0), Is.EqualTo(2f));
        }

        [Test]
        public void SampleAndHold_CapturesVectorOnTrigger()
        {
            var builder = new ControlGraphBuilder();
            int value = builder.AddInput("value", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int trigger = builder.AddInput("trigger", ControlSignalKind.Event, ControlValueType.Float);
            int hold = builder.AddOperation(ControlOpcode.SampleAndHold, ControlValueType.Vector3);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Vector3);
            builder.Connect(value, hold, "Value");
            builder.Connect(trigger, hold, "Trigger");
            builder.Connect(hold, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, new Vector3(1, 2, 3));
            executor.AddInputEvent(1, 0f, 1f);
            executor.Evaluate(ControlTestGraphs.Initial());
            executor.ClearInputEvents();
            executor.SetInput(0, new Vector3(9, 9, 9));
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));

            Assert.That(executor.GetOutput<Vector3>(0), Is.EqualTo(new Vector3(1, 2, 3)));
        }

        [Test]
        public void VectorEvents_CarryPayloadThroughMapPayload()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Event, ControlValueType.Vector3);
            int map = builder.AddOperation(ControlOpcode.MapPayload, ControlValueType.Vector3);
            builder.SetInputDefault(map, "Gain", 2f, 2f, 2f);
            builder.SetInputDefault(map, "Offset", 1f, 0f, 0f);
            int output = builder.AddOutput("out", ControlSignalKind.Event, ControlValueType.Vector3);
            builder.Connect(input, 0, map, 0);
            builder.Connect(map, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.AddInputEvent(0, 0f, new Vector3(1, 2, 3));
            executor.Evaluate(ControlTestGraphs.Initial());

            ReadOnlySpan<float> payload = executor.GetOutputEvent(0, 0, out _);
            Assert.That(payload.Length, Is.EqualTo(3));
            Assert.That(new Vector3(payload[0], payload[1], payload[2]), Is.EqualTo(new Vector3(3, 4, 6)));
        }
    }
}
