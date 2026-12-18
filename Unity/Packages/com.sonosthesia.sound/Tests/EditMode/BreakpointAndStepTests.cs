// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.4, M4).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The breakpoint envelope, the step modulator, the LFO's new shapes and the sync divisions (phase 5 plan §5.4, M4).</summary>
    public class BreakpointAndStepTests
    {
        const float Rate = 1500f; // control blocks a second at 48 kHz

        static BreakpointEnvelope Envelope(params (float time, float level, float curve)[] points)
        {
            var e = new BreakpointEnvelope();
            e.Init(Rate);
            e.SetCount(points.Length);
            for (int i = 0; i < points.Length; i++) e.SetPoint(i, points[i].time, points[i].level, points[i].curve);
            return e;
        }

        [Test, Category("P5M4")]
        public void SegmentTimesAreWithinOneBlock([Values(0f, 0.0004f, 0.013f, 0.25f, 3.7f, 20f)] float seconds, [Values(-1f, 0f, 0.6f)] float curve)
        {
            var e = Envelope((0f, 0f, 0f), (seconds, 1f, curve), (0.1f, 0.3f, 0f));
            e.GateOn();
            int updates = 0;
            float value;
            do
            {
                value = e.Next();
                updates++;
            }
            while (e.TargetPoint == 1);
            Assert.That(value, Is.EqualTo(1f), "the point's level, exactly");
            Assert.That(Math.Abs(updates - seconds * Rate), Is.LessThanOrEqualTo(1.0), $"{updates} updates for {seconds} s");
        }

        [Test, Category("P5M4")]
        public void CurvesBendTheSegmentAsDocumented()
        {
            float Mid(float curve)
            {
                var e = Envelope((0f, 0f, 0f), (1f, 1f, curve));
                e.GateOn();
                float v = 0;
                for (int i = 0; i < 750; i++) v = e.Next();
                return v;
            }
            Assert.That(Mid(0f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Mid(1f), Is.LessThan(0.1f), "slow at first");
            Assert.That(Mid(-1f), Is.GreaterThan(0.9f), "fast at first");
        }

        [Test, Category("P5M4")]
        public void SustainWaitsAndFollowsItsLevel()
        {
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.1f, 0.5f, 0f), (0.2f, 0f, 0f));
            e.SetSustain(2);
            e.GateOn();
            for (int i = 0; i < 3000; i++) e.Next();
            Assert.That(e.Value, Is.EqualTo(0.5f));
            e.SetPoint(2, 0.1f, 0.7f, 0f);
            Assert.That(e.Next(), Is.EqualTo(0.7f), "a held level follows its point");
            Assert.That(e.IsActive);
        }

        /// <summary>The loop's period is exact over a hundred turns: return over the start's time, then the segments to the end.</summary>
        [Test, Category("P5M4")]
        public void LoopPeriodIsExactOverAHundredTurns()
        {
            // Points: 0 start, 1 attack, 2 and 3 the loop, 4 sustain, 5 end.
            var e = Envelope((0.03f, 0f, 0f), (0.01f, 1f, 0f), (0.05f, 0.2f, 0.3f), (0.07f, 0.9f, -0.4f), (0.1f, 0.5f, 0f), (0.3f, 0f, 0f));
            e.SetLoop(2, 3);
            e.SetSustain(4);
            e.GateOn();
            var arrivals = new List<long>();
            long n = 0;
            int previous = e.TargetPoint;
            while (arrivals.Count < 101)
            {
                e.Next();
                n++;
                // Arriving at the loop's end turns the envelope back to its start.
                if (previous == 3 && e.TargetPoint == 2) arrivals.Add(n);
                previous = e.TargetPoint;
                Assert.That(n, Is.LessThan(10_000_000));
            }
            // One turn: back to point 2 over point 2's time, then to point 3 over point 3's.
            long period = e.Updates(0.05f) + e.Updates(0.07f);
            Assert.That(arrivals[100] - arrivals[0], Is.EqualTo(100 * period));
        }

        /// <summary>Every release leaves from where it is: no jump, whatever segment the gate falls in.</summary>
        [Test, Category("P5M4")]
        public void EveryReleaseIsContinuous([Values(3, 20, 80, 160, 400, 2000)] int releaseAt)
        {
            var e = Envelope((0f, 0f, 0f), (0.02f, 1f, 0.5f), (0.1f, 0.6f, 0f), (0.05f, 0.4f, 0f), (0.25f, 0.1f, -0.5f), (0.2f, 0.7f, 0f));
            e.endsAtZero = true;
            e.SetLoop(1, 3);
            e.SetSustain(3);
            e.GateOn();
            float last = 0f;
            for (int i = 0; i < releaseAt; i++) last = e.Next();
            e.GateOff();
            float first = e.Next();
            // The largest step a segment of this envelope makes in one update.
            Assert.That(Math.Abs(first - last), Is.LessThan(0.05f), $"step {first - last}");
            int guard = 0;
            while (e.IsActive && guard++ < 100000) e.Next();
            Assert.That(e.IsActive, Is.False, "it ends");
            Assert.That(e.Value, Is.EqualTo(0f), "the amplitude ends at 0 whatever is stored");
        }

        [Test, Category("P5M4")]
        public void AOneShotEndsWhateverTheGate()
        {
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.1f, 0.3f, 0f), (0.1f, 0f, 0f));
            e.GateOn();
            for (int i = 0; i < 5; i++) e.Next();
            e.GateOff();
            int n = 0;
            while (e.IsActive) { e.Next(); n++; Assert.That(n, Is.LessThan(100000)); }
            int expected = e.Updates(0.01f) + e.Updates(0.1f) + e.Updates(0.1f) - 5;
            Assert.That(n, Is.EqualTo(expected), "the gate off changed nothing");
        }

        [Test, Category("P5M4")]
        public void AChangedPointReAimsWithoutAJump()
        {
            var e = Envelope((0f, 0f, 0f), (1f, 1f, 0f), (0.1f, 0f, 0f));
            e.GateOn();
            float before = 0;
            for (int i = 0; i < 600; i++) before = e.Next();
            e.SetPoint(1, 1f, 0.2f, 0f);
            float after = e.Next();
            Assert.That(Math.Abs(after - before), Is.LessThan(0.01f), "no jump");
            int n = 1;
            while (e.TargetPoint == 1) { e.Next(); n++; }
            // The segment still ends at its time: 1500 updates from the start.
            Assert.That(600 + n, Is.EqualTo(e.Updates(1f)));
        }

        [Test, Category("P5M4")]
        public void ASustainAtTheLastPointFadesOnTheGateOff()
        {
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.1f, 0.8f, 0f));
            e.endsAtZero = true;
            e.SetSustain(2);
            e.GateOn();
            for (int i = 0; i < 1000; i++) e.Next();
            Assert.That(e.Value, Is.EqualTo(0f), "the amplitude's last level is 0, so its sustain there is 0");
            e.endsAtZero = false;
            for (int i = 0; i < 10; i++) e.Next();
            Assert.That(e.Value, Is.EqualTo(0.8f));
            e.GateOff();
            float first = e.Next();
            Assert.That(first, Is.EqualTo(0.8f).Within(1e-6f), "heads for the last point again from where it is");
        }

        // ------------------------------------------------------------------ the step modulator

        [Test, Category("P5M4")]
        public void StepsLandOnTheirTimes([Values(1, 3, 16)] int count, [Values(0.7f, 6f, 23.3f)] float stepsPerSecond)
        {
            var s = new StepModulator();
            s.Init(Rate);
            s.SetCount(count);
            for (int i = 0; i < count; i++) s.SetStep(i, -1f + 2f * i / Math.Max(1, count - 1));
            s.SetRate(stepsPerSecond);
            int updates = (int)(Rate * 30);
            var values = new float[updates];
            for (int i = 0; i < updates; i++) values[i] = s.Next();
            // Step k starts at update k / (steps an update), give or take the rounding of that product: within one update.
            for (int k = 1; k < 200; k++)
            {
                int start = (int)Math.Ceiling(k * Rate / stepsPerSecond);
                if (start + 1 >= updates) break;
                Assert.That(values[start + 1], Is.EqualTo(s.GetStep(k % count)), $"step {k} by update {start + 1}");
                if (count > 1 && start - 2 >= 0) Assert.That(values[start - 2], Is.EqualTo(s.GetStep((k - 1) % count)), $"step {k - 1} until update {start - 2}");
            }
        }

        [Test, Category("P5M4")]
        public void GlideMovesInAStraightLineToTheNextStep()
        {
            var s = new StepModulator();
            s.Init(Rate);
            s.SetCount(2);
            s.SetStep(0, -1f);
            s.SetStep(1, 1f);
            s.SetRate(Rate / 100f); // 100 updates a step
            s.glide = 0.5f;
            var v = new float[200];
            for (int i = 0; i < 200; i++) v[i] = s.Next();
            Assert.That(v[0], Is.EqualTo(-1f));
            Assert.That(v[49], Is.EqualTo(-1f), "held for the first half");
            Assert.That(v[75], Is.EqualTo(0f).Within(1e-4f), "halfway along the glide");
            Assert.That(v[100], Is.EqualTo(1f).Within(1e-4f));
            s.glide = 1f;
            s.Reset();
            Assert.That(s.Next(), Is.EqualTo(-1f));
            for (int i = 1; i < 50; i++) s.Next();
            Assert.That(s.Next(), Is.EqualTo(0f).Within(1e-4f), "a straight line across the whole step");
        }

        [Test, Category("P5M4")]
        public void ASyncedRateFollowsTheTempoWhenItMoves()
        {
            var s = new StepModulator();
            s.Init(Rate);
            s.SetCount(16);
            double expectedSteps = 0;
            // 120 then 90 then 174 beats a minute, a 16th a step, 2 s each.
            foreach (float tempo in new[] { 120f, 90f, 174f })
            {
                s.SetRate(SyncDivisions.Hz(SyncDivision.Sixteenth, tempo));
                for (int i = 0; i < 2 * Rate; i++) s.Next();
                expectedSteps += 2 * tempo / 60.0 * 4;
            }
            Assert.That(s.Position, Is.EqualTo(expectedSteps).Within(1e-6));
        }

        [Test, Category("P5M4")]
        public void DivisionsAreTheirBeats()
        {
            Assert.That(SyncDivisions.Hz(SyncDivision.Quarter, 120f), Is.EqualTo(2f));
            Assert.That(SyncDivisions.Hz(SyncDivision.OneBar, 120f), Is.EqualTo(0.5f));
            Assert.That(SyncDivisions.Hz(SyncDivision.EighthTriplet, 60f), Is.EqualTo(3f).Within(1e-5f));
            Assert.That(SyncDivisions.Hz(SyncDivision.QuarterDotted, 90f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(Enum.GetValues(typeof(SyncDivision)).Length, Is.EqualTo(SyncDivisions.Count));
        }

        // ------------------------------------------------------------------ the LFO's new shapes

        static float[] RenderLfo(LfoShape shape, float hz, int updates, uint seed = 1)
        {
            var lfo = new Lfo();
            lfo.Init(Rate);
            lfo.shape = shape;
            lfo.Seed(seed);
            lfo.SetRate(hz);
            var output = new float[updates];
            for (int i = 0; i < updates; i++) output[i] = lfo.Next();
            return output;
        }

        [Test, Category("P5M4")]
        public void NewShapesStayInRangeAndKeepTheirRate([Values(LfoShape.RampUp, LfoShape.RampDown, LfoShape.Square)] LfoShape shape)
        {
            float[] v = RenderLfo(shape, 3f, (int)Rate * 20);
            foreach (float x in v) Assert.That(x, Is.InRange(-1f, 1f));
            // Count the cycles by the falling edges of a ramp up or a square, the rising ones of a ramp down.
            int edges = 0;
            for (int i = 1; i < v.Length; i++)
                if (shape == LfoShape.RampDown ? v[i] - v[i - 1] > 1f : v[i - 1] - v[i] > 1f) edges++;
            Assert.That(edges, Is.EqualTo(60).Within(1));
            if (shape != LfoShape.Square) Assert.That(v[0], Is.EqualTo(0f), "starts at 0");
        }

        [Test, Category("P5M4")]
        public void RandomShapesAreSeededAndChangeOncePerCycle([Values(LfoShape.SampleAndHold, LfoShape.SmoothRandom)] LfoShape shape)
        {
            float[] a = RenderLfo(shape, 5f, (int)Rate * 4, 7), b = RenderLfo(shape, 5f, (int)Rate * 4, 7), c = RenderLfo(shape, 5f, (int)Rate * 4, 8);
            Assert.That(a, Is.EqualTo(b), "the same seed, the same values");
            Assert.That(a, Is.Not.EqualTo(c), "another seed, other values");
            foreach (float x in a) Assert.That(x, Is.InRange(-1f, 1f));
            if (shape == LfoShape.SampleAndHold)
            {
                int changes = 0;
                for (int i = 1; i < a.Length; i++) if (a[i] != a[i - 1]) changes++;
                Assert.That(changes, Is.EqualTo(20).Within(1), "one value a cycle");
            }
            else
            {
                double largest = 0;
                for (int i = 1; i < a.Length; i++) largest = Math.Max(largest, Math.Abs(a[i] - a[i - 1]));
                // A half cosine of at most 2 over 300 updates moves by at most 2π/2/300 an update.
                Assert.That(largest, Is.LessThan(Math.PI / 300 * 1.01), "no step");
            }
        }
    }
}
