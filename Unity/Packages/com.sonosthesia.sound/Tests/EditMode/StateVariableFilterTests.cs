// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using UnityEngine;

namespace Sonosthesia.Sound.Tests
{
    public class StateVariableFilterTests
    {
        const int SampleRate = 48000;

        static float[] ImpulseResponse(SvfMode mode, float cutoff, float q, int length)
        {
            var svf = new StateVariableFilter();
            svf.Init(SampleRate);
            svf.mode = mode;
            svf.SetCoefficients(cutoff, q);
            var output = new float[length];
            for (int i = 0; i < length; i++) output[i] = svf.Next(i == 0 ? 1f : 0f);
            return output;
        }

        /// <summary>Bilinear transform, prewarped at the cutoff, of 1/(s^2 + s/Q + 1) and its band and high outputs.</summary>
        static double AnalyticDb(SvfMode mode, double cutoff, double q, double f)
        {
            double w = Math.Tan(Math.PI * f / SampleRate) / Math.Tan(Math.PI * cutoff / SampleRate);
            // s = j w; denominator = 1 - w^2 + j w / Q.
            double dr = 1 - w * w, di = w / q;
            double nr = 1, ni = 0;
            if (mode == SvfMode.BandPass) { nr = 0; ni = w; }
            else if (mode == SvfMode.HighPass) { nr = -w * w; ni = 0; }
            double num = nr * nr + ni * ni, den = dr * dr + di * di;
            return 10 * Math.Log10(num / den);
        }

        [Test]
        public void MagnitudeMatchesDiscretisedPrototype(
            [Values(SvfMode.LowPass, SvfMode.BandPass, SvfMode.HighPass)] SvfMode mode,
            [Values(200f, 1000f, 5000f)] float cutoff,
            [Values(0.707f, 5f)] float q)
        {
            float[] ir = ImpulseResponse(mode, cutoff, q, SampleRate);
            double worst = 0;
            foreach (double ratio in new[] { 0.25, 0.5, 1.0, 2.0, 4.0 })
            {
                double f = cutoff * ratio;
                double measured = Spectrum.MagnitudeDb(ir, f, SampleRate);
                double expected = AnalyticDb(mode, cutoff, q, f);
                worst = Math.Max(worst, Math.Abs(measured - expected));
                Assert.That(measured, Is.EqualTo(expected).Within(0.5), $"at {f} Hz");
            }
            TestContext.WriteLine($"worst deviation {worst:E2} dB");
        }

        [Test]
        public void StableUnderAudioRateCutoffSweep([Values(SvfMode.LowPass, SvfMode.BandPass, SvfMode.HighPass)] SvfMode mode,
            [Values(50f, 500f)] float q)
        {
            var svf = new StateVariableFilter();
            svf.Init(SampleRate);
            svf.mode = mode;
            var random = new System.Random(1);
            const int frames = SampleRate * 4;
            const int sweep = SampleRate / 2;
            float peak = 0;
            for (int i = 0; i < frames; i++)
            {
                // Exponential sweep 20 Hz -> 20 kHz -> 20 Hz every half second, coefficients every sample.
                double position = (i % sweep) / (double)sweep;
                double triangle = position < 0.5 ? position * 2 : 2 - position * 2;
                float cutoff = (float)(20 * Math.Pow(1000, triangle));
                svf.SetCoefficients(cutoff, q);
                float input = (float)(random.NextDouble() * 2 - 1);
                float y = svf.Next(input);
                Assert.That(float.IsFinite(y), Is.True, $"non-finite at {i}");
                peak = Math.Max(peak, Math.Abs(y));
            }
            Debug.Log($"M5 SVF sweep {mode} Q={q}: peak |y| = {peak:F2} for full-scale noise");
            Assert.That(peak, Is.LessThan(4 * q + 4));
        }
    }
}
