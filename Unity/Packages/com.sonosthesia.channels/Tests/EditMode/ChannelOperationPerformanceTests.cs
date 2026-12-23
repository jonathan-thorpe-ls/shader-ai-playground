using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// The measurements of Phase 2 M11 for the operations: each operation alone, and a chain of
    /// Map, Envelope and Smooth, with 8, 64 and 256 live input streams whose changing fields are
    /// written every frame. Each frame is: the test's writer sets four fields of every stream,
    /// then the hub steps (the operations run in its step). The same frame with no operation is
    /// measured beside it, so the operation's own cost is the difference. Explicit, in the
    /// category <c>ChannelsPerformance</c>; reports in <c>Temp/ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class ChannelOperationPerformanceTests : OperationFixture
    {
        private const string Fields = "pitch:fixed, level, x, y, z";
        private static readonly int[] Counts = { 8, 64, 256 };

        /// <summary>The cost of a frame with <paramref name="streams"/> live input streams, and its bytes.</summary>
        private ChannelsProbe.Timing Measure(int streams, ChannelDeclaration[] rows, Action configure, out long bytes, out string check)
        {
            MakeHub(rows);
            configure?.Invoke();
            ChannelWriter writer = Writer("in");
            ControlChannel input = Channel("in");
            ChannelFieldHandle pitch = input.Schema.GetHandle("pitch");
            ChannelFieldHandle[] changing =
            {
                input.Schema.GetHandle("level"), input.Schema.GetHandle("x"), input.Schema.GetHandle("y"), input.Schema.GetHandle("z"),
            };
            double time = 1.0;
            Hub.ManualTime = time;
            StreamId[] ids = new StreamId[streams];
            for (int i = 0; i < streams; i++)
            {
                ids[i] = writer.Begin();
                writer.Set(ids[i], pitch, 40 + i % 48);
                writer.Set(ids[i], changing[0], 0.5f);
            }
            Hub.StepManual(time);
            Action frame = () =>
            {
                time += Frame;
                Hub.ManualTime = time;
                float t = (float)time;
                for (int i = 0; i < ids.Length; i++)
                {
                    writer.Set(ids[i], changing[0], 0.5f + 0.4f * Mathf.Sin(t + i));
                    writer.Set(ids[i], changing[1], Mathf.Sin(t * 3f + i));
                    writer.Set(ids[i], changing[2], Mathf.Cos(t * 2f + i));
                    writer.Set(ids[i], changing[3], i);
                }
                Hub.StepManual(time);
            };
            for (int i = 0; i < 300; i++) frame();
            bytes = AllocationProbe.SteadyAllocation(frame);
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(frame, calls: 500, runs: 7);
            Assert.That(input.LiveCount, Is.EqualTo(streams));
            List<string> outputs = new();
            for (int i = 0; i < Hub.ChannelCount; i++)
                if (Hub.GetChannel(i).Name != "in")
                    outputs.Add($"{Hub.GetChannel(i).Name} {Hub.GetChannel(i).LiveCount}");
            check = string.Join(", ", outputs);
            TearDownFixture();
            return timing;
        }

        private void Report(string name, Func<int, (ChannelDeclaration[] rows, Action configure)> make, Func<int, int> expectedLive)
        {
            List<string> lines = new();
            foreach (int streams in Counts)
            {
                ChannelsProbe.Timing baseline = Measure(streams, new[] { Row("in", Fields, streams, streams) }, null, out long baseBytes, out _);
                (ChannelDeclaration[] rows, Action configure) = make(streams);
                ChannelsProbe.Timing withOperation = Measure(streams, rows, configure, out long bytes, out string live);
                Assert.That(bytes, Is.Zero, $"{name}, {streams} streams");
                Assert.That(baseBytes, Is.Zero);
                double own = withOperation.Median - baseline.Median;
                lines.Add($"{streams} streams: {withOperation} with, {baseline.Median:0.0000} ms without, " +
                          $"{own:0.0000} ms for the operation ({own * 1000.0 / streams:0.00} µs per stream); live: {live}");
                StringAssert.Contains($" {expectedLive(streams)}", live, $"{name}: every output stream live");
            }
            ChannelsProbe.Report($"{name}, four fields written per stream per frame: {string.Join("; ", lines)}; 0 bytes");
        }

        /// <summary>An operation configured, then enabled (as the fixture asks).</summary>
        private void Op<T>(string name, Action<T> configure) where T : ChannelOperation
        {
            T operation = Add<T>(name);
            configure(operation);
            Enable(operation);
        }

        [Test]
        public void Map_At8_64_256() => Report("Map (3 assignments: a range, a step, a component)", n => (
            new[] { Row("in", Fields, n, n), Row("out", "pitch:fixed, level, x", n, n) },
            () => Op<ChannelMap>("map", o => o.Configure("in", "out",
                MapAssignment.FromField("pitch", "pitch").Step(1f),
                MapAssignment.FromField("level", "level").Range(0f, 1f, 0.2f, 1f),
                MapAssignment.FromField("x", "x")))), n => n);

        [Test]
        public void Envelope_At8_64_256() => Report("Envelope (Hold, scaled by level)", n => (
            new[] { Row("in", Fields, n, n), Row("out", "pitch:fixed, env", n, n) },
            () => Op<ChannelEnvelope>("envelope", o => o.Configure("in", "out", EnvelopeMode.Hold, 0.05f, 0.2f, 0.6f, 0.5f, "env", "level"))),
            n => n);

        [Test]
        public void Smooth_At8_64_256() => Report("Smooth (One Euro on x, y, z)", n => (
            new[] { Row("in", Fields, n, n), Row("out", Fields, n, n) },
            () => Op<ChannelSmooth>("smooth", o => o.ConfigureOneEuro("in", "out", 1f, 0.2f, 1f, "x", "y", "z"))), n => n);

        [Test]
        public void Admit_At8_64_256() => Report("Admit (a range of level, every stream admitted)", n => (
            new[] { Row("in", Fields, n, n), Row("out", Fields, n, n) },
            () => Op<ChannelAdmit>("admit", o => o.Configure("in", "out", "level", new Vector2(0f, 1f)))), n => n);

        [Test]
        public void Merge_At8_64_256() => Report("Merge (two inputs, one live, origin id)", n => (
            new[] { Row("in", Fields, n, n), Row("other", Fields, 4, 4), Row("out", Fields + ", origin:id:fixed", n, n) },
            () => Op<ChannelMerge>("merge", o => o.Configure("out", "origin", "in", "other"))), n => n);

        [Test]
        public void Split_At8_64_256() => Report("Split (in turn, two outputs)", n => (
            new[] { Row("in", Fields, n, n), Row("a", Fields, n, n), Row("b", Fields, n, n) },
            () => Op<ChannelSplit>("split", o => o.Configure("in", SplitMode.InTurn, 1, "a", "b"))), n => n / 2);

        [Test]
        public void ChainOfMapEnvelopeSmooth_At8_64_256() => Report("Chain: Map, then Envelope, then Smooth", n => (
            new[]
            {
                Row("in", Fields, n, n), Row("mapped", "pitch:fixed, level, x, y", n, n),
                Row("enveloped", "pitch:fixed, level, x, y, env", n, n), Row("out", "pitch:fixed, level, x, y, env", n, n),
            },
            () =>
            {
                Op<ChannelMap>("map", o => o.Configure("in", "mapped",
                    MapAssignment.FromField("level", "level").Range(0f, 1f, 0.2f, 1f), MapAssignment.FromField("y", "y")));
                Op<ChannelEnvelope>("envelope", o => o.Configure("mapped", "enveloped", EnvelopeMode.Hold, 0.05f, 0.2f, 0.6f, 0.5f, "env"));
                Op<ChannelSmooth>("smooth", o => o.ConfigureOneEuro("enveloped", "out", 1f, 0.2f, 1f, "x", "y"));
            }), n => n);
    }
}
