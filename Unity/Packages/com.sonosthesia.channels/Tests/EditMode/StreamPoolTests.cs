using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>Stream handlers and the stream pool (plan §5.4, M5).</summary>
    public sealed class StreamPoolTests
    {
        private readonly List<GameObject> _made = new();
        private readonly List<string> _log = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private GameObject _template;

        [SetUp]
        public void SetUp()
        {
            _log.Clear();
            RecordingStreamHandler.Log = _log;
            GameObject root = new("hub");
            _made.Add(root);
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("lamps", addedFields: "pitch:fixed, level", initialStrands: 2, maximumStrands: 64, tail: 0.5f),
                new ChannelDeclaration("pair", initialStrands: 2, maximumStrands: 2, whenFull: ChannelFullPolicy.StealOldest));
            _hub.TryGetChannel("lamps", out _channel);
            _template = new GameObject("lamp");
            _template.SetActive(false);
            _made.Add(_template);
            RecordingStreamHandler handler = _template.AddComponent<RecordingStreamHandler>();
            handler.RecordUpdates = false;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            RecordingStreamHandler.Log = null;
        }

        private StreamPool Pool(string channel = "lamps", bool enabled = true)
        {
            GameObject holder = new("pool");
            holder.SetActive(false);
            holder.transform.SetParent(_hub.transform, false);
            StreamPool pool = holder.AddComponent<StreamPool>();
            pool.Configure(channel, _template);
            pool.enabled = enabled;
            holder.SetActive(true);
            return pool;
        }

        private void Frame(StreamPool pool, double time)
        {
            pool.Refresh();
            _hub.StepManual(time);
        }

        [Test]
        public void EachStreamHasAnInstance_FromItsBeginToItsFree()
        {
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            StreamId a = writer.Begin();
            StreamId b = writer.Begin();
            Frame(pool, 0.0);
            Assert.That(pool.InUse, Is.EqualTo(2));
            Assert.That(pool.Made, Is.EqualTo(2));
            GameObject first = pool.InstanceOf(0);
            Assert.That(first.activeSelf, Is.True);
            Assert.That(first.GetComponent<RecordingStreamHandler>().Current, Is.EqualTo(a));
            Assert.That(pool.InstanceOf(1).GetComponent<RecordingStreamHandler>().Current, Is.EqualTo(b));

            writer.EndAll(StreamEndReason.Released);
            Frame(pool, 0.1);
            Frame(pool, 0.7);
            Assert.That(pool.InUse, Is.Zero);
            Assert.That(pool.FreeCount, Is.EqualTo(2));
            Assert.That(first.activeSelf, Is.False, "Deactivated when free.");
            Assert.That(_log.Where(l => l.StartsWith("free")).Count(), Is.EqualTo(2));
        }

        [Test]
        public void HandlersAreCalledBeginUpdateEndFree()
        {
            StreamPool pool = Pool();
            _template.GetComponent<RecordingStreamHandler>().RecordUpdates = true;
            ChannelWriter writer = _channel.CreateWriter();
            StreamId a = writer.Begin();
            Frame(pool, 0.0);
            writer.End(a);
            Frame(pool, 0.1);
            Frame(pool, 0.4);
            Frame(pool, 0.6);
            Assert.That(_log, Is.EqualTo(new[]
            {
                $"begin {a} on 0", $"update {a} Live",
                $"end {a} Released", $"update {a} Released",
                $"update {a} Released",
                $"free {a}"
            }));
        }

        [Test]
        public void TheTailKeepsTheInstanceAfterTheEnd()
        {
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            StreamId a = writer.Begin();
            Frame(pool, 0.0);
            writer.End(a);
            Frame(pool, 0.1);
            Assert.That(pool.InUse, Is.EqualTo(1));
            Assert.That(pool.InstanceOf(0).activeSelf, Is.True);
            Frame(pool, 0.4);
            Assert.That(pool.InUse, Is.EqualTo(1), "0.3 s into a 0.5 s tail.");
            Frame(pool, 0.6);
            Assert.That(pool.InUse, Is.Zero);
        }

        [Test]
        public void AnInstanceIsReused_ASecondRunOfTheSameLoadMakesNone_AndAllocatesNothing()
        {
            StreamPool pool = Pool();
            pool.Refresh();
            RecordingStreamHandler.Log = null; // the log formats strings; the pool must not allocate
            ChannelWriter writer = _channel.CreateWriter();
            ChannelFieldHandle pitch = _channel.Schema.GetHandle("pitch");
            double time = 0;

            void Load()
            {
                for (int frame = 0; frame < 40; frame++)
                {
                    _hub.ManualTime = time;
                    if (frame % 4 == 0)
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            StreamId id = writer.Begin();
                            writer.Set(id, pitch, i);
                        }
                    }
                    if (frame % 4 == 2)
                        writer.EndAll(StreamEndReason.Released);
                    _hub.StepManual(time);
                    time += 0.1;
                }
            }

            Action load = Load;
            load();
            int made = pool.Made;
            Assert.That(made, Is.GreaterThanOrEqualTo(6));
            long bytes = AllocationProbe.SteadyAllocation(load);
            Assert.That(pool.Made, Is.EqualTo(made), "The second run makes no instance.");
            Assert.That(bytes, Is.Zero);
        }

        [Test]
        public void APoolEnabledLateTakesUpTheStreamsInFlight()
        {
            ChannelWriter writer = _channel.CreateWriter();
            ChannelFieldHandle pitch = _channel.Schema.GetHandle("pitch");
            StreamId live = writer.Begin();
            writer.Set(live, pitch, 48f);
            StreamId released = writer.Begin();
            _hub.StepManual(0.0);
            writer.End(released);
            _hub.StepManual(0.1);

            StreamPool pool = Pool(enabled: false);
            pool.enabled = true;
            Assert.That(pool.InUse, Is.EqualTo(2));
            RecordingStreamHandler liveHandler = pool.InstanceOf(0).GetComponent<RecordingStreamHandler>();
            RecordingStreamHandler releasedHandler = pool.InstanceOf(1).GetComponent<RecordingStreamHandler>();
            Assert.That(liveHandler.Current, Is.EqualTo(live));
            Assert.That(liveHandler.Begins, Is.EqualTo(1));
            Assert.That(liveHandler.Ends, Is.Zero);
            Assert.That(releasedHandler.Current, Is.EqualTo(released));
            Assert.That(releasedHandler.Ends, Is.EqualTo(1), "A stream in its tail is taken up with its end.");
            Frame(pool, 0.7);
            Assert.That(pool.InUse, Is.EqualTo(1));
        }

        [Test]
        public void AStolenStrandGivesEndStolen_Free_ThenBeginForTheNewStream()
        {
            StreamPool pool = Pool("pair");
            _hub.TryGetChannel("pair", out ControlChannel pair);
            ChannelWriter writer = pair.CreateWriter();
            StreamId a = writer.Begin();
            Frame(pool, 0.0);
            StreamId b = writer.Begin();
            Frame(pool, 0.1);
            _log.Clear();
            StreamId c = writer.Begin();
            Frame(pool, 0.2);
            Assert.That(_log, Is.EqualTo(new[] { $"end {a} Stolen", $"free {a}", $"begin {c} on 0" }));
            Assert.That(pool.InUse, Is.EqualTo(2));
            Assert.That(pool.InstanceOf(1).GetComponent<RecordingStreamHandler>().Current, Is.EqualTo(b));
        }

        [Test]
        public void AHandlerCannotKeepItsInstance()
        {
            // 1.x: a handler that never said it had finished kept its pooled object forever.
            _template.AddComponent<StubbornHandler>();
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            for (int i = 0; i < 5; i++) writer.Begin();
            Frame(pool, 0.0);
            writer.EndAll(StreamEndReason.Released);
            Frame(pool, 0.1);
            Frame(pool, 1.0);
            Assert.That(pool.InUse, Is.Zero);
            Assert.That(pool.FreeCount, Is.EqualTo(pool.Made));
            Assert.That(pool.Made, Is.EqualTo(5));
        }

        [Test]
        public void TheRecordsGrowWithTheTable()
        {
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            StreamId[] ids = Enumerable.Range(0, 10).Select(_ => writer.Begin()).ToArray();
            Frame(pool, 0.0);
            Assert.That(_channel.Capacity, Is.EqualTo(16));
            Assert.That(pool.InUse, Is.EqualTo(10));
            for (int i = 0; i < ids.Length; i++)
                Assert.That(pool.InstanceOf(i).GetComponent<RecordingStreamHandler>().Current, Is.EqualTo(ids[i]));
        }

        [Test]
        public void DisablingThePoolFreesEveryInstance()
        {
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            writer.Begin();
            writer.Begin();
            Frame(pool, 0.0);
            pool.enabled = false;
            Assert.That(pool.InUse, Is.Zero);
            Assert.That(pool.FreeCount, Is.EqualTo(2));
            Assert.That(_channel.ListenerCount, Is.Zero);
            Assert.That(_log.Count(l => l.StartsWith("free")), Is.EqualTo(2));
            Assert.That(_log.Any(l => l.StartsWith("end")), Is.False, "The streams go on; only the pool let go.");
        }

        [Test]
        public void AChannelThatIsRemadeIsFollowed()
        {
            StreamPool pool = Pool();
            ChannelWriter writer = _channel.CreateWriter();
            writer.Begin();
            Frame(pool, 0.0);
            _hub.SetDeclarations(new[] { new ChannelDeclaration("lamps", addedFields: "pitch:fixed, level", tail: 0.1f) });
            Frame(pool, 0.1);
            Assert.That(pool.Channel, Is.Not.SameAs(_channel));
            Assert.That(pool.InUse, Is.Zero);
            Assert.That(_log.Count(l => l.Contains("Reset")), Is.EqualTo(1));
            pool.Channel.CreateWriter().Begin();
            Frame(pool, 0.2);
            Assert.That(pool.InUse, Is.EqualTo(1));
        }

        [Test]
        public void AMissingNameIsReportedOnThePool()
        {
            StreamPool pool = Pool("nothing");
            pool.Refresh();
            Assert.That(pool.Channel, Is.Null);
            Assert.That(pool.Problem, Does.Contain("'nothing'"));
            Assert.That(_hub.Problems.Any(p => p.Contains("'nothing'")), Is.True);
        }
    }
}
