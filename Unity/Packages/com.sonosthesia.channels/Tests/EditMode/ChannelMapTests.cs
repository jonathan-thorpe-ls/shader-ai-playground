using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// <see cref="ChannelMap"/> (plan §5.2, M2): each property against values worked out by hand,
    /// a fixed output that holds while its source moves, components in and out, the copy by
    /// name, a final field, the 1.x limits as a map into a channel with a lower maximum, the
    /// problems, rules 4 and 5, and 0 bytes per frame.
    /// </summary>
    public sealed class ChannelMapTests : OperationFixture
    {
        private const string InputFields = "note:fixed, x, v:vector2, rel:final";

        private ChannelMap Map(string input, string output, params MapAssignment[] assignments)
        {
            ChannelMap map = Add<ChannelMap>("map " + output);
            map.Configure(input, output, assignments);
            return Enable(map);
        }

        private static Gradient RedToBlue()
        {
            Gradient gradient = new();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.red, 0f), new GradientColorKey(Color.blue, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        [Test]
        public void EachProperty_AgainstValuesWorkedOutByHand()
        {
            MakeHub(Row("in", InputFields),
                Row("out", "pitch:fixed, px, level, k, hue:color, vel:vector2, pos:vector2, ageOut, cst, x, nothing, fin:final"));
            ChannelMap map = Map("in", "out",
                MapAssignment.FromField("pitch", "x").Range(0f, 1f, 48f, 72f).Step(1f),
                MapAssignment.FromField("px", "x").Range(0f, 1f, 10f, 20f, clamped: false),
                MapAssignment.FromField("level", "x").Range(0f, 1f, 0f, 2f),
                MapAssignment.FromField("k", "x").Range(0f, 1f, 0f, 1f).Curve(AnimationCurve.Linear(0f, 1f, 1f, 0f)),
                MapAssignment.FromField("hue", "x").Colours(RedToBlue()),
                MapAssignment.FromField("vel", "v").Range(0f, 1f, 0f, 10f),
                MapAssignment.FromField("pos.x", "v.y"),
                MapAssignment.FromConstant("pos.y", 7f),
                MapAssignment.FromBuiltIn("ageOut", StreamBuiltIn.Age),
                MapAssignment.FromConstant("cst", 3f),
                MapAssignment.FromField("fin", "rel").Range(0f, 1f, 0f, 2f, clamped: false));
            Assert.That(map.Problems, Is.Empty);

            ChannelWriter writer = Writer("in");
            ChannelSchema schema = Channel("in").Schema;
            Hub.ManualTime = 0;
            StreamId id = writer.Begin();
            writer.Set(id, schema.GetHandle("note"), 60f);
            writer.Set(id, schema.GetHandle("x"), 0.3f);
            writer.Set(id, schema.GetHandle("v"), new Vector2(0.5f, 0.25f));
            Step(0);

            StreamView output = Only(Channel("out"));
            Assert.That(Get(output, "pitch"), Is.EqualTo(55f), "48 + 24 × 0.3 = 55.2, to a step of 1");
            Assert.That(Get(output, "px"), Is.EqualTo(13f).Within(1e-5), "10 + 10 × 0.3");
            Assert.That(Get(output, "level"), Is.EqualTo(0.6f).Within(1e-5), "2 × 0.3");
            Assert.That(Get(output, "k"), Is.EqualTo(0.7f).Within(1e-5), "the curve 1 - t at 0.3");
            Color hue = GetColour(output, "hue");
            Assert.That(hue.r, Is.EqualTo(0.7f).Within(1e-3));
            Assert.That(hue.g, Is.EqualTo(0f).Within(1e-3));
            Assert.That(hue.b, Is.EqualTo(0.3f).Within(1e-3));
            Assert.That(hue.a, Is.EqualTo(1f).Within(1e-3));
            Assert.That(Get2(output, "vel"), Is.EqualTo(new Vector2(5f, 2.5f)), "each component from 0..1 to 0..10");
            Assert.That(Get2(output, "pos"), Is.EqualTo(new Vector2(0.25f, 7f)), "a component in, a component out, a constant");
            Assert.That(Get(output, "ageOut"), Is.EqualTo(0f));
            Assert.That(Get(output, "cst"), Is.EqualTo(3f));
            Assert.That(Get(output, "x"), Is.EqualTo(0.3f), "copied by name: no assignment");
            Assert.That(Get(output, "nothing"), Is.EqualTo(0f), "no assignment, no input field: the default");
            Assert.That(Get(output, "fin"), Is.EqualTo(0f), "a final field reads its default before the end");

            Hub.ManualTime = 0.5;
            writer.Set(id, schema.GetHandle("x"), 1.5f);
            Step(0.5);
            output = Only(Channel("out"));
            Assert.That(Get(output, "pitch"), Is.EqualTo(55f), "a fixed field holds");
            Assert.That(Get(output, "px"), Is.EqualTo(25f).Within(1e-5), "not clamped: 10 + 10 × 1.5");
            Assert.That(Get(output, "level"), Is.EqualTo(2f).Within(1e-5), "clamped at the end of From");
            Assert.That(Get(output, "k"), Is.EqualTo(0f).Within(1e-5));
            Assert.That(Get(output, "ageOut"), Is.EqualTo(0.5f).Within(1e-5));
            Assert.That(Get(output, "x"), Is.EqualTo(1.5f));
            Assert.That(GetColour(output, "hue").b, Is.EqualTo(1f).Within(1e-3), "the gradient's end, clamped");

            Hub.ManualTime = 0.6;
            writer.Set(id, schema.GetHandle("rel"), 0.4f);
            writer.End(id);
            Step(0.6);
            // A channel with no tail frees the strand in the step of its end: read the end at OnEnd.
            Assert.That(Events("out").Last().Reason, Is.EqualTo(StreamEndReason.Released));
        }

        [Test]
        public void AFinalFieldIsAssignedAtTheEnd()
        {
            MakeHub(Row("in", InputFields), Row("out", "fin:final", tail: 1f));
            Map("in", "out", MapAssignment.FromField("fin", "rel").Range(0f, 1f, 0f, 2f, clamped: false));
            ChannelWriter writer = Writer("in");
            StreamId id = writer.Begin();
            Step(0);
            Assert.That(Get(Only(Channel("out")), "fin"), Is.EqualTo(0f));

            Hub.ManualTime = 0.1;
            writer.Set(id, Channel("in").Schema.GetHandle("rel"), 0.4f);
            writer.End(id);
            Step(0.1);

            StreamView output = Only(Channel("out"));
            Assert.That(output.IsReleased, Is.True);
            Assert.That(Get(output, "fin"), Is.EqualTo(0.8f).Within(1e-5));
        }

        [Test]
        public void AFixedOutputHoldsWhileItsSourceMoves_ThePitchOfATouch()
        {
            MakeHub(Row("pad", "", schema: ChannelSchemas.PointerName), Row("keys", "pitch:fixed, bright"));
            Map("pad", "keys",
                MapAssignment.FromField("pitch", "position.x").Range(0f, 1f, 0f, 11f).Step(1f),
                MapAssignment.FromField("bright", "position.y"));
            ChannelWriter writer = Writer("pad");
            ChannelFieldHandle position = Channel("pad").Schema.GetHandle("position");
            StreamId id = writer.Begin();
            writer.Set(id, position, new Vector2(0.2f, 0.1f));
            Step(0);

            List<float> pitches = new(), brights = new();
            for (int frame = 1; frame <= 10; frame++)
            {
                double time = frame * Frame;
                Hub.ManualTime = time;
                writer.Set(id, position, new Vector2(0.2f + frame * 0.06f, 0.1f + frame * 0.08f));
                Step(time);
                StreamView key = Only(Channel("keys"));
                pitches.Add(Get(key, "pitch"));
                brights.Add(Get(key, "bright"));
            }
            Assert.That(pitches.Distinct(), Is.EqualTo(new[] { 2f }), "round(11 × 0.2) = 2, held while the finger moves to 0.8");
            Assert.That(brights.Last(), Is.EqualTo(0.9f).Within(1e-5), "a changing field follows the finger");
        }

        [Test]
        public void WithNoAssignment_TheMapCopiesWhatMatchesByNameAndType()
        {
            MakeHub(Row("in", InputFields), Row("out", "note:fixed, x:vector2, v:vector2, other"));
            Map("in", "out");
            ChannelWriter writer = Writer("in");
            ChannelSchema schema = Channel("in").Schema;
            StreamId id = writer.Begin();
            writer.Set(id, schema.GetHandle("note"), 61f);
            writer.Set(id, schema.GetHandle("x"), 0.5f);
            writer.Set(id, schema.GetHandle("v"), new Vector2(1f, 2f));
            Step(0);

            StreamView output = Only(Channel("out"));
            Assert.That(Get(output, "note"), Is.EqualTo(61f));
            Assert.That(Get2(output, "x"), Is.EqualTo(Vector2.zero), "same name, another type: not copied");
            Assert.That(Get2(output, "v"), Is.EqualTo(new Vector2(1f, 2f)), "a vector copied whole");
            Assert.That(Get(output, "other"), Is.EqualTo(0f));
        }

        [Test]
        public void TouchNodeMaxConcurrent_BlockAndSwitch_AreAMapIntoAChannelWithALowerMaximum()
        {
            MakeHub(Row("touches", "id:fixed"),
                Row("block", "id:fixed", 2, 2, ChannelFullPolicy.Refuse),
                Row("switch", "id:fixed", 2, 2, ChannelFullPolicy.StealOldest));
            Map("touches", "block");
            Map("touches", "switch");
            // Four touches, one per frame (a burst over the maximum in one frame would be dropped).
            Sequencer("touches", 0f, Enumerable.Range(0, 4).Select(i => new SequencerStep(i * 0.02f, 1f, i + 1)).ToArray());
            Run(0, 0.1, Frame);

            ControlChannel block = Channel("block");
            ControlChannel @switch = Channel("switch");
            Assert.That(block.LiveCount, Is.EqualTo(2));
            Assert.That(block.Counters.Refused, Is.EqualTo(2), "1.x Block: the newer touches are refused");
            Assert.That(block.ActiveStrands.ToArray().Select(s => Get(block.View(s), "id")), Is.EquivalentTo(new[] { 1f, 2f }));
            Assert.That(@switch.LiveCount, Is.EqualTo(2));
            Assert.That(@switch.Counters.Stolen, Is.EqualTo(2), "1.x Switch: the oldest touches give way");
            Assert.That(@switch.ActiveStrands.ToArray().Select(s => Get(@switch.View(s), "id")), Is.EquivalentTo(new[] { 3f, 4f }));
        }

        [Test]
        public void SettingsThatDoNotFitTheSchemas_AreProblems_AndTheOtherAssignmentsWork()
        {
            MakeHub(Row("in", InputFields), Row("out", "a, b:vector2, c"));
            ChannelMap map = Map("in", "out",
                MapAssignment.FromField("missing", "x"),
                MapAssignment.FromField("a", "nope"),
                MapAssignment.FromField("b", "v.q"),
                MapAssignment.FromField("a", "v"),
                MapAssignment.FromField("c", "x").Colours(RedToBlue()),
                MapAssignment.FromField("b", "x"));
            IReadOnlyList<string> problems = map.Problems;
            Assert.That(problems.Count, Is.EqualTo(5), string.Join("\n", problems));
            Assert.That(problems[0], Does.Contain("'missing' is not in the schema").And.Contain("fields: a, b, c"));
            Assert.That(problems[1], Does.Contain("input field 'nope'"));
            Assert.That(problems[2], Does.Contain("'q' is not a component"));
            Assert.That(problems[3], Does.Contain("2 components and the output 1"));
            Assert.That(problems[4], Does.Contain("gradient"));

            ChannelWriter writer = Writer("in");
            StreamId id = writer.Begin();
            writer.Set(id, Channel("in").Schema.GetHandle("x"), 0.5f);
            Step(0);
            Assert.That(Get2(Only(Channel("out")), "b"), Is.EqualTo(new Vector2(0.5f, 0.5f)), "a float source fills every component");
        }

        private List<StrandEvent> RunAt(double framesPerSecond)
        {
            TearDownFixture();
            SetUpFixture();
            MakeHub(Row("in", "note:fixed"), Row("out", "pitch:fixed"));
            Map("in", "out", MapAssignment.FromField("pitch", "note"));
            Sequencer("in", 0f,
                new SequencerStep(0.0123f, 0.071f, 60f),
                new SequencerStep(0.05f, 0.2f, 62f),
                new SequencerStep(0.31f, 0.004f, 64f));
            Run(0, 0.6, 1.0 / framesPerSecond);
            return Events("out");
        }

        [Test]
        public void Rule4_TheSameOutputEventTimesAt30And120FramesPerSecond()
        {
            List<StrandEvent> at30 = RunAt(30);
            List<StrandEvent> at120 = RunAt(120);
            Assert.That(at30.Count, Is.EqualTo(6));
            AssertSameTimes(at30, at120);
            Assert.That(at30.Select(e => e.Time).ToArray(), Is.EqualTo(new[] { 0.0123, 0.05, 0.0833, 0.25, 0.31, 0.314 }).Within(1e-6));
        }

        [Test]
        public void Rule5_ASecondStreamOnTheSameStrandStartsFromItsOwnValues()
        {
            MakeHub(Row("in", InputFields), Row("out", "pitch:fixed, level"));
            Map("in", "out",
                MapAssignment.FromField("pitch", "x", MapWhen.AtBegin).Range(0f, 1f, 48f, 72f).Step(1f),
                MapAssignment.FromField("level", "x", MapWhen.AtBegin));
            ChannelWriter writer = Writer("in");
            ChannelFieldHandle x = Channel("in").Schema.GetHandle("x");

            StreamId first = writer.Begin();
            writer.Set(first, x, 0.1f);
            Step(0);
            int firstStrand = Channel("out").ActiveStrands[0];
            Assert.That(Get(Only(Channel("out")), "pitch"), Is.EqualTo(50f), "48 + 2.4");
            Hub.ManualTime = 0.1;
            writer.End(first);
            Step(0.1);

            Hub.ManualTime = 0.2;
            StreamId second = writer.Begin();
            writer.Set(second, x, 0.9f);
            Step(0.2);
            StreamView output = Only(Channel("out"));
            Assert.That(output.Strand, Is.EqualTo(firstStrand), "the same strand");
            Assert.That(Get(output, "pitch"), Is.EqualTo(70f), "48 + 21.6, from its own value");
            Assert.That(Get(output, "level"), Is.EqualTo(0.9f).Within(1e-6));
        }

        [Test]
        public void AMapAllocatesNothingPerFrame()
        {
            MakeHub(Row("in", InputFields, tail: 0.05f), Row("out", "pitch:fixed, px, hue:color, k, fin:final"));
            Map("in", "out",
                MapAssignment.FromField("pitch", "x").Range(0f, 1f, 48f, 72f).Step(1f),
                MapAssignment.FromField("px", "x").Range(0f, 1f, 10f, 20f),
                MapAssignment.FromField("hue", "x").Colours(RedToBlue()),
                MapAssignment.FromField("k", "x").Curve(AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)),
                MapAssignment.FromField("fin", "rel"));
            Sequencer("in", 0.5f, Enumerable.Range(0, 8).Select(i => new SequencerStep(i * 0.05f, 0.3f, i, i / 8f, 0f, 0f, 1f)).ToArray());
            double time = 0;
            Assert.That(SteadyBytes(ref time), Is.Zero);
            Assert.That(Channel("out").Counters.Begun, Is.GreaterThan(30));
        }
    }
}
