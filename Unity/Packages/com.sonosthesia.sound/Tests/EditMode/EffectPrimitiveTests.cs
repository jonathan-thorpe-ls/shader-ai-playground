// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Native memory for a primitive under test, freed on dispose.</summary>
    public sealed unsafe class NativeFloats : IDisposable
    {
        public float* Pointer { get; private set; }

        public NativeFloats(int count)
        {
            Pointer = (float*)UnsafeUtility.Malloc(sizeof(float) * (long)Math.Max(1, count), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(Pointer, sizeof(float) * (long)Math.Max(1, count));
        }

        public void Dispose()
        {
            if (Pointer != null) UnsafeUtility.Free(Pointer, Allocator.Persistent);
            Pointer = null;
        }
    }

    /// <summary>The delay line, chorus, delay and reverb primitives (phase 2 plan M10).</summary>
    public unsafe class EffectPrimitiveTests
    {
        const float Sr = 48000f;

        /// <summary>
        /// Signed first moment over a window: where an interpolated impulse sits. Signed, because
        /// the interpolator's response has negative side lobes; it reproduces straight lines, so
        /// its signed moment is exactly the fractional delay.
        /// </summary>
        static double Centroid(float[] x, int from, int to)
        {
            double sum = 0, moment = 0;
            for (int i = from; i < to; i++)
            {
                sum += x[i];
                moment += (double)x[i] * i;
            }
            return sum != 0 ? moment / sum : double.NaN;
        }

        /// <summary>Phase of a signal at one frequency (single-bin DFT over whole cycles).</summary>
        static double PhaseAt(float[] x, int from, int count, double hz)
        {
            double w = 2 * Math.PI * hz / Sr, re = 0, im = 0;
            for (int n = 0; n < count; n++)
            {
                re += x[from + n] * Math.Cos(w * (from + n));
                im -= x[from + n] * Math.Sin(w * (from + n));
            }
            return Math.Atan2(im, re);
        }

        [Test]
        public void DelayWholeTimeMovesAnImpulseToTheSample()
        {
            int length = StereoDelay.LineLength(Sr);
            using var l = new NativeFloats(length);
            using var r = new NativeFloats(length);
            var delay = new StereoDelay();
            delay.Init(l.Pointer, r.Pointer, Sr);
            foreach (int d in new[] { 2, 480, 12000, 96000 })
            {
                delay.Clear();
                var wet = new float[d + 10];
                for (int n = 0; n < wet.Length; n++)
                {
                    delay.Next(n == 0 ? 1f : 0f, 0f, d, 0f, out wet[n], out _);
                }
                for (int n = 0; n < wet.Length; n++)
                    Assert.That(wet[n], Is.EqualTo(n == d ? 1f : 0f).Within(1e-12), $"delay {d}, frame {n} (the line carries a 1e-18 anti-denormal offset)");
            }
        }

        [Test]
        public void DelayFractionalTimeIsExactByPhaseAndCentroid()
        {
            int length = StereoDelay.LineLength(Sr);
            using var l = new NativeFloats(length);
            using var r = new NativeFloats(length);
            var delay = new StereoDelay();
            delay.Init(l.Pointer, r.Pointer, Sr);
            foreach (float d in new[] { 1000.37f, 2400.5f, 333.91f })
            {
                // Phase of a 300 Hz sine: 2 s, the second half measured (a whole number of cycles).
                delay.Clear();
                const double hz = 300;
                int frames = (int)(2 * Sr);
                var input = new float[frames];
                var wet = new float[frames];
                for (int n = 0; n < frames; n++)
                {
                    input[n] = (float)Math.Sin(2 * Math.PI * hz * n / Sr);
                    delay.Next(input[n], 0f, d, 0f, out wet[n], out _);
                }
                int from = frames / 2, count = (int)(Sr / hz * 150);
                double shift = PhaseAt(input, from, count, hz) - PhaseAt(wet, from, count, hz);
                double samples = shift / (2 * Math.PI) * Sr / hz;
                double period = Sr / hz;
                samples -= Math.Round((samples - d) / period) * period;
                Assert.That(samples, Is.EqualTo(d).Within(0.01), $"delay {d}: {samples:F4} by phase");

                delay.Clear();
                var impulse = new float[(int)d + 10];
                for (int n = 0; n < impulse.Length; n++) delay.Next(n == 0 ? 1f : 0f, 0f, d, 0f, out impulse[n], out _);
                Assert.That(Centroid(impulse, 0, impulse.Length), Is.EqualTo(d).Within(0.01), $"delay {d}: centroid");
            }
        }

        [Test]
        public void DelayFeedbackSetsTheDecayRatio([Values(0.3f, 0.7f, 0.95f)] float feedback)
        {
            int length = StereoDelay.LineLength(Sr);
            using var l = new NativeFloats(length);
            using var r = new NativeFloats(length);
            var delay = new StereoDelay();
            delay.Init(l.Pointer, r.Pointer, Sr);
            const int d = 4800;
            var wet = new float[6 * d];
            for (int n = 0; n < wet.Length; n++) delay.Next(n == 0 ? 1f : 0f, 0f, d, feedback, out wet[n], out _);
            double previous = 0;
            for (int echo = 1; echo < 6; echo++)
            {
                double sum = 0;
                for (int i = echo * d - 10; i < (echo + 1) * d - 10 && i < wet.Length; i++) sum += wet[i];
                if (echo > 1) Assert.That(sum / previous, Is.EqualTo(feedback).Within(1e-3), $"echo {echo}");
                previous = sum;
            }
        }

        [Test]
        public void ChorusSweepsItsDelayByDepthAtRate([Values(0.25f, 1f)] float depth, [Values(0.5f, 2f)] float rate)
        {
            int length = StereoChorus.LineLength(Sr);
            using var l = new NativeFloats(length);
            using var r = new NativeFloats(length);
            var chorus = new StereoChorus();
            chorus.Init(l.Pointer, r.Pointer, Sr);
            chorus.depth = depth;
            chorus.SetRate(rate);
            const int spacing = 1200;
            int frames = (int)(Sr * 2.5f);
            var left = new float[frames];
            var right = new float[frames];
            for (int n = 0; n < frames; n++)
            {
                float x = n % spacing == 0 ? 1f : 0f;
                chorus.Next(x, x, out left[n], out right[n]);
            }
            double lo = double.MaxValue, hi = double.MinValue, worst = 0;
            for (int k = 0; k + 1 < frames / spacing; k++)
            {
                int start = k * spacing;
                for (int channel = 0; channel < 2; channel++)
                {
                    double arrival = Centroid(channel == 0 ? left : right, start, start + spacing);
                    double measured = arrival - start;
                    float phase = (float)(arrival * rate / Sr % 1.0);
                    double expected = chorus.DelayAt(phase, channel);
                    worst = Math.Max(worst, Math.Abs(measured - expected));
                    if (channel == 0)
                    {
                        lo = Math.Min(lo, measured);
                        hi = Math.Max(hi, measured);
                    }
                }
            }
            double centre = StereoChorus.BaseDelaySeconds * Sr, sweep = StereoChorus.MaxSweepSeconds * depth * Sr;
            Debug.Log($"M10 chorus depth {depth} rate {rate}: delay {lo:F2} to {hi:F2} samples (expected {centre - sweep:F2} to {centre + sweep:F2}), worst error {worst:F3}");
            Assert.That(worst, Is.LessThan(0.5), "measured delay against the sine (left) and cosine (right) of the LFO");
            Assert.That(lo, Is.EqualTo(centre - sweep).Within(0.02 * sweep + 1));
            Assert.That(hi, Is.EqualTo(centre + sweep).Within(0.02 * sweep + 1));
        }

        /// <summary>T60 from the Schroeder backward-integrated energy decay, over -5 to -35 dB.</summary>
        public static double DecayTime(float[] ir, double sampleRate)
        {
            var edc = new double[ir.Length];
            double acc = 0;
            for (int i = ir.Length - 1; i >= 0; i--)
            {
                acc += (double)ir[i] * ir[i];
                edc[i] = acc;
            }
            double total = edc[0];
            int t5 = -1, t35 = -1;
            for (int i = 0; i < ir.Length; i++)
            {
                double db = 10 * Math.Log10(edc[i] / total);
                if (t5 < 0 && db <= -5) t5 = i;
                if (t35 < 0 && db <= -35) { t35 = i; break; }
            }
            return t5 < 0 || t35 < 0 ? double.NaN : 2.0 * (t35 - t5) / sampleRate;
        }

        static float[] ReverbImpulse(float decay, float damping, double seconds)
        {
            using var memory = new NativeFloats(FdnReverb.RequiredFloats(Sr));
            var reverb = new FdnReverb();
            reverb.Init(memory.Pointer, Sr);
            reverb.SetDecay(decay);
            reverb.SetDamping(damping);
            var ir = new float[(int)(seconds * Sr)];
            for (int n = 0; n < ir.Length; n++) reverb.Next(n == 0 ? 1f : 0f, out ir[n], out _);
            return ir;
        }

        [Test]
        public void ReverbDecayTimeIsWithinFifteenPercentOfTheSetting([Values(0.8f, 4f)] float decay)
        {
            float[] ir = ReverbImpulse(decay, 0f, decay * 1.5);
            double t60 = DecayTime(ir, Sr);
            Debug.Log($"M10 reverb decay {decay} s: measured T60 {t60:F3} s ({(t60 / decay - 1) * 100:F1} %)");
            Assert.That(t60, Is.EqualTo(decay).Within(0.15 * decay));
        }

        [Test]
        public void ReverbIsBoundedAtItsLargestSettingsWithFullScaleInput()
        {
            using var memory = new NativeFloats(FdnReverb.RequiredFloats(Sr));
            var reverb = new FdnReverb();
            reverb.Init(memory.Pointer, Sr);
            reverb.SetDecay(10f);
            reverb.SetDamping(0f);
            float peak = 0f;
            bool finite = true;
            for (int n = 0; n < (int)(20 * Sr); n++)
            {
                float x = n < 10 * Sr ? (n / 24 % 2 == 0 ? 1f : -1f) : 0f;   // full-scale 1 kHz square for 10 s, then silence
                reverb.Next(x, out float a, out float b);
                finite &= !float.IsNaN(a) && !float.IsInfinity(a) && !float.IsNaN(b) && !float.IsInfinity(b);
                peak = Math.Max(peak, Math.Max(Math.Abs(a), Math.Abs(b)));
            }
            Debug.Log($"M10 reverb, 10 s of full-scale 1 kHz square at decay 10 s: peak {peak:F3}");
            Assert.That(finite, Is.True);
            Assert.That(peak, Is.LessThan(8f));
        }

        [Test]
        public void ReverbTailDoesNotSlowDownAsItDecays()
        {
            using var memory = new NativeFloats(FdnReverb.RequiredFloats(Sr));
            var reverb = new FdnReverb();
            reverb.Init(memory.Pointer, Sr);
            reverb.SetDecay(0.3f);
            reverb.SetDamping(0.5f);
            const int chunk = 12000;
            var times = new List<double>();
            var watch = new Stopwatch();
            float sink = 0f;
            for (int c = 0; c < 120; c++)   // 30 s: the state would pass through denormal range without the guard
            {
                watch.Restart();
                for (int i = 0; i < chunk; i++)
                {
                    reverb.Next(c == 0 && i == 0 ? 1f : 0f, out float a, out float b);
                    sink += a + b;
                }
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            var sorted = new List<double>(times);
            sorted.Sort();
            double median = sorted[sorted.Count / 2];
            double slowest = sorted[sorted.Count - 1];
            int slow = times.FindAll(t => t > 3 * median).Count;
            Debug.Log($"M10 reverb tail, 120 chunks of 0.25 s: median {median:F3} ms, slowest {slowest:F3} ms, {slow} chunks over 3 x median (sink {sink})");
            Assert.That(slow, Is.LessThanOrEqualTo(2), "a decaying tail slowed processing (denormals)");
        }

        [Test]
        public void PanLawIsBalanceWithUnityAtTheCentre()
        {
            SubtractiveVoice.PanGains(0f, out float l, out float r);
            Assert.That((l, r), Is.EqualTo((1f, 1f)));
            SubtractiveVoice.PanGains(-1f, out l, out r);
            Assert.That((l, r), Is.EqualTo((1f, 0f)));
            SubtractiveVoice.PanGains(1f, out l, out r);
            Assert.That((l, r), Is.EqualTo((0f, 1f)));
            SubtractiveVoice.PanGains(0.5f, out l, out r);
            Assert.That((l, r), Is.EqualTo((0.5f, 1f)));
            SubtractiveVoice.PanGains(-0.25f, out l, out r);
            Assert.That((l, r), Is.EqualTo((1f, 0.75f)));
            SubtractiveVoice.PanGains(3f, out l, out r);
            Assert.That((l, r), Is.EqualTo((0f, 1f)), "clamped");
        }
    }
}
