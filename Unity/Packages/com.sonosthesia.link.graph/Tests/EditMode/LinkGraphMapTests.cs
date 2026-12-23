using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// <see cref="LinkGraphMap"/> (plan M8): a graph run between two channels of a hub on a manual
    /// clock gives, step by step, what the hub's engine (<see cref="LinkGraphRun"/>, held to the
    /// fixtures) gives on the same records; a holding graph keeps its output through the release
    /// and lets it go; errors are told and the rest runs; a graph from a file; a graph changed
    /// while a stream passes; nothing allocated while streams pass.
    /// </summary>
    public sealed class LinkGraphMapTests
    {
        private const double Step = 1.0 / 64.0;

        private GameObject _root;
        private ControlChannelHub _hub;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = null;
        }

        private const string InFields = "x, gain:fixed";
        private const string OutFields = "level, peak:final, start:fixed";

        /// <summary>x smoothed, then a tracked envelope of it; the gain to start; x at the end to peak.</summary>
        private const string Graph = @"{
          ""nodes"": [
            { ""id"": ""source"", ""type"": ""source"" },
            { ""id"": ""stream"", ""type"": ""stream"" },
            { ""id"": ""destination"", ""type"": ""destination"" },
            { ""id"": ""smooth"", ""type"": ""smooth"", ""options"": { ""rise"": 0.05, ""fall"": 0.1 } },
            { ""id"": ""env"", ""type"": ""trackedEnvelope"", ""options"": { ""attack"": 0.05, ""decay"": 0.1, ""sustain"": 0.6, ""release"": 0.25 } },
            { ""id"": ""latch"", ""type"": ""latch"", ""options"": { ""at"": ""end"" } }
          ],
          ""wires"": [
            { ""from"": ""source.x"", ""to"": ""smooth.value"" },
            { ""from"": ""smooth.value"", ""to"": ""env.amplitude"" },
            { ""from"": ""env.value"", ""to"": ""destination.level"" },
            { ""from"": ""source.gain"", ""to"": ""destination.start"" },
            { ""from"": ""source.x"", ""to"": ""latch.value"" },
            { ""from"": ""latch.value"", ""to"": ""destination.peak"" }
          ]
        }";

        private LinkGraphMap Make(LinkGraph graph, float margin = 1f / 64f, int maximum = 1024)
        {
            _root = new GameObject("graph map rig");
            _hub = _root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new[]
            {
                new ChannelDeclaration("in", ChannelSchemas.EmptyName, InFields, 16, maximum),
                new ChannelDeclaration("out", ChannelSchemas.EmptyName, OutFields, 16, maximum)
            });
            GameObject child = new("map");
            child.SetActive(false);
            child.transform.SetParent(_root.transform, false);
            LinkGraphMap map = child.AddComponent<LinkGraphMap>();
            map.Configure("in", "out", null, margin);
            map.SetGraph(graph);
            child.SetActive(true);
            return map;
        }

        private ControlChannel Channel(string name) => _hub.TryGetChannel(name, out ControlChannel c) ? c : null;

        private void Frame(double time, Action write = null)
        {
            _hub.ManualTime = time;
            write?.Invoke();
            _hub.StepManual(time);
        }

        private static LinkGraphSchema In() => new("", new[] { ("x", LinkGraphType.Float, LinkGraphMode.Changing), ("gain", LinkGraphType.Float, LinkGraphMode.Fixed) });

        private static LinkGraphSchema Out() => new("", new[]
        {
            ("level", LinkGraphType.Float, LinkGraphMode.Changing), ("peak", LinkGraphType.Float, LinkGraphMode.Final), ("start", LinkGraphType.Float, LinkGraphMode.Fixed)
        });

        private static float X(double t) => 0.5f + 0.4f * (float)Math.Sin(7.0 * t);

        [Test]
        public void TheMapWritesWhatTheHubsEngineSends()
        {
            LinkGraph graph = LinkGraph.Parse(Graph);
            LinkGraphMap map = Make(graph);
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            Assert.That(map.GraphErrors, Is.Empty);

            // The hub's engine on the same records: a begin, a set at each step, a tick at each step, the end.
            LinkGraphRun run = new(graph, In(), Out(), new LinkGraphRouteSettings { Tick = 64 });
            LinkGraphRecords records = new();
            Dictionary<string, float> hubValues = new();
            bool hubLive = false;
            void Gather()
            {
                foreach (LinkGraphRecord r in records.Records)
                {
                    if (r.Kind == LinkRecordKind.Begin) hubLive = true;
                    for (int k = 0; k < r.FieldCount; k++)
                    {
                        LinkGraphRecordField f = records.FieldOf(r, k);
                        hubValues[Out().Fields[f.Index].Name] = records.Value(f, 0);
                    }
                    if (r.Kind == LinkRecordKind.End) hubLive = false;
                }
                records.Clear();
            }
            long Us(double t) => (long)Math.Round(t * 1e6);

            ControlChannel input = Channel("in"), output = Channel("out");
            ChannelWriter w = input.CreateWriter(this);
            ChannelFieldHandle x = input.Schema.GetHandle("x"), gain = input.Schema.GetHandle("gain");
            ChannelFieldHandle level = output.Schema.GetHandle("level"), peak = output.Schema.GetHandle("peak"), start = output.Schema.GetHandle("start");
            StreamId id = default;
            float[] row = new float[2];

            double t0 = 4 * Step, tEnd = 36 * Step;
            int compared = 0, inTail = 0;
            double hubEndedAt = double.NaN, mapEndedAt = double.NaN;
            for (int k = 1; k <= 80; k++)
            {
                double t = k * Step;
                Frame(t, () =>
                {
                    if (t == t0)
                    {
                        id = w.Begin();
                        w.Set(id, x, X(t));
                        w.Set(id, gain, 0.75f);
                    }
                    else if (t > t0 && t < tEnd) w.Set(id, x, X(t));
                    else if (t == tEnd)
                    {
                        w.Set(id, x, X(t));
                        w.End(id);
                    }
                });
                row[0] = X(t);
                row[1] = 0.75f;
                if (t == t0) run.OnBegin(1, Us(t), row, records);
                else if (t > t0 && t < tEnd) run.OnSet(1, Us(t), row, records);
                else if (t == tEnd) run.OnEnd(1, Us(t), row, LinkEndReasons.Released, records);
                if (t != tEnd) run.OnTick(Us(t), records);
                Gather();

                bool mapLive = output.InUse > 0;
                if (hubLive && mapLive)
                {
                    StreamView v = output.View(output.ActiveStrands[0]);
                    Assert.That(v.GetFloat(level), Is.EqualTo(hubValues["level"]).Within(1e-5f), $"level at step {k}");
                    Assert.That(v.GetFloat(start), Is.EqualTo(0.75f), "a fixed field, at the begin");
                    compared++;
                    if (v.IsReleased) inTail++;
                }
                if (t >= t0 && t < tEnd) Assert.That(mapLive && hubLive, Is.True, $"both live at step {k}");
                if (!hubLive && double.IsNaN(hubEndedAt) && t > tEnd) hubEndedAt = t;
                if (!mapLive && double.IsNaN(mapEndedAt) && t > tEnd) mapEndedAt = t;
            }
            Assert.That(compared, Is.GreaterThan(40));
            Assert.That(inTail, Is.GreaterThan(10), "compared through the release too");
            Assert.That(hubValues["peak"], Is.EqualTo(X(tEnd)).Within(1e-6f), "the hub's final field");
            Assert.That(hubEndedAt, Is.InRange(tEnd + 0.25, tEnd + 0.25 + 2 * Step + 1e-9), "the hub ends the stream at a tick past the release");
            Assert.That(mapEndedAt - hubEndedAt, Is.InRange(0.0, map.Margin + 2 * Step), "the map's output is freed within a margin of the hub's end");
            Assert.That(map.Begun, Is.EqualTo(1));
            Assert.That(map.Ended, Is.EqualTo(1));
            Assert.That(map.LetGo, Is.EqualTo(1));
        }

        [Test]
        public void TheFinalFieldIsWrittenAtTheEnd()
        {
            LinkGraphMap map = Make(LinkGraph.Parse(Graph));
            ControlChannel input = Channel("in"), output = Channel("out");
            ChannelWriter w = input.CreateWriter(this);
            ChannelFieldHandle x = input.Schema.GetHandle("x"), peak = output.Schema.GetHandle("peak");
            StreamId id = default;
            Frame(Step, () =>
            {
                id = w.Begin();
                w.Set(id, x, 0.25f);
            });
            Frame(2 * Step, () => w.Set(id, x, 0.5f));
            Frame(3 * Step, () =>
            {
                w.Set(id, x, 0.875f);
                w.End(id);
            });
            StreamView v = output.View(output.ActiveStrands[0]);
            Assert.That(v.IsReleased, Is.True, "ended, in its tail");
            Assert.That(v.GetFloat(peak), Is.EqualTo(0.875f), "the latch at the end");
            Assert.That(map.Holding, Is.EqualTo(1));
        }

        [Test]
        public void AGraphWithAnErrorSaysSoAndRunsTheRest()
        {
            LinkGraph graph = LinkGraph.Parse(Graph);
            graph.Wires.Add(new LinkGraphWire("source.x", "destination.nothing"));
            LinkGraphMap map = Make(graph);
            Assert.That(map.GraphErrors.Select(e => (e.Node, e.Port, e.Code)), Is.EqualTo(new[] { ("destination", "nothing", LinkGraphError.MissingPort) }));
            Assert.That(map.Problems.Single(), Does.StartWith("The graph has an error: destination.nothing"));
            ControlChannel input = Channel("in"), output = Channel("out");
            ChannelWriter w = input.CreateWriter(this);
            Frame(Step, () => w.Set(w.Begin(), input.Schema.GetHandle("gain"), 0.5f));
            Assert.That(output.InUse, Is.EqualTo(1));
            Assert.That(output.View(output.ActiveStrands[0]).GetFloat(output.Schema.GetHandle("start")), Is.EqualTo(0.5f));
        }

        [Test]
        public void NoGraphIsAProblem()
        {
            LinkGraphMap map = Make(null);
            Assert.That(map.Problems.Single(), Does.StartWith("No graph"));
            Assert.That(map.Compiled, Is.Null);
            ChannelWriter w = Channel("in").CreateWriter(this);
            Frame(Step, () => w.Begin());
            Assert.That(Channel("out").InUse, Is.EqualTo(1), "the output stream is begun, with its defaults");
        }

        [Test]
        public void AGraphFileAsATextAssetRuns()
        {
            LinkGraphFile file = new() { Name = "doubled", From = In(), To = Out(), Graph = LinkGraph.Parse(@"{
              ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""destination"", ""type"": ""destination"" },
                { ""id"": ""twice"", ""type"": ""multiply"", ""inputs"": { ""b"": 2 } }
              ],
              ""wires"": [ { ""from"": ""source.x"", ""to"": ""twice.a"" }, { ""from"": ""twice.value"", ""to"": ""destination.level"" } ]
            }") };
            LinkGraphMap map = Make(null);
            TextAsset text = new(file.ToText());
            try
            {
                map.SetGraph(null);
                map.SetGraphFile(text);
                map.Refresh();
                Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
                ControlChannel input = Channel("in"), output = Channel("out");
                ChannelWriter w = input.CreateWriter(this);
                Frame(Step, () => w.Set(w.Begin(), input.Schema.GetHandle("x"), 0.375f));
                Assert.That(output.View(output.ActiveStrands[0]).GetFloat(output.Schema.GetHandle("level")), Is.EqualTo(0.75f));

                // The same text in a graph asset.
                LinkGraphAsset asset = ScriptableObject.CreateInstance<LinkGraphAsset>();
                asset.SetText(file.ToText());
                Assert.That(asset.TryRead(out LinkGraph g, out LinkGraphFile f, out string problem), Is.True, problem);
                Assert.That(f.Name, Is.EqualTo("doubled"));
                Assert.That(g.Nodes.Count, Is.EqualTo(3));
                Object.DestroyImmediate(asset);
            }
            finally
            {
                Object.DestroyImmediate(text);
            }
        }

        [Test]
        public void AGraphChangedWhileAStreamPassesKeepsTheStateOfTheNodesItKeeps()
        {
            LinkGraph graph = LinkGraph.Parse(Graph);
            LinkGraphMap map = Make(graph);
            ControlChannel input = Channel("in"), output = Channel("out");
            ChannelWriter w = input.CreateWriter(this);
            ChannelFieldHandle x = input.Schema.GetHandle("x");
            StreamId id = default;
            Frame(Step, () =>
            {
                id = w.Begin();
                w.Set(id, x, 0f);
            });
            for (int k = 2; k <= 6; k++) Frame(k * Step, () => w.Set(id, x, 1f));
            Assert.That(map.TryGetPort("smooth.value", out ReadOnlySpan<float> before), Is.True);
            float smoothed = before[0];
            Assert.That(smoothed, Is.InRange(0.3f, 0.95f), "on its way to 1");

            // The envelope taken away: the level is the smoothed x itself.
            LinkGraph changed = graph.Clone();
            changed.Nodes.RemoveAll(n => n.Id == "env");
            changed.Wires.RemoveAll(wire => wire.From.StartsWith("env.") || wire.To.StartsWith("env."));
            changed.Wires.Add(new LinkGraphWire("smooth.value", "destination.level"));
            map.SetGraph(changed);
            map.Refresh();
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            // The values row of the new graph is filled at its first evaluation, at the next step.
            Frame(7 * Step, () => w.Set(id, x, 1f));
            float level = output.View(output.ActiveStrands[0]).GetFloat(output.Schema.GetHandle("level"));
            Assert.That(level, Is.GreaterThan(smoothed).And.LessThan(1f), "the smooth node went on from where it was");
            Assert.That(map.TryGetPort("smooth.value", out ReadOnlySpan<float> now), Is.True);
            Assert.That(now[0], Is.EqualTo(level));
        }

        [Test]
        public void NothingIsAllocatedWhileStreamsPass()
        {
            LinkGraphMap map = Make(LinkGraph.Parse(Graph), maximum: 256);
            ControlChannel input = Channel("in");
            ChannelWriter w = input.CreateWriter(this);
            ChannelFieldHandle x = input.Schema.GetHandle("x");
            StreamId[] live = new StreamId[64];
            int frame = 0;
            double time = 0;
            void Frames(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    frame++;
                    time += Step;
                    Frame(time, () =>
                    {
                        // Two streams begin and two end each frame; each lives 32 frames, then releases.
                        for (int k = 0; k < 2; k++)
                        {
                            int at = (frame * 2 + k) % live.Length;
                            if (live[at].IsValid) w.End(live[at]);
                            live[at] = w.Begin();
                            w.Set(live[at], x, 0.5f + 0.01f * k);
                        }
                        for (int k = 0; k < live.Length; k++)
                            if (live[k].IsValid)
                                w.Set(live[k], x, 0.5f + 0.3f * (float)Math.Sin(time + k));
                    });
                }
            }
            Frames(300);
            Assert.That(map.Begun, Is.GreaterThan(500));
            Assert.That(map.LetGo, Is.GreaterThan(400));
            long bytes = long.MaxValue;
            for (int attempt = 0; attempt < 3 && bytes > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                Frames(100);
                bytes = Math.Min(bytes, recorder.CurrentValue - start);
            }
            Assert.That(bytes, Is.EqualTo(0), "bytes allocated by 100 frames of streams begun, set, ended and held");
        }
    }
}
