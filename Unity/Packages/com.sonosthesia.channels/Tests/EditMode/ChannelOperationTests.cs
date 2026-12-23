using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Editor;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// The operation base and the order of the step (plan §5.1, M1): the order of a chain and of
    /// two readers of one channel, a cycle, one writer kind per channel (D2), a follower's parents,
    /// times and reasons, refusal and steal on its output, enabling late, disabling, growth, writes
    /// during the tail (D3), the Inspectors, and 0 bytes per frame.
    /// </summary>
    public sealed class ChannelOperationTests
    {
        private const double Frame = 1.0 / 60.0;
        private readonly List<GameObject> _made = new();
        private readonly List<ChannelSequencer> _sequencers = new();
        private ControlChannelHub _hub;

        [SetUp]
        public void SetUp()
        {
            _sequencers.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            _sequencers.Clear();
            _hub = null;
        }

        private static ChannelDeclaration Row(string name, int initial = 16, int maximum = 1024,
            ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, float tail = 0f) =>
            new(name, ChannelSchemas.EmptyName, "pitch:fixed, level", initial, maximum, whenFull, "", tail);

        private ControlChannelHub MakeHub(params ChannelDeclaration[] rows)
        {
            GameObject root = new("hub");
            _made.Add(root);
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, rows);
            return _hub;
        }

        // On an inactive object, so that the component is configured before it is enabled.
        private T Add<T>(string name) where T : Component
        {
            GameObject made = new(name);
            made.SetActive(false);
            made.transform.SetParent(_hub.transform, false);
            return made.AddComponent<T>();
        }

        private TestRelay Relay(string name, string output, params string[] inputs) => Relay(name, output, 0, inputs);

        private TestRelay Relay(string name, string output, int limit, params string[] inputs)
        {
            TestRelay relay = Add<TestRelay>(name);
            relay.Configure(output, limit, inputs);
            relay.gameObject.SetActive(true);
            return relay;
        }

        private ChannelSequencer Sequencer(string channel, float loop, params SequencerStep[] steps)
        {
            ChannelSequencer sequencer = Add<ChannelSequencer>("sequencer " + channel);
            sequencer.Configure(channel, steps, loop);
            sequencer.gameObject.SetActive(true); // plays on enable
            _sequencers.Add(sequencer);
            return sequencer;
        }

        // One frame as Unity runs it: sources in Update, the hub in LateUpdate.
        private void Step(double time)
        {
            _hub.ManualTime = time;
            foreach (ChannelSequencer sequencer in _sequencers)
                if (sequencer != null && sequencer.isActiveAndEnabled)
                    sequencer.Tick();
            _hub.StepManual(time);
        }

        private ControlChannel Channel(string name)
        {
            Assert.That(_hub.TryGetChannel(name, out ControlChannel channel), Is.True, name);
            return channel;
        }

        private static StreamView Only(ControlChannel channel)
        {
            Assert.That(channel.InUse, Is.EqualTo(1), channel.ToString());
            return channel.View(channel.ActiveStrands[0]);
        }

        [Test]
        public void AChainOfThreeOperations_RunsInOrder_AndCarriesAStreamInOneFrame()
        {
            // Rows and operations in the reverse of the chain: the hub orders them.
            MakeHub(Row("d"), Row("c"), Row("b"), Row("a"));
            Relay("r3", "d", "c");
            Relay("r2", "c", "b");
            Relay("r1", "b", "a");
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 60f, 0.25f));

            Step(0);

            Assert.That(_hub.DescribeOrder(), Is.EqualTo("a, TestRelay 'r1', b, TestRelay 'r2', c, TestRelay 'r3', d"));
            StreamView a = Only(Channel("a"));
            StreamView b = Only(Channel("b"));
            StreamView c = Only(Channel("c"));
            StreamView d = Only(Channel("d"));
            Assert.That(b.Parent, Is.EqualTo(a.Id));
            Assert.That(c.Parent, Is.EqualTo(b.Id));
            Assert.That(d.Parent, Is.EqualTo(c.Id));
            ChannelFieldHandle pitch = Channel("d").Schema.GetHandle("pitch");
            ChannelFieldHandle level = Channel("d").Schema.GetHandle("level");
            Assert.That(d.GetFloat(pitch), Is.EqualTo(60f));
            Assert.That(d.GetFloat(level), Is.EqualTo(0.25f));
            Assert.That(_hub.Problems, Is.Empty);
            Assert.That(_hub.WriterOf(Channel("d")).name, Is.EqualTo("r3"));
            Assert.That(_hub.WriterOf(Channel("a")), Is.Null);
        }

        [Test]
        public void TwoOperationsReadingOneChannel_BothFollowInTheSameFrame()
        {
            MakeHub(Row("b"), Row("a"), Row("c"));
            Relay("to b", "b", "a");
            Relay("to c", "c", "a");
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 61f, 0f));

            Step(0);

            string order = _hub.DescribeOrder();
            Assert.That(order.IndexOf("a,", StringComparison.Ordinal), Is.LessThan(order.IndexOf("'to b'", StringComparison.Ordinal)));
            Assert.That(order.IndexOf("a,", StringComparison.Ordinal), Is.LessThan(order.IndexOf("'to c'", StringComparison.Ordinal)));
            Assert.That(order.IndexOf("'to b'", StringComparison.Ordinal), Is.LessThan(order.LastIndexOf(" b", StringComparison.Ordinal)));
            Assert.That(Only(Channel("b")).Parent, Is.EqualTo(Only(Channel("a")).Id));
            Assert.That(Only(Channel("c")).Parent, Is.EqualTo(Only(Channel("a")).Id));
        }

        [Test]
        public void ACycleIsReported_AndTheOperationThatClosesItReadsTheLastFrame()
        {
            MakeHub(Row("src"), Row("a"), Row("b"));
            TestRelay merge = Relay("merge", "a", "src", "b");
            TestRelay back = Relay("back", "b", 1, "a");
            Sequencer("src", 0f, new SequencerStep(0f, 1f, 62f, 0f));

            Step(0);
            Assert.That(Channel("a").InUse, Is.EqualTo(1), "The source's stream reaches a in its frame.");
            Assert.That(Channel("b").InUse, Is.EqualTo(1), "and b.");
            StreamId fromB = Only(Channel("b")).Id;

            Step(Frame);
            Assert.That(Channel("a").InUse, Is.EqualTo(2), "b's stream reaches a one frame later.");
            Assert.That(Channel("a").View(Channel("a").ActiveStrands[1]).Parent, Is.EqualTo(fromB));

            ChannelOperation closing = merge.ClosesCycle ? merge : back;
            Assert.That(merge.ClosesCycle ^ back.ClosesCycle, Is.True, "Exactly one operation closes the cycle.");
            Assert.That(closing.Problems.Any(p => p.Contains("cycle")), Is.True);
            Assert.That(_hub.Problems.Count(p => p.Contains("cycle")), Is.EqualTo(1));
            ChannelOperation other = closing == merge ? (ChannelOperation)back : merge;
            Assert.That(other.Problems, Is.Empty);
        }

        [Test]
        public void D2_AChannelWrittenByAnOperationAndBySources_IsAProblemOnTheHubAndTheOperation()
        {
            MakeHub(Row("a"), Row("b"));
            TestRelay relay = Relay("relay", "b", "a");
            Sequencer("b", 0f, new SequencerStep(0f, 1f, 63f, 0f));

            Step(0);

            Assert.That(_hub.Problems.Count(p => p.Contains("not both")), Is.EqualTo(1));
            Assert.That(relay.Problems.Count(p => p.Contains("not both") && p.Contains("sequencer b")), Is.EqualTo(1));
            Assert.That(relay.Runs, Is.True, "The operation still runs; the problem is reported.");
        }

        [Test]
        public void TwoOperationsWritingOneChannel_TheSecondDoesNotRun()
        {
            MakeHub(Row("a"), Row("b"));
            TestRelay first = Relay("first", "b", "a");
            TestRelay second = Relay("second", "b", "a");
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 64f, 0f));

            Step(0);

            Assert.That(first.Runs, Is.True);
            Assert.That(second.Runs, Is.False);
            Assert.That(second.Problems.Any(p => p.Contains("one operation writing it")), Is.True);
            Assert.That(_hub.Problems.Any(p => p.Contains("'second' does not run")), Is.True);
            Assert.That(Channel("b").InUse, Is.EqualTo(1), "Only the first follows.");
        }

        [Test]
        public void AFollowerKeepsTheParentTheTimesAndTheReason()
        {
            MakeHub(Row("a"), Row("b"));
            Relay("relay", "b", "a");
            ChannelSequencer sequencer = Sequencer("a", 0f,
                new SequencerStep(0.005f, 0.02f, 1f, 0f),
                new SequencerStep(0.03f, 10f, 2f, 0f));
            List<StrandEvent> aEvents = new(), bEvents = new();

            for (int frame = 0; frame < 5; frame++)
            {
                Step(frame * Frame);
                aEvents.AddRange(Channel("a").Begun.ToArray());
                aEvents.AddRange(Channel("a").Ended.ToArray());
                bEvents.AddRange(Channel("b").Begun.ToArray());
                bEvents.AddRange(Channel("b").Ended.ToArray());
            }
            sequencer.enabled = false; // the second stream ends with SourceLost
            Step(5 * Frame);
            aEvents.AddRange(Channel("a").Ended.ToArray());
            bEvents.AddRange(Channel("b").Ended.ToArray());

            aEvents = aEvents.OrderBy(e => e.Time).ToList();
            bEvents = bEvents.OrderBy(e => e.Time).ToList();
            Assert.That(bEvents.Count, Is.EqualTo(aEvents.Count));
            for (int i = 0; i < aEvents.Count; i++)
            {
                Assert.That(bEvents[i].Time, Is.EqualTo(aEvents[i].Time).Within(1e-9), $"event {i}");
                Assert.That(bEvents[i].Reason, Is.EqualTo(aEvents[i].Reason), $"event {i}");
            }
            Assert.That(aEvents.Select(e => e.Reason), Is.EqualTo(new[]
            {
                StreamEndReason.None, StreamEndReason.Released, StreamEndReason.None, StreamEndReason.SourceLost
            }));
            Assert.That(bEvents[0].Time, Is.EqualTo(0.005).Within(1e-9));
        }

        [Test]
        public void TheOutputRefuses_TheInputStreamHasNoOutput_AndTheOutputCounts()
        {
            MakeHub(Row("a"), Row("b", 1, 1));
            TestRelay relay = Relay("relay", "b", "a");
            // Two frames apart: more begins in one frame than the maximum would be dropped (Design §5.5).
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 1f, 0f), new SequencerStep(0.02f, 1f, 2f, 0f));

            // The follower drops a refused or stolen output stream at its next run.
            for (int frame = 0; frame < 4; frame++)
                Step(frame * Frame);

            Assert.That(Channel("a").LiveCount, Is.EqualTo(2));
            Assert.That(Channel("b").LiveCount, Is.EqualTo(1));
            Assert.That(Channel("b").Counters.Refused, Is.EqualTo(1));
            Assert.That(relay.FollowedCount, Is.EqualTo(1));
        }

        [Test]
        public void TheOutputSteals_TheFollowerStopsWritingTheStolenStream()
        {
            MakeHub(Row("a"), Row("b", 1, 1, ChannelFullPolicy.StealOldest));
            TestRelay relay = Relay("relay", "b", "a");
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 1f, 0f), new SequencerStep(0.02f, 1f, 2f, 0f));

            // The follower drops a refused or stolen output stream at its next run.
            for (int frame = 0; frame < 4; frame++)
                Step(frame * Frame);

            Assert.That(Channel("b").Counters.Stolen, Is.EqualTo(1));
            Assert.That(relay.FollowedCount, Is.EqualTo(1));
            StreamView b = Only(Channel("b"));
            Assert.That(b.GetFloat(Channel("b").Schema.GetHandle("pitch")), Is.EqualTo(2f));
        }

        [Test]
        public void EnabledLate_TheFollowerTakesUpTheStreamsInFlight()
        {
            MakeHub(Row("a"), Row("b"));
            TestRelay relay = Relay("relay", "b", "a");
            relay.enabled = false;
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 1f, 0f), new SequencerStep(0.001f, 1f, 2f, 0f));
            Step(0);
            Assert.That(Channel("b").InUse, Is.Zero);

            relay.enabled = true;
            Step(Frame);

            Assert.That(Channel("b").LiveCount, Is.EqualTo(2));
            HashSet<StreamId> parents = new(Channel("b").ActiveStrands.ToArray().Select(s => Channel("b").View(s).Parent));
            HashSet<StreamId> inputs = new(Channel("a").ActiveStrands.ToArray().Select(s => Channel("a").View(s).Id));
            Assert.That(parents, Is.EquivalentTo(inputs));
        }

        [Test]
        public void Disabled_TheFollowerEndsItsStreamsWithSourceLost()
        {
            MakeHub(Row("a"), Row("b"));
            TestRelay relay = Relay("relay", "b", "a");
            Sequencer("a", 0f, new SequencerStep(0f, 1f, 1f, 0f));
            Step(0);
            Assert.That(Channel("b").LiveCount, Is.EqualTo(1));

            relay.enabled = false;
            Step(Frame);

            Assert.That(Channel("b").LiveCount, Is.Zero);
            Assert.That(Channel("b").Ended.ToArray().Select(e => e.Reason), Is.EqualTo(new[] { StreamEndReason.SourceLost }));
            Assert.That(Channel("a").LiveCount, Is.EqualTo(1), "The input is not touched.");
        }

        [Test]
        public void TheInputGrowsWhileTheFollowerRuns_EveryStreamIsFollowed()
        {
            MakeHub(Row("a", 2, 64), Row("b", 2, 64));
            Relay("relay", "b", "a");
            SequencerStep[] steps = Enumerable.Range(0, 20).Select(i => new SequencerStep(i * 0.004f, 1f, i, 0f)).ToArray();
            Sequencer("a", 0f, steps);

            for (int frame = 0; frame < 6; frame++)
                Step(frame * Frame);

            ControlChannel a = Channel("a");
            ControlChannel b = Channel("b");
            Assert.That(a.Capacity, Is.GreaterThanOrEqualTo(20));
            Assert.That(b.LiveCount, Is.EqualTo(20));
            ChannelFieldHandle pitch = b.Schema.GetHandle("pitch");
            foreach (int strand in b.ActiveStrands)
            {
                StreamView output = b.View(strand);
                Assert.That(a.TryGetStrand(output.Parent, out int inputStrand), Is.True);
                Assert.That(output.GetFloat(pitch), Is.EqualTo(a.View(inputStrand).GetFloat(pitch)));
            }
        }

        [Test]
        public void D3_TheWriterSetsChangingFieldsDuringTheTail_UntilTheStrandIsFreed()
        {
            ManualChannelClock clock = new();
            ControlChannel channel = new("lit", ChannelSchema.Extend(ChannelSchemas.Empty, "level"),
                ChannelSettings.Default.WithTail(0.5), clock);
            ChannelFieldHandle level = channel.Schema.GetHandle("level");
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            channel.Step(0);
            writer.End(id);
            clock.Now = 0.1;
            channel.Step(0.1);
            Assert.That(channel.View(0).IsReleased, Is.True);

            writer.Set(id, level, 0.7f);
            clock.Now = 0.2;
            channel.Step(0.2);
            Assert.That(channel.View(0).GetFloat(level), Is.EqualTo(0.7f), "A write during the tail is seen.");

            clock.Now = 0.7;
            channel.Step(0.7);
            Assert.That(channel.InUse, Is.Zero);
            writer.Set(id, level, 0.9f);
            clock.Now = 0.8;
            channel.Step(0.8);
            Assert.That(channel.InUse, Is.Zero, "After the free, a write does nothing.");
        }

        [Test]
        public void TheInspectorsShowTheOrderTheWriterAndTheProblems()
        {
            MakeHub(Row("a"), Row("b"));
            TestRelay relay = Relay("relay", "b", "a");
            TestRelay lost = Relay("lost", "nowhere", "a");
            Step(0);

            ControlChannelHubEditor hubEditor = (ControlChannelHubEditor)UnityEditor.Editor.CreateEditor(_hub);
            ChannelOperationEditor relayEditor = (ChannelOperationEditor)UnityEditor.Editor.CreateEditor(relay);
            ChannelOperationEditor lostEditor = (ChannelOperationEditor)UnityEditor.Editor.CreateEditor(lost);
            try
            {
                VisualElement hubRoot = hubEditor.CreateInspectorGUI();
                Assert.That(hubRoot.Q<Label>(ControlChannelHubEditor.OrderName).text, Does.Contain("a, TestRelay 'relay', b"));
                VisualElement b = hubRoot.Q(ControlChannelHubEditor.ChannelPrefix + "b");
                Assert.That(b.Q<Label>(ControlChannelHubEditor.WriterName).text, Does.Contain("'relay'"));

                VisualElement relayRoot = relayEditor.CreateInspectorGUI();
                Assert.That(relayRoot.Q<Label>(ChannelOperationEditor.StatusName).text, Does.Contain("Runs on 'hub'"));
                Assert.That(relayRoot.Q(ChannelOperationEditor.ProblemsName).childCount, Is.Zero);

                VisualElement lostRoot = lostEditor.CreateInspectorGUI();
                Assert.That(lostRoot.Q(ChannelOperationEditor.ProblemsName).childCount, Is.EqualTo(1));
                Assert.That(lost.Problems[0], Does.Contain("'nowhere'"));
            }
            finally
            {
                Object.DestroyImmediate(hubEditor);
                Object.DestroyImmediate(relayEditor);
                Object.DestroyImmediate(lostEditor);
            }
        }

        [Test]
        public void AChainAllocatesNothingPerFrame()
        {
            MakeHub(Row("a", 16, 64, tail: 0.1f), Row("b", 16, 64), Row("c", 16, 64));
            Relay("r1", "b", "a");
            Relay("r2", "c", "b");
            SequencerStep[] steps = Enumerable.Range(0, 8).Select(i => new SequencerStep(i * 0.05f, 0.3f, i, 0.5f)).ToArray();
            Sequencer("a", 0.5f, steps);

            double time = 0;
            for (int frame = 0; frame < 300; frame++)
                Step(time += Frame);
            Action window = () =>
            {
                for (int frame = 0; frame < 100; frame++)
                    Step(time += Frame);
            };
            Assert.That(AllocationProbe.SteadyAllocation(window), Is.Zero);
            Assert.That(Channel("c").Counters.Begun, Is.GreaterThan(30));
        }
    }
}
