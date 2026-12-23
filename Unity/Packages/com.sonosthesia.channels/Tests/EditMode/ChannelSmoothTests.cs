using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// <see cref="ChannelSmooth"/> (plan §5.4, M4): a step settles; a noisy still input is smoothed
    /// more than a fast move (One Euro); per component; a frame with no time holds; the problems;
    /// rule 4 within a stated tolerance (a filter integrates per frame, on values held between
    /// frames); rule 5; 0 bytes per frame.
    /// </summary>
    public sealed class ChannelSmoothTests : OperationFixture
    {
        private ChannelWriter? _held;
        private ChannelWriter _writer => _held.Value;
        private StreamId _id;

        [SetUp]
        public void SetUpWriter() => _held = null;

        private ChannelSmooth Smooth(Action<ChannelSmooth> configure)
        {
            ChannelSmooth smooth = Add<ChannelSmooth>("smooth");
            configure(smooth);
            Enable(smooth);
            Assert.That(smooth.Problems, Is.Empty, string.Join("\n", smooth.Problems));
            return smooth;
        }

        private void Begin(float x, Vector2 p = default)
        {
            _held ??= Writer("in");
            _id = _writer.Begin();
            _writer.Set(_id, Channel("in").Schema.GetHandle("x"), x);
            _writer.Set(_id, Channel("in").Schema.GetHandle("p"), p);
        }

        private float FrameAt(double time, float x)
        {
            Hub.ManualTime = time;
            _writer.Set(_id, Channel("in").Schema.GetHandle("x"), x);
            Step(time);
            return Get(Only(Channel("out")), "x");
        }

        private void MakeChannels() => MakeHub(Row("in", "x, p:vector2, n:fixed"), Row("out", "x, p:vector2, n:fixed"));

        [Test]
        public void TimeConstant_AStepSettles_AsTheExponentialWorkedOutByHand()
        {
            MakeChannels();
            Smooth(s => s.ConfigureTimeConstant("in", "out", 0.1f, "x"));
            Begin(0f);
            Step(0);
            float last = 0f;
            for (int frame = 1; frame <= 60; frame++)
                last = FrameAt(frame / 60.0, 1f);
            // Constant input between frames: the product of the steps is exp(-T / tau) exactly.
            Assert.That(last, Is.EqualTo(1f - (float)Math.Exp(-1.0 / 0.1)).Within(1e-5));
            Assert.That(FrameAt(1.5, 1f), Is.GreaterThan(last));
        }

        [Test]
        public void OneEuro_AStepSettles()
        {
            MakeChannels();
            Smooth(s => s.ConfigureOneEuro("in", "out", 1f, 0.5f, 1f, "x"));
            Begin(0f);
            Step(0);
            List<float> values = new();
            for (int frame = 1; frame <= 180; frame++)
                values.Add(FrameAt(frame / 60.0, 1f));
            Assert.That(values[0], Is.GreaterThan(0f).And.LessThan(0.5f), "the first frame moves part of the way");
            for (int i = 1; i < values.Count; i++)
                Assert.That(values[i], Is.GreaterThanOrEqualTo(values[i - 1] - 1e-6f), "no overshoot back");
            Assert.That(values.Last(), Is.EqualTo(1f).Within(1e-3), "settled after 3 s");
        }

        private static double Deviation(IReadOnlyList<float> values)
        {
            double mean = values.Average(v => (double)v);
            return Math.Sqrt(values.Average(v => (v - mean) * (v - mean)));
        }

        [Test]
        public void OneEuro_ANoisyStillInputIsSmoothedMoreThanAFastMove()
        {
            const float minCutoff = 1f, beta = 2f;
            System.Random random = new(7);
            MakeChannels();
            Smooth(s => s.ConfigureOneEuro("in", "out", minCutoff, beta, 1f, "x"));
            Begin(0.5f);
            Step(0);
            List<float> raw = new(), still = new();
            for (int frame = 1; frame <= 240; frame++)
            {
                float x = 0.5f + (float)(random.NextDouble() - 0.5) * 0.02f;
                float y = FrameAt(frame / 60.0, x);
                if (frame > 60) { raw.Add(x); still.Add(y); }
            }
            double noise = Deviation(still) / Deviation(raw);

            // Then a fast move: 2 units per second for a second. The lag behind the input, with
            // beta and without (a filter of the same minimum cutoff that does not adapt).
            double Lag(float b)
            {
                TearDownFixture();
                SetUpFixture();
                _held = null;
                MakeChannels();
                Smooth(s => s.ConfigureOneEuro("in", "out", minCutoff, b, 1f, "x"));
                Begin(0f);
                Step(0);
                float y = 0f;
                for (int frame = 1; frame <= 60; frame++)
                    y = FrameAt(frame / 60.0, 2f * frame / 60f);
                return 2f - y;
            }
            double adaptive = Lag(beta), fixedCutoff = Lag(0f);
            // Measured on 2026-12-16: noise kept 0.249; lag 0.035 with beta 2, 0.318 without.
            Assert.That(noise, Is.LessThan(0.35), "still: most of the jitter is gone");
            Assert.That(adaptive, Is.LessThan(fixedCutoff * 0.5), "moving: the cutoff rises and the lag falls");
        }

        [Test]
        public void EachComponentIsFilteredOnItsOwn_AndOtherFieldsAreCopied()
        {
            MakeChannels();
            Smooth(s => s.ConfigureTimeConstant("in", "out", 0.1f, "p"));
            Begin(0f, new Vector2(0f, 3f));
            _writer.Set(_id, Channel("in").Schema.GetHandle("n"), 9f);
            Step(0);
            Hub.ManualTime = 0.1;
            _writer.Set(_id, Channel("in").Schema.GetHandle("p"), new Vector2(1f, 3f));
            _writer.Set(_id, Channel("in").Schema.GetHandle("x"), 0.75f);
            Step(0.1);
            StreamView output = Only(Channel("out"));
            Vector2 p = Get2(output, "p");
            Assert.That(p.x, Is.EqualTo(1f - (float)Math.Exp(-1.0)).Within(1e-5));
            Assert.That(p.y, Is.EqualTo(3f), "a still component stays where it started");
            Assert.That(Get(output, "x"), Is.EqualTo(0.75f), "not named: copied");
            Assert.That(Get(output, "n"), Is.EqualTo(9f));
        }

        [Test]
        public void AFrameWithNoTimeHolds()
        {
            MakeChannels();
            Smooth(s => s.ConfigureTimeConstant("in", "out", 0.1f, "x"));
            Begin(0f);
            Step(0);
            float first = FrameAt(0.1, 1f);
            Assert.That(FrameAt(0.1, 1f), Is.EqualTo(first), "the same time again: no step");
            Assert.That(FrameAt(0.1, 5f), Is.EqualTo(first));
        }

        [Test]
        public void SettingsThatDoNotFitTheSchemas_AreProblems_AndAreCopied()
        {
            MakeHub(Row("in", "q:quaternion, k:id, f:fixed, a:vector2"), Row("out", "q:quaternion, k:id, f:fixed, a, b"));
            ChannelSmooth smooth = Add<ChannelSmooth>("smooth");
            smooth.ConfigureTimeConstant("in", "out", 0.1f, "q", "k", "f", "a", "b", "z");
            Enable(smooth);
            IReadOnlyList<string> problems = smooth.Problems;
            Assert.That(problems.Count, Is.EqualTo(6), string.Join("\n", problems));
            Assert.That(problems[0], Does.Contain("quaternions are not filtered yet"));
            Assert.That(problems[1], Does.Contain("an id is not filtered"));
            Assert.That(problems[2], Does.Contain("only a changing field is filtered"));
            Assert.That(problems[3], Does.Contain("has no float field 'a'"));
            Assert.That(problems[4], Does.Contain("has no float field 'b'"));
            Assert.That(problems[5], Does.Contain("'z' is not in the output schema"));
        }

        private List<(double time, float value)> SineAt(double framesPerSecond, Action<ChannelSmooth> configure)
        {
            TearDownFixture();
            SetUpFixture();
            _held = null;
            MakeChannels();
            Smooth(configure);
            Begin(0f);
            Step(0);
            List<(double, float)> values = new();
            int frames = (int)Math.Round(2.0 * framesPerSecond);
            for (int frame = 1; frame <= frames; frame++)
            {
                double time = frame / framesPerSecond;
                values.Add((time, FrameAt(time, (float)Math.Sin(2.0 * Math.PI * 0.5 * time))));
            }
            return values;
        }

        /// <summary>
        /// The tolerance: the input is a sine of 0.5 Hz and amplitude 1, held between frames, so
        /// the inputs of the two runs differ by up to its slope (π) times the frame (1/30 s), about
        /// 0.105. The filtered values must differ less than the inputs do: 0.1. Measured on
        /// 2026-12-16: 0.072 (One Euro, minimum cutoff 1 Hz, beta 0.5) and 0.035 (time constant
        /// 0.1 s).
        /// </summary>
        private const float FrameRateTolerance = 0.1f;

        [TestCase(SmoothMethod.TimeConstant)]
        [TestCase(SmoothMethod.OneEuro)]
        public void Rule4_TheSameValuesAt30And120FramesPerSecond_WithinTheStatedTolerance(SmoothMethod method)
        {
            Action<ChannelSmooth> configure = method == SmoothMethod.TimeConstant
                ? s => s.ConfigureTimeConstant("in", "out", 0.1f, "x")
                : s => s.ConfigureOneEuro("in", "out", 1f, 0.5f, 1f, "x");
            List<(double time, float value)> at30 = SineAt(30, configure);
            List<(double time, float value)> at120 = SineAt(120, configure);
            double worst = 0;
            for (int i = 0; i < at30.Count; i++)
            {
                Assert.That(at120[i * 4 + 3].time, Is.EqualTo(at30[i].time).Within(1e-12));
                worst = Math.Max(worst, Math.Abs(at120[i * 4 + 3].value - at30[i].value));
            }
            Assert.That(worst, Is.LessThan(FrameRateTolerance));
        }

        [Test]
        public void Rule5_ASecondStreamOnTheSameStrand_StartsFromItsOwnValue()
        {
            MakeHub(Row("in", "x, p:vector2, n:fixed"), Row("out", "x", 1, 1));
            Smooth(s => s.ConfigureOneEuro("in", "out", 1f, 0.5f, 1f, "x"));
            Begin(0f);
            Step(0);
            for (int frame = 1; frame <= 30; frame++)
                FrameAt(frame / 60.0, 1f);
            int strand = Channel("out").ActiveStrands[0];
            Hub.ManualTime = 0.6;
            _writer.End(_id);
            Step(0.6);
            Step(0.7);
            Assert.That(Channel("out").InUse, Is.Zero);

            Hub.ManualTime = 1.0;
            Begin(5f);
            Step(1.0);
            Assert.That(Channel("out").ActiveStrands[0], Is.EqualTo(strand), "the same strand");
            Assert.That(Get(Only(Channel("out")), "x"), Is.EqualTo(5f), "its own first value, not the last stream's");
            Assert.That(FrameAt(1.0 + 1 / 60.0, 5f), Is.EqualTo(5f).Within(1e-6), "and no speed carried over");
        }

        [Test]
        public void ASmoothAllocatesNothingPerFrame()
        {
            MakeHub(Row("in", "x, p:vector2"), Row("out", "x, p:vector2"));
            Smooth(s => s.ConfigureOneEuro("in", "out", 1f, 0.5f, 1f, "x", "p"));
            Sequencer("in", 0.5f, Enumerable.Range(0, 8).Select(i => new SequencerStep(i * 0.05f, 0.2f, i / 8f, i, -i)).ToArray());
            double time = 0;
            Assert.That(SteadyBytes(ref time), Is.Zero);
            Assert.That(Channel("out").Counters.Begun, Is.GreaterThan(30));
        }
    }
}
