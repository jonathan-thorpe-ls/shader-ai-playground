using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels.Tests;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The cost of a physics step of the touch sources (Phase 3 §6, M10): four pads and 2, 8 or
    /// 32 actors circling over them, entering and leaving, each actor sampled once per step and
    /// tested against every pad. Explicit, category <c>ChannelsPerformance</c>; reports in
    /// <c>Temp/ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class TouchPerformanceTests
    {
        private const int Pads = 4;
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        [TestCase(2)]
        [TestCase(8)]
        [TestCase(32)]
        public void ATouchStep(int actors)
        {
            GameObject root = new("hub");
            _made.Add(root);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 64, maximumStrands: 64));
            Assert.That(hub.TryGetChannel("touch", out ControlChannel touch), Is.True);

            TouchSource[] sources = new TouchSource[Pads];
            for (int p = 0; p < Pads; p++)
            {
                GameObject pad = new($"pad {p}");
                pad.transform.SetParent(root.transform, false);
                pad.transform.position = new Vector3(-0.9f + 0.6f * p, 0f, 0f);
                BoxCollider box = pad.AddComponent<BoxCollider>();
                box.size = new Vector3(0.5f, 0.1f, 0.5f);
                sources[p] = pad.AddComponent<TouchSource>();
                sources[p].Configure("touch", box);
            }
            Transform[] bodies = new Transform[actors];
            for (int a = 0; a < actors; a++)
            {
                GameObject actor = new($"actor {a}");
                _made.Add(actor);
                actor.AddComponent<SphereCollider>().radius = 0.04f;
                actor.AddComponent<TouchActor>();
                bodies[a] = actor.transform;
            }

            double time = 10.0;
            int step = 0;
            void Step()
            {
                time += 0.02;
                step++;
                for (int a = 0; a < bodies.Length; a++)
                {
                    float phase = step * 0.02f * (0.3f + 0.01f * a) + a * 0.7f;
                    bodies[a].position = new Vector3(1.3f * Mathf.Sin(phase), 0.06f * Mathf.Sin(3f * phase), 0.2f * Mathf.Cos(phase));
                }
                hub.ManualTime = time;
                for (int p = 0; p < sources.Length; p++)
                    sources[p].Tick();
                hub.StepManual(time);
            }

            for (int i = 0; i < 200; i++) Step();
            // Step by step, the bytes and how many steps allocated: the Editor allocates on its own
            // threads (about 3.5 KB/s on 2026-12-17) and the meter counts every thread, so 500 steps
            // of 32 actors (0.4 s) are rarely 0 bytes. A cost per step or per begin shows in most steps.
            long begunBeforeBytes = touch.Counters.Begun;
            long bytes = 0;
            int allocating = 0;
            ChannelsProbe.AllocationMeter meter = ChannelsProbe.AllocationMeter.Start();
            long last = meter.Bytes;
            for (int i = 0; i < 500; i++)
            {
                Step();
                long now = meter.Bytes;
                if (now != last)
                {
                    allocating++;
                    bytes += now - last;
                }
                last = now;
            }
            meter.Dispose();
            long begunWhileMeasured = touch.Counters.Begun - begunBeforeBytes;
            int live = touch.LiveCount;
            long begunBefore = touch.Counters.Begun;
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(Step, calls: 500, runs: 7);
            long begun = touch.Counters.Begun - begunBefore;
            ChannelsProbe.Report($"{Pads} pads, {actors} actors: {timing} per physics step (sources and hub step); " +
                                 $"{live} live after warm-up, {begun} streams begun while timed; " +
                                 $"{bytes} bytes in {allocating} of 500 steps ({begunWhileMeasured} streams begun)");
            Assert.That(begun, Is.GreaterThan(0), "actors entered and left while timed");
            Assert.That(allocating, Is.LessThanOrEqualTo(System.Math.Min(10, begunWhileMeasured / 2)),
                "steps that allocated: more than the Editor's own threads account for");
        }
    }
}
