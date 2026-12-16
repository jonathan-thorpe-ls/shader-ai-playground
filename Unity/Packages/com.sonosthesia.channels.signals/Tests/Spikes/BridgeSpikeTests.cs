using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Signals.Editor;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Signals.Tests.Spikes
{
    /// <summary>
    /// The spikes of Control Channels Phase 2 (plan §5.6, M6), kept as a record. Each answers one
    /// question about the public API of Control Signals as it is, before the bridge is built on it:
    /// K1 a request source fed by a channel that grows, K2 a reset of a target's graph at a chosen
    /// evaluation, K3 the cost of many targets sharing one graph, K4 a source node in another
    /// package's editor assembly. Nothing in Control Signals is changed for them.
    /// </summary>
    public sealed class BridgeSpikeTests
    {
        private const double Frame = 1.0 / 60.0;
        private const string FixturePath = "Assets/Scenes/ControlChannels/BridgeSpikeFixture.controlgraph";

        private readonly List<Object> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _objects)
                if (made != null)
                    Object.DestroyImmediate(made);
            _objects.Clear();
            AssetDatabase.DeleteAsset(FixturePath);
        }

        // ---------------------------------------------------------------- helpers

        private CompiledControlGraph Build(ControlGraphBuilder builder)
        {
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();
            _objects.Add(graph);
            return graph;
        }

        private ControlSignalTarget Target(CompiledControlGraph graph, string name = "target")
        {
            GameObject made = new(name);
            _objects.Add(made);
            ControlSignalTarget target = made.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            return target;
        }

        private static long Allocated(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        private static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, Allocated(window));
            return smallest;
        }

        /// <summary>
        /// A request source of the spikes: claims <c>channel:&lt;name&gt;.count</c> (continuous)
        /// and <c>channel:&lt;name&gt;.begun</c> (events) for one channel, and writes them each
        /// evaluation from the channel's table. Not a component: the API under test is the
        /// interface, whoever implements it.
        /// </summary>
        private sealed class SpikeChannelSource : IControlRequestSource, IControlFrameContributor
        {
            private readonly ControlChannel _channel;
            private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
            private int _count = -1;
            private int _begun = -1;

            public SpikeChannelSource(ControlChannel channel) => _channel = channel;

            public int Resolves { get; private set; }
            public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
            public int EventCapacity => 64;

            public void Resolve(in ControlRequestContext context)
            {
                Resolves++;
                List<ControlInputDescriptor> schema = new();
                _count = _begun = -1;
                for (int i = 0; i < context.InputCount; i++)
                {
                    ControlGraphInput input = context.GetInput(i);
                    if (!ControlRequestName.IsIn(input.Name, "channel")) continue;
                    if (!ControlRequestName.TryParse(input.Name, out ControlRequestName request, out string error))
                    {
                        context.Report(error);
                        continue;
                    }
                    string signal = request.Signal;
                    int dot = signal.IndexOf('.');
                    if (dot <= 0 || signal.Substring(0, dot) != _channel.Name)
                    {
                        context.Report($"'{input.Name}': no channel '{signal}'.");
                        continue;
                    }
                    switch (signal.Substring(dot + 1))
                    {
                        case "count":
                            _count = schema.Count;
                            schema.Add(ControlInputDescriptor.Continuous<float>(input.Name));
                            break;
                        case "begun":
                            _begun = schema.Count;
                            schema.Add(ControlInputDescriptor.Event<float>(input.Name));
                            break;
                        default:
                            context.Report($"'{input.Name}': unknown signal.");
                            break;
                    }
                }
                _schema = schema.ToArray();
            }

            public void Contribute(ControlSourceBinding binding)
            {
                binding.BeginFrame();
                if (_count >= 0)
                    binding.SetContinuous(binding.GetHandle(_count), (float)_channel.LiveCount);
                if (_begun < 0) return;
                ControlInputHandle handle = binding.GetHandle(_begun);
                ReadOnlySpan<StrandEvent> begun = _channel.Begun;
                for (int i = 0; i < begun.Length; i++)
                    binding.AddEvent(handle, (float)(begun[i].Time - _channel.FrameTime), 1f);
            }
        }

        /// <summary>Writes one continuous value and a number of events, as a stream's source would.</summary>
        private sealed class SpikeStreamSource : IControlRequestSource, IControlFrameContributor
        {
            private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
            private int _level = -1;
            private int _begin = -1;

            public float Level;
            public int Begins;

            public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
            public int EventCapacity => 0;

            public void Resolve(in ControlRequestContext context)
            {
                List<ControlInputDescriptor> schema = new();
                _level = _begin = -1;
                for (int i = 0; i < context.InputCount; i++)
                {
                    ControlGraphInput input = context.GetInput(i);
                    if (input.Name == "stream:level") { _level = schema.Count; schema.Add(ControlInputDescriptor.Continuous<float>(input.Name)); }
                    else if (input.Name == "stream:begin") { _begin = schema.Count; schema.Add(ControlInputDescriptor.Event<float>(input.Name)); }
                }
                _schema = schema.ToArray();
            }

            public void Contribute(ControlSourceBinding binding)
            {
                binding.BeginFrame();
                if (_level >= 0) binding.SetContinuous(binding.GetHandle(_level), Level);
                if (_begin >= 0)
                    for (int i = 0; i < Begins; i++)
                        binding.AddEvent(binding.GetHandle(_begin), -0.001f * i, 1f);
                Begins = 0;
            }
        }

        // ---------------------------------------------------------------- K1

        private static CompiledControlGraph K1Graph(Func<ControlGraphBuilder, CompiledControlGraph> build)
        {
            ControlGraphBuilder builder = new();
            int count = builder.AddInput("channel:notes.count", ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Last);
            int begun = builder.AddInput("channel:notes.begun", ControlSignalKind.Event, ControlValueType.Float);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int outCount = builder.AddOutput("count", ControlSignalKind.Continuous, ControlValueType.Float);
            int outBegun = builder.AddOutput("begun", ControlSignalKind.Event, ControlValueType.Float);
            int outTotal = builder.AddOutput("total", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(count, 0, outCount, 0);
            builder.Connect(begun, 0, outBegun, 0);
            builder.Connect(begun, 0, counter, 0);
            builder.Connect(counter, 0, outTotal, 0);
            return build(builder);
        }

        [Test]
        public void K1_ARequestSourceFedByAGrowingChannel_WritesValuesAndEventsWithTheirOffsets_AtZeroBytes()
        {
            ManualChannelClock clock = new();
            ControlChannel channel = new("notes", ChannelSchema.Create("k1"), new ChannelSettings(4, 1024), clock);
            ChannelWriter writer = channel.CreateWriter(this);
            CompiledControlGraph graph = K1Graph(Build);
            ControlSignalTarget target = Target(graph);
            SpikeChannelSource source = new(channel);
            ControlSourceBinding binding = target.Bind(source);
            Assert.That(target.Problems, Is.Empty, string.Join("\n", target.Problems));
            Assert.That(source.Resolves, Is.GreaterThanOrEqualTo(1));
            Assert.That(binding.SchemaCount, Is.EqualTo(2), "both inputs claimed");

            ControlGraphExecutor executor = target.Executor;
            Assert.That(executor.TryGetOutputIndex("begun", out int begunOutput), Is.True);
            StreamId[] ring = new StreamId[90];
            int next = 0;
            long begins = 0;
            double time = 0;
            float[] expected = new float[3];

            // Three begins a frame at offsets of -1, -5 and -10 ms; each stream lives 30 frames, so 90
            // are live in steady state. The table grows from 4 to 128 strands while the target runs.
            void Frame(bool check)
            {
                time += BridgeSpikeTests.Frame;
                clock.Now = time;
                for (int k = 0; k < 3; k++)
                {
                    if (ring[next].IsValid) writer.End(ring[next]);
                    clock.Now = time - 0.001 - 0.0045 * k;
                    ring[next] = writer.Begin();
                    next = (next + 1) % ring.Length;
                    begins++;
                }
                clock.Now = time;
                channel.Step(time);
                target.Evaluate(ControlFrameHeader.Forward(time, BridgeSpikeTests.Frame));
                if (!check) return;
                Assert.That(target.TryGetOutput("count", out float count), Is.True);
                Assert.That(count, Is.EqualTo(channel.LiveCount));
                ReadOnlySpan<StrandEvent> begun = channel.Begun;
                Assert.That(executor.GetOutputEventCount(begunOutput), Is.EqualTo(begun.Length));
                for (int e = 0; e < begun.Length; e++)
                    expected[e] = (float)(begun[e].Time - channel.FrameTime);
                Array.Sort(expected, 0, begun.Length);
                for (int e = 0; e < begun.Length; e++)
                {
                    executor.GetOutputEvent(begunOutput, e, out float offset);
                    Assert.That(offset, Is.EqualTo(expected[e]).Within(1e-6), $"event {e}");
                }
                Assert.That(target.TryGetOutput("total", out float total), Is.True);
                Assert.That(total, Is.EqualTo(begins));
            }

            target.Evaluate(new ControlFrameHeader(0, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial));
            for (int frame = 0; frame < 60; frame++)
                Frame(check: true);
            Assert.That(channel.Capacity, Is.EqualTo(128), "the table grew under the target");
            Assert.That(channel.LiveCount, Is.EqualTo(90), "3 begins and 3 ends a frame, each stream 30 frames long");

            Action window = () =>
            {
                for (int frame = 0; frame < 100; frame++)
                    Frame(check: false);
            };
            for (int frame = 0; frame < 200; frame++)
                Frame(check: false);
            long bytes = SteadyAllocation(window);
            Frame(check: true);
            Debug.Log($"[Bridge spike K1] {bytes} bytes over 100 frames, 90 live streams, 3 begins and 3 ends a frame");
            Assert.That(bytes, Is.Zero);
            Assert.That(binding.DroppedEvents, Is.Zero);
        }

        // ---------------------------------------------------------------- K2

        [Test]
        public void K2_ASourceCanResetItsTargetsGraphAtAChosenEvaluation_AtZeroBytes()
        {
            ControlGraphBuilder builder = new();
            int begin = builder.AddInput("stream:begin", ControlSignalKind.Event, ControlValueType.Float);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int output = builder.AddOutput("total", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(begin, 0, counter, 0);
            builder.Connect(counter, 0, output, 0);
            ControlSignalTarget target = Target(Build(builder));
            SpikeStreamSource source = new();
            target.Bind(source);

            double time = 0;
            float Evaluate(int begins)
            {
                time += Frame;
                source.Begins = begins;
                target.Evaluate(ControlFrameHeader.Forward(time, Frame));
                Assert.That(target.TryGetOutput("total", out float total), Is.True);
                return total;
            }

            Assert.That(Evaluate(1), Is.EqualTo(1f));
            Assert.That(Evaluate(2), Is.EqualTo(3f));
            Assert.That(Evaluate(0), Is.EqualTo(3f), "the state carries");

            // The public executor's Reset: the next evaluation starts from fresh state.
            target.Executor.Reset(ControlDiscontinuity.Reset);
            Assert.That(Evaluate(1), Is.EqualTo(1f), "reset, then this frame's begin");
            Assert.That(target.Executor.LastResetReason, Is.EqualTo(ControlDiscontinuity.Reset));
            Assert.That(target.EffectiveClock, Is.Not.EqualTo(ControlClock.Timeline), "no Timeline frame was submitted");
            Assert.That(Evaluate(1), Is.EqualTo(2f));

            Action resetAndEvaluate = () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    target.Executor.Reset(ControlDiscontinuity.Reset);
                    time += Frame;
                    source.Begins = 1;
                    target.Evaluate(ControlFrameHeader.Forward(time, Frame));
                }
            };
            resetAndEvaluate();
            Assert.That(SteadyAllocation(resetAndEvaluate), Is.Zero);
            Assert.That(target.TryGetOutput("total", out float last), Is.True);
            Assert.That(last, Is.EqualTo(1f));
        }

        // ---------------------------------------------------------------- K3

        /// <summary>About ten operations: a continuous chain and two event operations.</summary>
        private CompiledControlGraph K3Graph()
        {
            ControlGraphBuilder builder = new();
            int level = builder.AddInput("stream:level", ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Last);
            int begin = builder.AddInput("stream:begin", ControlSignalKind.Event, ControlValueType.Float);
            int smooth = builder.AddOperation(ControlOpcode.Smooth, ControlValueType.Float, 0, new[] { 0.1f });
            int abs = builder.AddOperation(ControlOpcode.Abs, ControlValueType.Float);
            int sin = builder.AddOperation(ControlOpcode.Sin, ControlValueType.Float);
            int fract = builder.AddOperation(ControlOpcode.Fract, ControlValueType.Float);
            int invert = builder.AddOperation(ControlOpcode.Invert, ControlValueType.Float);
            int decay = builder.AddOperation(ControlOpcode.Decay, ControlValueType.Float, 0, new[] { 1f, 0f });
            int multiply = builder.AddOperation(ControlOpcode.Multiply, ControlValueType.Float);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(level, 0, smooth, 0);
            builder.Connect(smooth, 0, abs, 0);
            builder.Connect(abs, 0, sin, 0);
            builder.Connect(sin, 0, fract, 0);
            builder.Connect(fract, 0, invert, 0);
            builder.Connect(begin, 0, decay, 0);
            builder.Connect(invert, 0, multiply, 0);
            builder.Connect(decay, 0, multiply, 1);
            builder.Connect(begin, 0, counter, 0);
            builder.Connect(multiply, 0, add, 0);
            builder.Connect(counter, 0, add, 1);
            builder.Connect(add, 0, output, 0);
            return Build(builder);
        }

        [Test]
        public void K3_TheCostOfTargetsSharingOneGraph()
        {
            CompiledControlGraph graph = K3Graph();
            List<string> lines = new();
            foreach (int count in new[] { 8, 64, 256 })
            {
                ControlSignalTarget[] targets = new ControlSignalTarget[count];
                SpikeStreamSource[] sources = new SpikeStreamSource[count];
                long setup = Allocated(() =>
                {
                    for (int i = 0; i < count; i++)
                    {
                        targets[i] = Target(graph, "k3 " + i);
                        sources[i] = new SpikeStreamSource();
                        targets[i].Bind(sources[i]);
                    }
                });
                double time = 0;
                int frame = 0;
                void EvaluateAll()
                {
                    time += Frame;
                    frame++;
                    ControlFrameHeader header = ControlFrameHeader.Forward(time, Frame);
                    for (int i = 0; i < count; i++)
                    {
                        sources[i].Level = (float)Math.Sin(time + i);
                        if ((frame + i) % 30 == 0) sources[i].Begins = 1;
                        targets[i].Evaluate(header);
                    }
                }
                for (int warm = 0; warm < 100; warm++) EvaluateAll();
                double[] runs = new double[7];
                for (int run = 0; run < runs.Length; run++)
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    for (int f = 0; f < 100; f++) EvaluateAll();
                    runs[run] = watch.Elapsed.TotalMilliseconds / 100;
                }
                Array.Sort(runs);
                Action window = () => { for (int f = 0; f < 50; f++) EvaluateAll(); };
                long steady = SteadyAllocation(window);
                string line = $"{count} targets: {runs[3]:0.000} ms per frame ({runs[0]:0.000}..{runs[6]:0.000}), " +
                              $"{runs[3] * 1000.0 / count:0.00} µs per target, setup {setup / count} bytes per target " +
                              $"(target, executor, binding), steady {steady} bytes";
                lines.Add(line);
                Assert.That(steady, Is.Zero, line);
                foreach (ControlSignalTarget target in targets)
                    Object.DestroyImmediate(target.gameObject);
            }
            string report = $"[Bridge spike K3] graph of {graph.InputCount} inputs, 9 operations; " + string.Join("; ", lines) +
                            $"; {SystemInfo.processorType.Trim()}, Unity {Application.unityVersion}, " +
                            $"{UnityEditor.Compilation.CompilationPipeline.codeOptimization} code";
            Debug.Log(report);
            TestContext.WriteLine(report);
            Assert.Pass(report);
        }

        // ---------------------------------------------------------------- K4

        private static void Set<T>(INode node, string option, T value)
        {
            INodeOption target = node.GetNodeOptionByName(option);
            Assert.That(target, Is.Not.Null, option);
            Assert.That(target.TrySetValue(value), Is.True, option);
        }

        [Test]
        public void K4_ASourceNodeInAnotherPackagesEditorAssembly_IsFoundAndCompiles()
        {
            Assert.That(TypeCache.GetTypesDerivedFrom<ControlSourceNode>(), Does.Contain(typeof(ChannelSummaryNode)),
                "the graph tools find node types through the type cache, as the tooltip test does");
            Assert.That(TypeCache.GetTypesWithAttribute<UseWithGraphAttribute>(), Does.Contain(typeof(ChannelSummaryNode)));

            AssetDatabase.DeleteAsset(FixturePath);
            ControlSignalGraph graph = GraphDatabase.CreateGraph<ControlSignalGraph>(FixturePath);
            // Run with a node of its own in M6; since M8 with Channel Summary, the node it stood for.
            ChannelSummaryNode node = new();
            graph.AddNode(node);
            Set(node, ChannelNodeBase.ChannelOption, "pads");
            node.DefineNode();
            foreach ((string port, string name, ControlSignalKind kind) in new[]
                     {
                         ("Count", "count", ControlSignalKind.Continuous),
                         ("Begun", "begun", ControlSignalKind.Event),
                     })
            {
                ControlOutputNode output = new();
                graph.AddNode(output);
                Set(output, ControlOutputNode.NameOption, name);
                Set(output, ControlOutputNode.KindOption, kind);
                Set(output, ControlOutputNode.TypeOption, ControlValueTypeOption.Float);
                output.DefineNode();
                graph.Connect(node.GetOutputPortByName(port), output.GetInputPortByName(ControlOutputNode.ValuePort));
            }
            ControlGraphLayout.Apply(graph);
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(graph);
            Assert.That(compilation.Succeeded, Is.True, () => string.Join("\n", compilation.Errors.Select(e => e.Message)));
            CompiledControlGraph compiled = compilation.Result.CreateAsset();
            _objects.Add(compiled);
            List<string> inputs = Enumerable.Range(0, compiled.InputCount).Select(i => compiled.GetInput(i).Name).OrderBy(n => n).ToList();
            Assert.That(inputs, Is.EqualTo(new[] { "channel:pads.begun", "channel:pads.count" }));
            Assert.That(compiled.GetInput(compiled.TryGetInputIndex("channel:pads.begun", out int b) ? b : -1).Kind, Is.EqualTo(ControlSignalKind.Event));
        }
    }
}
