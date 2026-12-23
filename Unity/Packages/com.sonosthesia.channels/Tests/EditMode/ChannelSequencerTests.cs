using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>The sequencer (plan §5.5, M6).</summary>
    [NoAutoStaticsCleanup]
    public sealed class ChannelSequencerTests
    {
        private readonly List<GameObject> _made = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private ChannelSequencer _sequencer;

        [SetUp]
        public void SetUp()
        {
            GameObject root = new("hub");
            _made.Add(root);
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("seq", addedFields: "pitch:fixed, level, where:vector3", tail: 0.25f));
            _hub.TryGetChannel("seq", out _channel);
            GameObject source = new("sequencer");
            source.transform.SetParent(root.transform, false);
            _sequencer = source.AddComponent<ChannelSequencer>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        private static readonly SequencerStep[] Overlapping =
        {
            new(0.000f, 0.50f, 60, 0.8f, 1, 2, 3),
            new(0.130f, 0.20f, 62, 0.5f),
            new(0.250f, 0.00f, 64, 0.3f),
            new(0.333f, 0.71f, 65, 1.0f),
            new(0.900f, 0.05f, 67, 0.2f),
        };

        private List<(string kind, double time, float pitch)> Play(int framesPerSecond, double seconds, double start = 0.0)
        {
            List<(string, double, float)> events = new();
            ChannelFieldHandle pitch = _channel.Schema.GetHandle("pitch");
            _hub.ManualTime = start;
            _sequencer.Play();
            double delta = 1.0 / framesPerSecond;
            for (int frame = 0; frame * delta <= seconds + 1e-9; frame++)
            {
                double now = start + frame * delta;
                _hub.ManualTime = now;
                _sequencer.Tick();
                _hub.StepManual(now);
                foreach (StrandEvent e in _channel.Begun)
                    events.Add(("begin", e.Time, _channel.Values(e.Strand)[pitch.Offset]));
                foreach (StrandEvent e in _channel.Ended)
                    events.Add(("end", e.Time, 0f));
            }
            return events;
        }

        [Test]
        public void EventTimesEqualTheAuthoredTimes_At30And120FramesPerSecond()
        {
            _sequencer.Configure("seq", Overlapping, 0f, false);
            List<(string kind, double time, float pitch)> at30 = Play(30, 2.0, start: 10.0);
            _sequencer.Stop();
            List<(string kind, double time, float pitch)> at120 = Play(120, 2.0, start: 20.0);

            foreach ((List<(string kind, double time, float pitch)> run, double start) in new[] { (at30, 10.0), (at120, 20.0) })
            {
                double[] begins = Overlapping.Select(s => start + s.start).OrderBy(t => t).ToArray();
                double[] ends = Overlapping.Select(s => start + s.start + (double)s.length).OrderBy(t => t).ToArray();
                Assert.That(run.Where(e => e.kind == "begin").Select(e => e.time).OrderBy(t => t), Is.EqualTo(begins).Within(1e-9));
                Assert.That(run.Where(e => e.kind == "end").Select(e => e.time).OrderBy(t => t), Is.EqualTo(ends).Within(1e-9));
                Assert.That(run.Where(e => e.kind == "begin").Select(e => e.pitch).OrderBy(p => p), Is.EqualTo(new[] { 60f, 62f, 64f, 65f, 67f }));
            }
            Assert.That(_sequencer.IsPlaying, Is.False, "Played once, it stops.");
        }

        [Test]
        public void TheRowSetsEachFieldInSchemaOrder()
        {
            _sequencer.Configure("seq", new[] { new SequencerStep(0f, 1f, 60, 0.8f, 1, 2, 3) }, 0f, false);
            Play(60, 0.1);
            StreamView view = _channel.View(_channel.ActiveStrands[0]);
            Assert.That(view.GetFloat(_channel.Schema.GetHandle("pitch")), Is.EqualTo(60f));
            Assert.That(view.GetFloat(_channel.Schema.GetHandle("level")), Is.EqualTo(0.8f));
            Assert.That(view.GetVector3(_channel.Schema.GetHandle("where")), Is.EqualTo(new Vector3(1, 2, 3)));
        }

        [Test]
        public void ALoopPlaysAgain()
        {
            _sequencer.Configure("seq", new[] { new SequencerStep(0.2f, 0.3f, 50) }, 1f, false);
            List<(string kind, double time, float pitch)> events = Play(60, 3.5);
            Assert.That(events.Where(e => e.kind == "begin").Select(e => e.time), Is.EqualTo(new[] { 0.2, 1.2, 2.2, 3.2 }).Within(1e-6));
            Assert.That(events.Where(e => e.kind == "end").Select(e => e.time), Is.EqualTo(new[] { 0.5, 1.5, 2.5 }).Within(1e-6));
            Assert.That(_sequencer.IsPlaying, Is.True);
        }

        [Test]
        public void DisablingEndsTheStreamsWithSourceLost()
        {
            _sequencer.Configure("seq", new[] { new SequencerStep(0f, 5f, 50), new SequencerStep(0f, 5f, 51) }, 0f, false);
            Play(60, 0.1);
            Assert.That(_channel.LiveCount, Is.EqualTo(2));
            _sequencer.enabled = false;
            _hub.StepManual(0.2);
            Assert.That(_channel.LiveCount, Is.Zero);
            Assert.That(_channel.Ended.Length, Is.EqualTo(2));
            Assert.That(_channel.Ended.ToArray().All(e => e.Reason == StreamEndReason.SourceLost), Is.True);
        }

        [Test]
        public void AMissingChannelIsReported()
        {
            _sequencer.Configure("absent", Overlapping, 0f, false);
            _sequencer.Play();
            _sequencer.Tick();
            Assert.That(_sequencer.Problem, Does.Contain("'absent'"));
        }

        [Test]
        public void ASteadyLoopAllocatesNothing()
        {
            _sequencer.Configure("seq", Overlapping, 1f, false);
            _hub.ManualTime = 0;
            _sequencer.Play();
            double time = 0;
            System.Action frames = () =>
            {
                for (int i = 0; i < 120; i++)
                {
                    time += 1.0 / 60.0;
                    _hub.ManualTime = time;
                    _sequencer.Tick();
                    _hub.StepManual(time);
                }
            };
            frames();
            Assert.That(AllocationProbe.SteadyAllocation(frames), Is.Zero);
        }
    }
}
