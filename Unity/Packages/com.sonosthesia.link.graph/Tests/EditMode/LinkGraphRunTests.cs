using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Profiling;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>What the fixtures do not say: a graph changed while streams pass keeps the state of the nodes it keeps, and a steady run allocates nothing (Phase 4 rule 13).</summary>
    public sealed class LinkGraphRunTests
    {
        private static LinkGraphSchema One() => new("one", new[] { ("x", LinkGraphType.Float, LinkGraphMode.Changing) });

        private static LinkGraphSchema Level() => new("level", new[] { ("level", LinkGraphType.Float, LinkGraphMode.Changing) });

        private static LinkGraph Smoothed(float rise, string extra = null)
        {
            LinkGraph g = new();
            g.Nodes.Add(new LinkGraphNode("source", "source"));
            g.Nodes.Add(new LinkGraphNode("destination", "destination", 600));
            LinkGraphNode smooth = new("smooth", "smooth", 300);
            smooth.Options["rise"] = (double)rise;
            smooth.Options["fall"] = (double)rise;
            g.Nodes.Add(smooth);
            g.Wires.Add(new LinkGraphWire("source.x", "smooth.value"));
            if (extra == null) g.Wires.Add(new LinkGraphWire("smooth.value", "destination.level"));
            else
            {
                g.Nodes.Add(new LinkGraphNode(extra, "negate", 450));
                g.Wires.Add(new LinkGraphWire("smooth.value", $"{extra}.value"));
                g.Wires.Add(new LinkGraphWire($"{extra}.value", "destination.level"));
            }
            return g;
        }

        [Test]
        public void AGraphChangedWhileAStreamPassesKeepsTheStateOfTheNodesItKeeps()
        {
            LinkGraphRun run = new(Smoothed(0.1f), One(), Level(), new LinkGraphRouteSettings { Tick = 100 });
            LinkGraphRecords output = new();
            float[] row = { 0f };
            run.OnBegin(1, 0, row, output);
            row[0] = 1f;
            run.OnSet(1, 10_000, row, output);
            for (long t = 20_000; t <= 100_000; t += 10_000) run.OnTick(t, output);
            Assert.That(run.TryGetPort(1, "smooth.value", out ReadOnlySpan<float> before), Is.True);
            float smoothed = before[0];
            Assert.That(smoothed, Is.GreaterThan(0.3f).And.LessThan(0.9f));

            run.SetGraph(Smoothed(0.1f, "flip"), new LinkGraphRouteSettings { Tick = 100 });
            output.Clear();
            run.OnTick(100_000, output);
            Assert.That(run.TryGetPort(1, "smooth.value", out ReadOnlySpan<float> after), Is.True);
            Assert.That(after[0], Is.EqualTo(smoothed).Within(1e-6f), "the smooth node kept its state");
            Assert.That(run.TryGetPort(1, "flip.value", out ReadOnlySpan<float> flipped), Is.True);
            Assert.That(flipped[0], Is.EqualTo(-smoothed).Within(1e-6f));
        }

        [Test]
        public void ARunOfManyStreamsAllocatesNothingOnceWarm()
        {
            LinkGraphSchema from = new("touchish", new[]
            {
                ("position", LinkGraphType.Vector3, LinkGraphMode.Changing),
                ("speed", LinkGraphType.Float, LinkGraphMode.Changing),
                ("pressure", LinkGraphType.Float, LinkGraphMode.Changing)
            });
            from.WithRange("speed", 0, 2).WithRange("pressure", 0, 1);
            LinkGraphSchema to = new("note", new[]
            {
                ("pitch", LinkGraphType.Float, LinkGraphMode.Fixed),
                ("velocity", LinkGraphType.Float, LinkGraphMode.Fixed),
                ("pressure", LinkGraphType.Float, LinkGraphMode.Changing),
                ("releaseVelocity", LinkGraphType.Float, LinkGraphMode.Final)
            });
            to.WithRange("pressure", 0, 1);
            LinkGraph g = LinkGraph.Parse(@"{
              ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""stream"", ""type"": ""stream"" },
                { ""id"": ""destination"", ""type"": ""destination"", ""inputs"": { ""pitch"": 60 } },
                { ""id"": ""split"", ""type"": ""split"", ""options"": { ""type"": ""vector3"" } },
                { ""id"": ""curve"", ""type"": ""curve"", ""options"": { ""in"": [0, 2], ""out"": [0, 1] } },
                { ""id"": ""env"", ""type"": ""trackedEnvelope"", ""options"": { ""attack"": 0.01, ""decay"": 0.1, ""sustain"": 0.6, ""release"": 0.3 } },
                { ""id"": ""smooth"", ""type"": ""smooth"", ""options"": { ""rise"": 0.02, ""fall"": 0.05 } },
                { ""id"": ""latch"", ""type"": ""latch"", ""options"": { ""at"": ""end"" } }
              ],
              ""wires"": [
                { ""from"": ""source.speed"", ""to"": ""curve.value"" },
                { ""from"": ""curve.value"", ""to"": ""destination.velocity"" },
                { ""from"": ""source.pressure"", ""to"": ""env.amplitude"" },
                { ""from"": ""env.value"", ""to"": ""smooth.value"" },
                { ""from"": ""smooth.value"", ""to"": ""destination.pressure"" },
                { ""from"": ""source.position"", ""to"": ""split.value"" },
                { ""from"": ""split.x"", ""to"": ""latch.value"" },
                { ""from"": ""latch.value"", ""to"": ""destination.releaseVelocity"" }
              ]
            }");
            LinkGraphRun run = new(g, from, to, new LinkGraphRouteSettings { Streams = 256, Tick = 100, Tail = 1 });
            Assert.That(run.Errors(), Is.Empty, string.Join("; ", run.Errors()));
            LinkGraphRecords output = new();
            float[] row = new float[from.Width];
            long time = 0;
            uint next = 1;
            void Window(int frames)
            {
                for (int f = 0; f < frames; f++)
                {
                    output.Clear();
                    time += 10_000;
                    // Four streams begin, every stream moves, four end, each frame.
                    for (int k = 0; k < 4; k++)
                    {
                        row[0] = k * 0.1f;
                        row[3] = 0.5f + 0.1f * k;
                        row[4] = 0.8f;
                        run.OnBegin(next++, time, row, output);
                    }
                    for (uint s = next - 24; s < next; s++)
                    {
                        row[4] = 0.5f + 0.4f * MathF.Sin(time * 1e-5f + s);
                        run.OnSet(s, time, row, output);
                    }
                    for (uint s = next - 28; s < next - 24; s++) run.OnEnd(s, time, row, LinkEndReasons.Released, output);
                    run.OnTick(time, output);
                }
            }
            Window(200);
            Assert.That(run.Counters.Begun, Is.GreaterThan(700));
            Assert.That(run.Counters.Ended, Is.GreaterThan(600));
            long bytes = long.MaxValue;
            for (int attempt = 0; attempt < 3 && bytes > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                Window(200);
                bytes = Math.Min(bytes, recorder.CurrentValue - start);
            }
            Assert.That(bytes, Is.EqualTo(0), "bytes allocated by 200 frames of streams begun, set, ended and held");
        }
    }
}
