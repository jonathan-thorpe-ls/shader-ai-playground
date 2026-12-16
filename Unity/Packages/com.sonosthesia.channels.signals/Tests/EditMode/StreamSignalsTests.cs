using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Signals.Tests
{
    /// <summary>
    /// Stream Signals (plan M9, Design §12.3): a stream pool whose prefab holds a target and Stream
    /// Signals. Each object's graph sees its own stream's fields and events with their offsets, a
    /// reused object starts afresh, problems show, and frames allocate nothing. The hub steps on a
    /// manual clock; the tests evaluate the targets as their <c>LateUpdate</c> would.
    /// </summary>
    public sealed class StreamSignalsTests : BridgeFixture
    {
        private readonly List<Object> _owned = new();
        private StreamPool _pool;
        private GameObject _template;

        [TearDown]
        public void TearDownStreams()
        {
            foreach (Object made in _owned)
                if (made != null)
                    Object.DestroyImmediate(made);
            _owned.Clear();
            _pool = null;
            _template = null;
        }

        /// <summary>A pool under the hub whose prefab (an inactive template) holds a target with the graph and Stream Signals.</summary>
        private StreamPool Pool(string channel, CompiledControlGraph graph, string fields, bool deactivate = true)
        {
            _template = new GameObject("template");
            _owned.Add(_template);
            _template.SetActive(false);
            ControlSignalTarget target = _template.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            _template.AddComponent<StreamSignals>().Configure(ChannelSchemas.EmptyName, fields);

            GameObject poolObject = new("pool");
            poolObject.transform.SetParent(Hub.transform, false);
            _pool = poolObject.AddComponent<StreamPool>();
            _pool.Configure(channel, _template, deactivate: deactivate);
            _pool.Refresh();
            return _pool;
        }

        /// <summary>The hub steps (the pool's handlers run in the step), then each active pooled target evaluates.</summary>
        private void Tick(Action<double> writes = null)
        {
            At(Time + BridgeFixture.Frame);
            writes?.Invoke(Time);
            Hub.StepManual(Time);
            ControlFrameHeader header = ControlFrameHeader.Forward(Time, BridgeFixture.Frame);
            foreach (ControlSignalTarget target in _pool.GetComponentsInChildren<ControlSignalTarget>(false))
                target.Evaluate(header);
        }

        private ControlSignalTarget TargetOf(ChannelWriter writer, StreamId id)
        {
            Assert.That(writer.Channel.TryGetStrand(id, out int strand), Is.True);
            GameObject instance = _pool.InstanceOf(strand);
            Assert.That(instance, Is.Not.Null);
            return instance.GetComponent<ControlSignalTarget>();
        }

        private static float Value(ControlSignalTarget target, string name)
        {
            Assert.That(target.TryGetInputValue(name, out float value), Is.True, $"'{name}' is available");
            return value;
        }

        private static List<(float offset, float payload)> Events(ControlSignalTarget target, string name)
        {
            ControlGraphExecutor executor = target.Executor;
            Assert.That(executor.TryGetOutputIndex(name, out int output), Is.True, name);
            List<(float, float)> events = new();
            for (int e = 0; e < executor.GetOutputEventCount(output); e++)
            {
                ReadOnlySpan<float> payload = executor.GetOutputEvent(output, e, out float offset);
                events.Add((offset, payload[0]));
            }
            return events;
        }

        [Test]
        public void AnObjectsGraph_SeesItsStreamsFieldsAndEvents_WithTheirOffsets()
        {
            MakeHub(Row("notes", "level, tint:color", tail: 0.5f));
            string level = ChannelRequestNames.Stream("level");
            string tint = ChannelRequestNames.Stream("tint");
            string gate = ChannelRequestNames.Stream("gate");
            string age = ChannelRequestNames.Stream("age");
            string release = ChannelRequestNames.Stream("release");
            string begin = ChannelRequestNames.Stream("begin", "level");
            string end = ChannelRequestNames.Stream("end");
            Pool("notes", Graph(Value(level), Value(tint, ControlValueType.Color), Value(gate), Value(age), Value(release),
                Events(begin), Events(end)), "level, tint:color");
            ChannelWriter writer = Writer("notes");
            StreamId id = default;
            Tick(_ =>
            {
                id = writer.Begin(-0.004);
                writer.Set(id, Field("notes", "level"), 0.3f);
                writer.Set(id, Field("notes", "tint"), new Color(0.1f, 0.2f, 0.3f, 1f));
            });
            ControlSignalTarget target = TargetOf(writer, id);
            Assert.That(target.Problems, Is.Empty, string.Join("\n", target.Problems));
            Assert.That(Value(target, level), Is.EqualTo(0.3f));
            Assert.That(target.TryGetInputValue(tint, out Color colour), Is.True);
            Assert.That(colour, Is.EqualTo(new Color(0.1f, 0.2f, 0.3f, 1f)));
            Assert.That(Value(target, gate), Is.EqualTo(1f));
            Assert.That(Value(target, age), Is.EqualTo(0.004f).Within(1e-5f));
            List<(float offset, float payload)> begins = Events(target, begin);
            Assert.That(begins, Has.Count.EqualTo(1));
            Assert.That(begins[0].offset, Is.EqualTo(-0.004f).Within(1e-6f));
            Assert.That(begins[0].payload, Is.EqualTo(0.3f), "the payload field");
            Assert.That(Events(target, end), Is.Empty);

            Tick(_ => writer.Set(id, Field("notes", "level"), 0.6f));
            Assert.That(Value(target, level), Is.EqualTo(0.6f));
            Assert.That(Events(target, begin), Is.Empty, "the begin is an event of its frame only");

            Tick(_ => writer.End(id, timeOffset: -0.002));
            Assert.That(Events(target, end).Select(e => e.offset), Is.EqualTo(new[] { -0.002f }).Within(1e-6f));
            Assert.That(Value(target, gate), Is.Zero);
            Tick();
            Assert.That(Value(target, release), Is.EqualTo((float)BridgeFixture.Frame + 0.002f).Within(1e-5f), "in its tail");
            Assert.That(Value(target, level), Is.EqualTo(0.6f), "fields are read during the tail");
        }

        [Test]
        public void TwoObjects_OnTwoStreams_SeeTheirOwnOnly()
        {
            MakeHub(Row("notes", "level"));
            string level = ChannelRequestNames.Stream("level");
            string begin = ChannelRequestNames.Stream("begin");
            Pool("notes", Graph(Value(level), Events(begin)), "level");
            ChannelWriter writer = Writer("notes");
            StreamId a = default, b = default;
            Tick(_ =>
            {
                a = writer.Begin();
                writer.Set(a, Field("notes", "level"), 0.25f);
            });
            Tick(_ =>
            {
                b = writer.Begin();
                writer.Set(b, Field("notes", "level"), 0.75f);
            });
            ControlSignalTarget ta = TargetOf(writer, a), tb = TargetOf(writer, b);
            Assert.That(ta, Is.Not.SameAs(tb));
            Assert.That(Value(ta, level), Is.EqualTo(0.25f));
            Assert.That(Value(tb, level), Is.EqualTo(0.75f));
            Assert.That(Events(ta, begin), Is.Empty, "b's begin is not a's");
            Assert.That(Events(tb, begin), Has.Count.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AReusedObject_StartsAfresh(bool deactivateWhenFree)
        {
            MakeHub(Row("notes", ""));
            ControlGraphBuilder builder = new();
            int beginInput = builder.AddInput(ChannelRequestNames.Stream("begin"), ControlSignalKind.Event, ControlValueType.Float);
            int counter = builder.AddOperation(ControlOpcode.Counter, ControlValueType.Float, 0, new[] { 0f });
            int total = builder.AddOutput("total", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(beginInput, 0, counter, 0);
            builder.Connect(counter, 0, total, 0);
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True);
            CompiledControlGraph graph = result.CreateAsset();
            _owned.Add(graph);
            Pool("notes", graph, "", deactivateWhenFree);
            ChannelWriter writer = Writer("notes");

            StreamId first = default;
            Tick(_ => first = writer.Begin());
            ControlSignalTarget target = TargetOf(writer, first);
            Assert.That(target.TryGetOutput("total", out float count), Is.True);
            Assert.That(count, Is.EqualTo(1f));
            Tick(_ => writer.End(first));
            Tick(); // freed one step after an end with no tail
            Assert.That(_pool.InUse, Is.Zero);
            Assert.That(target.gameObject.activeSelf, Is.EqualTo(!deactivateWhenFree), "a free object is inactive when the pool deactivates it");

            StreamId second = default;
            Tick(_ => second = writer.Begin());
            Assert.That(TargetOf(writer, second), Is.SameAs(target), "the free object is reused");
            Assert.That(target.TryGetOutput("total", out count), Is.True);
            Assert.That(count, Is.EqualTo(1f), "the counter started afresh with the new stream");
            Assert.That(_pool.Made, Is.EqualTo(1));
        }

        [Test]
        public void Problems_AgainstTheNamedSchema_AndAgainstTheChannel_ShowOnTheTarget()
        {
            MakeHub(Row("notes", "level"));
            string level = ChannelRequestNames.Stream("level");
            Pool("notes", Graph(
                Value(level),
                Value(ChannelRequestNames.Stream("nothing")),             // not in the named schema
                Value(ChannelRequestNames.Stream("pos"), ControlValueType.Vector2), // named, but a float there
                Value(ChannelRequestNames.Stream("extra")),               // named, but not in the channel
                Value("stream:level;strand=1")), "level, pos, extra");    // a key Stream Signals does not take
            ChannelWriter writer = Writer("notes");
            StreamId id = default;
            Tick(_ =>
            {
                id = writer.Begin();
                writer.Set(id, Field("notes", "level"), 0.5f);
            });
            ControlSignalTarget target = TargetOf(writer, id);
            string all = string.Join("\n", target.Problems);
            Assert.That(all, Does.Contain("the schema of Stream Signals has no field 'nothing'"));
            Assert.That(all, Does.Contain("'stream:pos' is Continuous Vector2 in the graph"));
            Assert.That(all, Does.Contain("channel 'notes' has no field 'extra'"));
            Assert.That(all, Does.Contain("unknown key 'strand'"));
            Assert.That(target.Problems, Has.Count.EqualTo(4), all);
            Assert.That(Value(target, level), Is.EqualTo(0.5f), "the other inputs work");
        }

        [Test]
        public void SixtyFourObjects_AllocateNothing_InSteadyFrames()
        {
            MakeHub(Row("notes", "level, tint:color", initial: 64, maximum: 64));
            Pool("notes", Graph(Value(ChannelRequestNames.Stream("level")), Value(ChannelRequestNames.Stream("tint"), ControlValueType.Color),
                Value(ChannelRequestNames.Stream("age")), Events(ChannelRequestNames.Stream("begin")), Events(ChannelRequestNames.Stream("end"))),
                "level, tint:color");
            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle level = Field("notes", "level");
            StreamId[] ids = new StreamId[64];
            Tick(_ =>
            {
                for (int i = 0; i < ids.Length; i++)
                    ids[i] = writer.Begin();
            });
            ControlSignalTarget[] targets = _pool.GetComponentsInChildren<ControlSignalTarget>(false);
            Assert.That(targets, Has.Length.EqualTo(64));
            float phase = 0;
            Action frame = () =>
            {
                At(Time + BridgeFixture.Frame);
                phase += 0.01f;
                for (int i = 0; i < ids.Length; i++)
                    writer.Set(ids[i], level, phase + i);
                Hub.StepManual(Time);
                ControlFrameHeader header = ControlFrameHeader.Forward(Time, BridgeFixture.Frame);
                for (int t = 0; t < targets.Length; t++)
                    targets[t].Evaluate(header);
            };
            Action window = () =>
            {
                for (int f = 0; f < 100; f++)
                    frame();
            };
            window();
            Assert.That(SteadyAllocation(window), Is.Zero, "bytes over 100 frames, 64 objects");
        }

        [Test]
        public void WithObjectsKeptActive_BeginsAndEndsAllocateNothing()
        {
            MakeHub(Row("notes", "level", initial: 16, maximum: 16));
            Pool("notes", Graph(Value(ChannelRequestNames.Stream("level")), Events(ChannelRequestNames.Stream("begin")),
                Events(ChannelRequestNames.Stream("end"))), "level", deactivate: false);
            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle level = Field("notes", "level");
            StreamId[] ring = new StreamId[8];
            int next = 0;
            ControlSignalTarget[] targets = null;
            Action frame = () =>
            {
                At(Time + BridgeFixture.Frame);
                if (ring[next].IsValid) writer.End(ring[next]);
                ring[next] = writer.Begin();
                writer.Set(ring[next], level, next);
                next = (next + 1) % ring.Length;
                Hub.StepManual(Time);
                ControlFrameHeader header = ControlFrameHeader.Forward(Time, BridgeFixture.Frame);
                for (int t = 0; t < targets.Length; t++)
                    targets[t].Evaluate(header);
            };
            for (int f = 0; f < 40; f++)
                Tick(_ =>
                {
                    if (ring[next].IsValid) writer.End(ring[next]);
                    ring[next] = writer.Begin();
                    next = (next + 1) % ring.Length;
                });
            targets = _pool.GetComponentsInChildren<ControlSignalTarget>(true);
            Assert.That(_pool.Made, Is.LessThanOrEqualTo(10), "objects are reused");
            Action window = () =>
            {
                for (int f = 0; f < 100; f++)
                    frame();
            };
            window();
            Assert.That(SteadyAllocation(window), Is.Zero, "a begin and an end every frame, on reused objects kept active");
        }

        [Test]
        public void WithObjectsDeactivated_EachBeginRebuildsTheTarget_AndItsCostIsRecorded()
        {
            MakeHub(Row("notes", "level", initial: 16, maximum: 16));
            Pool("notes", Graph(Value(ChannelRequestNames.Stream("level")), Events(ChannelRequestNames.Stream("begin"))), "level");
            ChannelWriter writer = Writer("notes");
            StreamId[] ring = new StreamId[8];
            int next = 0;
            Action<double> churn = _ =>
            {
                if (ring[next].IsValid) writer.End(ring[next]);
                ring[next] = writer.Begin();
                next = (next + 1) % ring.Length;
            };
            for (int f = 0; f < 40; f++)
                Tick(churn);
            int made = _pool.Made;
            ControlSignalTarget[] all = _pool.GetComponentsInChildren<ControlSignalTarget>(true);
            long bytes = SteadyAllocation(() =>
            {
                for (int f = 0; f < 100; f++)
                {
                    At(Time + BridgeFixture.Frame);
                    churn(Time);
                    Hub.StepManual(Time);
                    ControlFrameHeader header = ControlFrameHeader.Forward(Time, BridgeFixture.Frame);
                    for (int i = 0; i < all.Length; i++)
                        if (all[i].isActiveAndEnabled)
                            all[i].Evaluate(header);
                }
            });
            Assert.That(_pool.Made, Is.EqualTo(made), "no object was made in the window");
            // Control Signals rebuilds a target when its object is activated (Backlog §8): the bytes
            // are that rebuild's.
            Debug.Log($"[Stream Signals] objects deactivated when free: {bytes / 100} bytes per begin (100 begins, {made} objects)");
            Assert.Pass($"{bytes / 100} bytes per begin");
        }
    }
}
