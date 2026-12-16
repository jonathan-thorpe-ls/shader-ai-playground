// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.5, M10).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The output limiter (phase 3 plan §5.5, M10). Offline, through the Burst-compiled renderer.</summary>
    public unsafe class LimiterTests
    {
        const int Sr = 48000;
        static readonly float Ceiling = (float)Math.Pow(10, PeakLimiter.DefaultCeilingDb / 20.0);

        static string Inv(FormattableString s) => FormattableString.Invariant(s);
        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>
        /// The plan's worst case: eight saw notes at full velocity, open filter, delay feedback 95 %
        /// at mix 1, reverb 10 s at mix 1, master gain 0 dB. The notes are held 4 s, then released.
        /// </summary>
        public static List<SynthEvent> WorstCase()
        {
            var events = new List<SynthEvent>
            {
                Set(P.MasterGainDb, 0f), Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f), Set(P.AmpRelease, 0.2f),
                Set(P.CutoffHz, 20000f), Set(P.FilterSustain, 1f), Set(P.Osc1Shape, 0f), Set(P.Osc1Level, 1f),
                Set(P.Osc2Shape, 0f), Set(P.Osc2Level, 1f),
                Set(P.DelayOn, 1f), Set(P.DelayTimeSeconds, 0.25f), Set(P.DelayFeedback, 0.95f), Set(P.DelayMix, 1f),
                Set(P.ReverbOn, 1f), Set(P.ReverbDecaySeconds, 10f), Set(P.ReverbDamping, 0f), Set(P.ReverbMix, 1f),
            };
            for (int k = 0; k < 8; k++)
            {
                events.Add(SynthEvent.NoteOn(0, k + 1, 36 + 5 * k, 1f));
                events.Add(SynthEvent.NoteOff(4 * Sr, k + 1));
            }
            return events;
        }

        /// <summary>Peak, the time spent over a level, and the longest run over it, both channels.</summary>
        static (float peak, double secondsOver, double longestOver) Over(float[] l, float[] r, float level)
        {
            float peak = 0f;
            long over = 0, run = 0, longest = 0;
            for (int i = 0; i < l.Length; i++)
            {
                float a = Math.Max(Math.Abs(l[i]), Math.Abs(r[i]));
                peak = Math.Max(peak, a);
                if (a > level)
                {
                    over++;
                    run++;
                    longest = Math.Max(longest, run);
                }
                else run = 0;
            }
            return (peak, over / (double)Sr, longest / (double)Sr);
        }

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (BitConverter.SingleToInt32Bits(a[i]) != BitConverter.SingleToInt32Bits(b[i])) return i;
            return -1;
        }

        [Test, Category("M10")]
        public void TheWorstCaseWithoutTheLimiterIsMeasured()
        {
            var (l, r) = OfflineRenderer.RenderStereo(WorstCase(), 10 * Sr);
            var (peak, secondsOver, longest) = Over(l, r, 1f);
            Debug.Log(Inv($"M10 worst case, no limiter: peak {peak:F2} ({20 * Math.Log10(peak):F1} dBFS), {secondsOver:F2} s of 10 over 0 dBFS, longest run {longest * 1000:F0} ms"));
            Assert.That(peak, Is.GreaterThan(1f), "the worst case was meant to go over full scale");
        }

        [Test, Category("M10")]
        public void TheWorstCaseStaysUnderTheCeiling()
        {
            var (l, r) = OfflineRenderer.RenderStereo(WorstCase(), 10 * Sr, limiter: true);
            var (peak, secondsOver, _) = Over(l, r, Ceiling * (1f + 1e-6f));
            Debug.Log(Inv($"M10 worst case, limiter: peak {peak:F6} against a ceiling of {Ceiling:F6}; {secondsOver * Sr:F0} samples over"));
            Assert.That(peak, Is.LessThanOrEqualTo(Ceiling * (1f + 1e-6f)));
        }

        [Test, Category("M10")]
        public void AFullScaleSquareStaysUnderTheCeiling()
        {
            var events = new List<SynthEvent>
            {
                Set(P.MasterGainDb, 0f), Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f), Set(P.AmpRelease, 0f),
                Set(P.CutoffHz, 20000f), Set(P.FilterSustain, 1f), Set(P.Osc1Shape, 1f), Set(P.PulseWidth, 0.5f), Set(P.Osc1Level, 1f),
                Set(P.Osc2Shape, 1f), Set(P.Osc2Level, 1f),
                SynthEvent.NoteOn(0, 1, 45, 1f), SynthEvent.NoteOff(Sr, 1),
            };
            var (rawL, rawR) = OfflineRenderer.RenderStereo(events, 2 * Sr);
            var (l, r) = OfflineRenderer.RenderStereo(events, 2 * Sr, limiter: true);
            float rawPeak = Over(rawL, rawR, 1f).peak;
            float peak = Over(l, r, Ceiling).peak;
            Debug.Log(Inv($"M10 full-scale square: peak {rawPeak:F3} without the limiter, {peak:F6} with it"));
            Assert.That(rawPeak, Is.GreaterThan(Ceiling));
            Assert.That(peak, Is.LessThanOrEqualTo(Ceiling * (1f + 1e-6f)));
        }

        /// <summary>
        /// Under the ceiling the gain stays exactly 1: the phase 1 sequence, 30 dB down (at full gain it
        /// peaks at 4.8), is bit-identical with and without the limiter.
        /// </summary>
        [Test, Category("M10")]
        public void UnderTheCeilingTheOutputIsBitIdentical()
        {
            List<SynthEvent> Quiet()
            {
                // The sequence sets the master gain to -6 dB at frame 200000: every master gain goes 30 dB down.
                var events = SubtractiveSynthTests.Sequence();
                for (int i = 0; i < events.Count; i++)
                    if (events[i].kind == SynthEventKind.SetParameter && events[i].parameter == (int)P.MasterGainDb)
                        events[i] = Set(P.MasterGainDb, events[i].value0 - 30f, events[i].time);
                events.Insert(0, Set(P.MasterGainDb, -42f));
                return events;
            }
            var (refL, refR) = OfflineRenderer.RenderStereo(Quiet(), 5 * Sr);
            var (l, r) = OfflineRenderer.RenderStereo(Quiet(), 5 * Sr, limiter: true);
            Debug.Log(Inv($"M10 transparency: the quiet sequence peaks at {Over(refL, refR, Ceiling).peak:F3}"));
            Assert.That(Over(refL, refR, Ceiling).peak, Is.LessThanOrEqualTo(Ceiling), "the sequence must stay under the ceiling for this test");
            Assert.That(FirstDifference(refL, l), Is.EqualTo(-1));
            Assert.That(FirstDifference(refR, r), Is.EqualTo(-1));
        }

        /// <summary>The release: after a burst the gain recovers with a 100 ms time constant.</summary>
        [Test, Category("M10")]
        public void TheReleaseTakesItsTime()
        {
            var limiter = new PeakLimiter();
            limiter.Init(Sr);
            int burst = Sr / 20, tail = 2 * Sr;
            float hit = 2f * Ceiling;
            for (int i = 0; i < burst; i++)
            {
                float l = (i & 1) == 0 ? hit : -hit, r = l;
                limiter.Next(ref l, ref r);
            }
            float lowest = limiter.Gain;
            int toHalfway = -1, toOne = -1;
            // Distance to 1 at the end of the burst is 1 - 0.5 = 0.5; 1/e of it remains after one time constant.
            float target = 1f - (1f - lowest) / (float)Math.E;
            for (int i = 0; i < tail; i++)
            {
                float l = 0.1f, r = 0.1f;
                limiter.Next(ref l, ref r);
                if (toHalfway < 0 && limiter.Gain >= target) toHalfway = i + 1;
                if (toOne < 0 && limiter.Gain == 1f) toOne = i + 1;
            }
            double timeConstantMs = toHalfway * 1000.0 / Sr, toOneMs = toOne * 1000.0 / Sr;
            Debug.Log(Inv($"M10 release: gain {lowest:F3} after a burst at +6 dB over the ceiling; 1 - 1/e of the way back in {timeConstantMs:F1} ms; exactly 1 after {toOneMs:F0} ms"));
            Assert.That(lowest, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(timeConstantMs, Is.EqualTo(100.0).Within(1.0));
            Assert.That(toOne, Is.GreaterThan(0), "the gain never came back to exactly 1");
        }

        /// <summary>The limiter works per frame, so the host's block size does not change the output.</summary>
        [Test, Category("M10")]
        public void TheLimitedOutputDoesNotDependOnHostBlockSize()
        {
            var (refL, refR) = OfflineRenderer.RenderStereo(WorstCase(), 3 * Sr, 256, limiter: true);
            foreach (int block in new[] { 64, 37, 1024 })
            {
                var (l, r) = OfflineRenderer.RenderStereo(WorstCase(), 3 * Sr, block, limiter: true);
                Assert.That(FirstDifference(refL, l), Is.EqualTo(-1), $"left, block {block}");
                Assert.That(FirstDifference(refR, r), Is.EqualTo(-1), $"right, block {block}");
            }
        }

        /// <summary>The cost of the limiter, on the speed test's case (eight ladder voices, every effect).</summary>
        [Test, Category("M10")]
        public void TheLimiterCostIsMeasured()
        {
            var events = WorstCase();
            events.Add(Set(P.FilterType, 3f));
            const int seconds = 10;
            double Best(bool limiter)
            {
                OfflineRenderer.RenderStereo(events, Sr, limiter: limiter);
                double best = double.MaxValue;
                for (int run = 0; run < 3; run++)
                {
                    var watch = Stopwatch.StartNew();
                    OfflineRenderer.RenderStereo(events, seconds * Sr, limiter: limiter);
                    best = Math.Min(best, watch.Elapsed.TotalSeconds);
                }
                return seconds / best;
            }
            double without = Best(false), with = Best(true);
            Debug.Log(Inv($"M10 speed, worst case with the ladder: {without:F1} x real time without the limiter, {with:F1} x with it ({100 * (without / with - 1):F1} % more time)"));
            // A sanity bound: the figure is the result; one comparison measured 3.7 % and another 13.4 % in the same session.
            Assert.That(with, Is.GreaterThan(0.75 * without));
        }
    }
}
