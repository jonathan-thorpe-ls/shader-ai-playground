using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>Builds compiled graphs for tests and destroys them afterwards.</summary>
    internal sealed class ControlTestGraphs : IDisposable
    {
        private readonly List<Object> _objects = new();

        public CompiledControlGraph Build(ControlGraphBuilder builder)
        {
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();
            _objects.Add(graph);
            return graph;
        }

        public ControlGraphExecutor Executor(ControlGraphBuilder builder) => new(Build(builder));

        public T Track<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        public GameObject GameObject(string name) => Track(new GameObject(name));

        public void Dispose()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
        }

        public static ControlFrameHeader Forward(double time, double deltaTime) =>
            ControlFrameHeader.Forward(time, deltaTime);

        public static ControlFrameHeader Initial(double time = 0) =>
            new(time, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial);

        public static ControlFrameHeader Seek(double time) =>
            new(time, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Seek);

        public static ControlFrameHeader Reverse(double time, double deltaTime) =>
            new(time, deltaTime, ControlPlaybackDirection.Reverse, ControlDiscontinuity.None);

        /// <summary>Envelope parameters with every fixed slot set, ADSR mode.</summary>
        public static float[] Adsr(
            float attack,
            float decay,
            float sustainLevel,
            float sustain,
            float release,
            ControlEnvelopeOverlap overlap = ControlEnvelopeOverlap.Max,
            ControlEnvelopeScale scale = ControlEnvelopeScale.Payload,
            int voices = 8)
        {
            var parameters = new float[ControlOpSignatures.EnvelopeFixedCount];
            parameters[ControlOpSignatures.EnvelopeMode] = (float)ControlEnvelopeMode.Adsr;
            parameters[ControlOpSignatures.EnvelopeOverlap] = (float)overlap;
            parameters[ControlOpSignatures.EnvelopeScale] = (float)scale;
            parameters[ControlOpSignatures.EnvelopeAttack] = attack;
            parameters[ControlOpSignatures.EnvelopeDecay] = decay;
            parameters[ControlOpSignatures.EnvelopeSustainLevel] = sustainLevel;
            parameters[ControlOpSignatures.EnvelopeSustain] = sustain;
            parameters[ControlOpSignatures.EnvelopeRelease] = release;
            parameters[ControlOpSignatures.EnvelopeDuration] = 1f;
            parameters[ControlOpSignatures.EnvelopeVoices] = voices;
            parameters[ControlOpSignatures.EnvelopeSampleCount] = 0;
            return parameters;
        }
    }
}
