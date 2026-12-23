using System;
using System.Collections.Generic;
using NUnit.Framework;
using R3;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Testing;

namespace Sonosthesia.Channels.Reactive.Tests
{
    /// <summary>
    /// The R3 adapter (plan §5.1, M2): a channel as an observable of streams, and a writer fed
    /// by observables. Channels on a manual clock, stepped by the test; R3's fake frame provider
    /// where a test needs frames.
    /// </summary>
    public sealed class ChannelObservablesTests
    {
        private ManualChannelClock _clock;
        private ControlChannel _channel;
        private ChannelWriter _writer;
        private ChannelFieldHandle _level;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualChannelClock(10.0);
            ChannelSchema schema = ChannelSchema.Create("r3-test-" + Guid.NewGuid().ToString("N"),
                ChannelFieldDefinition.Fixed("key"),
                ChannelFieldDefinition.Changing("level"));
            _channel = new ControlChannel("streams", schema, new ChannelSettings(2, 64, tail: 0.1), _clock);
            _writer = _channel.CreateWriter(this);
            _level = schema.GetHandle("level");
            _now = 10.0;
        }

        private void Step()
        {
            _now += 1.0 / 60.0;
            _clock.Now = _now;
            _channel.Step(_now);
        }

        private StreamId Begin(float level)
        {
            StreamId id = _writer.Begin();
            _writer.Set(id, _level, level);
            return id;
        }

        [Test]
        public void ALateSubscriberGetsTheStreamsInFlight_ThenTheNewOnes()
        {
            Begin(0.1f);
            Begin(0.2f);
            Step();
            List<StreamId> seen = new();
            using IDisposable subscription = _channel.ObserveStreams().Subscribe(stream => seen.Add(stream.Id));
            Assert.That(seen.Count, Is.EqualTo(2), "the streams in flight, at the subscription");
            StreamId third = Begin(0.3f);
            Assert.That(seen.Count, Is.EqualTo(2), "a begin is seen at the step, not at the write");
            Step();
            Assert.That(seen, Has.Count.EqualTo(3).And.Contains(third));
        }

        [Test]
        public void TwoSubscribersSeeTheSameStreamsAndValues()
        {
            List<string> a = new(), b = new();
            using IDisposable first = Subscribe(a);
            Begin(0.25f);
            Step();
            using IDisposable second = Subscribe(b);
            StreamId id = _channel.ActiveStrands.Length > 0 ? _channel.View(_channel.ActiveStrands[0]).Id : default;
            _writer.Set(id, _level, 0.5f);
            Step();
            _writer.Set(id, _level, 0.75f);
            Step();
            _writer.End(id, StreamEndReason.Killed);
            Step();
            Assert.That(a, Is.EqualTo(new[] { "begin", "update 0.25", "update 0.5", "update 0.75", "end Killed" }));
            Assert.That(b, Is.EqualTo(new[] { "begin", "update 0.5", "update 0.75", "end Killed" }),
                "the second subscriber arrived after the first update: the same stream, the same values from then on");
        }

        private IDisposable Subscribe(List<string> log) => _channel.ObserveStreams().Subscribe(stream =>
        {
            log.Add("begin");
            stream.Updated.Subscribe(s => log.Add("update " + s.View.GetFloat(_level).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
            stream.Ended.Subscribe(reason => log.Add($"end {reason}"));
        });

        [Test]
        public void EndedGivesTheReasonToASubscriberThatArrivesLate_AndFreedFollowsTheTail()
        {
            ChannelStream held = null;
            using IDisposable subscription = _channel.ObserveStreams().Subscribe(stream => held = stream);
            StreamId id = Begin(1f);
            Step();
            Assert.That(held, Is.Not.Null);
            Assert.That(held.Id, Is.EqualTo(id));
            Assert.That(held.IsLive, Is.True);
            _writer.End(id, StreamEndReason.TimedOut);
            Step();
            Assert.That(held.IsLive, Is.False);
            StreamEndReason late = StreamEndReason.None;
            bool lateCompleted = false;
            held.Ended.Subscribe(reason => late = reason, _ => lateCompleted = true);
            Assert.That(late, Is.EqualTo(StreamEndReason.TimedOut), "a subscriber after the end gets the reason");
            Assert.That(lateCompleted, Is.True);
            bool freed = false;
            held.Freed.Subscribe(_ => freed = true);
            Assert.That(freed, Is.False, "still in its tail of 0.1 s");
            for (int i = 0; i < 8; i++) Step();
            Assert.That(freed, Is.True, "freed when the tail is over");
        }

        [Test]
        public void AStreamThatBeginsAndEndsInOneFrameIsSeenWithItsValuesAndItsEnd()
        {
            float level = -1f;
            StreamEndReason reason = StreamEndReason.None;
            using IDisposable subscription = _channel.ObserveStreams().Subscribe(stream =>
            {
                level = stream.View.GetFloat(_level);
                stream.Ended.Subscribe(r => reason = r);
            });
            StreamId id = Begin(0.6f);
            _writer.End(id);
            Step();
            Assert.That(level, Is.EqualTo(0.6f));
            Assert.That(reason, Is.EqualTo(StreamEndReason.Released));
        }

        [Test]
        public void DisposalLeavesNoListener_AndTheStreamsHandedOutComplete()
        {
            int listeners = _channel.ListenerCount;
            bool updatedCompleted = false;
            IDisposable first = _channel.ObserveStreams().Subscribe(stream => stream.Updated.Subscribe(_ => { }, _ => updatedCompleted = true));
            IDisposable second = _channel.ObserveStreams().Subscribe(_ => { });
            Assert.That(_channel.ListenerCount, Is.EqualTo(listeners + 1), "subscribers of a channel share one listener");
            Begin(0.5f);
            Step();
            first.Dispose();
            Assert.That(_channel.ListenerCount, Is.EqualTo(listeners + 1), "one subscriber left");
            second.Dispose();
            Assert.That(_channel.ListenerCount, Is.EqualTo(listeners), "the last disposal removes the listener");
            Assert.That(updatedCompleted, Is.True, "a stream handed out completes when the adapter lets go");
        }

        [Test]
        public void FollowsATableThatGrows()
        {
            List<int> strands = new();
            using IDisposable subscription = _channel.ObserveStreams().Subscribe(stream => strands.Add(stream.Strand));
            for (int i = 0; i < 10; i++) Begin(i / 10f);
            Step();
            Assert.That(_channel.Capacity, Is.GreaterThanOrEqualTo(10), "the table grew from 2");
            Assert.That(strands, Is.EquivalentTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }));
            int updates = 0;
            using IDisposable all = _channel.ObserveStreams().Subscribe(stream => stream.Updated.Subscribe(_ => updates++));
            Step();
            Assert.That(updates, Is.EqualTo(10), "every stream, on every strand of the grown table, updates once per frame");
        }

        [Test]
        public void TheWriterBeginsWritesAndEndsAStreamPerInnerObservable()
        {
            Subject<Observable<float>> outer = new();
            using IDisposable writing = _channel.WriteStreams(outer, "level");
            Subject<float> inner = new();
            outer.OnNext(inner);
            inner.OnNext(0.4f);
            Step();
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            Assert.That(_channel.View(_channel.ActiveStrands[0]).GetFloat(_level), Is.EqualTo(0.4f));
            inner.OnNext(0.9f);
            Step();
            Assert.That(_channel.View(_channel.ActiveStrands[0]).GetFloat(_level), Is.EqualTo(0.9f));
            inner.OnCompleted();
            Step();
            Assert.That(_channel.LiveCount, Is.Zero);
            Assert.That(_channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.Released));

            Subject<float> failing = new();
            outer.OnNext(failing);
            Step();
            failing.OnCompleted(new InvalidOperationException("test"));
            Step();
            Assert.That(_channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.Killed), "an inner observable that fails ends its stream as killed");
        }

        [Test]
        public void DisposingTheWriterEndsItsLiveStreams()
        {
            Subject<Observable<float>> outer = new();
            IDisposable writing = _channel.WriteStreams(outer, "level");
            outer.OnNext(new Subject<float>());
            outer.OnNext(new Subject<float>());
            Step();
            Assert.That(_channel.LiveCount, Is.EqualTo(2));
            writing.Dispose();
            Step();
            Assert.That(_channel.LiveCount, Is.Zero);
            Assert.That(_channel.Ended.Length, Is.EqualTo(2));
            foreach (StrandEvent e in _channel.Ended)
                Assert.That(e.Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        [Test]
        public void TheWriterFollowsFramesOfR3sFakeFrameProvider()
        {
            FakeFrameProvider frames = new();
            Subject<Observable<float>> outer = new();
            using IDisposable writing = _channel.WriteStreams(outer, "level");
            // Three frames of values, then completion: a stream three frames long.
            outer.OnNext(Observable.EveryUpdate(frames).Select(_ => (float)frames.GetFrameCount()).Take(3));
            List<float> levels = new();
            for (int i = 0; i < 5; i++)
            {
                frames.Advance();
                Step();
                if (_channel.LiveCount > 0) levels.Add(_channel.View(_channel.ActiveStrands[0]).GetFloat(_level));
            }
            Assert.That(levels.Count, Is.EqualTo(2), "live after the first two frames; the third value completes it");
            Assert.That(_channel.Counters.Ended, Is.EqualTo(1));
            Assert.That(levels[1], Is.GreaterThan(levels[0]), "each frame wrote the frame's count");
        }

        [Test, Explicit, Category(ChannelsProbe.Category)]
        public void CostPerStream()
        {
            // Streams begin and end in turn; one subscriber that subscribes to each stream's Updated and Ended.
            int streams = 0;
            using IDisposable subscription = _channel.ObserveStreams().Subscribe(stream =>
            {
                streams++;
                stream.Updated.Subscribe(_ => { });
                stream.Ended.Subscribe(_ => { });
            });
            StreamId[] live = new StreamId[8];
            for (int i = 0; i < live.Length; i++) live[i] = Begin(0.5f);
            Step();
            int turn = 0;
            Action frameWithTurnover = () =>
            {
                _writer.End(live[turn % live.Length]);
                live[turn % live.Length] = Begin(0.5f);
                turn++;
                Step();
            };
            Action frameWithUpdates = () =>
            {
                for (int i = 0; i < live.Length; i++) _writer.Set(live[i], _level, 0.25f);
                Step();
            };
            for (int i = 0; i < 200; i++) frameWithTurnover();
            long turnoverBytes = 0;
            const int turns = 100;
            for (int i = 0; i < turns; i++) turnoverBytes += AllocationProbe.AllocatedBytes(frameWithTurnover);
            long updateBytes = AllocationProbe.SteadyAllocation(frameWithUpdates);
            ChannelsProbe.Timing turnover = ChannelsProbe.PerCall(frameWithTurnover, 200);
            ChannelsProbe.Timing updates = ChannelsProbe.PerCall(frameWithUpdates, 200);
            ChannelsProbe.Report($"adapter, 8 live streams, 1 subscriber with Updated and Ended per stream: " +
                                 $"a frame where one stream ends and one begins {turnover}, {turnoverBytes / (double)turns:0} B; " +
                                 $"a frame of updates only {updates}, {updateBytes} B");
            Assert.That(updateBytes, Is.Zero, "updates allocate nothing");
        }
    }
}
