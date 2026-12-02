using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class PulseEnvelopeExecutorTests
    {
        private const string PulseName = "test.pulse";
        private const string OutputName = "test.envelope";

        [Test]
        public void Adsr_EvaluatesAllSegmentsAtAbsoluteTimelineTime()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Max,
                PulseEnvelopeScale.None));

            Assert.That(Evaluate(executor, 0.0, 1f, 1f, true), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.1, 1f, 1f, false), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.3, 1f, 1f, false), Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.5, 1f, 1f, false), Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.7, 1f, 1f, false), Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.8, 1f, 1f, false), Is.Zero.Within(0.0001f));
        }

        [Test]
        public void MaxOverlap_KeepsLargestIndependentVoice()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Max,
                PulseEnvelopeScale.Strength,
                curveSamples: new[] { 1f, 1f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 1f));

            Assert.That(Evaluate(executor, 0.0, 0.7f, 1f, true), Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.25, 0.9f, 1f, true), Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.5, 0f, 0f, false), Is.EqualTo(0.9f).Within(0.0001f));
        }

        [Test]
        public void AddOverlap_SumsScaledIndependentVoices()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Add,
                PulseEnvelopeScale.Strength,
                curveSamples: new[] { 1f, 1f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 1f));

            Assert.That(Evaluate(executor, 0.0, 0.7f, 1f, true), Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.25, 0.4f, 1f, true), Is.EqualTo(1.1f).Within(0.0001f));
            Assert.That(Evaluate(executor, 1.0, 0f, 0f, false), Is.EqualTo(0.4f).Within(0.0001f));
        }

        [Test]
        public void Envelope_CapturesMagnitudeOnlyAtTrigger()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Add,
                PulseEnvelopeScale.Magnitude,
                curveSamples: new[] { 1f, 1f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 1f));

            Assert.That(Evaluate(executor, 0.0, 0f, 0.5f, true), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(Evaluate(executor, 0.5, 1f, 2f, false), Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void CustomCurve_InterpolatesCompiledSamples()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Max,
                PulseEnvelopeScale.None,
                curveSamples: new[] { 0f, 1f, 0f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 2f));

            Assert.That(Evaluate(executor, 0.0, 1f, 1f, true), Is.Zero.Within(0.0001f));
            Assert.That(Evaluate(executor, 0.5, 0f, 0f, false), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(Evaluate(executor, 1.0, 0f, 0f, false), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(Evaluate(executor, 1.5, 0f, 0f, false), Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void Discontinuity_ClearsActiveEnvelopeVoices()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Add,
                PulseEnvelopeScale.None,
                curveSamples: new[] { 1f, 1f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 1f));

            Evaluate(executor, 0.0, 1f, 1f, true);
            Assert.That(Evaluate(executor, 0.5, 1f, 1f, false, true),
                Is.Zero.Within(0.0001f));
        }

        [Test]
        public void Executor_WarmedEnvelopeEvaluationDoesNotAllocate()
        {
            ControlGraphExecutor executor = CreateExecutor(Envelope(
                PulseEnvelopeOverlap.Add,
                PulseEnvelopeScale.Strength,
                curveSamples: new[] { 1f, 0f },
                mode: PulseEnvelopeMode.CustomCurve,
                duration: 0.5f));
            Evaluate(executor, 0.0, 1f, 1f, true);

            ControlSignalFrame frame = Frame(0.25, 0f, 0f, false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 100; index++)
                executor.Evaluate(frame);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
        }

        private static ControlGraphExecutor CreateExecutor(PulseEnvelopeRuntimeData envelope)
        {
            ControlSignalProfile profile = Profile();
            CompiledControlGraph graph = ScriptableObject.CreateInstance<CompiledControlGraph>();
            graph.Configure(
                profile,
                new[]
                {
                    new ControlOperation
                    {
                        Kind = ControlOperationKind.PulseStrengthSource,
                        OutputType = ControlSignalType.Pulse,
                        InputA = -1,
                        InputB = -1,
                        SourceIndex = 0
                    },
                    new ControlOperation
                    {
                        Kind = ControlOperationKind.PulseEnvelope,
                        OutputType = ControlSignalType.Continuous,
                        InputA = 0,
                        InputB = 0,
                        StateOffset = 0,
                        StateComponentCount = envelope.MaximumVoices * 2,
                        PulseEnvelope = envelope
                    }
                },
                new[]
                {
                    new ControlGraphOutput
                    {
                        Name = OutputName,
                        Id = ControlSignalId.FromString(OutputName).Value,
                        OperationIndex = 1,
                        Type = ControlSignalType.Continuous
                    }
                },
                envelope.MaximumVoices * 2,
                0);
            return new ControlGraphExecutor(graph);
        }

        private static PulseEnvelopeRuntimeData Envelope(
            PulseEnvelopeOverlap overlap,
            PulseEnvelopeScale scale,
            float[] curveSamples = null,
            PulseEnvelopeMode mode = PulseEnvelopeMode.Adsr,
            float duration = 0f)
        {
            return new PulseEnvelopeRuntimeData
            {
                Mode = mode,
                Overlap = overlap,
                Scale = scale,
                Attack = 0.2f,
                Decay = 0.2f,
                SustainLevel = 0.4f,
                Sustain = 0.2f,
                Release = 0.2f,
                Duration = duration,
                MaximumVoices = 4,
                CurveSamples = curveSamples ?? Array.Empty<float>()
            };
        }

        private static float Evaluate(
            ControlGraphExecutor executor,
            double time,
            float strength,
            float magnitude,
            bool started,
            bool discontinuous = false)
        {
            executor.Evaluate(Frame(time, strength, magnitude, started, discontinuous));
            Assert.That(executor.TryGetOutput(0, out float value, out _), Is.True);
            return value;
        }

        private static ControlSignalFrame Frame(
            double time,
            float strength,
            float magnitude,
            bool started,
            bool discontinuous = false)
        {
            return new ControlSignalFrame(
                Profile(),
                time,
                1.0 / 120.0,
                ControlPlaybackDirection.Forward,
                discontinuous,
                Array.Empty<float>(),
                Array.Empty<byte>(),
                new[] { strength },
                new[] { magnitude },
                new[] { (byte)(started ? 1 : 0) });
        }

        private static ControlSignalProfile Profile()
        {
            return new ControlSignalProfile(
                "Pulse Envelope Tests",
                Array.Empty<ControlSignalDescriptor>(),
                new[]
                {
                    new ControlSignalDescriptor
                    {
                        Name = PulseName,
                        Type = ControlSignalType.Pulse
                    }
                });
        }
    }
}
