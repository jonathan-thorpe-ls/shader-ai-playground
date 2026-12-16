using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// <see cref="ChannelAdmit"/>, <see cref="ChannelMerge"/> and <see cref="ChannelSplit"/> (plan
    /// §5.5, M5): each rule against streams worked out by hand; the same seed gives the same
    /// choices; a stream admitted or routed at its begin stays where it is until its end,
    /// whatever its fields do later; parents kept; the problems; rule 4; disabling ends what an
    /// operation began; 0 bytes per frame.
    /// </summary>
    public sealed class ChannelRoutingTests : OperationFixture
    {
        /// <summary>One stream per value, every 0.1 s from 0.1, each 0.05 s long.</summary>
        private static SequencerStep[] Notes(params float[] values) =>
            values.Select((v, i) => new SequencerStep(0.1f + i * 0.1f, 0.05f, v)).ToArray();

        private static double[] Begins(List<StrandEvent> events) =>
            events.Where(e => e.Reason == StreamEndReason.None).Select(e => e.Time).ToArray();

        private static double[] BeginsOf(params int[] indices) => indices.Select(i => 0.1 + i * 0.1).ToArray();

        private T Op<T>(Action<T> configure) where T : FollowOperation
        {
            T op = Add<T>(typeof(T).Name);
            configure(op);
            Enable(op);
            Assert.That(op.Problems, Is.Empty, string.Join("\n", op.Problems));
            return op;
        }

        // ---------------------------------------------------------------- Admit

        [Test]
        public void Admit_ARange_AtTheBegin()
        {
            MakeHub(Row("in", "vel:fixed"), Row("out", "vel:fixed"));
            ChannelAdmit admit = Op<ChannelAdmit>(a => a.Configure("in", "out", "vel", new Vector2(0.5f, 0.8f)));
            Sequencer("in", 0f, Notes(0.2f, 0.6f, 0.9f, 0.5f, 0.8f));
            Run(0, 0.7, Frame);
            Assert.That(Begins(Events("out")), Is.EqualTo(BeginsOf(1, 3, 4)).Within(1e-6), "0.6, 0.5 and 0.8 (ends included)");
            Assert.That(admit.NotAdmitted, Is.EqualTo(2));
        }

        [Test]
        public void Admit_EveryNth_OfTheBeginsTheRangePassed()
        {
            MakeHub(Row("in", "vel:fixed"), Row("out", ""));
            ChannelAdmit admit = Op<ChannelAdmit>(a => a.Configure("in", "out", "vel", new Vector2(0.5f, 1f), everyNth: 2));
            Sequencer("in", 0f, Notes(0.9f, 0.1f, 0.9f, 0.9f, 0.1f, 0.9f, 0.9f));
            Run(0, 0.9, Frame);
            // Passed the range: 0, 2, 3, 5, 6. Every second of those: 2 and 5.
            Assert.That(Begins(Events("out")), Is.EqualTo(BeginsOf(2, 5)).Within(1e-6));
            Assert.That(admit.NotAdmitted, Is.EqualTo(5));
        }

        private double[] AdmittedWith(int seed)
        {
            TearDownFixture();
            SetUpFixture();
            MakeHub(Row("in", "vel:fixed", 4, 64), Row("out", "", 4, 64));
            Op<ChannelAdmit>(a => a.Configure("in", "out", chance: 0.5f, randomSeed: seed));
            Sequencer("in", 0f, Enumerable.Range(0, 200).Select(i => new SequencerStep(0.01f + i * 0.01f, 0.005f, 1f)).ToArray());
            Run(0, 2.1, Frame);
            return Begins(Events("out"));
        }

        [Test]
        public void Admit_AProbability_TheSameSeedGivesTheSameChoices()
        {
            double[] first = AdmittedWith(11);
            double[] again = AdmittedWith(11);
            double[] other = AdmittedWith(12);
            Assert.That(again, Is.EqualTo(first));
            Assert.That(other, Is.Not.EqualTo(first));
            Assert.That(first.Length, Is.InRange(70, 130), "about half of 200");
        }

        [Test]
        public void Admit_AStreamAdmittedAtItsBegin_StaysUntilItsEnd_WhateverItsFieldsDo()
        {
            MakeHub(Row("in", "vel"), Row("out", "vel"));
            Op<ChannelAdmit>(a => a.Configure("in", "out", "vel", new Vector2(0.5f, 1f)));
            ChannelWriter writer = Writer("in");
            ChannelFieldHandle vel = Channel("in").Schema.GetHandle("vel");
            StreamId id = writer.Begin();
            writer.Set(id, vel, 0.7f);
            Step(0);
            StreamView output = Only(Channel("out"));
            Assert.That(output.Parent, Is.EqualTo(id), "the parent");
            for (int frame = 1; frame <= 10; frame++)
            {
                Hub.ManualTime = frame * Frame;
                writer.Set(id, vel, 0.1f);
                Step(frame * Frame);
            }
            Assert.That(Get(Only(Channel("out")), "vel"), Is.EqualTo(0.1f), "still there, and following");
            Hub.ManualTime = 0.25;
            writer.End(id);
            Step(0.25);
            Step(0.3);
            Assert.That(Channel("out").InUse, Is.Zero);
            Assert.That(Events("out").Last().Reason, Is.EqualTo(StreamEndReason.Released));
        }

        [Test]
        public void Admit_ARangeOnAFieldThatIsMissing_IsAProblem_AndAdmitsNothing()
        {
            MakeHub(Row("in", "vel:vector2"), Row("out", ""));
            ChannelAdmit admit = Add<ChannelAdmit>("admit");
            admit.Configure("in", "out", "speed", new Vector2(0f, 1f));
            Enable(admit);
            Assert.That(admit.Problems.Single(), Does.Contain("'speed' is not in the input schema"));
            admit.Configure("in", "out", "vel", new Vector2(0f, 1f));
            Assert.That(admit.Problems.Single(), Does.Contain("a range needs a float field"));
            Sequencer("in", 0f, Notes(0.5f));
            Run(0, 0.3, Frame);
            Assert.That(Events("out"), Is.Empty);
        }

        // ---------------------------------------------------------------- Merge

        [Test]
        public void Merge_FieldsMatchedByNameAndType_TheOrigin_AndTheParents()
        {
            MakeHub(Row("a", "note:fixed, x"), Row("b", "note:fixed, y:vector2"),
                Row("out", "note:fixed, x, y:vector2, origin:id:fixed"));
            Op<ChannelMerge>(m => m.Configure("out", "origin", "a", "b"));
            ChannelWriter wa = Writer("a"), wb = Writer("b");
            StreamId sa = wa.Begin(), sb = wb.Begin();
            wa.Set(sa, Channel("a").Schema.GetHandle("note"), 60f);
            wa.Set(sa, Channel("a").Schema.GetHandle("x"), 0.25f);
            wb.Set(sb, Channel("b").Schema.GetHandle("note"), 72f);
            wb.Set(sb, Channel("b").Schema.GetHandle("y"), new Vector2(1f, 2f));
            Step(0);

            ControlChannel output = Channel("out");
            Assert.That(output.InUse, Is.EqualTo(2));
            StreamView[] views = output.ActiveStrands.ToArray().Select(s => output.View(s)).OrderBy(v => Get(v, "origin")).ToArray();
            Assert.That(views[0].Parent, Is.EqualTo(sa));
            Assert.That(Get(views[0], "origin"), Is.EqualTo(0f));
            Assert.That(Get(views[0], "note"), Is.EqualTo(60f));
            Assert.That(Get(views[0], "x"), Is.EqualTo(0.25f));
            Assert.That(Get2(views[0], "y"), Is.EqualTo(Vector2.zero), "a lacks y: the default");
            Assert.That(views[1].Parent, Is.EqualTo(sb));
            Assert.That(Get(views[1], "origin"), Is.EqualTo(1f));
            Assert.That(Get(views[1], "note"), Is.EqualTo(72f));
            Assert.That(Get(views[1], "x"), Is.EqualTo(0f), "b lacks x: the default");
            Assert.That(Get2(views[1], "y"), Is.EqualTo(new Vector2(1f, 2f)));
        }

        [Test]
        public void Merge_IntoALowerMaximum_IsASharedLimit()
        {
            MakeHub(Row("a", "note:fixed"), Row("b", "note:fixed"), Row("out", "note:fixed", 3, 3));
            Op<ChannelMerge>(m => m.Configure("out", null, "a", "b"));
            Sequencer("a", 0f, new SequencerStep(0.0f, 1f, 1f), new SequencerStep(0.05f, 1f, 2f));
            Sequencer("b", 0f, new SequencerStep(0.02f, 1f, 3f), new SequencerStep(0.07f, 1f, 4f));
            Run(0, 0.2, Frame);
            ControlChannel output = Channel("out");
            Assert.That(output.LiveCount, Is.EqualTo(3));
            Assert.That(output.Counters.Refused, Is.EqualTo(1));
            Assert.That(output.ActiveStrands.ToArray().Select(s => Get(output.View(s), "note")), Is.EquivalentTo(new[] { 1f, 2f, 3f }));
        }

        [Test]
        public void Merge_AnOriginFieldThatIsNotAnId_IsAProblem()
        {
            MakeHub(Row("a", ""), Row("b", ""), Row("out", "origin, last:id:final"));
            ChannelMerge merge = Add<ChannelMerge>("merge");
            merge.Configure("out", "source", "a", "b");
            Enable(merge);
            Assert.That(merge.Problems.Single(), Does.Contain("'source' is not in the output schema").And.Contain("source:id:fixed"));
            merge.Configure("out", "origin", "a", "b");
            Assert.That(merge.Problems.Single(), Does.Contain("needs an id field"));
            merge.Configure("out", "last", "a", "b");
            Assert.That(merge.Problems.Single(), Does.Contain("is final"));
        }

        // ---------------------------------------------------------------- Split

        [Test]
        public void Split_InTurn()
        {
            MakeHub(Row("in", "note:fixed"), Row("one", ""), Row("two", ""), Row("three", ""));
            Op<ChannelSplit>(s => s.Configure("in", SplitMode.InTurn, 0, "one", "two", "three"));
            Sequencer("in", 0f, Notes(1, 2, 3, 4, 5));
            Run(0, 0.7, Frame);
            Assert.That(Begins(Events("one")), Is.EqualTo(BeginsOf(0, 3)).Within(1e-6));
            Assert.That(Begins(Events("two")), Is.EqualTo(BeginsOf(1, 4)).Within(1e-6));
            Assert.That(Begins(Events("three")), Is.EqualTo(BeginsOf(2)).Within(1e-6));
        }

        private (double[] one, double[] two) SplitAtRandom(int seed)
        {
            TearDownFixture();
            SetUpFixture();
            MakeHub(Row("in", "", 4, 64), Row("one", "", 4, 64), Row("two", "", 4, 64));
            Op<ChannelSplit>(s => s.Configure("in", SplitMode.Random, seed, "one", "two"));
            Sequencer("in", 0f, Enumerable.Range(0, 100).Select(i => new SequencerStep(0.01f + i * 0.01f, 0.005f)).ToArray());
            Run(0, 1.1, Frame);
            return (Begins(Events("one")), Begins(Events("two")));
        }

        [Test]
        public void Split_AtRandom_TheSameSeedGivesTheSameChoices()
        {
            (double[] one, double[] two) first = SplitAtRandom(5);
            (double[] one, double[] two) again = SplitAtRandom(5);
            (double[] one, double[] two) other = SplitAtRandom(6);
            Assert.That(again.one, Is.EqualTo(first.one));
            Assert.That(again.two, Is.EqualTo(first.two));
            Assert.That(other.one, Is.Not.EqualTo(first.one));
            Assert.That(first.one.Length + first.two.Length, Is.EqualTo(100));
            Assert.That(first.one.Length, Is.InRange(30, 70));
        }

        [Test]
        public void Split_ByField_AKeyboardSplit_AndAStreamStaysWhereItWasSent()
        {
            MakeHub(Row("in", "pitch"), Row("low", "pitch"), Row("high", "pitch"));
            ChannelSplit split = Op<ChannelSplit>(s => s.ConfigureByField("in", "pitch",
                ("low", new Vector2(0f, 59f)), ("high", new Vector2(60f, 127f))));
            ChannelWriter writer = Writer("in");
            ChannelFieldHandle pitch = Channel("in").Schema.GetHandle("pitch");
            StreamId low = writer.Begin(), high = writer.Begin(), none = writer.Begin();
            writer.Set(low, pitch, 40f);
            writer.Set(high, pitch, 60f);
            writer.Set(none, pitch, 200f);
            Step(0);
            Assert.That(Only(Channel("low")).Parent, Is.EqualTo(low));
            Assert.That(Only(Channel("high")).Parent, Is.EqualTo(high));
            Assert.That(split.NotFollowed, Is.EqualTo(1), "200 is in no range");

            Hub.ManualTime = 0.1;
            writer.Set(low, pitch, 90f);  // a bend across the split
            Step(0.1);
            Assert.That(Get(Only(Channel("low")), "pitch"), Is.EqualTo(90f), "it stays on low, and follows");
            Assert.That(Only(Channel("high")).Parent, Is.EqualTo(high));
        }

        [Test]
        public void Split_AFieldThatIsMissing_IsAProblem()
        {
            MakeHub(Row("in", "pitch"), Row("low", ""), Row("high", ""));
            ChannelSplit split = Add<ChannelSplit>("split");
            split.ConfigureByField("in", "pitch", ("low", new Vector2(0f, 59f)), ("high", new Vector2(60f, 127f)));
            Enable(split);
            Assert.That(split.Problems, Is.Empty);
            split.ConfigureByField("in", "speed", ("low", new Vector2(0f, 59f)));
            Assert.That(split.Problems.Single(), Does.Contain("'speed' is not in the input schema"));
        }

        // ---------------------------------------------------------------- all three

        public enum Kind { Admit, Merge, Split }

        private void Build(Kind kind, ChannelDeclaration extra = null)
        {
            List<ChannelDeclaration> rows = new() { Row("in", "vel:fixed"), Row("out", "vel:fixed") };
            if (kind != Kind.Admit) rows.Add(Row("other", "vel:fixed"));
            MakeHub(rows.ToArray());
            switch (kind)
            {
                case Kind.Admit: Op<ChannelAdmit>(a => a.Configure("in", "out", "vel", new Vector2(0.5f, 1f))); break;
                case Kind.Merge: Op<ChannelMerge>(m => m.Configure("out", null, "in", "other")); break;
                default: Op<ChannelSplit>(s => s.Configure("in", SplitMode.InTurn, 0, "out", "other")); break;
            }
        }

        private List<StrandEvent> EventsAt(Kind kind, double framesPerSecond)
        {
            TearDownFixture();
            SetUpFixture();
            Build(kind);
            Sequencer("in", 0f,
                new SequencerStep(0.0123f, 0.071f, 0.9f), new SequencerStep(0.05f, 0.2f, 0.7f),
                new SequencerStep(0.21f, 0.03f, 0.2f), new SequencerStep(0.31f, 0.004f, 0.6f),
                new SequencerStep(0.4f, 0.1f, 0.8f));
            Run(0, 0.7, 1.0 / framesPerSecond);
            return Events("out");
        }

        [TestCase(Kind.Admit, 8)]
        [TestCase(Kind.Merge, 10)]
        [TestCase(Kind.Split, 6)]
        public void Rule4_TheSameOutputEventTimesAt30And120FramesPerSecond(Kind kind, int count)
        {
            List<StrandEvent> at30 = EventsAt(kind, 30);
            List<StrandEvent> at120 = EventsAt(kind, 120);
            Assert.That(at30.Count, Is.EqualTo(count));
            AssertSameTimes(at30, at120);
        }

        [TestCase(Kind.Admit)]
        [TestCase(Kind.Merge)]
        [TestCase(Kind.Split)]
        public void DisablingEndsWhatItBegan_AndLeavesTheInputAlone(Kind kind)
        {
            Build(kind);
            ChannelWriter writer = Writer("in");
            StreamId id = writer.Begin();
            writer.Set(id, Channel("in").Schema.GetHandle("vel"), 0.9f);
            Step(0);
            Assert.That(Channel("out").InUse, Is.EqualTo(1));
            FollowOperation op = Hub.GetComponentInChildren<FollowOperation>();
            op.gameObject.SetActive(false);
            Step(0.1);
            Assert.That(Events("out").Last().Reason, Is.EqualTo(StreamEndReason.SourceLost));
            Assert.That(Channel("in").IsActive(id), Is.True);
        }

        [Test]
        public void AChainOfTheThree_AllocatesNothingPerFrame()
        {
            MakeHub(Row("in", "vel:fixed, x"), Row("loud", "vel:fixed, x"), Row("left", "vel:fixed, x"),
                Row("right", "vel:fixed, x"), Row("both", "vel:fixed, x, origin:id:fixed"));
            Op<ChannelAdmit>(a => a.Configure("in", "loud", "vel", new Vector2(0.3f, 1f), chance: 0.8f, randomSeed: 3));
            Op<ChannelSplit>(s => s.Configure("loud", SplitMode.Random, 4, "left", "right"));
            Op<ChannelMerge>(m => m.Configure("both", "origin", "left", "right"));
            Sequencer("in", 0.5f, Enumerable.Range(0, 8).Select(i => new SequencerStep(i * 0.05f, 0.2f, i / 8f + 0.1f, i)).ToArray());
            double time = 0;
            Assert.That(SteadyBytes(ref time), Is.Zero);
            Assert.That(Channel("both").Counters.Begun, Is.GreaterThan(20));
        }
    }
}
