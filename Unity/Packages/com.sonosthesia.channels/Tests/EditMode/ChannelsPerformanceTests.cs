using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// The measurements of plan M10. Explicit, in the category <c>ChannelsPerformance</c>: run
    /// them with <c>--filter ChannelsPerformance --filter-type Category --include-explicit true</c>.
    /// Each writes its numbers with their conditions (rule 6) to <c>Temp/ChannelsPerformance</c>.
    /// Budgets are loose on purpose; the numbers are the result.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class ChannelsPerformanceTests
    {
        private static readonly ChannelSchema Schema = ChannelSchema.Extend(ChannelSchemas.Empty,
            "pitch:fixed, level, x, y, z, w");

        private static ControlChannel Make(int capacity, ManualChannelClock clock) =>
            new("perf", Schema, new ChannelSettings(capacity, capacity), clock);

        /// <summary>The step with <paramref name="inUse"/> live strands, with or without five fields set per stream per frame.</summary>
        private static ChannelsProbe.Timing StepTiming(int capacity, int inUse, bool write, out long bytes)
        {
            ManualChannelClock clock = new();
            ControlChannel channel = Make(capacity, clock);
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] ids = new StreamId[inUse];
            for (int i = 0; i < inUse; i++)
            {
                ids[i] = writer.Begin();
                writer.Set(ids[i], Schema.GetHandle("pitch"), i);
            }
            channel.Step(0.0);
            ChannelFieldHandle[] fields =
            {
                Schema.GetHandle("level"), Schema.GetHandle("x"), Schema.GetHandle("y"), Schema.GetHandle("z"), Schema.GetHandle("w"),
            };
            double time = 0.0;
            Action frame = () =>
            {
                time += 1.0 / 60.0;
                clock.Now = time;
                if (write)
                    for (int i = 0; i < ids.Length; i++)
                        for (int f = 0; f < fields.Length; f++)
                            writer.Set(ids[i], fields[f], (float)time + f);
                channel.Step(time);
            };
            frame();
            bytes = AllocationProbe.SteadyAllocation(frame);
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(frame, calls: 2000, runs: 7);
            Assert.That(channel.LiveCount, Is.EqualTo(inUse));
            return timing;
        }

        [Test]
        public void StepWithEightStrandsInUse_At16_256_1024()
        {
            List<string> lines = new();
            double smallest = double.MaxValue, largest = 0;
            foreach (int capacity in new[] { 16, 256, 1024 })
            {
                ChannelsProbe.Timing timing = StepTiming(capacity, 8, write: false, out long bytes);
                Assert.That(bytes, Is.Zero);
                lines.Add($"capacity {capacity}: {timing}");
                smallest = Math.Min(smallest, timing.Median);
                largest = Math.Max(largest, timing.Median);
            }
            ChannelsProbe.Report($"step, 8 strands in use, no write: {string.Join("; ", lines)}; 0 bytes");
            Assert.That(largest, Is.LessThan(smallest * 3 + 0.0005), "invariant 11: the cost follows the strands in use, not the capacity");
        }

        [Test]
        public void StepWithEveryStrandInUse_FiveFieldsSetPerStream_At16_256_1024()
        {
            List<string> lines = new();
            foreach (int capacity in new[] { 16, 256, 1024 })
            {
                ChannelsProbe.Timing timing = StepTiming(capacity, capacity, write: true, out long bytes);
                Assert.That(bytes, Is.Zero);
                lines.Add($"capacity {capacity}: {timing}, {timing.Median / capacity * 1e6:0} ns per stream");
            }
            ChannelsProbe.Report($"step, every strand in use, 5 fields set per stream per frame (writes included): {string.Join("; ", lines)}; 0 bytes");
        }

        [Test]
        public void GrowthFrom16To1024_TimeAndBytesOfEachDoubling()
        {
            List<string> lines = new();
            const int runs = 5;
            Dictionary<int, List<double>> times = new();
            Dictionary<int, long> bytes = new();
            for (int run = 0; run < runs; run++)
            {
                ManualChannelClock clock = new();
                ControlChannel channel = new("grow", Schema, new ChannelSettings(16, 1024), clock);
                int capacity = channel.Capacity;
                while (capacity < 1024)
                {
                    int target = capacity * 2;
                    Stopwatch watch = Stopwatch.StartNew();
                    long allocated = AllocationProbe.AllocatedBytes(() => channel.Reserve(target));
                    watch.Stop();
                    Assert.That(channel.Capacity, Is.EqualTo(target));
                    if (!times.TryGetValue(target, out List<double> list)) times[target] = list = new List<double>();
                    list.Add(watch.Elapsed.TotalMilliseconds);
                    bytes[target] = allocated;
                    capacity = target;
                }
            }
            foreach (KeyValuePair<int, List<double>> entry in times)
                lines.Add($"{entry.Key / 2} to {entry.Key}: {new ChannelsProbe.Timing(entry.Value)}, {bytes[entry.Key]} bytes");
            ChannelsProbe.Report($"growth by Reserve, {Schema.Width} floats per strand: {string.Join("; ", lines)}");
        }

        [TestCase(8)]
        [TestCase(64)]
        [TestCase(256)]
        public void StreamPool_TwoHandlersPerObject(int streams)
        {
            GameObject root = new("perf hub");
            try
            {
                ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
                hub.Configure(ChannelClockMode.Manual, false,
                    new ChannelDeclaration("perf", ChannelSchemas.EmptyName, "pitch:fixed, level", 16, 1024));
                hub.TryGetChannel("perf", out ControlChannel channel);
                GameObject template = new("template");
                template.SetActive(false);
                template.transform.SetParent(root.transform, false);
                template.AddComponent<RecordingStreamHandler>();
                template.AddComponent<RecordingStreamHandler>();
                GameObject poolObject = new("pool");
                poolObject.transform.SetParent(root.transform, false);
                StreamPool pool = poolObject.AddComponent<StreamPool>();
                pool.Configure("perf", template);
                RecordingStreamHandler.Log = null;

                ChannelWriter writer = channel.CreateWriter();
                ChannelFieldHandle level = channel.Schema.GetHandle("level");
                StreamId[] ids = new StreamId[streams];
                double time = 0.0;
                hub.ManualTime = time;
                for (int i = 0; i < streams; i++) ids[i] = writer.Begin();
                hub.StepManual(time);
                Assert.That(pool.InUse, Is.EqualTo(streams));

                // A frame: every stream sets its level; the pool calls both handlers of each object.
                Action frame = () =>
                {
                    time += 1.0 / 60.0;
                    hub.ManualTime = time;
                    for (int i = 0; i < ids.Length; i++) writer.Set(ids[i], level, (float)time);
                    hub.StepManual(time);
                };
                frame();
                long bytes = AllocationProbe.SteadyAllocation(frame);
                ChannelsProbe.Timing steady = ChannelsProbe.PerCall(frame, calls: 500, runs: 7, warmUp: 50);

                // A turnover: every stream ends and a new one begins on the freed objects.
                Action turnover = () =>
                {
                    time += 1.0 / 60.0;
                    hub.ManualTime = time;
                    for (int i = 0; i < ids.Length; i++)
                    {
                        writer.End(ids[i]);
                        ids[i] = writer.Begin();
                    }
                    hub.StepManual(time);
                };
                turnover();
                long turnoverBytes = AllocationProbe.SteadyAllocation(turnover);
                ChannelsProbe.Timing churn = ChannelsProbe.PerCall(turnover, calls: 100, runs: 7, warmUp: 10);
                Assert.That(pool.Made, Is.LessThanOrEqualTo(streams * 2));
                ChannelsProbe.Report($"pool, {streams} streams, 2 handlers per object: steady frame {steady}, {bytes} bytes; " +
                                     $"every stream ended and begun again in one frame {churn}, {turnoverBytes} bytes; {pool.Made} objects made");
                Assert.That(bytes, Is.Zero);
                Assert.That(turnoverBytes, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
