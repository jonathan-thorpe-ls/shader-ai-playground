using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The measurements of Control Channels Phase 6 (plan S2 and M8): what the wider rows of the
    /// <c>collision</c> and <c>touch</c> schemas cost a channel of 256 streams, and a step of the
    /// touch source with the fields of Phase 6 against the same step with the fields of Phase 3
    /// only, on the same machine. Explicit, category <c>ChannelsPerformance</c>; reports in
    /// <c>Temp/ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class ContactDetailPerformanceTests
    {
        private const int Streams = 256;
        private readonly List<Object> _made = new();

        [OneTimeSetUp]
        public void Register() => Assert.That(EarlierSchemas.Register(out string error), Is.True, error);

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        /// <summary>
        /// A frame of a channel with every one of 256 strands live: the changing fields a source
        /// writes each physics step set on every stream, then the step.
        /// </summary>
        private static ChannelsProbe.Timing Frame(ChannelSchema schema, string[] written, out long bytes)
        {
            ManualChannelClock clock = new();
            ControlChannel channel = new("perf", schema, new ChannelSettings(Streams, Streams), clock);
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] ids = new StreamId[Streams];
            for (int i = 0; i < Streams; i++) ids[i] = writer.Begin();
            channel.Step(0.0);
            ChannelFieldHandle[] fields = Array.ConvertAll(written, schema.GetHandle);
            foreach (ChannelFieldHandle field in fields) Assert.That(field.IsValid, Is.True);
            double time = 0.0;
            Action frame = () =>
            {
                time += 0.02;
                clock.Now = time;
                for (int i = 0; i < ids.Length; i++)
                    for (int f = 0; f < fields.Length; f++)
                    {
                        ChannelFieldHandle field = fields[f];
                        if (field.Type == ChannelFieldType.Float) writer.Set(ids[i], field, (float)time);
                        else if (field.Type == ChannelFieldType.Vector3) writer.Set(ids[i], field, new Vector3((float)time, 1f, 2f));
                        else writer.Set(ids[i], field, Quaternion.identity);
                    }
                channel.Step(time);
            };
            frame();
            bytes = AllocationProbe.SteadyAllocation(frame);
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(frame, calls: 500, runs: 7);
            Assert.That(channel.LiveCount, Is.EqualTo(Streams));
            return timing;
        }

        private static readonly string[] CollisionPhase1Writes = { "relativeVelocity", "force" };
        private static readonly string[] CollisionPhase6Writes =
            { "relativeVelocity", "force", "contacts", "slideSpeed", "slide", "twistRate", "twist" };
        private static readonly string[] TouchPhase3Writes = { "position", "velocity", "speed", "distance", "twist", "pinch", "curl", "grip" };
        private static readonly string[] TouchPhase6Writes =
        {
            "position", "velocity", "speed", "distance", "twist", "pinch", "curl", "grip",
            "depth", "normal", "slideSpeed", "slide", "rotation", "twistRate",
        };

        [Test]
        public void S2_WiderRows_At256Streams()
        {
            List<string> lines = new();
            void Measure(string what, ChannelSchema schema, string[] written)
            {
                ChannelsProbe.Timing timing = Frame(schema, written, out long bytes);
                Assert.That(bytes, Is.Zero);
                lines.Add($"{what} ({schema.Width} floats, {written.Length} fields set): {timing}, {timing.Median / Streams * 1e6:0} ns per stream");
            }
            Measure("collision, Phase 1", EarlierSchemas.Collision, CollisionPhase1Writes);
            Measure("collision, Phase 6 row, Phase 1 writes", ChannelSchemas.Collision, CollisionPhase1Writes);
            Measure("collision, Phase 6", ChannelSchemas.Collision, CollisionPhase6Writes);
            Measure("touch, Phase 3", EarlierSchemas.Touch, TouchPhase3Writes);
            Measure("touch, Phase 6 row, Phase 3 writes", ChannelSchemas.Touch, TouchPhase3Writes);
            Measure("touch, Phase 6", ChannelSchemas.Touch, TouchPhase6Writes);
            ChannelsProbe.Report($"a frame of 256 live streams, the changing fields a source writes each step set on each, then the step: {string.Join("; ", lines)}; 0 bytes");
        }

        /// <summary>A step of four touch pads and eight actors circling over them, with the given schema.</summary>
        private ChannelsProbe.Timing TouchStep(string schema, out int begun)
        {
            GameObject root = new("hub");
            _made.Add(root);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("touch", schema, initialStrands: 64, maximumStrands: 64));
            Assert.That(hub.TryGetChannel("touch", out ControlChannel touch), Is.True, string.Join("; ", hub.Problems));
            TouchSource[] sources = new TouchSource[4];
            for (int p = 0; p < sources.Length; p++)
            {
                GameObject pad = new($"pad {p}");
                pad.transform.SetParent(root.transform, false);
                pad.transform.position = new Vector3(-0.9f + 0.6f * p, 0f, 0f);
                BoxCollider box = pad.AddComponent<BoxCollider>();
                box.size = new Vector3(0.5f, 0.1f, 0.5f);
                sources[p] = pad.AddComponent<TouchSource>();
                sources[p].Configure("touch", box);
            }
            Transform[] bodies = new Transform[8];
            for (int a = 0; a < bodies.Length; a++)
            {
                GameObject actor = new($"actor {a}");
                _made.Add(actor);
                actor.AddComponent<SphereCollider>().radius = 0.04f;
                actor.AddComponent<TouchActor>();
                bodies[a] = actor.transform;
            }
            double time = 0.0;
            int step = 0;
            Action frame = () =>
            {
                time += 0.02;
                step++;
                for (int a = 0; a < bodies.Length; a++)
                {
                    float phase = 0.7f * a + 0.9f * (float)time * (1f + 0.1f * a);
                    bodies[a].SetPositionAndRotation(new Vector3(1.1f * Mathf.Sin(phase), 0.06f * Mathf.Sin(2.3f * phase), 0.2f * Mathf.Cos(phase)),
                        Quaternion.AngleAxis(40f * (float)time * a, Vector3.up));
                }
                hub.ManualTime = time;
                foreach (TouchSource source in sources) source.Tick();
                hub.StepManual(time);
            };
            for (int i = 0; i < 200; i++) frame();
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(frame, calls: 500, runs: 7, warmUp: 0);
            begun = (int)touch.Counters.Begun;
            return timing;
        }

        [Test]
        public void M8_ATouchStep_Phase6AgainstPhase3Fields()
        {
            ChannelsProbe.Timing phase3 = TouchStep(EarlierSchemas.Touch.Name, out int begun3);
            TearDown();
            ChannelsProbe.Timing phase6 = TouchStep(ChannelSchemas.TouchName, out int begun6);
            TearDown();
            ChannelsProbe.Timing again3 = TouchStep(EarlierSchemas.Touch.Name, out _);
            ChannelsProbe.Report($"a step of 4 pads and 8 actors: Phase 3 fields {phase3} ({begun3} begins), Phase 6 fields {phase6} ({begun6} begins), " +
                                 $"Phase 3 fields again {again3}");
            Assert.That(begun6, Is.EqualTo(begun3), "the same touches");
        }
    }
}
