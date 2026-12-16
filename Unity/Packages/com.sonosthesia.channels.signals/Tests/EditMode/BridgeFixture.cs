using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Signals;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Signals.Tests
{
    /// <summary>
    /// What the bridge's tests share: a hub on a manual clock, graphs made in code whose every
    /// input goes straight to an output of the same name, a target with <see cref="ChannelSignals"/>
    /// under the hub, and frames run as Unity runs them (the hub steps, the bridge refreshes, the
    /// target evaluates).
    /// </summary>
    public abstract class BridgeFixture
    {
        protected const double Frame = 1.0 / 60.0;

        private readonly List<Object> _made = new();
        protected ControlChannelHub Hub;
        protected ControlSignalTarget Target;
        protected ChannelSignals Signals;
        protected double Time;

        [TearDown]
        public void TearDownFixture()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            Hub = null;
            Target = null;
            Signals = null;
            Time = 0;
        }

        protected static ChannelDeclaration Row(string name, string fields, int initial = 16, int maximum = 1024,
            ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, float tail = 0f) =>
            new(name, ChannelSchemas.EmptyName, fields, initial, maximum, whenFull, "", tail);

        protected ControlChannelHub MakeHub(params ChannelDeclaration[] rows) => MakeHub(ChannelClockMode.Manual, rows);

        protected ControlChannelHub MakeHub(ChannelClockMode clock, params ChannelDeclaration[] rows)
        {
            GameObject root = new("hub");
            _made.Add(root);
            Hub = root.AddComponent<ControlChannelHub>();
            Hub.Configure(clock, false, rows);
            return Hub;
        }

        /// <summary>One input of a graph made in code: a request name, its kind and type.</summary>
        protected readonly struct In
        {
            public readonly string Name;
            public readonly ControlSignalKind Kind;
            public readonly int Type;

            public In(string name, ControlSignalKind kind, int type)
            {
                Name = name;
                Kind = kind;
                Type = type;
            }
        }

        protected static In Value(string name, int type = ControlValueType.Float) => new(name, ControlSignalKind.Continuous, type);
        protected static In Events(string name) => new(name, ControlSignalKind.Event, ControlValueType.Float);

        /// <summary>A graph whose inputs each go to an output of the same name.</summary>
        protected CompiledControlGraph Graph(params In[] inputs)
        {
            ControlGraphBuilder builder = new();
            foreach (In input in inputs)
            {
                int node = input.Kind == ControlSignalKind.Continuous
                    ? builder.AddInput(input.Name, input.Kind, input.Type, ControlCombine.Last)
                    : builder.AddInput(input.Name, input.Kind, input.Type);
                int output = builder.AddOutput(input.Name, input.Kind, input.Type);
                builder.Connect(node, 0, output, 0);
            }
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();
            _made.Add(graph);
            return graph;
        }

        /// <summary>A target with Channel Signals on a child of the hub (or at the root when there is no hub).</summary>
        protected ChannelSignals Reader(CompiledControlGraph graph, string name = "reader")
        {
            GameObject made = new(name);
            _made.Add(made);
            if (Hub != null)
                made.transform.SetParent(Hub.transform, false);
            Target = made.AddComponent<ControlSignalTarget>();
            Target.SetGraph(graph);
            Signals = made.AddComponent<ChannelSignals>();
            return Signals;
        }

        protected ControlChannel Channel(string name)
        {
            Assert.That(Hub.TryGetChannel(name, out ControlChannel channel), Is.True, name);
            return channel;
        }

        protected ChannelWriter Writer(string channel) => Channel(channel).CreateWriter(this);

        protected ChannelFieldHandle Field(string channel, string field) => Channel(channel).Schema.GetHandle(field);

        /// <summary>Sets the time for the writes of a frame; <see cref="Step"/> then runs the frame.</summary>
        protected void At(double time)
        {
            Time = time;
            Hub.ManualTime = time;
        }

        /// <summary>The hub steps at the time set by <see cref="At"/>, the bridge refreshes, the target evaluates.</summary>
        protected void Step()
        {
            Hub.StepManual(Time);
            Signals.Refresh();
            Target.Evaluate(ControlFrameHeader.Forward(Time, Frame));
        }

        protected void Next(Action<double> writes = null)
        {
            At(Time + Frame);
            writes?.Invoke(Time);
            Step();
        }

        protected float Float(string name)
        {
            Assert.That(Target.TryGetInputValue(name, out float value), Is.True, $"'{name}' is available");
            return value;
        }

        protected T Get<T>(string name) where T : unmanaged
        {
            Assert.That(Target.TryGetInputValue(name, out T value), Is.True, $"'{name}' is available");
            return value;
        }

        protected bool Available(string name) => Target.TryGetInputValue(name, out float _) ||
                                                 Target.TryGetInputValue(name, out Vector2 _) ||
                                                 Target.TryGetInputValue(name, out Vector3 _) ||
                                                 Target.TryGetInputValue(name, out Quaternion _) ||
                                                 Target.TryGetInputValue(name, out Color _);

        /// <summary>The events of an event input in the last evaluation, as (offset, payload).</summary>
        protected List<(float offset, float payload)> EventsOf(string name)
        {
            ControlGraphExecutor executor = Target.Executor;
            Assert.That(executor.TryGetOutputIndex(name, out int output), Is.True, name);
            List<(float, float)> events = new();
            for (int e = 0; e < executor.GetOutputEventCount(output); e++)
            {
                ReadOnlySpan<float> payload = executor.GetOutputEvent(output, e, out float offset);
                events.Add((offset, payload[0]));
            }
            return events;
        }

        protected static long Allocated(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        /// <summary>The fewest managed bytes over a few runs of <paramref name="window"/> (*GC Allocated In Frame*).</summary>
        protected static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, Allocated(window));
            return smallest;
        }

        protected int CountOf(string problemPart)
        {
            int count = 0;
            foreach (string problem in Target.Problems)
                if (problem.Contains(problemPart))
                    count++;
            return count;
        }
    }
}
