// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M11: the modal bank and the scrape exciter).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// <see cref="ModalBank"/> and <see cref="ScrapeExciter"/> (phase 4 plan M11), offline, through
    /// their Burst entry points where time or the compiled code matters.
    /// </summary>
    public unsafe class ResonatorPrimitiveTests
    {
        const int Sr = 48000;
        const int Block = 32;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        sealed class Bank : IDisposable
        {
            readonly NativeFloats _memory;
            public readonly ModalBank* bank;
            readonly NativeFloats _self;

            public Bank(int modes, int inputs)
            {
                _memory = new NativeFloats(4 * ModalBank.Float4sFor(modes, inputs));
                _self = new NativeFloats((sizeof(ModalBank) + 3) / 4);
                bank = (ModalBank*)_self.Pointer;
                bank->Init((float4*)_memory.Pointer, modes, inputs, Sr);
            }

            public void Dispose()
            {
                _memory.Dispose();
                _self.Dispose();
            }

            /// <summary>Renders in blocks of <paramref name="block"/>; input is one channel (or null), applied to every input with its weight.</summary>
            public (float[] left, float[] right) Render(float[] input, int frames, int block = 256, Action<int> beforeBlock = null)
            {
                var l = new float[frames];
                var r = new float[frames];
                var scratch = new float[block * bank->Inputs];
                fixed (float* pl = l)
                fixed (float* pr = r)
                fixed (float* ps = scratch)
                {
                    for (int start = 0; start < frames; start += block)
                    {
                        int n = Math.Min(block, frames - start);
                        beforeBlock?.Invoke(start);
                        if (input != null)
                            for (int c = 0; c < bank->Inputs; c++)
                                for (int i = 0; i < n; i++) ps[c * block + i] = input[start + i];
                        ResonatorPrimitivesBurst.ProcessBank(bank, input != null ? ps : null, block, pl + start, pr + start, n);
                    }
                }
                return (l, r);
            }
        }

        static float[] Impulse(int frames)
        {
            var x = new float[frames];
            x[0] = 1f;
            return x;
        }

        static float[] Noise(int frames, uint seed)
        {
            var noise = new WhiteNoise();
            noise.Init(seed);
            var x = new float[frames];
            for (int i = 0; i < frames; i++) x[i] = noise.Next();
            return x;
        }

        static double Rms(float[] x, int start, int count) => SignalAnalysis.Rms(new ReadOnlySpan<float>(x, start, count));

        [Test, Category("P4M11")]
        public void EachModeRingsAtItsFrequencyAndFallsSixtyDecibelsInItsDecayTime()
        {
            var lines = new List<string>();
            foreach (float f in new[] { 55f, 440f, 2000f, 9000f })
            foreach (float t60 in new[] { 0.5f, 3f })
            {
                using var b = new Bank(1, 1);
                b.bank->SetMode(0, f, t60, 1f);
                b.bank->SetWeight(0, 0, 1f);
                int frames = (int)(t60 * Sr) + Sr / 10;
                float[] y = b.Render(Impulse(frames), frames).left;
                double measured = SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(y, 0, Math.Min(frames, Sr / 2)), Sr);
                // Decay rate from the RMS of two windows of whole periods: 0.1 s in, and 0.8 of T60 in.
                int window = (int)Math.Round(Math.Ceiling(0.05 * f) * Sr / f);
                int t1 = Sr / 10, t2 = (int)(0.8 * t60 * Sr);
                double dbPerSecond = 20 * Math.Log10(Rms(y, t1, window) / Rms(y, t2, window)) / ((t2 - t1) / (double)Sr);
                double t60Measured = 60 / dbPerSecond;
                lines.Add(Inv($"{f} Hz, {t60} s: {measured:F3} Hz, T60 {t60Measured:F3} s"));
                Assert.That(measured, Is.EqualTo(f).Within(f * 0.001), $"{f} Hz frequency");
                Assert.That(t60Measured, Is.EqualTo(t60).Within(t60 * 0.05), $"{f} Hz, {t60} s decay");
            }
            Debug.Log("P4M11 modes: " + string.Join("; ", lines));
        }

        [Test, Category("P4M11")]
        public void AnImpulseGivesTheModesGainAsItsPeak()
        {
            using var b = new Bank(3, 1);
            float[] gains = { 0.37f, 1f, 2.5f };
            float[] freqs = { 300f, 1234f, 5000f };
            float[] peaks = new float[3];
            for (int k = 0; k < 3; k++)
            {
                for (int j = 0; j < 3; j++)
                {
                    b.bank->SetMode(j, freqs[j], 1f, gains[j]);
                    b.bank->SetWeight(0, j, j == k ? 1f : 0f);
                }
                b.bank->Reset();
                float[] y = b.Render(Impulse(Sr / 4), Sr / 4).left;
                peaks[k] = SignalAnalysis.Peak(y);
                Assert.That(y[0], Is.EqualTo(gains[k]).Within(1e-6f), $"mode {k}: the first sample is the gain");
                Assert.That(peaks[k], Is.EqualTo(gains[k]).Within(gains[k] * 1e-6f), $"mode {k}: peak");
                Assert.That(b.bank->Peak(k), Is.EqualTo(gains[k]).Within(gains[k] * 1e-6f), $"mode {k}: the bank's peak");
            }
            Debug.Log(Inv($"P4M11 impulse peaks: {string.Join(", ", peaks.Select(p => p.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)))} for gains 0.37, 1, 2.5"));
        }

        static (float f, float t60, float g, float w, float pl, float pr) ModeSpec(System.Random rng, int k) =>
            ((float)(60 * Math.Pow(2, rng.NextDouble() * 8)), (float)(0.1 + rng.NextDouble() * 4), (float)(0.2 + rng.NextDouble()),
             (float)(rng.NextDouble() * 2 - 1), (float)rng.NextDouble(), (float)rng.NextDouble());

        [Test, Category("P4M11")]
        public void ThirtyTwoModesSumToTheThirtyTwoSingleModeRenders()
        {
            var rng = new System.Random(11);
            var specs = Enumerable.Range(0, 32).Select(k => ModeSpec(rng, k)).ToArray();
            int frames = Sr / 2;
            float[] input = Noise(frames, 5);
            float[] sumL = new float[frames], sumR = new float[frames];
            for (int k = 0; k < 32; k++)
            {
                using var single = new Bank(1, 1);
                var s = specs[k];
                single.bank->SetMode(0, s.f, s.t60, s.g);
                single.bank->SetWeight(0, 0, s.w);
                single.bank->SetPan(0, s.pl, s.pr);
                var (l, r) = single.Render(input, frames, 37);
                for (int i = 0; i < frames; i++)
                {
                    sumL[i] += l[i];
                    sumR[i] += r[i];
                }
            }
            using var all = new Bank(32, 1);
            for (int k = 0; k < 32; k++)
            {
                var s = specs[k];
                all.bank->SetMode(k, s.f, s.t60, s.g);
                all.bank->SetWeight(0, k, s.w);
                all.bank->SetPan(k, s.pl, s.pr);
            }
            var (al, ar) = all.Render(input, frames, 37);
            double peak = Math.Max(SignalAnalysis.Peak(sumL), SignalAnalysis.Peak(sumR));
            double worst = 0;
            for (int i = 0; i < frames; i++) worst = Math.Max(worst, Math.Max(Math.Abs(al[i] - sumL[i]), Math.Abs(ar[i] - sumR[i])));
            Debug.Log(Inv($"P4M11 32 modes against 32 single renders: largest difference {worst:E2} on a peak of {peak:F2}"));
            Assert.That(worst, Is.LessThan(1e-5 * peak), "the bank is the sum of its modes, within rounding");
        }

        [Test, Category("P4M11")]
        public void SweepingTheLowestModeTwoOctavesWhileItRingsStaysBounded()
        {
            // The swept mode alone (the others silent), so the peaks measured are its own.
            using var b = new Bank(4, 1);
            float[] freqs = { 110f, 220f, 330f, 440f };
            for (int k = 0; k < 4; k++)
            {
                b.bank->SetMode(k, freqs[k], 3f, k == 0 ? 1f : 0f);
                b.bank->SetWeight(0, k, 1f);
            }
            int frames = Sr / 2;
            float[] input = Impulse(frames);
            // Unswept reference, then the same with the lowest mode swept 110 to 440 Hz over 100 ms from 0.1 s.
            float[] still = b.Render(input, frames, Block).left;
            b.bank->Reset();
            int sweepStart = Sr / 10, sweepFrames = Sr / 10;
            float[] swept = b.Render(input, frames, Block, start =>
            {
                double t = math.saturate((start - sweepStart) / (double)sweepFrames);
                b.bank->SetMode(0, (float)(110 * Math.Pow(4, t)), 3f, 1f);
            }).left;
            // From the first block after the first change, in two windows: during the sweep, and after it.
            int from = sweepStart + 2 * Block, after = sweepStart + sweepFrames;
            float Peak(float[] y, int start, int count) => SignalAnalysis.Peak(new ReadOnlySpan<float>(y, start, count));
            float stillDuring = Peak(still, from, after - from), sweptDuring = Peak(swept, from, after - from);
            float stillAfter = Peak(still, after, frames - after), sweptAfter = Peak(swept, after, frames - after);
            bool finite = swept.All(float.IsFinite);
            double sweptFrequency = SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(swept, after, frames - after), Sr);
            Debug.Log(Inv($"P4M11 sweep, one mode 110 to 440 Hz in 100 ms while ringing: peak during the sweep {sweptDuring:F4} (unswept {stillDuring:F4}), after it {sweptAfter:F4} (unswept {stillAfter:F4}); frequency after {sweptFrequency:F2} Hz"));
            Assert.That(finite, Is.True);
            Assert.That(sweptDuring, Is.LessThanOrEqualTo(2f * stillDuring));
            Assert.That(sweptAfter, Is.LessThanOrEqualTo(2f * stillAfter));
            Assert.That(sweptAfter, Is.EqualTo(stillAfter).Within(0.02f * stillAfter), "the amplitude is the same as unswept: a sweep moves only the phase");
            Assert.That(sweptFrequency, Is.EqualTo(440.0).Within(0.44));
        }

        [Test, Category("P4M11")]
        public void AModeAtOrAboveFortyFivePercentOfTheSampleRateIsSilent()
        {
            int frames = Sr / 10;
            float[] input = Noise(frames, 3);
            input[0] = 1f;
            foreach (float ratio in new[] { 0.45f, 0.46f, 0.6f })
            {
                using var b = new Bank(1, 1);
                b.bank->SetMode(0, ratio * Sr, 1f, 1f);
                b.bank->SetWeight(0, 0, 1f);
                var (l, r) = b.Render(input, frames);
                Assert.That(l.All(v => v == 0f) && r.All(v => v == 0f), Is.True, $"{ratio} of the sample rate sounds");
            }
            using var below = new Bank(1, 1);
            below.bank->SetMode(0, 0.449f * Sr, 1f, 1f);
            below.bank->SetWeight(0, 0, 1f);
            Assert.That(SignalAnalysis.Peak(below.Render(input, frames).left), Is.GreaterThan(0.1f), "just below the limit it rings");
        }

        [Test, Category("P4M11")]
        public void ATailFallingToSilenceDoesNotSlowDown()
        {
            using var b = new Bank(32, 1);
            for (int k = 0; k < 32; k++)
            {
                b.bank->SetMode(k, 100f * (k + 1), 0.3f, 1f);
                b.bank->SetWeight(0, k, 1f);
            }
            const int chunk = 12000, block = 256;
            var l = new float[chunk];
            var r = new float[chunk];
            var x = new float[block];
            var times = new List<double>();
            var watch = new Stopwatch();
            fixed (float* pl = l)
            fixed (float* pr = r)
            fixed (float* px = x)
            {
                for (int c = 0; c < 120; c++) // 30 s: without the flush the states would pass through denormal range
                {
                    watch.Restart();
                    for (int start = 0; start < chunk; start += block)
                    {
                        x[0] = c == 0 && start == 0 ? 1f : 0f;
                        ResonatorPrimitivesBurst.ProcessBank(b.bank, px, block, pl + start, pr + start, block);
                    }
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            double Median(IEnumerable<double> v)
            {
                var s = v.OrderBy(d => d).ToList();
                return s[s.Count / 2];
            }
            double busy = Median(times.Take(4)), tail = Median(times.Skip(100));
            Debug.Log(Inv($"P4M11 bank tail, 32 modes, chunks of 0.25 s: ringing {busy:F3} ms, after 25 s {tail:F3} ms (ratio {tail / busy:F2})"));
            Assert.That(tail, Is.LessThan(1.5 * busy), "a decaying tail slowed the bank down (denormals)");
        }

        // The exciter.

        sealed class Exciter : IDisposable
        {
            readonly NativeFloats _self;
            public readonly ScrapeExciter* exciter;

            public Exciter(uint seed)
            {
                _self = new NativeFloats((sizeof(ScrapeExciter) + 3) / 4);
                exciter = (ScrapeExciter*)_self.Pointer;
                exciter->Init(Sr, seed);
            }

            public void Dispose() => _self.Dispose();

            /// <summary>Blocks of <see cref="Block"/> frames; the targets of each block from <paramref name="targets"/>.</summary>
            public float[] Render(int frames, Func<int, (float speed, float pressure, float roughness)> targets, float[] gainTrace = null)
            {
                var y = new float[frames];
                fixed (float* py = y)
                fixed (float* pg = gainTrace)
                {
                    for (int start = 0, b = 0; start < frames; start += Block, b++)
                    {
                        var (s, p, rough) = targets(b);
                        int n = Math.Min(Block, frames - start);
                        if (gainTrace != null) exciter->Process(py + start, n, s, p, rough, pg + start);
                        else ResonatorPrimitivesBurst.ProcessExciter(exciter, py + start, n, s, p, rough);
                    }
                }
                return y;
            }
        }

        [Test, Category("P4M11")]
        public void TheExciterIsExactlyZeroAtSpeedZero()
        {
            using var e = new Exciter(1);
            float[] still = e.Render(Sr, _ => (0f, 1f, 0.5f));
            Assert.That(still.All(v => v == 0f), Is.True, "still, full pressure");
            // Moving, then still again: from the first block that ends at speed 0, nothing.
            int moving = 100;
            float[] y = e.Render(Sr / 2, b => (b < moving ? 0.6f : 0f, 1f, 1f));
            Assert.That(SignalAnalysis.Peak(new ReadOnlySpan<float>(y, 0, moving * Block)), Is.GreaterThan(0f));
            Assert.That(y.Skip((moving + 1) * Block).All(v => v == 0f), Is.True, "after the speed reached 0");
            float[] light = e.Render(Sr / 4, _ => (0.8f, 0f, 0.5f));
            Assert.That(light.Skip(Block).All(v => v == 0f), Is.True, "pressure 0");
        }

        [Test, Category("P4M11")]
        public void TheExcitersLevelFollowsPressure()
        {
            var lines = new List<string>();
            double reference = 0;
            foreach (float p in new[] { 1f, 0.5f, 0.25f, 0.1f })
            {
                using var e = new Exciter(7);
                float[] y = e.Render(Sr, _ => (0.5f, p, 0.5f));
                double db = 20 * Math.Log10(Rms(y, Sr / 10, Sr - Sr / 10));
                if (p == 1f) reference = db;
                double expected = reference + 20 * Math.Log10(p);
                lines.Add(Inv($"pressure {p}: {db - reference:F2} dB (expected {20 * Math.Log10(p):F2})"));
                Assert.That(db, Is.EqualTo(expected).Within(0.5), $"pressure {p}");
            }
            Debug.Log("P4M11 exciter level: " + string.Join("; ", lines));
        }

        [Test, Category("P4M11")]
        public void TheExcitersCentroidRisesWithSpeed()
        {
            var centroids = new List<double>();
            foreach (float s in new[] { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f })
            {
                using var e = new Exciter(9);
                float[] y = e.Render(Sr, _ => (s, 1f, 0.5f));
                centroids.Add(SignalAnalysis.SpectralCentroid(new ReadOnlySpan<float>(y, Sr / 10, Sr - Sr / 10), Sr));
            }
            Debug.Log("P4M11 exciter centroid at speeds 0.1, 0.3, 0.5, 0.7, 0.9: " + string.Join(", ", centroids.Select(c => Inv($"{c:F0} Hz"))));
            for (int i = 1; i < centroids.Count; i++) Assert.That(centroids[i], Is.GreaterThan(centroids[i - 1]), $"speed step {i}");
        }

        [Test, Category("P4M11")]
        public void TheExcitersGainHasNoStepAtABlockBoundary()
        {
            var rng = new System.Random(4);
            int blocks = 400;
            var targets = Enumerable.Range(0, blocks).Select(_ => ((float)rng.NextDouble(), (float)rng.NextDouble(), 0.5f)).ToArray();
            var gain = new float[blocks * Block];
            using var e = new Exciter(2);
            e.Render(blocks * Block, b => targets[b], gain);
            double worstRatio = 0, worstAtBoundary = 0, worstInside = 0;
            float s0 = 0f, p0 = 0f;
            for (int b = 0; b < blocks; b++)
            {
                var (s1, p1, _) = targets[b];
                // Gain = s p with s and p linear over the block: its change per sample is at most this.
                double bound = (Math.Abs(s1 - s0) * Math.Max(p0, p1) + Math.Abs(p1 - p0) * Math.Max(s0, s1)) / Block + 1e-6;
                for (int i = 0; i < Block; i++)
                {
                    int n = b * Block + i;
                    double change = Math.Abs(gain[n] - (n > 0 ? gain[n - 1] : 0f));
                    worstRatio = Math.Max(worstRatio, change / bound);
                    if (i == 0) worstAtBoundary = Math.Max(worstAtBoundary, change);
                    else worstInside = Math.Max(worstInside, change);
                }
                s0 = s1;
                p0 = p1;
            }
            Debug.Log(Inv($"P4M11 exciter gain, 400 random blocks: largest change per sample {worstAtBoundary:E3} at a boundary, {worstInside:E3} inside; largest against the ramp's bound {worstRatio:F3}"));
            Assert.That(worstRatio, Is.LessThanOrEqualTo(1.0), "a change between samples beyond what the ramp allows");
        }

        [Test, Category("P4M11")]
        public void TheExciterIsTheSameForTheSameSeed()
        {
            Func<int, (float, float, float)> targets = b => (0.5f + 0.4f * MathF.Sin(b * 0.05f), 0.7f, 0.6f);
            using var a = new Exciter(42);
            using var b = new Exciter(42);
            using var c = new Exciter(43);
            float[] ya = a.Render(Sr / 2, targets), yb = b.Render(Sr / 2, targets), yc = c.Render(Sr / 2, targets);
            Assert.That(ya.SequenceEqual(yb), Is.True, "same seed");
            Assert.That(ya.SequenceEqual(yc), Is.False, "another seed");
        }

        /// <summary>Eight held notes of the state variable low-pass, for the cost comparison.</summary>
        static List<SynthEvent> EightSvfNotes()
        {
            var events = new List<SynthEvent>
            {
                SynthEvent.SetParameter(0, P.Osc2Level, 0.7f), SynthEvent.SetParameter(0, P.FilterType, (float)SynthFilterType.SvfLowPass),
                SynthEvent.SetParameter(0, P.Resonance, 0.5f), SynthEvent.SetParameter(0, P.FilterEnvOctaves, 2f),
            };
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            return events;
        }

        static double ContactsMicrosecondsPerBlock(int seconds, int runs)
        {
            const int host = 256;
            int frames = seconds * Sr;
            var l = new float[frames];
            var r = new float[frames];
            var scratch = new float[4 * Block];
            double best = double.MaxValue;
            for (int run = 0; run <= runs; run++)
            {
                using var b = new Bank(32, 4);
                var rng = new System.Random(1);
                for (int k = 0; k < 32; k++)
                {
                    b.bank->SetMode(k, 80f * (k + 1) * (1f + 0.01f * k), 3f, 1f);
                    for (int c = 0; c < 4; c++) b.bank->SetWeight(c, k, (float)rng.NextDouble());
                }
                using var exciters = new NativeFloats(4 * ((sizeof(ScrapeExciter) + 3) / 4));
                var ex = (ScrapeExciter*)exciters.Pointer;
                for (int c = 0; c < 4; c++) ex[c].Init(Sr, (uint)(c + 1));
                var watch = Stopwatch.StartNew();
                fixed (float* pl = l)
                fixed (float* pr = r)
                fixed (float* ps = scratch)
                {
                    for (int start = 0; start < frames; start += host)
                        ResonatorPrimitivesBurst.ProcessContacts(b.bank, ex, ps, pl + start, pr + start, Math.Min(host, frames - start), Block, 0.6f, 0.8f, 0.5f);
                }
                double elapsed = watch.Elapsed.TotalSeconds;
                if (run > 0) best = Math.Min(best, elapsed);
            }
            return best * 1e6 / (frames / (double)host);
        }

        [Test, Category("P4M11"), Category("P4Cost")]
        public void ThirtyTwoModesWithFourContactsCostAgainstEightStateVariableNotes()
        {
            double blockUs = 256 * 1e6 / Sr;
            double modes = double.MaxValue, svf = double.MaxValue;
            for (int round = 0; round < 3; round++)
            {
                modes = Math.Min(modes, ContactsMicrosecondsPerBlock(3, 2));
                svf = Math.Min(svf, BlockCostTests.MicrosecondsPerBlock(EightSvfNotes(), 3, 2));
            }
            Debug.Log(Inv($"P4 cost: 32 modes, 4 scraping contacts: {modes:F1} us per 256-frame block ({100 * modes / blockUs:F2} % of a block); 8 state variable notes: {svf:F1} us ({100 * svf / blockUs:F2} %); ratio {modes / svf:F2}"));
            Assert.That(modes, Is.LessThan(blockUs));
        }
    }
}
