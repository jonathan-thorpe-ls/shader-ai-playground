using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Channels.Signals.Tests
{
    /// <summary>
    /// The measurement of Phase 2 M11 for <see cref="ChannelSignals"/>: the target's evaluation
    /// (Channel Signals' <c>Contribute</c>, then the graph) with 0, 8 and 64 live streams on the
    /// channel read, for a summary graph and for a graph of eight strands. The graph's own cost
    /// does not depend on the streams, so the growth from 0 streams is what Contribute adds. Explicit, in the
    /// category <c>ChannelsPerformance</c>; the report goes to <c>Temp/ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category("ChannelsPerformance"), NoAutoStaticsCleanup]
    public sealed class BridgePerformanceTests : BridgeFixture
    {
        private const string Fields = "level, x, y";
        private const int Strands = 8;

        private static In[] SummaryInputs() => new[]
        {
            Value(ChannelRequestNames.Count("pads")),
            Events(ChannelRequestNames.Begun("pads", "level")),
            Events(ChannelRequestNames.Ended("pads")),
            Value(ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Max)),
            Value(ChannelRequestNames.Reduced("pads", "x", ChannelReduce.Mean)),
            Value(ChannelRequestNames.Reduced("pads", "y", ChannelReduce.Sum)),
        };

        private static In[] StrandInputs()
        {
            List<In> inputs = new();
            for (int k = 0; k < Strands; k++)
            {
                inputs.Add(Value(ChannelRequestNames.Strand("pads", "level", k)));
                inputs.Add(Value(ChannelRequestNames.Strand("pads", "gate", k)));
                inputs.Add(Events(ChannelRequestNames.StrandBegin("pads", k, "level")));
            }
            return inputs.ToArray();
        }

        /// <summary>Milliseconds per evaluation (median of 7 runs of 500), with <paramref name="streams"/> live streams, three fields written per stream per frame.</summary>
        private (double median, double min, double max, long bytes) Measure(Func<In[]> inputs, int streams)
        {
            MakeHub(Row("pads", Fields, 64, 64));
            Reader(Graph(inputs()));
            ChannelWriter writer = Writer("pads");
            ChannelFieldHandle level = Field("pads", "level"), x = Field("pads", "x"), y = Field("pads", "y");
            At(1.0);
            StreamId[] ids = new StreamId[streams];
            for (int i = 0; i < streams; i++) ids[i] = writer.Begin();
            Step();
            Stopwatch watch = new();
            void RunFrame()
            {
                At(Time + BridgeFixture.Frame);
                float t = (float)Time;
                for (int i = 0; i < ids.Length; i++)
                {
                    writer.Set(ids[i], level, 0.5f + 0.4f * Mathf.Sin(t + i));
                    writer.Set(ids[i], x, Mathf.Sin(3f * t + i));
                    writer.Set(ids[i], y, i);
                }
                Hub.StepManual(Time);
                ControlFrameHeader header = ControlFrameHeader.Forward(Time, BridgeFixture.Frame);
                watch.Start();
                Target.Evaluate(header);
                watch.Stop();
            }
            for (int i = 0; i < 200; i++) RunFrame();
            long bytes = AllocationProbe.SteadyAllocation(() => { for (int i = 0; i < 100; i++) RunFrame(); });
            double[] runs = new double[7];
            for (int run = 0; run < runs.Length; run++)
            {
                watch.Reset();
                for (int i = 0; i < 500; i++) RunFrame();
                runs[run] = watch.Elapsed.TotalMilliseconds / 500;
            }
            Assert.That(Channel("pads").LiveCount, Is.EqualTo(streams));
            Assert.That(Signals.UsableCount, Is.EqualTo(Signals.RequestCount), () => string.Join("\n", Signals.Problems));
            Array.Sort(runs);
            TearDownFixture();
            return (runs[runs.Length / 2], runs[0], runs[^1], bytes);
        }

        private void Report(string name, Func<In[]> inputs)
        {
            List<string> lines = new();
            double zero = 0;
            foreach (int streams in new[] { 0, 8, 64 })
            {
                (double median, double min, double max, long bytes) = Measure(inputs, streams);
                Assert.That(bytes, Is.Zero, $"{name}, {streams} streams");
                if (streams == 0) zero = median;
                string added = streams == 0 ? "" : $", {(median - zero) * 1000.0:0.0} µs more than with none ({(median - zero) * 1000.0 / streams:0.00} µs per stream)";
                lines.Add($"{streams} streams: {median:0.0000} ms ({min:0.0000}..{max:0.0000}, 7 runs){added}");
            }
            string conditions = $"{SystemInfo.processorType.Trim()}, Unity {Application.unityVersion}, " +
                                $"{(Application.isBatchMode ? "batch mode" : "windowed")}, {(Application.isFocused ? "focused" : "not focused")}, " +
                                $"{(Debug.isDebugBuild ? "Debug" : "Release")} code";
            string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [Channels performance] Channel Signals, {name}, one evaluation of the target: " +
                          $"{string.Join("; ", lines)}; 0 bytes; {conditions}";
            Debug.Log(text);
            Directory.CreateDirectory("Temp/ChannelsPerformance");
            File.AppendAllText($"Temp/ChannelsPerformance/ChannelSignals_{name.Split(' ').First()}.txt", text + "\n");
        }

        [Test]
        public void ChannelSignals_Summary_At0_8_64() => Report("summary (count, begun, ended, three reduced fields)", SummaryInputs);

        [Test]
        public void ChannelSignals_EightStrands_At0_8_64() => Report("eight strands (level, gate, begin for each)", StrandInputs);
    }
}
