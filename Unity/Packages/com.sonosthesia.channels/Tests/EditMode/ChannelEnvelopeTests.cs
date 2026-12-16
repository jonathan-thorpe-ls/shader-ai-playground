using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// <see cref="ChannelEnvelope"/> (plan §5.3, M3): each stage against values worked out by
    /// hand, an end during the attack, a stream shorter than a frame in each mode, the output
    /// freed when the level reaches 0 and not before, the scale, the problems, rules 4 and 5, and
    /// 0 bytes per frame. Times are binary fractions so that the hand values are exact.
    /// </summary>
    public sealed class ChannelEnvelopeTests : OperationFixture
    {
        // Attack 1/8 s, decay 1/4 s, sustain 1/2, release 1/2 s.
        private const float A = 0.125f, D = 0.25f, S = 0.5f, R = 0.5f;

        private ChannelEnvelope Envelope(EnvelopeMode mode, float attack = A, float decay = D, float sustain = S,
            float release = R, string scale = "")
        {
            ChannelEnvelope envelope = Add<ChannelEnvelope>("envelope");
            envelope.Configure("in", "out", mode, attack, decay, sustain, release, "level", scale);
            return Enable(envelope);
        }

        private void Setup(EnvelopeMode mode, params SequencerStep[] steps)
        {
            MakeHub(Row("in", "vel:fixed, x"), Row("out", "level, x"));
            Assert.That(Envelope(mode).Problems, Is.Empty);
            Sequencer("in", 0f, steps);
        }

        /// <summary>The level at <paramref name="time"/>, or null when the output has no stream.</summary>
        private float? LevelAt(double time)
        {
            Step(time);
            ControlChannel output = Channel("out");
            if (output.InUse == 0) return null;
            return Get(Only(output), "level");
        }

        [Test]
        public void Hold_EachStageAgainstValuesWorkedOutByHand()
        {
            Setup(EnvelopeMode.Hold, new SequencerStep(0f, 1f, 1f, 0.25f));
            Assert.That(LevelAt(0), Is.EqualTo(0f), "the begin");
            Assert.That(LevelAt(0.0625), Is.EqualTo(0.5f).Within(1e-6), "half the attack");
            Assert.That(LevelAt(0.125), Is.EqualTo(1f).Within(1e-6), "the top");
            Assert.That(LevelAt(0.25), Is.EqualTo(0.75f).Within(1e-6), "half the decay: 1 - 0.5 × 0.5");
            Assert.That(LevelAt(0.5), Is.EqualTo(0.5f).Within(1e-6), "the sustain");
            Assert.That(LevelAt(0.9375), Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(LevelAt(1.0), Is.EqualTo(0.5f).Within(1e-6), "the end");
            Assert.That(Get(Only(Channel("out")), "x"), Is.EqualTo(0.25f), "other fields copied by name");
            Assert.That(LevelAt(1.125), Is.EqualTo(0.375f).Within(1e-6), "a quarter of the release");
            Assert.That(Only(Channel("out")).IsReleased, Is.True, "in its tail, the level still written");
            Assert.That(LevelAt(1.4375), Is.EqualTo(0.0625f).Within(1e-6));
            Assert.That(LevelAt(1.5), Is.Null, "freed when the level reaches 0");
        }

        [Test]
        public void Pulse_EachStageAgainstValuesWorkedOutByHand_WhateverTheLength()
        {
            Setup(EnvelopeMode.Pulse, new SequencerStep(0f, 1f, 1f, 0f), new SequencerStep(2f, 0.0625f, 1f, 0f));
            Assert.That(LevelAt(0.0625), Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(LevelAt(0.25), Is.EqualTo(0.5f).Within(1e-6), "half the decay to 0");
            Assert.That(LevelAt(0.375), Is.EqualTo(0f).Within(1e-6));
            Assert.That(LevelAt(0.75), Is.EqualTo(0f), "a longer stream: the output lives on at 0");
            Assert.That(LevelAt(1.0), Is.Null, "and ends with it");

            // A stream shorter than the pulse: the output is kept until the pulse is over.
            Assert.That(LevelAt(2.0625), Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(Only(Channel("out")).IsReleased, Is.True);
            Assert.That(LevelAt(2.25), Is.EqualTo(0.5f).Within(1e-6), "the pulse goes on after the end");
            Assert.That(LevelAt(2.3125), Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(LevelAt(2.375), Is.Null, "freed when the pulse is over");
        }

        [Test]
        public void AnEndDuringTheAttack_ReleasesFromTheLevelReached()
        {
            MakeHub(Row("in", "vel:fixed, x"), Row("out", "level"));
            Envelope(EnvelopeMode.Hold, attack: 0.5f);
            Sequencer("in", 0f, new SequencerStep(0f, 0.25f, 1f));
            Assert.That(LevelAt(0.25), Is.EqualTo(0.5f).Within(1e-6), "the level reached");
            Assert.That(LevelAt(0.5), Is.EqualTo(0.25f).Within(1e-6), "half the release from 0.5");
            Assert.That(LevelAt(0.6875), Is.EqualTo(0.0625f).Within(1e-6));
            Assert.That(LevelAt(0.75), Is.Null);
        }

        [Test]
        public void AStreamShorterThanAFrame_InEachMode()
        {
            foreach (EnvelopeMode mode in new[] { EnvelopeMode.Hold, EnvelopeMode.Pulse })
            {
                TearDownFixture();
                SetUpFixture();
                // Begins at 1/64 and ends at 1/32, both within the frame from 0 to 1/16.
                Setup(mode, new SequencerStep(0.015625f, 0.015625f, 1f, 0f));
                Step(0);
                float? level = LevelAt(0.0625);
                List<StrandEvent> events = Events("out");
                Assert.That(events.Select(e => e.Time), Is.EqualTo(new[] { 0.015625, 0.03125 }).Within(1e-9), mode.ToString());
                float expected = mode == EnvelopeMode.Hold
                    ? 0.125f * (1f - 0.03125f / R)  // reached 1/8 of the attack, then 1/32 s of release
                    : 0.375f;                         // 3/64 s into an attack of 1/8 s
                Assert.That(level, Is.EqualTo(expected).Within(1e-6), mode.ToString());
            }
        }

        [Test]
        public void TheScale_ReadAtTheBegin_MultipliesTheLevel()
        {
            MakeHub(Row("in", "vel:fixed, x"), Row("out", "level"));
            Assert.That(Envelope(EnvelopeMode.Hold, scale: "vel").Problems, Is.Empty);
            Sequencer("in", 0f, new SequencerStep(0f, 1f, 0.5f));
            Assert.That(LevelAt(0.125), Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(LevelAt(0.5), Is.EqualTo(0.25f).Within(1e-6));
        }

        [Test]
        public void SettingsThatDoNotFitTheSchemas_AreProblems()
        {
            MakeHub(Row("in", "vel:vector2"), Row("out", "gain:fixed, colour:color"));
            ChannelEnvelope missing = Add<ChannelEnvelope>("missing");
            missing.Configure("in", "out", EnvelopeMode.Hold, A, D, S, R, "level", "speed");
            Enable(missing);
            Assert.That(missing.Problems.Count, Is.EqualTo(2), string.Join("\n", missing.Problems));
            Assert.That(missing.Problems[0], Does.Contain("'level' is not in the output schema").And.Contain("Added Fields"));
            Assert.That(missing.Problems[1], Does.Contain("'speed' is not in the input schema"));
            missing.enabled = false;

            ChannelEnvelope wrong = Add<ChannelEnvelope>("wrong");
            wrong.Configure("in", "out", EnvelopeMode.Hold, A, D, S, R, "gain", "vel");
            Enable(wrong);
            Assert.That(wrong.Problems.Count, Is.EqualTo(2), string.Join("\n", wrong.Problems));
            Assert.That(wrong.Problems[0], Does.Contain("needs a changing field"));
            Assert.That(wrong.Problems[1], Does.Contain("a scale needs a float field"));
            wrong.Configure("in", "out", EnvelopeMode.Hold, A, D, S, R, "colour");
            Assert.That(wrong.Problems.Single(), Does.Contain("needs a float field"));
        }

        private List<(double time, float level)> LevelsAt(double framesPerSecond)
        {
            TearDownFixture();
            SetUpFixture();
            MakeHub(Row("in", "vel:fixed"), Row("out", "level"));
            Envelope(EnvelopeMode.Hold, 0.1f, 0.2f, 0.6f, 0.3f, "vel");
            Sequencer("in", 0f, new SequencerStep(0.0123f, 0.071f, 0.8f), new SequencerStep(0.05f, 0.4f, 1f),
                new SequencerStep(0.31f, 0.004f, 0.5f));
            List<(double, float)> levels = new();
            int frames = (int)System.Math.Round(1.2 * framesPerSecond);
            for (int frame = 0; frame <= frames; frame++)
            {
                double time = frame / framesPerSecond;
                Step(time);
                ControlChannel output = Channel("out");
                float sum = 0f;
                foreach (int strand in output.ActiveStrands.ToArray())
                    sum += Get(output.View(strand), "level");
                levels.Add((time, sum));
            }
            return levels;
        }

        [Test]
        public void Rule4_TheSameLevelsAtTheSameTimes_At30And120FramesPerSecond()
        {
            List<(double time, float level)> at30 = LevelsAt(30);
            List<(double time, float level)> at120 = LevelsAt(120);
            List<StrandEvent> events120 = Events("out");
            Assert.That(at30.Count(l => l.level > 0), Is.GreaterThan(10));
            for (int i = 0; i < at30.Count; i++)
            {
                Assert.That(at120[i * 4].time, Is.EqualTo(at30[i].time).Within(1e-12));
                Assert.That(at120[i * 4].level, Is.EqualTo(at30[i].level).Within(1e-5), $"at {at30[i].time:F4} s");
            }
            LevelsAt(30);
            AssertSameTimes(Events("out"), events120);
        }

        [Test]
        public void Rule5_ASecondStreamOnTheSameStrand_StartsFromItsOwnValues()
        {
            MakeHub(Row("in", "vel:fixed"), Row("out", "level", 1, 1));
            Envelope(EnvelopeMode.Hold, scale: "vel");
            Sequencer("in", 0f, new SequencerStep(0f, 1f, 0.5f), new SequencerStep(3f, 1f, 1f));
            Assert.That(LevelAt(0.5), Is.EqualTo(0.25f).Within(1e-6));
            int strand = Channel("out").ActiveStrands[0];
            Assert.That(LevelAt(1.0), Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(LevelAt(1.5), Is.Null);
            Assert.That(LevelAt(3), Is.EqualTo(0f), "the attack starts again at 0");
            Assert.That(Channel("out").ActiveStrands[0], Is.EqualTo(strand), "the same strand");
            Assert.That(LevelAt(3.0625), Is.EqualTo(0.5f).Within(1e-6), "half the attack at its own scale, 1");
            Assert.That(LevelAt(3.5), Is.EqualTo(0.5f).Within(1e-6));
        }

        [Test]
        public void AnEnvelopeAllocatesNothingPerFrame()
        {
            MakeHub(Row("in", "vel:fixed, x"), Row("out", "level, x"));
            Envelope(EnvelopeMode.Hold, scale: "vel");
            Sequencer("in", 0.5f, Enumerable.Range(0, 8).Select(i => new SequencerStep(i * 0.05f, 0.1f + i * 0.02f, 1f - i / 10f, i)).ToArray());
            double time = 0;
            Assert.That(SteadyBytes(ref time), Is.Zero);
            Assert.That(Channel("out").Counters.Begun, Is.GreaterThan(30));
        }
    }
}
