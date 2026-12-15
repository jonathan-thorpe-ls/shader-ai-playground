// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using UnityEngine;

namespace Sonosthesia.Sound.Tests
{
    public class LadderFilterTests
    {
        const int SampleRate = 48000;

        static LadderFilter Create(float cutoff, float feedback)
        {
            var ladder = new LadderFilter();
            ladder.Init(SampleRate);
            ladder.SetCoefficients(cutoff, feedback);
            return ladder;
        }

        [Test]
        public void MinusThreeDbPointAtLowResonance([Values(200f, 1000f, 5000f)] float cutoff)
        {
            // Small amplitude keeps the tanh stages linear.
            const float amplitude = 1e-4f;
            var ladder = Create(cutoff, 0f);
            var ir = new float[SampleRate];
            for (int i = 0; i < ir.Length; i++) ir[i] = ladder.Next(i == 0 ? amplitude : 0f) / amplitude;

            double dc = Spectrum.MagnitudeDb(ir, 0, SampleRate);
            double lo = 1, hi = cutoff;
            for (int i = 0; i < 60; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Spectrum.MagnitudeDb(ir, mid, SampleRate) - dc > -3.0103) lo = mid; else hi = mid;
            }
            double measured = 0.5 * (lo + hi);
            // Four poles at the cutoff: |H| = (1 + w^2)^-2, -3 dB at w = sqrt(2^(1/4) - 1), mapped through the prewarped bilinear transform.
            double ratio = Math.Sqrt(Math.Pow(2, 0.25) - 1);
            double expected = SampleRate / Math.PI * Math.Atan(ratio * Math.Tan(Math.PI * cutoff / SampleRate));
            Debug.Log($"M5 ladder -3 dB, cutoff {cutoff} Hz, k=0: measured {measured:F2} Hz, expected {expected:F2} Hz (analog {ratio * cutoff:F2} Hz)");
            Assert.That(Math.Abs(measured - expected) / expected, Is.LessThan(0.05));
        }

        [Test]
        public void SelfOscillatesAtCutoff([Values(200f, 1000f, 5000f)] float cutoff)
        {
            var ladder = Create(cutoff, LadderFilter.MaxFeedback);
            var output = new float[SampleRate * 2];
            for (int i = 0; i < output.Length; i++) output[i] = ladder.Next(i == 0 ? 0.1f : 0f);
            var tail = new ReadOnlySpan<float>(output, SampleRate, SampleRate);
            double measured = SignalAnalysis.EstimateFrequency(tail, SampleRate);
            Debug.Log($"M5 ladder self-oscillation, cutoff {cutoff} Hz, k={LadderFilter.MaxFeedback}: {measured:F2} Hz " +
                      $"({(measured / cutoff - 1) * 100:F2} %), peak {SignalAnalysis.Peak(tail):F3}");
            Assert.That(Math.Abs(measured - cutoff) / cutoff, Is.LessThan(0.03));
        }

        [Test]
        public void BoundedForFullScaleInput([Values(100f, 1000f, 10000f)] float cutoff)
        {
            var ladder = Create(cutoff, LadderFilter.MaxFeedback);
            var random = new System.Random(2);
            float peak = 0;
            for (int i = 0; i < SampleRate * 2; i++)
            {
                // A full-scale 110 Hz square for the first second, full-scale noise for the second.
                float input = i < SampleRate ? ((i / 218) % 2 == 0 ? 1f : -1f) : (float)(random.NextDouble() * 2 - 1);
                float y = ladder.Next(input);
                Assert.That(float.IsFinite(y), Is.True);
                peak = Math.Max(peak, Math.Abs(y));
            }
            Debug.Log($"M5 ladder full-scale input, cutoff {cutoff} Hz, k={LadderFilter.MaxFeedback}: peak |y| = {peak:F3}");
            Assert.That(peak, Is.LessThan(1.5f));
        }

        [Test]
        public void TanhMatchesTheLibrary()
        {
            double worst = 0, worstRelative = 0;
            for (int i = -240000; i <= 240000; i++)
            {
                float x = i * 5e-5f;
                double exact = Math.Tanh(x);
                double error = Math.Abs(LadderFilter.Tanh(x) - exact);
                worst = Math.Max(worst, error);
                if (exact != 0) worstRelative = Math.Max(worstRelative, error / Math.Abs(exact));
            }
            Debug.Log($"M9 ladder tanh over [-12, 12]: largest error {worst:E2}, relative {worstRelative:E2}");
            Assert.That(worst, Is.LessThan(3e-7));
            Assert.That(worstRelative, Is.LessThan(5e-7));
        }
    }
}
