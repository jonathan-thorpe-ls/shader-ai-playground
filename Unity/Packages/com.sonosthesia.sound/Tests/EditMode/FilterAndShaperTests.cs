// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections.LowLevel.Unsafe;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The comb, the drive filter, the shapers, the EQ sections and the noise colour (phase 5 plan §5.5, M5).</summary>
    public unsafe class FilterAndShaperTests
    {
        const int Sr = 48000;
        const int Block = SubtractiveSynth.ControlBlockFrames;

        static string F(double x, string format = "F2") => x.ToString(format, CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ comb

        sealed class Comb : IDisposable
        {
            public CombFilter filter;
            readonly float* _buffer;

            public Comb()
            {
                _buffer = (float*)UnsafeUtility.Malloc(CombFilter.BufferLength * sizeof(float), 16, Unity.Collections.Allocator.Persistent);
                filter.Init(_buffer, Sr);
            }

            public float[] Run(float[] input, float hz, float feedback, float dampHz)
            {
                var y = (float[])input.Clone();
                fixed (float* p = y) fixed (CombFilter* c = &filter)
                    WavetablePrimitivesBurst.ProcessComb(c, p, y.Length, Block, hz, feedback, dampHz);
                return y;
            }

            public void Dispose() => UnsafeUtility.Free(_buffer, Unity.Collections.Allocator.Persistent);
        }

        static float[] Impulse(int n)
        {
            var x = new float[n];
            x[0] = 1f;
            return x;
        }

        static double MagnitudeAt(float[] h, double hz) => Spectrum.MagnitudeDb(h, hz, Sr);

        /// <summary>The peak of a response between two frequencies, by golden section on its magnitude.</summary>
        static double PeakBetween(float[] h, double low, double high)
        {
            const double phi = 0.6180339887498949;
            double a = low, b = high;
            double c = b - phi * (b - a), d = a + phi * (b - a);
            double fc = MagnitudeAt(h, c), fd = MagnitudeAt(h, d);
            for (int i = 0; i < 40; i++)
            {
                if (fc > fd) { b = d; d = c; fd = fc; c = b - phi * (b - a); fc = MagnitudeAt(h, c); }
                else { a = c; c = d; fc = fd; d = a + phi * (b - a); fd = MagnitudeAt(h, d); }
            }
            return 0.5 * (a + b);
        }

        static double Cents(double hz, double target) => 1200 * Math.Log(hz / target, 2);

        /// <summary>The first peaks at multiples of the tuned frequency (plan §5.5: within a cent at 440 Hz).</summary>
        [Test] // Phase 5, M5
        public void TheCombPeaksAtItsFrequency([Values(20000f, 5000f, 1500f)] float dampHz)
        {
            const double hz = 440;
            using var comb = new Comb();
            float[] h = comb.Run(Impulse(1 << 16), (float)hz, 0.9f, dampHz);
            var parts = new List<string>();
            double first = 0;
            for (int k = 1; k <= 4; k++)
            {
                double peak = PeakBetween(h, hz * (k - 0.4), hz * (k + 0.4));
                double cents = Cents(peak, k * hz);
                if (k == 1) first = cents;
                parts.Add(string.Format(CultureInfo.InvariantCulture, "peak {0} {1:F3} cents", k, cents));
            }
            Debug.Log($"P5M5 comb at 440 Hz, feedback 0.9, damping {F(dampHz, "F0")} Hz: " + string.Join(", ", parts));
            Assert.That(Math.Abs(first), Is.LessThan(1.0), "the first peak within a cent");
        }

        /// <summary>Sixty seconds of white noise at the largest feedback, both signs, at 440 Hz and at the lowest frequency (plan §5.5).</summary>
        [Test] // Phase 5, M5
        public void TheCombIsStableAtFullFeedback([Values(440f, CombFilter.MinHz)] float hz, [Values(1f, -1f)] float feedback)
        {
            using var comb = new Comb();
            var noise = new WhiteNoise();
            noise.Init(7);
            var x = new float[Sr];
            double peak = 0, sumSq = 0;
            long count = 0;
            for (int second = 0; second < 60; second++)
            {
                for (int i = 0; i < x.Length; i++) x[i] = noise.Next();
                float[] y = comb.Run(x, hz, feedback, 20000f);
                for (int i = 0; i < y.Length; i++)
                {
                    Assert.That(float.IsFinite(y[i]), $"sample {count} is not finite");
                    peak = Math.Max(peak, Math.Abs(y[i]));
                    if (second >= 50) { sumSq += (double)y[i] * y[i]; count++; }
                }
            }
            double rms = Math.Sqrt(sumSq / count);
            Debug.Log($"P5M5 comb stability, {F(hz)} Hz, feedback {F(feedback * CombFilter.MaxFeedback)}, 60 s of white noise: peak {F(peak)}, RMS over the last 10 s {F(rms, "F3")} (the input's {F(1 / Math.Sqrt(3), "F3")})");
            // The loop gain is at most 0.98: the power gain of white noise is about 1 / (1 - 0.98^2) = 25.
            Assert.That(rms, Is.LessThan(10 / Math.Sqrt(3)));
        }

        /// <summary>A tuning that moves within a block glides: no step in the output larger than the input's.</summary>
        [Test] // Phase 5, M5
        public void TheCombDelayRampsWithinTheBlock()
        {
            using var comb = new Comb();
            var x = new float[Sr / 2];
            for (int i = 0; i < x.Length; i++) x[i] = (float)Math.Sin(2 * Math.PI * 110 * i / Sr);
            var y = new float[x.Length];
            fixed (float* px = x) fixed (float* py = y) fixed (CombFilter* c = &comb.filter)
            {
                for (int start = 0; start < x.Length; start += Block)
                {
                    float hz = 200f + 400f * start / x.Length; // a sweep, block by block
                    c->SetBlock(hz, 0.5f, 8000f);
                    for (int i = 0; i < Block; i++) py[start + i] = c->Next(px[start + i], (i + 1) / (float)Block);
                }
            }
            double largest = 0;
            for (int i = 1; i < y.Length; i++) largest = Math.Max(largest, Math.Abs(y[i] - y[i - 1]));
            Debug.Log($"P5M5 comb sweep 200 to 600 Hz over 0.5 s of a 110 Hz sine: largest sample-to-sample step {F(largest, "F4")}");
            // A 110 Hz sine changes by at most 2 pi 110 / 48000 = 0.0144 a sample; the comb's gain is at most 2.
            Assert.That(largest, Is.LessThan(0.06));
        }

        // ------------------------------------------------------------------ drive filter

        /// <summary>At a small level the drive filter is the linear state variable filter (its magnitude is then the analytic one).</summary>
        [Test] // Phase 5, M5
        public void TheDriveFilterIsTheSvfAtSmallLevels([Values(SvfMode.LowPass, SvfMode.BandPass, SvfMode.HighPass)] SvfMode mode)
        {
            var drive = new DriveFilter { mode = mode };
            drive.Init(Sr);
            drive.SetCoefficients(1000f, 4f);
            var svf = new StateVariableFilter { mode = mode };
            svf.Init(Sr);
            svf.SetCoefficients(1000f, 4f);
            var noise = new WhiteNoise();
            noise.Init(3);
            double worst = 0, peak = 0;
            for (int i = 0; i < Sr; i++)
            {
                float x = 1e-3f * noise.Next();
                float a = drive.Next(x), b = svf.Next(x);
                worst = Math.Max(worst, Math.Abs(a - b));
                peak = Math.Max(peak, Math.Abs(b));
            }
            Debug.Log($"P5M5 drive filter against the SVF, {mode}, 1 kHz, Q 4, noise at 1e-3: largest difference {(worst == 0 ? "none" : F(20 * Math.Log10(worst / peak), "F1") + " dB")} relative to the peak");
            Assert.That(worst / peak, Is.LessThan(1e-3));
        }

        /// <summary>The SVF's own magnitude at the cutoff: the low-pass's gain there is Q (Simper's response).</summary>
        [Test] // Phase 5, M5
        public void TheDriveFilterMagnitudeAtItsCutoffIsQ([Values(0.7071f, 2f, 8f)] float q)
        {
            var drive = new DriveFilter { mode = SvfMode.LowPass };
            drive.Init(Sr);
            drive.SetCoefficients(2000f, q);
            var h = new float[1 << 14];
            for (int i = 0; i < h.Length; i++) h[i] = drive.Next(i == 0 ? 1e-4f : 0f) * 1e4f;
            double db = MagnitudeAt(h, 2000);
            double expected = 20 * Math.Log10(q);
            Debug.Log($"P5M5 drive filter low-pass at its cutoff (2 kHz), Q {F(q)}: {F(db, "F3")} dB, analytic {F(expected, "F3")} dB");
            Assert.That(db, Is.EqualTo(expected).Within(0.05));
        }

        /// <summary>Bounded and finite at every corner of cutoff, resonance and drive, with a full-scale input (plan §5.5).</summary>
        [Test] // Phase 5, M5
        public void TheDriveFilterIsBoundedAtEveryCorner()
        {
            float[] cutoffs = { 1f, 20f, 1000f, 23520f };
            float[] qs = { StateVariableFilter.MinQ, 0.7071f, 50f, 1000f };
            float[] drives = { 1f, DriveFilter.MaxDrive };
            double largest = 0;
            string at = "";
            foreach (SvfMode mode in new[] { SvfMode.LowPass, SvfMode.BandPass, SvfMode.HighPass })
            foreach (float cutoff in cutoffs)
            foreach (float q in qs)
            foreach (float d in drives)
            foreach (int input in new[] { 0, 1, 2 })
            {
                var f = new DriveFilter { mode = mode };
                f.Init(Sr);
                f.SetCoefficients(cutoff, q);
                f.SetDrive(d);
                var noise = new WhiteNoise();
                noise.Init(11);
                for (int i = 0; i < Sr / 2; i++)
                {
                    // Full-scale noise, a full-scale square at 50 Hz, a full-scale sine at the cutoff.
                    float x = input == 0 ? noise.Next()
                        : input == 1 ? ((i / 480) % 2 == 0 ? 1f : -1f)
                        : (float)Math.Sin(2 * Math.PI * Math.Min(cutoff, 20000) * i / Sr);
                    float y = f.Next(x);
                    Assert.That(float.IsFinite(y), $"{mode} {cutoff} Hz Q {q} drive {d} input {input}: sample {i} not finite");
                    if (Math.Abs(y) > largest)
                    {
                        largest = Math.Abs(y);
                        at = $"{mode}, {cutoff} Hz, Q {q}, drive {d}, input {input}";
                    }
                }
            }
            Debug.Log($"P5M5 drive filter at its corners: largest output {F(largest)} ({at})");
            Assert.That(largest, Is.LessThan(8));
        }

        // ------------------------------------------------------------------ shapers

        static float[] ShapedSine(ShaperMode mode, bool plain, double hz, int sampleRate, int frames, float drive, bool twice = false)
        {
            var shaper = new Shaper { mode = mode, plain = plain };
            shaper.Reset();
            var y = new float[frames];
            for (int i = 0; i < frames; i++) y[i] = (float)Math.Sin(2 * Math.PI * hz * i / sampleRate);
            fixed (float* p = y)
            {
                if (twice) WavetablePrimitivesBurst.ProcessShaperTwice(&shaper, p, frames, drive, 1f);
                else WavetablePrimitivesBurst.ProcessShaper(&shaper, p, frames, drive, 1f, 16f);
            }
            return y;
        }

        /// <summary>
        /// The shapers' aliasing by the oversampled measure (§5.1), with and without anti-aliasing,
        /// against the plain shaper at 192 kHz: reported, with the starting target of 20 dB better
        /// than no anti-aliasing at drive 8 (plan §5.5). The sine is at 1031 Hz rather than 1 kHz:
        /// 48 kHz is a multiple of 1 kHz, so every alias of a 1 kHz sine lands on a harmonic and none
        /// can be seen. Where the plain form does not alias (the folder at drive 8 has harmonics to
        /// about 14 kHz only), there is nothing to gain and nothing is held.
        /// </summary>
        [Test] // Phase 5, M5
        public void TheShapersAliasLessThanTheirPlainForms([Values(ShaperMode.Drive, ShaperMode.Fold)] ShaperMode mode)
        {
            const double hz = 1031;
            const int start = 4096;
            const double nothing = -150;
            int end = start + Spectrum.AliasingFftSize;
            var parts = new List<string>();
            foreach (float drive in new[] { 2f, 8f, 16f, 32f })
            {
                float[] reference = ShapedSine(mode, true, hz, 4 * Sr, OversampledAliasing.ReferenceFrames(end), drive);
                var plain = OversampledAliasing.Measure(ShapedSine(mode, true, hz, Sr, end, drive), reference, start, hz);
                var smooth = OversampledAliasing.Measure(ShapedSine(mode, false, hz, Sr, end, drive), reference, start, hz);
                if (plain.upTo20kDb <= nothing)
                {
                    parts.Add($"drive {F(drive, "F0")}: no aliasing in the plain form; anti-aliased {smooth}");
                    continue;
                }
                double below = plain.below10kDb - smooth.below10kDb, upTo = plain.upTo20kDb - smooth.upTo20kDb;
                parts.Add($"drive {F(drive, "F0")}: plain {plain}; anti-aliased {smooth}; gained {F(below, "F1")} dB below 10 kHz, {F(upTo, "F1")} dB up to 20 kHz");
                if (drive == 8f && upTo < 20)
                    Debug.LogWarning($"P5M5 {mode} at drive 8 gained {F(below, "F1")} dB below 10 kHz and {F(upTo, "F1")} dB up to 20 kHz, short of the starting target of 20 dB (reported, not held)");
                Assert.That(upTo, Is.GreaterThan(0), $"drive {drive}: anti-aliasing must help");
                if (plain.below10kDb > nothing) Assert.That(below, Is.GreaterThan(0), $"drive {drive}: anti-aliasing must help below 10 kHz");
            }
            Debug.Log($"P5M5 shaper aliasing, {mode}, a {F(hz, "F0")} Hz sine at full scale: " + string.Join(" | ", parts));
        }

        /// <summary>
        /// At twice the rate (<see cref="Shaper.NextTwice"/>) the shapers alias at least 20 dB less below
        /// 10 kHz than at the plain rate, or less than -100 dB (plan of phase 7, §7.5).
        /// </summary>
        [Test] // Phase 7, M6
        public void TheShapersAtTwiceTheRateAliasMuchLess([Values(ShaperMode.Drive, ShaperMode.Fold)] ShaperMode mode)
        {
            const double hz = 1031;
            const int start = 4096;
            int end = start + Spectrum.AliasingFftSize;
            var parts = new List<string>();
            foreach (float drive in new[] { 2f, 8f, 16f, 32f })
            {
                float[] reference = ShapedSine(mode, true, hz, 4 * Sr, OversampledAliasing.ReferenceFrames(end), drive);
                var once = OversampledAliasing.Measure(ShapedSine(mode, false, hz, Sr, end, drive), reference, start, hz);
                var twice = OversampledAliasing.Measure(ShapedSine(mode, false, hz, Sr, end, drive, true), reference, start, hz);
                parts.Add($"drive {F(drive, "F0")}: {once}; at twice the rate {twice}");
                Assert.That(twice.below10kDb, Is.LessThan(Math.Max(once.below10kDb - 20, -100)), $"drive {drive}");
            }
            Debug.Log($"P7M6 shaper aliasing, {mode}, a {F(hz, "F0")} Hz sine at full scale: " + string.Join(" | ", parts));
        }

        /// <summary>At twice the rate a slow sine still follows the curve, silence stays silent, and a share of 0 is the input about two samples late, at its level to 15 kHz.</summary>
        [Test] // Phase 7, M6
        public void AtTwiceTheRateTheCurveAndTheDryPartHold([Values(ShaperMode.Drive, ShaperMode.Fold)] ShaperMode mode)
        {
            var shaper = new Shaper { mode = mode };
            shaper.Reset();
            for (int i = 0; i < 64; i++) Assert.That(Math.Abs(shaper.NextTwice(0f, 8f, 1f)), Is.LessThan(1e-6), "silence, from the first sample");
            double peak = 0;
            for (int i = 0; i < 9600; i++)
            {
                float y = shaper.NextTwice((float)Math.Sin(2 * Math.PI * 50 * i / Sr), 0.8f, 1f);
                if (i > 4800) peak = Math.Max(peak, Math.Abs(y));
            }
            // The drive is held at 1 or more.
            Assert.That(peak, Is.EqualTo(mode == ShaperMode.Drive ? Math.Tanh(1) : 1).Within(1e-3));
            foreach (double hz in new[] { 100.0, 5000.0, 15000.0 })
            {
                shaper.Reset();
                double input = 0, output = 0;
                for (int i = 0; i < 9600; i++)
                {
                    float x = (float)Math.Sin(2 * Math.PI * hz * i / Sr), y = shaper.NextTwice(x, 8f, 0f);
                    if (i < 4800) continue;
                    input += x * x;
                    output += y * y;
                }
                Assert.That(10 * Math.Log10(output / input), Is.EqualTo(0).Within(0.05), $"the dry part at {hz} Hz");
            }
        }

        /// <summary>Drive is tanh and Fold the sine folder, at their antiderivative form's half-sample delay.</summary>
        [Test] // Phase 5, M5
        public void TheShapersFollowTheirCurves([Values(ShaperMode.Drive, ShaperMode.Fold)] ShaperMode mode)
        {
            var shaper = new Shaper { mode = mode };
            shaper.Reset();
            double worst = 0;
            float previous = 0f;
            for (int i = 0; i < 4000; i++)
            {
                float x = (float)Math.Sin(2 * Math.PI * 50 * i / Sr);
                float y = shaper.Next(x, 3f);
                double mid = 3.0 * 0.5 * (x + previous);
                double expected = mode == ShaperMode.Drive ? Math.Tanh(mid) : Math.Sin(0.5 * Math.PI * mid);
                if (i > 0) worst = Math.Max(worst, Math.Abs(y - expected));
                previous = x;
            }
            Debug.Log($"P5M5 {mode} at drive 3 against its curve at the half-sample midpoint, 50 Hz: largest difference {F(worst, "E2")}");
            Assert.That(worst, Is.LessThan(2e-3));
        }

        /// <summary>Crush rounds to its bit depth and holds for its share of samples.</summary>
        [Test] // Phase 5, M5
        public void CrushHoldsAndRounds()
        {
            var shaper = new Shaper { mode = ShaperMode.Crush };
            shaper.Reset();
            var values = new HashSet<float>();
            int changes = 0;
            float last = float.NaN;
            for (int i = 0; i < 4800; i++)
            {
                float y = shaper.Next((float)Math.Sin(2 * Math.PI * 100 * i / Sr), 1f, 0.25f, 3f);
                values.Add(y);
                if (y != last) changes++;
                last = y;
            }
            Debug.Log($"P5M5 crush, 3 bits, a quarter of the samples: {values.Count} levels, {changes} changes in 4800 samples");
            Assert.That(values.Count, Is.LessThanOrEqualTo(9), "3 bits: -4/4 to 4/4");
            Assert.That(changes, Is.LessThanOrEqualTo(4800 / 4 + 1));
        }

        // ------------------------------------------------------------------ biquad

        static float[] BiquadImpulse(BiquadMode mode, float hz, float gainDb, float q = 0.70710678f)
        {
            var b = new Biquad();
            b.Set(mode, Sr, hz, gainDb, q);
            var h = new float[1 << 17];
            for (int i = 0; i < h.Length; i++) h[i] = b.Next(i == 0 ? 1f : 0f);
            return h;
        }

        /// <summary>
        /// The EQ sections against their analog prototypes: a peak has its gain at its frequency and
        /// none at DC; a shelf has its gain on its side, none on the other, and half its gain in dB at
        /// its frequency (the cookbook's shelves are symmetric in dB about it).
        /// </summary>
        [Test] // Phase 5, M5
        public void TheEqSectionsMeetTheirPrototypes([Values(-12f, 6f)] float gainDb, [Values(30f, 1000f, 10000f)] float hz)
        {
            float[] peak = BiquadImpulse(BiquadMode.Peak, hz, gainDb, 2f);
            float[] low = BiquadImpulse(BiquadMode.LowShelf, hz, gainDb);
            float[] high = BiquadImpulse(BiquadMode.HighShelf, hz, gainDb);
            double peakAt = MagnitudeAt(peak, hz), peakDc = MagnitudeAt(peak, 0);
            double lowDc = MagnitudeAt(low, 0), lowAt = MagnitudeAt(low, hz), lowTop = MagnitudeAt(low, Sr / 2.0);
            double highDc = MagnitudeAt(high, 0), highAt = MagnitudeAt(high, hz), highTop = MagnitudeAt(high, Sr / 2.0);
            Debug.Log($"P5M5 EQ {F(gainDb, "F0")} dB at {F(hz, "F0")} Hz: peak {F(peakAt, "F3")} at f, {F(peakDc, "F3")} at DC; low shelf {F(lowDc, "F3")} at DC, {F(lowAt, "F3")} at f, {F(lowTop, "F3")} at Nyquist; high shelf {F(highDc, "F3")} at DC, {F(highAt, "F3")} at f, {F(highTop, "F3")} at Nyquist");
            // At 30 Hz the poles sit within 0.004 of 1 and the coefficients are floats: the DC gain moves
            // by up to 0.06 dB (measured 2026-12-18), well under what can be heard.
            double tolerance = hz < 100 ? 0.1 : 0.05;
            Assert.That(peakAt, Is.EqualTo(gainDb).Within(0.01));
            Assert.That(peakDc, Is.EqualTo(0).Within(tolerance));
            Assert.That(lowDc, Is.EqualTo(gainDb).Within(tolerance));
            Assert.That(lowAt, Is.EqualTo(gainDb / 2).Within(tolerance));
            Assert.That(highTop, Is.EqualTo(gainDb).Within(tolerance));
            Assert.That(highAt, Is.EqualTo(gainDb / 2).Within(tolerance));
            if (hz <= 1000)
            {
                Assert.That(lowTop, Is.EqualTo(0).Within(tolerance));
                Assert.That(highDc, Is.EqualTo(0).Within(tolerance));
            }
        }

        // ------------------------------------------------------------------ noise colour

        /// <summary>The tilt keeps the level at its ends and moves the centroid from dark to bright.</summary>
        [Test] // Phase 5, M5
        public void TheNoiseColourTiltsAndKeepsItsLevel()
        {
            const int n = 1 << 17;
            var parts = new List<string>();
            double previousCentroid = 0, whiteRms = 0;
            var rmsAt = new Dictionary<float, double>();
            foreach (float colour in new[] { -1f, -0.5f, 0f, 0.5f, 1f })
            {
                var noise = new NoiseColour();
                noise.Init(Sr, 5);
                var y = new float[n];
                fixed (float* p = y)
                    WavetablePrimitivesBurst.ProcessNoiseColour(&noise, p, n, colour);
                double sumSq = 0;
                for (int i = 0; i < n; i++) sumSq += (double)y[i] * y[i];
                double rms = Math.Sqrt(sumSq / n);
                double[] m = Spectrum.Magnitudes(y, n);
                double num = 0, den = 0;
                for (int b = 1; b < m.Length; b++)
                {
                    double power = m[b] * m[b];
                    num += power * b * Sr / (double)n;
                    den += power;
                }
                double centroid = num / den;
                rmsAt[colour] = rms;
                if (colour == 0f) whiteRms = rms;
                parts.Add($"colour {F(colour, "F1")}: centroid {F(centroid, "F0")} Hz, RMS {F(rms, "F3")}");
                Assert.That(centroid, Is.GreaterThan(previousCentroid), "the centroid rises with the colour");
                previousCentroid = centroid;
            }
            Debug.Log("P5M5 noise colour: " + string.Join(", ", parts));
            Assert.That(20 * Math.Log10(rmsAt[-1f] / whiteRms), Is.EqualTo(0).Within(0.5));
            Assert.That(20 * Math.Log10(rmsAt[1f] / whiteRms), Is.EqualTo(0).Within(0.5));
        }

        // ------------------------------------------------------------------ denormals and cost

        static bool Subnormal(float y) => y != 0f && Math.Abs(y) < float.Epsilon * (1 << 23);

        /// <summary>
        /// No denormal slow-down on a decaying tail (plan §5.5): after a burst, twenty seconds of
        /// silence through each filter give no subnormal sample, and the last second costs no more than
        /// twice the first.
        /// </summary>
        [Test] // Phase 5, M5
        public void DecayingTailsStayOutOfDenormalRange()
        {
            const int frames = 20 * Sr;
            var x = new float[frames];
            var noise = new WhiteNoise();
            noise.Init(9);
            for (int i = 0; i < 4800; i++) x[i] = noise.Next();
            var parts = new List<string>();

            void Check(string name, float[] y, double firstMs, double lastMs)
            {
                int subnormal = 0;
                foreach (float v in y) if (Subnormal(v)) subnormal++;
                parts.Add($"{name}: {subnormal} subnormal samples, last second {F(lastMs, "F3")} ms against the first {F(firstMs, "F3")} ms");
                Assert.That(subnormal, Is.Zero, name);
                Assert.That(lastMs, Is.LessThan(2 * firstMs + 0.2), name);
            }

            (double first, double last) Time(Action<int, int> run)
            {
                var sw = Stopwatch.StartNew();
                run(0, Sr);
                double first = sw.Elapsed.TotalMilliseconds;
                run(Sr, frames - 2 * Sr);
                sw.Restart();
                run(frames - Sr, Sr);
                return (first, sw.Elapsed.TotalMilliseconds);
            }

            using (var comb = new Comb())
            {
                var y = (float[])x.Clone();
                var (a, b) = Time((s, n) =>
                {
                    fixed (float* p = y) fixed (CombFilter* c = &comb.filter)
                        WavetablePrimitivesBurst.ProcessComb(c, p + s, n, Block, 200f, 0.9f, 3000f);
                });
                Check("comb", y, a, b);
            }
            {
                var f = new DriveFilter[1];
                f[0].mode = SvfMode.LowPass;
                f[0].Init(Sr);
                f[0].SetCoefficients(500f, 2f);
                var y = (float[])x.Clone();
                var (a, b) = Time((s, n) =>
                {
                    fixed (float* p = y) fixed (DriveFilter* pf = f)
                        WavetablePrimitivesBurst.ProcessDriveFilter(pf, p + s, n);
                });
                Check("drive filter", y, a, b);
            }
            {
                var q = new Biquad[1];
                q[0].Set(BiquadMode.Peak, Sr, 100f, 12f, 8f);
                var y = (float[])x.Clone();
                var (a, b) = Time((s, n) =>
                {
                    fixed (float* p = y) fixed (Biquad* pq = q)
                        WavetablePrimitivesBurst.ProcessBiquad(pq, p + s, n);
                });
                Check("peak", y, a, b);
            }
            Debug.Log("P5M5 decaying tails, 0.1 s of noise then 19.9 s of silence: " + string.Join("; ", parts));
        }

        static double Best(Action run, int frames)
        {
            run();
            double best = double.MaxValue;
            for (int r = 0; r < 7; r++)
            {
                var sw = Stopwatch.StartNew();
                run();
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds * 1e6 / frames);
            }
            return best;
        }

        /// <summary>Nanoseconds a sample of each primitive through Burst (plan §5.5).</summary>
        [Test] // Phase 5, M5
        public void CostPerSampleThroughBurst()
        {
            const int frames = 1 << 16;
            var x = new float[frames];
            var noise = new WhiteNoise();
            noise.Init(1);
            for (int i = 0; i < frames; i++) x[i] = 0.5f * noise.Next();
            var y = new float[frames];
            var parts = new List<string>();
            using var comb = new Comb();
            var drive = new DriveFilter[1];
            drive[0].mode = SvfMode.LowPass;
            drive[0].Init(Sr);
            drive[0].SetCoefficients(800f, 4f);
            drive[0].SetDrive(6f);
            // Drive, Drive plain, Fold, Crush, then Drive and Fold at twice the rate.
            var shapers = new Shaper[6];
            shapers[0].mode = ShaperMode.Drive;
            shapers[1].mode = ShaperMode.Drive;
            shapers[1].plain = true;
            shapers[2].mode = ShaperMode.Fold;
            shapers[3].mode = ShaperMode.Crush;
            shapers[4].mode = ShaperMode.Drive;
            shapers[5].mode = ShaperMode.Fold;
            for (int i = 0; i < shapers.Length; i++) shapers[i].Reset();
            var eq = new Biquad[1];
            eq[0].Set(BiquadMode.Peak, Sr, 1000f, 6f, 1f);
            var colour = new NoiseColour[1];
            colour[0].Init(Sr, 3);
            fixed (float* px = x) fixed (float* py = y)
            fixed (DriveFilter* pd = drive) fixed (Shaper* ps = shapers) fixed (Biquad* pq = eq) fixed (NoiseColour* pn = colour)
            fixed (CombFilter* pc = &comb.filter)
            {
                float* src = px, dst = py;
                DriveFilter* d = pd;
                Shaper* sh = ps;
                Biquad* q = pq;
                NoiseColour* nc = pn;
                CombFilter* c = pc;
                void Copy() => UnsafeUtility.MemCpy(dst, src, frames * sizeof(float));
                parts.Add("comb " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessComb(c, dst, frames, Block, 220f, 0.8f, 6000f); }, frames)));
                parts.Add("drive filter " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessDriveFilter(d, dst, frames); }, frames)));
                parts.Add("Drive " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaper(sh, dst, frames, 8f, 1f, 16f); }, frames)));
                parts.Add("Drive plain " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaper(sh + 1, dst, frames, 8f, 1f, 16f); }, frames)));
                parts.Add("Fold " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaper(sh + 2, dst, frames, 8f, 1f, 16f); }, frames)));
                parts.Add("Drive at twice the rate " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaperTwice(sh + 4, dst, frames, 8f, 1f); }, frames)));
                parts.Add("Fold at twice the rate " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaperTwice(sh + 5, dst, frames, 8f, 1f); }, frames)));
                parts.Add("Crush " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessShaper(sh + 3, dst, frames, 1f, 0.3f, 6f); }, frames)));
                parts.Add("EQ section " + F(Best(() => { Copy(); WavetablePrimitivesBurst.ProcessBiquad(q, dst, frames); }, frames)));
                parts.Add("noise colour " + F(Best(() => WavetablePrimitivesBurst.ProcessNoiseColour(nc, dst, frames, -0.4f), frames)));
                double copy = Best(Copy, frames);
                parts.Add("(the copy alone " + F(copy) + ")");
            }
            Debug.Log("P5M5 cost, ns a sample through Burst, copy of the input included, best of 7 runs of 65 536 samples: " + string.Join(", ", parts));
        }
    }
}
