using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEditor.Compilation;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// The measurements of plan M11 on Unity's side (<c>Docs/Link/Design.md</c> §25.14):
    /// <list type="bullet">
    /// <item>what one evaluation of a graph costs by its size, on the graphs that
    /// <c>Link/Hub/channels/tests/m11_cost.rs</c> times in the hub's engine, made by the same rule;</item>
    /// <item>a step of <see cref="LinkGraphMap"/> beside a step of Control Channels' <see cref="ChannelMap"/>
    /// doing the same four things (two remaps, a curve, a constant), on a hub of a manual clock, each
    /// against a rig with no operation, and what each allocates.</item>
    /// </list>
    /// Explicit: they measure the machine. Reports in <c>Temp/LinkPerformance</c>.
    /// </summary>
    [Explicit, Category("LinkPerformance")]
    public sealed class LinkGraphCostTests
    {
        private const int Streams = 100;
        private const int Warm = 100;
        private const int Rounds = 2000;
        private static readonly int[] Sizes = { 1, 4, 16, 64, 256 };
        private static readonly string[] SceneGraphs = { "strike glow", "touch level", "pad glow", "pad centred", "pad echo" };

        private static string Reports
        {
            get
            {
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "LinkPerformance"));
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        private static string Num(double v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ evaluation by size

        private static LinkGraphSchema ChainIn() => new("chainIn", new[] { ("x", LinkGraphType.Float, LinkGraphMode.Changing) });
        private static LinkGraphSchema ChainOut() => new("chainOut", new[] { ("y", LinkGraphType.Float, LinkGraphMode.Changing) });

        /// <summary>The rule of <c>m11_cost.rs</c>: math is multiply by 1.001 and add 0.001 in turn; time is Smooth (0.05, 0.1).</summary>
        private static LinkGraph Chain(string kind, int n)
        {
            StringBuilder nodes = new();
            StringBuilder wires = new();
            nodes.Append(@"{ ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""stream"", ""type"": ""stream"" }, { ""id"": ""destination"", ""type"": ""destination"" }");
            string last = "source.x";
            for (int k = 0; k < n; k++)
            {
                string id = "n" + k;
                string input;
                if (kind == "math")
                {
                    bool multiply = k % 2 == 0;
                    nodes.Append($@", {{ ""id"": ""{id}"", ""type"": ""{(multiply ? "multiply" : "add")}"", ""inputs"": {{ ""b"": {(multiply ? "1.001" : "0.001")} }} }}");
                    input = "a";
                }
                else
                {
                    nodes.Append($@", {{ ""id"": ""{id}"", ""type"": ""smooth"", ""options"": {{ ""rise"": 0.05, ""fall"": 0.1 }} }}");
                    input = "value";
                }
                if (wires.Length > 0) wires.Append(", ");
                wires.Append($@"{{ ""from"": ""{last}"", ""to"": ""{id}.{input}"" }}");
                last = id + ".value";
            }
            if (wires.Length > 0) wires.Append(", ");
            wires.Append($@"{{ ""from"": ""{last}"", ""to"": ""destination.y"" }}");
            return LinkGraph.Parse($@"{{ ""nodes"": [ {nodes} ], ""wires"": [ {wires} ] }}");
        }

        /// <summary>Nanoseconds for one evaluation of one stream, over <see cref="Rounds"/> steps of <see cref="Streams"/> streams.</summary>
        private static double Time(LinkGraph g, LinkGraphSchema from, LinkGraphSchema to)
        {
            LinkCompiledGraph c = LinkCompiledGraph.Compile(g, from, to);
            Assert.That(c.Errors, Is.Empty, string.Join("; ", c.Errors));
            float[][] rows = new float[Streams][];
            float[][] states = new float[Streams][];
            for (int s = 0; s < Streams; s++)
            {
                rows[s] = (float[])c.Template.Clone();
                states[s] = new float[c.StateWidth];
            }
            int source = c.SourceWidth;
            bool sink = false;
            void Step(int k)
            {
                LinkGraphContext x = new() { Age = k * 0.01f, Dt = 0.01f };
                for (int s = 0; s < Streams; s++)
                {
                    float[] row = rows[s];
                    float v = k * 0.037f + s * 0.11f;
                    v -= MathF.Floor(v);
                    for (int q = 0; q < source; q++) row[q] = v;
                    sink ^= c.Evaluate(row, states[s], x);
                }
            }
            for (int k = 0; k < Warm; k++) Step(k);
            Stopwatch watch = Stopwatch.StartNew();
            for (int k = Warm; k < Warm + Rounds; k++) Step(k);
            watch.Stop();
            if (sink) Debug.Log("");
            return watch.Elapsed.TotalMilliseconds * 1e6 / ((double)Rounds * Streams);
        }

        [Test]
        public void M11_TheCostOfAnEvaluationByGraphSize()
        {
            StringBuilder report = new();
            report.AppendLine($"M11 Unity engine ({CompilationPipeline.codeOptimization} code, the Editor's Mono): {Streams} streams x {Rounds} steps; ns for one evaluation of one stream");
            report.AppendLine("graph\tnodes\tns\tns a node");
            foreach (string kind in new[] { "math", "time" })
                foreach (int n in Sizes)
                {
                    LinkGraph g = Chain(kind, n);
                    double ns = Time(g, ChainIn(), ChainOut());
                    report.AppendLine($"{kind} {n}\t{g.Nodes.Count}\t{Num(ns)}\t{Num(ns / n, "0.00")}");
                }
            foreach (string name in SceneGraphs)
            {
                string path = Path.Combine(LinkGraphTestFiles.Link, "Graphs", name + ".linkgraph.json");
                Assert.That(LinkGraphFile.TryParse(File.ReadAllText(path), out LinkGraphFile file, out string problem), Is.True, problem);
                double ns = Time(file.Graph, file.From, file.To);
                report.AppendLine($"{name}\t{file.Graph.Nodes.Count}\t{Num(ns)}\t{Num(ns / file.Graph.Nodes.Count, "0.00")}");
            }
            File.WriteAllText(Path.Combine(Reports, "m11_evaluation.txt"), report.ToString());
            Debug.Log(report.ToString());
        }

        // ------------------------------------------------------------------ a step beside Map

        private const string InFields = "x, y, z, gain:fixed";
        private const string OutFields = "level, size, glow, key:fixed";

        /// <summary>What the Map below does, as a graph: x remapped, y through the default keys (EaseInOut), z remapped down, a constant key.</summary>
        private const string Graph = @"{
          ""nodes"": [
            { ""id"": ""source"", ""type"": ""source"" },
            { ""id"": ""stream"", ""type"": ""stream"" },
            { ""id"": ""destination"", ""type"": ""destination"" },
            { ""id"": ""level"", ""type"": ""remap"", ""options"": { ""in"": [0, 1], ""out"": [0.2, 1] } },
            { ""id"": ""size"", ""type"": ""curve"", ""options"": { ""in"": [0, 1], ""out"": [0, 1] } },
            { ""id"": ""glow"", ""type"": ""remap"", ""options"": { ""in"": [0, 1], ""out"": [1, 0] } },
            { ""id"": ""key"", ""type"": ""constant"", ""options"": { ""value"": 60 } }
          ],
          ""wires"": [
            { ""from"": ""source.x"", ""to"": ""level.value"" },
            { ""from"": ""level.value"", ""to"": ""destination.level"" },
            { ""from"": ""source.y"", ""to"": ""size.value"" },
            { ""from"": ""size.value"", ""to"": ""destination.size"" },
            { ""from"": ""source.z"", ""to"": ""glow.value"" },
            { ""from"": ""glow.value"", ""to"": ""destination.glow"" },
            { ""from"": ""key.value"", ""to"": ""destination.key"" }
          ]
        }";

        private sealed class Rig
        {
            public string Name;
            public GameObject Root;
            public ControlChannelHub Hub;
            public ChannelWriter Writer;
            public ChannelFieldHandle X, Y, Z, Gain;
            public StreamId[] Live;
            public ControlChannel Out;
            public double Time;
        }

        private readonly List<Rig> _rigs = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Rig r in _rigs)
                if (r.Root != null) Object.DestroyImmediate(r.Root);
            _rigs.Clear();
        }

        private Rig Make(string name, Action<GameObject> operation)
        {
            Rig r = new() { Name = name, Root = new GameObject("cost rig " + name), Live = new StreamId[Streams] };
            r.Hub = r.Root.AddComponent<ControlChannelHub>();
            r.Hub.Configure(ChannelClockMode.Manual, false, new[]
            {
                new ChannelDeclaration("in", ChannelSchemas.EmptyName, InFields, 16, 256),
                new ChannelDeclaration("out", ChannelSchemas.EmptyName, OutFields, 16, 256)
            });
            if (operation != null)
            {
                GameObject child = new("operation");
                child.SetActive(false);
                child.transform.SetParent(r.Root.transform, false);
                operation(child);
                child.SetActive(true);
            }
            Assert.That(r.Hub.TryGetChannel("in", out ControlChannel input), Is.True);
            Assert.That(r.Hub.TryGetChannel("out", out r.Out), Is.True);
            r.Writer = input.CreateWriter(this);
            r.X = input.Schema.GetHandle("x");
            r.Y = input.Schema.GetHandle("y");
            r.Z = input.Schema.GetHandle("z");
            r.Gain = input.Schema.GetHandle("gain");
            _rigs.Add(r);
            return r;
        }

        /// <summary>One frame: every stream's three changing fields set, then the hub stepped.</summary>
        private static void Frame(Rig r, int frame)
        {
            r.Time += 1.0 / 100.0;
            r.Hub.ManualTime = r.Time;
            for (int s = 0; s < Streams; s++)
            {
                if (!r.Live[s].IsValid)
                {
                    r.Live[s] = r.Writer.Begin();
                    r.Writer.Set(r.Live[s], r.Gain, 1f);
                }
                float v = frame * 0.037f + s * 0.11f;
                v -= MathF.Floor(v);
                r.Writer.Set(r.Live[s], r.X, v);
                r.Writer.Set(r.Live[s], r.Y, 1f - v);
                r.Writer.Set(r.Live[s], r.Z, v * 0.5f);
            }
            r.Hub.StepManual(r.Time);
        }

        [Test]
        public void M11_AStepOfAGraphMapBesideAMap()
        {
            Rig none = Make("none", null);
            Rig map = Make("Map", child =>
            {
                ChannelMap m = child.AddComponent<ChannelMap>();
                m.Configure("in", "out",
                    MapAssignment.FromField("level", "x").Range(0f, 1f, 0.2f, 1f),
                    MapAssignment.FromField("size", "y").Curve(AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)),
                    MapAssignment.FromField("glow", "z").Range(0f, 1f, 1f, 0f),
                    MapAssignment.FromConstant("key", 60f));
            });
            LinkGraphMap graphMap = null;
            Rig graph = Make("LinkGraphMap", child =>
            {
                graphMap = child.AddComponent<LinkGraphMap>();
                graphMap.Configure("in", "out", null);
                graphMap.SetGraph(LinkGraph.Parse(Graph));
            });
            Assert.That(graphMap.Problems, Is.Empty, string.Join("; ", graphMap.Problems));
            Assert.That(graphMap.GraphErrors, Is.Empty);

            Rig[] rigs = { none, map, graph };
            const int frames = 600;
            int frame = 0;
            foreach (Rig r in rigs)
                for (int k = 0; k < 120; k++) Frame(r, frame + k);
            frame += 120;

            // The two operations write the same values (the streams' values sorted, field by field).
            foreach (string field in new[] { "level", "size", "glow", "key" })
            {
                List<float> Values(Rig r)
                {
                    ChannelFieldHandle h = r.Out.Schema.GetHandle(field);
                    List<float> values = new();
                    ReadOnlySpan<int> active = r.Out.ActiveStrands;
                    for (int i = 0; i < active.Length; i++) values.Add(r.Out.View(active[i]).GetFloat(h));
                    values.Sort();
                    return values;
                }
                List<float> a = Values(map), b = Values(graph);
                Assert.That(a.Count, Is.EqualTo(Streams), field);
                Assert.That(b.Count, Is.EqualTo(Streams), field);
                float worst = 0f;
                for (int i = 0; i < a.Count; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
                Assert.That(worst, Is.LessThan(2e-3f), field);
            }

            Dictionary<Rig, double> best = new();
            Dictionary<Rig, long> bytes = new();
            foreach (Rig r in rigs)
            {
                best[r] = double.MaxValue;
                bytes[r] = long.MaxValue;
            }
            Stopwatch watch = new();
            for (int attempt = 0; attempt < 5; attempt++)
                foreach (Rig r in rigs)
                {
                    using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                    long start = recorder.CurrentValue;
                    watch.Restart();
                    for (int k = 0; k < frames; k++) Frame(r, frame + k);
                    watch.Stop();
                    bytes[r] = Math.Min(bytes[r], recorder.CurrentValue - start);
                    best[r] = Math.Min(best[r], watch.Elapsed.TotalMilliseconds * 1e3 / frames);
                }

            StringBuilder report = new();
            report.AppendLine($"M11 a step of {Streams} streams, each set on three fields a frame, on a hub of a manual clock ({CompilationPipeline.codeOptimization} code); best of 5 runs of {frames} frames");
            report.AppendLine("rig\tus a frame\tus a frame over none\tns a stream\tbytes allocated in the run");
            foreach (Rig r in rigs)
            {
                double over = best[r] - best[none];
                report.AppendLine($"{r.Name}\t{Num(best[r], "0.0")}\t{Num(over, "0.0")}\t{Num(over * 1e3 / Streams, "0")}\t{bytes[r]}");
            }
            File.WriteAllText(Path.Combine(Reports, "m11_step.txt"), report.ToString());
            Debug.Log(report.ToString());
            Assert.That(bytes[graph], Is.EqualTo(0), "LinkGraphMap allocates while streams pass");
        }
    }
}
