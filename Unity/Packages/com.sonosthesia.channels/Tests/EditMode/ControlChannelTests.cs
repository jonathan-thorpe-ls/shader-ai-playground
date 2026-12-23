using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// The table as data (Design §17): commands in, strand states, values and events out, with
    /// explicit times and no scene. One test per rule of plan §5.2; tests named after a 1.x
    /// defect keep the defect's number (Done/Preliminary.md §3.5).
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelTests
    {
        private static readonly ChannelSchema Notes = ChannelSchema.Create("test-notes",
            ChannelFieldDefinition.Fixed("pitch"),
            ChannelFieldDefinition.Changing("level"),
            ChannelFieldDefinition.Final("releaseVelocity"),
            ChannelFieldDefinition.Changing("where", ChannelFieldType.Vector3));

        private static readonly ChannelFieldHandle Pitch = Notes.GetHandle("pitch");
        private static readonly ChannelFieldHandle Level = Notes.GetHandle("level");
        private static readonly ChannelFieldHandle ReleaseVelocity = Notes.GetHandle("releaseVelocity");
        private static readonly ChannelFieldHandle Where = Notes.GetHandle("where");

        private ManualChannelClock _clock;

        [SetUp]
        public void SetUp() => _clock = new ManualChannelClock();

        private ControlChannel Make(int initial = 16, int maximum = 1024,
            ChannelFullPolicy policy = ChannelFullPolicy.Refuse, double tail = 0, string ranking = null) =>
            new("test", Notes, new ChannelSettings(initial, maximum, policy, ranking, tail), _clock);

        private void StepAt(ControlChannel channel, double time)
        {
            _clock.Now = time;
            channel.Step(time);
        }

        private static StreamView ViewOf(ControlChannel channel, StreamId id)
        {
            Assert.That(channel.TryGetStrand(id, out int strand), Is.True, $"{id} holds no strand.");
            return channel.View(strand);
        }

        // ------------------------------------------------------------ order and time

        [Test]
        public void BeginsAndEndsApplyInTimeOrder_TiesInArrivalOrder()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            _clock.Now = 1.0;
            StreamId b = writer.Begin(-0.2);    // 0.8
            StreamId a = writer.Begin(-0.5);    // 0.5
            writer.End(b, StreamEndReason.Released, -0.1); // 0.9
            StreamId c = writer.Begin(-0.5);    // 0.5, after a
            RecordingListener recorder = new();
            channel.AddListener(recorder);
            channel.Step(1.0);

            Assert.That(channel.Begun.ToArray().Select(e => e.Id), Is.EqualTo(new[] { a, c, b }));
            Assert.That(channel.Begun.ToArray().Select(e => e.Time), Is.EqualTo(new[] { 0.5, 0.5, 0.8 }).Within(1e-12));
            Assert.That(channel.Ended.ToArray().Select(e => e.Id), Is.EqualTo(new[] { b }));
            Assert.That(channel.Ended[0].Time, Is.EqualTo(0.9).Within(1e-12));
            Assert.That(recorder.Calls, Is.EqualTo(new[]
            {
                $"begin 0 {a}", $"begin 1 {c}", $"begin 2 {b}", $"end 2 {b} Released", "free 2", "stepped"
            }));
        }

        [Test]
        public void AnEndBeforeItsBeginIsMovedToTheBegin()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            _clock.Now = 1.0;
            StreamId a = writer.Begin();
            writer.End(a, StreamEndReason.Released, -0.5);
            channel.Step(1.0);
            Assert.That(channel.Begun.Length, Is.EqualTo(1));
            Assert.That(channel.Ended.Length, Is.EqualTo(1));
            Assert.That(channel.Ended[0].Time, Is.EqualTo(1.0));
        }

        [Test]
        public void AFixedFieldTakesTheValuesOfTheBeginFrame_LaterWritesAreIgnoredAndCounted()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            writer.Set(id, Pitch, 60f);
            writer.Set(id, Pitch, 62f); // the last write of the begin frame wins
            StepAt(channel, 0.1);
            Assert.That(ViewOf(channel, id).GetFloat(Pitch), Is.EqualTo(62f));

            writer.Set(id, Pitch, 70f);
            writer.Set(id, Level, 0.5f);
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, id).GetFloat(Pitch), Is.EqualTo(62f));
            Assert.That(ViewOf(channel, id).GetFloat(Level), Is.EqualTo(0.5f));
            Assert.That(channel.Counters.FixedWritesIgnored, Is.EqualTo(1));
        }

        [Test]
        public void ChangingFieldsCollapseToTheLastWriteOfTheFrame()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            StepAt(channel, 0.1);
            writer.Set(id, Level, 0.1f);
            writer.Set(id, Level, 0.2f);
            writer.Set(id, Where, new Vector3(1, 2, 3));
            Assert.That(ViewOf(channel, id).GetFloat(Level), Is.Zero, "Readers see the last step until the next.");
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, id).GetFloat(Level), Is.EqualTo(0.2f));
            Assert.That(ViewOf(channel, id).GetVector3(Where), Is.EqualTo(new Vector3(1, 2, 3)));
        }

        [Test]
        public void FinalFieldsReadAsTheDefaultUntilTheEnd()
        {
            ControlChannel channel = Make(tail: 1.0);
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            writer.Set(id, ReleaseVelocity, 0.3f);
            StepAt(channel, 0.1);
            Assert.That(ViewOf(channel, id).GetFloat(ReleaseVelocity), Is.Zero);
            writer.Set(id, ReleaseVelocity, 0.7f);
            writer.End(id);
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, id).IsReleased, Is.True);
            Assert.That(ViewOf(channel, id).GetFloat(ReleaseVelocity), Is.EqualTo(0.7f));
        }

        [Test]
        public void AStreamThatBeginsAndEndsInOneFrame_GivesABeginAndAnEndInOrder_AndIsNeverSeenLive()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            RecordingListener recorder = new();
            channel.AddListener(recorder);
            StreamId id = writer.Begin(-0.01);
            writer.End(id);
            StepAt(channel, 0.1);
            Assert.That(recorder.Calls, Is.EqualTo(new[] { $"begin 0 {id}", $"end 0 {id} Released", "free 0", "stepped" }));
            Assert.That(channel.ActiveStrands.Length, Is.Zero, "After the step no reader sees it live.");
            Assert.That(channel.Begun.Length, Is.EqualTo(1));
            Assert.That(channel.Ended.Length, Is.EqualTo(1));
            Assert.That(channel.IsActive(id), Is.False);
        }

        [Test]
        public void AZeroTailFreesTheStrandInTheStepOfItsEnd()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            StepAt(channel, 0.1);
            writer.End(id);
            StepAt(channel, 0.2);
            Assert.That(channel.InUse, Is.Zero);
            Assert.That(channel.Strands[0].Phase, Is.EqualTo(StrandPhase.Free));
        }

        [Test]
        public void ATailKeepsTheStrandReleased_ThenFreesIt()
        {
            ControlChannel channel = Make(tail: 0.5);
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            StepAt(channel, 0.0);
            _clock.Now = 1.0;
            writer.End(id);
            channel.Step(1.0);
            StreamView view = ViewOf(channel, id);
            Assert.That(view.Phase, Is.EqualTo(StrandPhase.Released));
            Assert.That(view.Gate, Is.Zero);
            Assert.That(view.Active, Is.EqualTo(1f));
            StepAt(channel, 1.25);
            Assert.That(ViewOf(channel, id).Release, Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(ViewOf(channel, id).TailProgress, Is.EqualTo(0.5f).Within(1e-6));
            StepAt(channel, 1.5);
            Assert.That(channel.IsActive(id), Is.False);
            Assert.That(channel.InUse, Is.Zero);
        }

        [Test]
        public void DuringTheTailTheWriterMaySetChangingFields_AfterTheFreeWritesDoNothing()
        {
            ControlChannel channel = Make(tail: 1.0);
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            StepAt(channel, 0.0);
            writer.End(id);
            StepAt(channel, 0.1);
            writer.Set(id, Level, 0.25f); // a release that a Phase 2 envelope writes
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, id).GetFloat(Level), Is.EqualTo(0.25f));

            StepAt(channel, 1.2); // the tail is over
            Assert.That(channel.IsActive(id), Is.False);
            writer.Set(id, Level, 0.9f);
            StepAt(channel, 1.3);
            Assert.That(channel.Values(0)[Level.Offset], Is.EqualTo(0.25f), "A write after the free reaches nothing.");
        }

        [Test]
        public void ExtendTailLengthensOneStream_EvenFromOnEnd()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            ExtendingListener extender = new() { Seconds = 0.5 };
            channel.AddListener(extender);
            StreamId id = writer.Begin();
            StepAt(channel, 0.0);
            writer.End(id);
            StepAt(channel, 0.1);
            Assert.That(ViewOf(channel, id).IsReleased, Is.True, "Extended from OnEnd, the zero tail does not free it.");
            StepAt(channel, 0.45);
            Assert.That(channel.IsActive(id), Is.True);
            StepAt(channel, 0.5);
            Assert.That(channel.IsActive(id), Is.False);
        }

        private sealed class ExtendingListener : IChannelListener
        {
            public double Seconds;
            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnBegin(ControlChannel channel, int strand) { }
            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) => channel.ExtendTail(channel.Strands[strand].Id, Seconds);
            public void OnFree(ControlChannel channel, int strand) { }
            public void OnStepped(ControlChannel channel) { }
        }

        // ------------------------------------------------------------ admission and growth

        [Test]
        public void TheLowestFreeStrandIsTakenFirst()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] ids = Enumerable.Range(0, 6).Select(_ => writer.Begin()).ToArray();
            StepAt(channel, 0.0);
            writer.End(ids[5]);
            writer.End(ids[2]);
            StepAt(channel, 0.1);
            Assert.That(channel.ActiveStrands.ToArray(), Is.EqualTo(new[] { 0, 1, 3, 4 }));
            StreamId next = writer.Begin();
            StreamId after = writer.Begin();
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, next).Strand, Is.EqualTo(2));
            Assert.That(ViewOf(channel, after).Strand, Is.EqualTo(5));
        }

        [Test]
        public void ABeginWithNoFreeStrandGrowsTheTable_StreamsInFlightAreUnchanged()
        {
            ControlChannel channel = Make(initial: 4);
            ChannelWriter writer = channel.CreateWriter();
            StreamId first = writer.Begin();
            StreamId second = writer.Begin();
            writer.Set(first, Pitch, 40f);
            writer.Set(second, Pitch, 41f);
            StepAt(channel, 0.0);
            writer.Set(first, Level, 0.4f);
            writer.Set(second, Where, new Vector3(4, 5, 6));
            StepAt(channel, 0.1);
            int firstStrand = ViewOf(channel, first).Strand;
            int secondStrand = ViewOf(channel, second).Strand;

            RecordingListener recorder = new();
            channel.AddListener(recorder);
            StreamId[] nine = Enumerable.Range(0, 9).Select(i => writer.Begin()).ToArray();
            for (int i = 0; i < nine.Length; i++)
                writer.Set(nine[i], Pitch, 50 + i);
            StepAt(channel, 0.2);

            Assert.That(channel.Capacity, Is.EqualTo(16), "4 doubled twice holds 11 streams.");
            Assert.That(channel.Counters.Grown, Is.EqualTo(1));
            Assert.That(recorder.Calls[0], Is.EqualTo("capacity 16"), "OnCapacityChanged comes before any other callback of the step.");
            Assert.That(ViewOf(channel, first).Strand, Is.EqualTo(firstStrand));
            Assert.That(ViewOf(channel, second).Strand, Is.EqualTo(secondStrand));
            Assert.That(ViewOf(channel, first).GetFloat(Pitch), Is.EqualTo(40f));
            Assert.That(ViewOf(channel, first).GetFloat(Level), Is.EqualTo(0.4f));
            Assert.That(ViewOf(channel, second).GetVector3(Where), Is.EqualTo(new Vector3(4, 5, 6)));
            Assert.That(ViewOf(channel, first).Phase, Is.EqualTo(StrandPhase.Live));
            for (int i = 0; i < nine.Length; i++)
                Assert.That(ViewOf(channel, nine[i]).GetFloat(Pitch), Is.EqualTo(50 + i));
            Assert.That(channel.InUse, Is.EqualTo(11));
            Assert.That(channel.Counters.Refused, Is.Zero);
        }

        [Test]
        public void TheTableNeverShrinks()
        {
            ControlChannel channel = Make(initial: 2);
            ChannelWriter writer = channel.CreateWriter();
            for (int i = 0; i < 20; i++) writer.Begin();
            StepAt(channel, 0.0);
            Assert.That(channel.Capacity, Is.EqualTo(32));
            writer.EndAll(StreamEndReason.Released);
            StepAt(channel, 0.1);
            StepAt(channel, 10.0);
            Assert.That(channel.InUse, Is.Zero);
            Assert.That(channel.Capacity, Is.EqualTo(32));
        }

        [Test]
        public void GrowthStopsAtTheMaximum()
        {
            ControlChannel channel = Make(initial: 4, maximum: 6);
            ChannelWriter writer = channel.CreateWriter();
            for (int i = 0; i < 10; i++) writer.Begin();
            StepAt(channel, 0.0);
            Assert.That(channel.Capacity, Is.EqualTo(6));
            Assert.That(channel.InUse, Is.EqualTo(6));
            // The pending list is bounded by the maximum (Design §5.5): the four begins beyond it are dropped and counted.
            Assert.That(channel.Counters.Dropped, Is.EqualTo(4));
            Assert.That(channel.Counters.Refused, Is.Zero);
        }

        [Test]
        public void ReserveGrowsAhead_AndTheBeginsThatFollowAllocateNothing()
        {
            ControlChannel channel = Make(initial: 4);
            CountingListener counter = new();
            channel.AddListener(counter);
            channel.Reserve(64);
            Assert.That(channel.Capacity, Is.EqualTo(64));
            Assert.That(counter.CapacityChanges, Is.EqualTo(1));
            ChannelWriter writer = channel.CreateWriter();
            double time = 0;

            void Load()
            {
                _clock.Now = time;
                for (int i = 0; i < 50; i++)
                {
                    StreamId id = writer.Begin();
                    writer.Set(id, Pitch, i);
                }
                channel.Step(time);
                time += 0.1;
                writer.EndAll(StreamEndReason.Released);
                _clock.Now = time;
                channel.Step(time);
                time += 0.1;
            }

            Action load = Load;
            load(); // the dictionary and lists reach their size
            long bytes = AllocationProbe.SteadyAllocation(load);
            Assert.That(bytes, Is.Zero);
            Assert.That(channel.Counters.Grown, Is.EqualTo(1), "Only the Reserve grew the table.");
        }

        [Test]
        public void AtTheMaximum_AReleasedStrandIsTakenBeforeThePolicy_AndTheCutTailIsCounted()
        {
            ControlChannel channel = Make(initial: 2, maximum: 2, policy: ChannelFullPolicy.StealOldest, tail: 5);
            ChannelWriter writer = channel.CreateWriter();
            StreamId a = writer.Begin();
            StreamId b = writer.Begin();
            StepAt(channel, 0.0);
            writer.End(b);
            StepAt(channel, 0.1);
            StreamId c = writer.Begin();
            StepAt(channel, 0.2);
            Assert.That(ViewOf(channel, c).Strand, Is.EqualTo(1), "c takes b's released strand.");
            Assert.That(ViewOf(channel, a).IsLive, Is.True, "a is not stolen.");
            Assert.That(channel.Counters.TailsCut, Is.EqualTo(1));
            Assert.That(channel.Counters.Stolen, Is.Zero);
        }

        [Test]
        public void TheStrandReleasedFirstIsTheOneTaken()
        {
            ControlChannel channel = Make(initial: 3, maximum: 3, tail: 5);
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] ids = { writer.Begin(), writer.Begin(), writer.Begin() };
            StepAt(channel, 0.0);
            writer.End(ids[2]);
            StepAt(channel, 0.1);
            writer.End(ids[0]);
            StepAt(channel, 0.2);
            StreamId next = writer.Begin();
            StepAt(channel, 0.3);
            Assert.That(ViewOf(channel, next).Strand, Is.EqualTo(2));
        }

        [Test]
        public void StealOldest_EndsTheVictimWithStolenAtTheTimeOfTheNewBegin()
        {
            ControlChannel channel = Make(initial: 2, maximum: 2, policy: ChannelFullPolicy.StealOldest);
            ChannelWriter writer = channel.CreateWriter();
            _clock.Now = 0;
            StreamId a = writer.Begin();
            StepAt(channel, 0.0);
            StreamId b = writer.Begin();
            StepAt(channel, 0.1);
            RecordingListener recorder = new();
            channel.AddListener(recorder);
            _clock.Now = 0.3;
            StreamId c = writer.Begin(-0.05);
            channel.Step(0.3);

            Assert.That(channel.IsActive(a), Is.False);
            Assert.That(ViewOf(channel, c).Strand, Is.EqualTo(0));
            Assert.That(ViewOf(channel, b).IsLive, Is.True);
            Assert.That(channel.Ended.Length, Is.EqualTo(1));
            Assert.That(channel.Ended[0].Id, Is.EqualTo(a));
            Assert.That(channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.Stolen));
            Assert.That(channel.Ended[0].Time, Is.EqualTo(0.25).Within(1e-12));
            Assert.That(recorder.Calls, Is.EqualTo(new[] { $"end 0 {a} Stolen", "free 0", $"begin 0 {c}", "stepped" }));
            Assert.That(channel.Counters.Stolen, Is.EqualTo(1));
        }

        [Test]
        public void StealLowest_StealsTheLowestOfTheRankingField()
        {
            ControlChannel channel = Make(initial: 3, maximum: 3, policy: ChannelFullPolicy.StealLowest, ranking: "level");
            Assert.That(channel.WhenFull, Is.EqualTo(ChannelFullPolicy.StealLowest));
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] ids = { writer.Begin(), writer.Begin(), writer.Begin() };
            writer.Set(ids[0], Level, 0.5f);
            writer.Set(ids[1], Level, 0.2f);
            writer.Set(ids[2], Level, 0.9f);
            StepAt(channel, 0.0);
            StreamId next = writer.Begin();
            StepAt(channel, 0.1);
            Assert.That(channel.IsActive(ids[1]), Is.False);
            Assert.That(channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.Stolen));
            Assert.That(ViewOf(channel, next).Strand, Is.EqualTo(1));
        }

        [Test]
        public void StealLowestWithoutARankingFieldStealsTheOldest()
        {
            ControlChannel channel = Make(initial: 1, maximum: 1, policy: ChannelFullPolicy.StealLowest, ranking: "missing");
            Assert.That(channel.WhenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));
        }

        [Test]
        public void ARefusedBeginNeverBecomesLive_AndWritesToItDoNothing()
        {
            ControlChannel channel = Make(initial: 1, maximum: 1);
            ChannelWriter writer = channel.CreateWriter();
            StreamId a = writer.Begin();
            writer.Set(a, Pitch, 1f);
            StepAt(channel, 0.0);
            CountingListener counter = new();
            channel.AddListener(counter);
            StreamId refused = writer.Begin();
            writer.Set(refused, Pitch, 2f);
            StepAt(channel, 0.05);
            Assert.That(counter.Begins, Is.Zero);
            Assert.That(channel.Counters.Refused, Is.EqualTo(1));
            Assert.That(writer.IsLive(refused), Is.False);
            writer.Set(refused, Level, 0.5f);
            writer.End(refused);
            StepAt(channel, 0.1);
            Assert.That(ViewOf(channel, a).GetFloat(Pitch), Is.EqualTo(1f));
            Assert.That(ViewOf(channel, a).GetFloat(Level), Is.Zero);
            Assert.That(counter.Ends, Is.Zero);
        }

        [Test]
        public void AnEndForALiveStreamAlwaysApplies_EvenWithThePendingListFull_NotesThatStick()
        {
            ControlChannel channel = Make(initial: 4, maximum: 4);
            ChannelWriter writer = channel.CreateWriter();
            StreamId[] live = Enumerable.Range(0, 4).Select(_ => writer.Begin()).ToArray();
            StepAt(channel, 0.0);
            // The pending list holds at most the maximum: fill it, and one more is dropped.
            _clock.Now = 0.1;
            for (int i = 0; i < 5; i++) writer.Begin();
            Assert.That(channel.PendingBegins, Is.EqualTo(4));
            Assert.That(channel.Counters.Dropped, Is.EqualTo(1));
            foreach (StreamId id in live)
                writer.End(id, StreamEndReason.Released, -0.05); // before the begins
            channel.Step(0.1);
            foreach (StreamId id in live)
                Assert.That(writer.IsLive(id), Is.False, "Every end applied.");
            Assert.That(channel.Counters.Ended, Is.EqualTo(4));
            Assert.That(channel.LiveCount, Is.EqualTo(4), "The four pending begins took the freed strands.");
        }

        // ------------------------------------------------------------ writers and identity

        [Test]
        public void EndAllLeavesNoLiveStreamOfThatWriter_Defects8And13()
        {
            ControlChannel channel = Make();
            ChannelWriter mine = channel.CreateWriter(new object());
            ChannelWriter other = channel.CreateWriter(new object());
            StreamId[] myStreams = { mine.Begin(), mine.Begin() };
            StreamId theirs = other.Begin();
            StepAt(channel, 0.0);
            StreamId pending = mine.Begin();
            mine.EndAll();
            StepAt(channel, 0.1);
            foreach (StreamId id in myStreams)
                Assert.That(channel.IsActive(id), Is.False);
            Assert.That(channel.IsActive(pending), Is.False, "A begin still pending ends with the others.");
            Assert.That(channel.Ended.ToArray().All(e => e.Reason == StreamEndReason.SourceLost), Is.True);
            Assert.That(other.IsLive(theirs), Is.True);
        }

        [Test]
        public void TheSameIdentifierIsNeverIssuedTwice_Defect5()
        {
            ControlChannel first = Make();
            ControlChannel second = Make();
            ChannelWriter a = first.CreateWriter();
            ChannelWriter b = second.CreateWriter();
            HashSet<StreamId> seen = new();
            for (int frame = 0; frame < 50; frame++)
            {
                for (int i = 0; i < 10; i++)
                {
                    Assert.That(seen.Add(a.Begin()), Is.True);
                    Assert.That(seen.Add(b.Begin()), Is.True);
                }
                a.EndAll();
                b.EndAll();
                StepAt(first, frame * 0.1);
                second.Step(frame * 0.1);
            }
            Assert.That(seen.All(id => id.IsValid), Is.True);
        }

        [Test]
        public void AWriterOfAnOwnerThatIsGoneHasItsStreamsEnded_SourceLost()
        {
            ControlChannel channel = Make();
            object owner = new();
            ChannelWriter writer = channel.CreateWriter(owner);
            StreamId id = writer.Begin();
            StepAt(channel, 0.0);
            channel.EndStreamsOfGoneOwners(o => ReferenceEquals(o, owner));
            StepAt(channel, 0.1);
            Assert.That(channel.IsActive(id), Is.False);
            Assert.That(channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        [Test]
        public void TheSameOwnerGetsTheSameWriter()
        {
            ControlChannel channel = Make();
            object owner = new();
            StreamId id = channel.CreateWriter(owner).Begin();
            channel.CreateWriter(owner).EndAll();
            StepAt(channel, 0.0);
            Assert.That(channel.Counters.Ended, Is.EqualTo(1));
            Assert.That(channel.IsActive(id), Is.False);
        }

        [Test]
        public void AParentIsKept()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId parent = new(123456);
            StreamId id = writer.Begin(0, parent);
            StepAt(channel, 0.0);
            Assert.That(ViewOf(channel, id).Parent, Is.EqualTo(parent));
        }

        // ------------------------------------------------------------ readers

        [Test]
        public void AReaderAddedAfterABeginFindsTheStreamInActiveStrands_StreamsInFlightNotReplayed()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            StreamId id = writer.Begin();
            writer.Set(id, Pitch, 64f);
            StepAt(channel, 0.0);
            StepAt(channel, 0.1);
            // A reader arriving now.
            Assert.That(channel.ActiveStrands.Length, Is.EqualTo(1));
            StreamView view = channel.View(channel.ActiveStrands[0]);
            Assert.That(view.Id, Is.EqualTo(id));
            Assert.That(view.GetFloat(Pitch), Is.EqualTo(64f));
        }

        [Test]
        public void ActiveStrandsHoldExactlyTheLiveAndReleasedStrands_InStrandOrder()
        {
            ControlChannel channel = Make(initial: 4, maximum: 48, policy: ChannelFullPolicy.StealOldest, tail: 0.15);
            ChannelWriter writer = channel.CreateWriter();
            System.Random random = new(7);
            List<StreamId> issued = new();
            double time = 0;
            for (int frame = 0; frame < 400; frame++)
            {
                _clock.Now = time;
                int begins = random.Next(0, 6);
                for (int i = 0; i < begins; i++)
                    issued.Add(writer.Begin(-random.NextDouble() * 0.016));
                int ends = random.Next(0, 6);
                for (int i = 0; i < ends && issued.Count > 0; i++)
                {
                    int pick = random.Next(issued.Count);
                    writer.End(issued[pick], StreamEndReason.Released, -random.NextDouble() * 0.016);
                    issued.RemoveAt(pick);
                }
                channel.Step(time);
                time += 1.0 / 60.0;

                int[] expected = Enumerable.Range(0, channel.Capacity).Where(s => channel.Strands[s].Phase != StrandPhase.Free).ToArray();
                Assert.That(channel.ActiveStrands.ToArray(), Is.EqualTo(expected), $"Frame {frame}.");
                Assert.That(channel.InUse, Is.LessThanOrEqualTo(channel.Capacity));
            }
            Assert.That(channel.Capacity, Is.LessThanOrEqualTo(48));
        }

        [Test]
        public void StreamViewReadsTheBuiltInValues()
        {
            ControlChannel channel = Make(tail: 1.0);
            ChannelWriter writer = channel.CreateWriter();
            _clock.Now = 2.0;
            StreamId id = writer.Begin(-0.25);
            channel.Step(2.0);
            StreamView view = ViewOf(channel, id);
            Assert.That(view.Gate, Is.EqualTo(1f));
            Assert.That(view.Active, Is.EqualTo(1f));
            Assert.That(view.Age, Is.EqualTo(0.25f).Within(1e-6), "Age is right in the first frame (1.x defect 8).");
            Assert.That(view.Release, Is.Zero);
            Assert.That(view.GetBuiltIn(StreamBuiltIn.Age), Is.EqualTo(view.Age));
            _clock.Now = 3.0;
            writer.End(id, StreamEndReason.Killed, -0.5);
            channel.Step(3.0);
            view = ViewOf(channel, id);
            Assert.That(view.Gate, Is.Zero);
            Assert.That(view.Active, Is.EqualTo(1f));
            Assert.That(view.Release, Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(view.EndReason, Is.EqualTo(StreamEndReason.Killed));
        }

        [Test]
        public void ListenersAreCalledInTheOrderOfTheStep()
        {
            ControlChannel channel = Make(initial: 2, tail: 0.1);
            ChannelWriter writer = channel.CreateWriter();
            StreamId a = writer.Begin();
            StreamId b = writer.Begin();
            StepAt(channel, 0.0);
            writer.End(a);
            StepAt(channel, 0.05);
            RecordingListener recorder = new();
            channel.AddListener(recorder);
            _clock.Now = 0.2;
            StreamId c = writer.Begin(-0.02);
            StreamId d = writer.Begin(-0.01);
            writer.End(b, StreamEndReason.Released, -0.015);
            channel.Step(0.2);
            Assert.That(recorder.Calls, Is.EqualTo(new[]
            {
                "capacity 4",
                "free 0",                    // a's tail ended
                $"begin 0 {c}",              // 0.18
                $"end 1 {b} Released",       // 0.185
                $"begin 2 {d}",              // 0.19
                "stepped"
            }));
        }

        [Test]
        public void ClearEndsEveryStreamWithReset()
        {
            ControlChannel channel = Make(tail: 1.0);
            ChannelWriter writer = channel.CreateWriter();
            StreamId a = writer.Begin();
            StreamId b = writer.Begin();
            StepAt(channel, 0.0);
            writer.End(b);
            StepAt(channel, 0.1);
            writer.Begin();
            RecordingListener recorder = new();
            channel.AddListener(recorder);
            channel.Clear();
            Assert.That(recorder.Calls, Is.EqualTo(new[] { $"end 0 {a} Reset", "free 0", "free 1" }));
            Assert.That(channel.InUse, Is.Zero);
            Assert.That(channel.PendingBegins, Is.Zero);
            Assert.That(channel.Counters.Dropped, Is.EqualTo(1));
        }

        [Test]
        public void CommandsIssuedFromAListenerWaitForTheNextStep()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            EchoListener echo = new() { Writer = writer };
            channel.AddListener(echo);
            StreamId first = writer.Begin();
            StepAt(channel, 0.0);
            Assert.That(channel.InUse, Is.EqualTo(1));
            Assert.That(channel.PendingBegins, Is.EqualTo(1));
            StepAt(channel, 0.1);
            Assert.That(channel.InUse, Is.EqualTo(2));
            Assert.That(channel.IsActive(first), Is.True);
        }

        private sealed class EchoListener : IChannelListener
        {
            public ChannelWriter Writer;
            private bool _done;
            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnBegin(ControlChannel channel, int strand)
            {
                if (_done) return;
                _done = true;
                Writer.Begin();
            }
            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            public void OnFree(ControlChannel channel, int strand) { }
            public void OnStepped(ControlChannel channel) { }
        }

        // ------------------------------------------------------------ frame rate and allocation

        [Test]
        public void SteppedAt30And120FramesPerSecond_TheSameCommandsGiveTheSameEventTimes()
        {
            (double begin, double end)[] script =
            {
                (0.013, 0.31), (0.05, 0.051), (0.2, 0.9), (0.21, 0.4), (0.5, 0.75), (0.77, 1.3), (1.0, 1.0)
            };
            List<string> at30 = Run(30, script);
            List<string> at120 = Run(120, script);
            Assert.That(at30, Is.Not.Empty);
            Assert.That(at120, Is.EqualTo(at30));
        }

        private List<string> Run(int framesPerSecond, (double begin, double end)[] script)
        {
            ControlChannel channel = Make(tail: 0.2);
            ChannelWriter writer = channel.CreateWriter();
            List<string> events = new();
            StreamId[] ids = new StreamId[script.Length];
            bool[] begun = new bool[script.Length];
            bool[] ended = new bool[script.Length];
            double delta = 1.0 / framesPerSecond;
            for (int frame = 0; frame * delta < 2.0; frame++)
            {
                double now = frame * delta;
                _clock.Now = now;
                for (int i = 0; i < script.Length; i++)
                {
                    if (!begun[i] && script[i].begin <= now)
                    {
                        ids[i] = writer.Begin(script[i].begin - now);
                        writer.Set(ids[i], Pitch, i);
                        begun[i] = true;
                    }
                    if (begun[i] && !ended[i] && script[i].end <= now)
                    {
                        writer.End(ids[i], StreamEndReason.Released, script[i].end - now);
                        ended[i] = true;
                    }
                }
                channel.Step(now);
                foreach (StrandEvent e in channel.Begun)
                    events.Add($"begin {channel.Values(e.Strand)[Pitch.Offset]} {e.Time:0.000000}");
                foreach (StrandEvent e in channel.Ended)
                    events.Add($"end {e.Time:0.000000} {e.Reason}");
            }
            events.Sort(StringComparer.Ordinal);
            return events;
        }

        [Test]
        public void AStepWithNoCommandAllocatesNothing()
        {
            ControlChannel channel = Make();
            ChannelWriter writer = channel.CreateWriter();
            for (int i = 0; i < 8; i++) writer.Begin();
            StepAt(channel, 0.0);
            double time = 0.0;
            Action step = () => { time += 0.01; channel.Step(time); };
            step();
            Assert.That(AllocationProbe.SteadyAllocation(step), Is.Zero);
        }

        [Test]
        public void AStepWithBeginsSetsAndEndsAllocatesNothingAfterWarmUp()
        {
            ControlChannel channel = Make(tail: 0.05);
            ChannelWriter writer = channel.CreateWriter();
            CountingListener counter = new();
            channel.AddListener(counter);
            StreamId[] ids = new StreamId[24];
            double time = 0.0;

            void Frames()
            {
                for (int frame = 0; frame < 30; frame++)
                {
                    time += 1.0 / 60.0;
                    _clock.Now = time;
                    for (int i = 0; i < ids.Length; i++)
                    {
                        if (ids[i].IsValid && (frame + i) % 7 == 0)
                        {
                            writer.Set(ids[i], ReleaseVelocity, 0.5f);
                            writer.End(ids[i], StreamEndReason.Released, -0.001);
                            ids[i] = default;
                        }
                        else if (!ids[i].IsValid && (frame + i) % 3 == 0)
                        {
                            ids[i] = writer.Begin(-0.002);
                            writer.Set(ids[i], Pitch, i);
                        }
                        else if (ids[i].IsValid)
                        {
                            writer.Set(ids[i], Level, frame * 0.01f);
                            writer.Set(ids[i], Where, new Vector3(i, frame, 0));
                        }
                    }
                    channel.Step(time);
                }
            }

            Action frames = Frames;
            frames(); // warm-up: growth, dictionary entries
            long grownBefore = channel.Counters.Grown;
            long bytes = AllocationProbe.SteadyAllocation(frames);
            Assert.That(bytes, Is.Zero);
            Assert.That(channel.Counters.Grown, Is.EqualTo(grownBefore));
            Assert.That(counter.Begins, Is.GreaterThan(50));
            Assert.That(counter.Ends, Is.GreaterThan(50));
        }
    }
}
