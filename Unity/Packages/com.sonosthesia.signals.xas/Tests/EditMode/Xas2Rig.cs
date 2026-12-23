using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Unity.Scripting.LifecycleManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>One graph input of a test rig: a request name and what the graph expects of it.</summary>
    internal readonly struct RigInput
    {
        public readonly string Name;
        public readonly ControlSignalKind Kind;
        public readonly int ValueType;
        public readonly ControlCombine Combine;

        public RigInput(string name, ControlSignalKind kind = ControlSignalKind.Continuous,
            int valueType = ControlValueType.Float, ControlCombine combine = ControlCombine.Blend)
        {
            Name = name;
            Kind = kind;
            ValueType = valueType;
            Combine = combine;
        }

        public static implicit operator RigInput(string name) => new(name);
        public static implicit operator RigInput(Xas2Request request) => new(request.ToName(), request.Kind);
        public static RigInput Event(string name) => new(name, ControlSignalKind.Event);
    }

    /// <summary>
    /// A director, a Timeline with one XAS version 2 track, a target and a
    /// graph that passes each requested input straight to an output. Tests
    /// step the director and read what arrived.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal sealed class Xas2Rig : IDisposable
    {
        public const string FixturePath = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/conformance.xas";

        private static byte[] _fixture;
        private readonly List<Object> _objects = new();
        private readonly List<RigInput> _inputs = new();

        public Xas2Analysis Analysis { get; }
        public Xas2File File => Analysis.File;
        public TimelineAsset Timeline { get; }
        public Xas2Track Track { get; }
        public ControlSignalTarget Target { get; }
        public PlayableDirector Director { get; }
        public CompiledControlGraph Graph { get; private set; }

        public static byte[] FixtureBytes()
        {
            _fixture ??= System.IO.File.ReadAllBytes(Path.GetFullPath(FixturePath));
            return (byte[])_fixture.Clone();
        }

        public static Xas2Analysis FixtureAnalysis(string name = "Conformance") =>
            Xas2Analysis.CreateFromBytes(FixtureBytes(), name);

        public Xas2Rig(params RigInput[] inputs)
        {
            Analysis = Keep(FixtureAnalysis());
            Assert.That(Analysis.IsValid, Is.True, Analysis.Error);
            Timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            Track = Timeline.CreateTrack<Xas2Track>(null, "XAS");
            Target = Keep(new GameObject("Target")).AddComponent<ControlSignalTarget>();
            Director = Keep(new GameObject("Director")).AddComponent<PlayableDirector>();
            Director.playableAsset = Timeline;
            Director.SetGenericBinding(Track, Target);
            SetGraph(inputs);
        }

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        /// <summary>Compiles a graph with one input per request, each wired to an output named "o&lt;index&gt;".</summary>
        public static CompiledControlGraph BuildGraph(IReadOnlyList<RigInput> inputs)
        {
            var builder = new ControlGraphBuilder();
            for (int index = 0; index < inputs.Count; index++)
            {
                RigInput input = inputs[index];
                int node = builder.AddInput(input.Name, input.Kind, input.ValueType, input.Combine);
                int output = builder.AddOutput("o" + index, input.Kind, input.ValueType);
                builder.Connect(node, output, "Value");
            }
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            return result.CreateAsset();
        }

        public void SetGraph(params RigInput[] inputs)
        {
            _inputs.Clear();
            _inputs.AddRange(inputs);
            if (inputs.Length == 0)
                return;     // a rig made to look at the file before choosing its requests
            Graph = Keep(BuildGraph(_inputs));
            Target.SetGraph(Graph);
        }

        /// <summary>Plays a graph built elsewhere (from Graph Toolkit nodes); read it through <see cref="Target"/>.</summary>
        public void SetGraph(CompiledControlGraph graph)
        {
            _inputs.Clear();
            Graph = Keep(graph);
            Target.SetGraph(Graph);
        }

        /// <summary>A named continuous output of the graph.</summary>
        public T Output<T>(string name) where T : unmanaged
        {
            Assert.That(Target.TryGetOutput(name, out T value), Is.True,
                $"Output '{name}' is unavailable. Problems: {string.Join(" | ", Target.Problems)}");
            return value;
        }

        /// <summary>The events of a named output this frame.</summary>
        public int OutputEventCount(string name)
        {
            Assert.That(Target.Executor.TryGetOutputIndex(name, out int output), Is.True, name);
            return Target.Executor.GetOutputEventCount(output);
        }

        public TimelineClip AddClip(double start = 0, double duration = -1, double clipIn = 0, double timeScale = 1,
            Xas2Analysis analysis = null)
        {
            TimelineClip clip = Track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = analysis ?? Analysis;
            clip.start = start;
            clip.timeScale = timeScale;
            clip.clipIn = clipIn;
            clip.duration = duration > 0 ? duration : (Analysis.Duration - clipIn) / timeScale;
            return clip;
        }

        /// <summary>Call after adding clips, and again after changing them.</summary>
        public void Build()
        {
            Director.RebuildGraph();
        }

        /// <summary>Moves the director to a time, evaluates the Timeline and then the target.</summary>
        public void Step(double time)
        {
            Director.time = time;
            Director.Evaluate();
            Target.Evaluate();
        }

        /// <summary>Plays forward from one time to another in steps, ending exactly on the second.</summary>
        public void Play(double from, double to, double step = 1.0 / 60)
        {
            int steps = Math.Max(1, (int)Math.Ceiling((to - from) / step - 1e-9));
            for (int index = 0; index <= steps; index++)
                Step(index == steps ? to : from + index * step);
        }

        public bool Available(int input) => Target.TryGetInputValue(_inputs[input].Name, out float _);

        public float Value(int input)
        {
            Assert.That(Target.TryGetInputValue(_inputs[input].Name, out float value), Is.True,
                $"'{_inputs[input].Name}' is unavailable. Problems: {string.Join(" | ", Target.Problems)}");
            return value;
        }

        public T Value<T>(int input) where T : unmanaged
        {
            Assert.That(Target.TryGetInputValue(_inputs[input].Name, out T value), Is.True,
                $"'{_inputs[input].Name}' is unavailable. Problems: {string.Join(" | ", Target.Problems)}");
            return value;
        }

        private int Output(int input)
        {
            Assert.That(Target.Executor.TryGetOutputIndex("o" + input, out int output), Is.True);
            return output;
        }

        public int EventCount(int input) => Target.Executor.GetOutputEventCount(Output(input));

        public float EventPayload(int input, int index, out float offset) =>
            Target.Executor.GetOutputEvent(Output(input), index, out offset)[0];

        public Xas2EventView View(string stream, string label = null, string channel = null)
        {
            Xas2EventStreamInfo info = File.GetEvents(stream).Info;
            Assert.That(Xas2EventFilter.TryCreate(info, channel != null ? new[] { channel } : null,
                label != null ? new[] { label } : null, null, out Xas2EventFilter filter, out string error), Is.True, error);
            return File.GetView(stream, filter);
        }

        public void Dispose()
        {
            foreach (Object value in _objects)
            {
                if (value == null)
                    continue;
                Object.DestroyImmediate(value);
            }
            _objects.Clear();
        }
    }
}
