// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Tests
{
    public class WhiteNoiseTests
    {
        const int Frames = 480000;

        static unsafe float[] Render(uint seed, int frames = Frames)
        {
            var noise = new WhiteNoise();
            noise.Init(seed);
            var output = new float[frames];
            fixed (float* p = output) noise.Process(p, frames);
            return output;
        }

        [Test]
        public void MeanAndRmsOverTenSeconds([Values(0u, 1u, 12345u)] uint seed)
        {
            float[] signal = Render(seed);
            double expectedRms = 1.0 / Math.Sqrt(3.0);
            Assert.That(Math.Abs(SignalAnalysis.Mean(signal)), Is.LessThan(0.01));
            Assert.That(Math.Abs(SignalAnalysis.Rms(signal) - expectedRms) / expectedRms, Is.LessThan(0.02));
            Assert.That(SignalAnalysis.Peak(signal), Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void SeedsDifferAndRepeat()
        {
            Assert.That(Render(7, 1024), Is.EqualTo(Render(7, 1024)));
            Assert.That(Render(7, 1024), Is.Not.EqualTo(Render(8, 1024)));
            Assert.That(Render(0, 1024), Is.Not.EqualTo(Render(1, 1024)));
        }
    }

    public class OnePoleLowPassTests
    {
        const int SampleRate = 48000;

        static unsafe float[] ImpulseResponse(float cutoff, int frames)
        {
            var filter = new OnePoleLowPass();
            filter.Init(SampleRate);
            filter.SetCutoff(cutoff);
            var ir = new float[frames];
            ir[0] = 1f;
            fixed (float* p = ir) filter.Process(p, frames);
            return ir;
        }

        [Test]
        public void MinusThreeDecibelsAtCutoff([Values(100f, 1000f, 10000f)] float cutoff)
        {
            float[] ir = ImpulseResponse(cutoff, SampleRate);
            double dc = Spectrum.MagnitudeDb(ir, 0, SampleRate);
            double target = dc - 10 * Math.Log10(2);
            double low = 1, high = SampleRate * 0.49;
            for (int i = 0; i < 60; i++)
            {
                double mid = 0.5 * (low + high);
                if (Spectrum.MagnitudeDb(ir, mid, SampleRate) > target) low = mid; else high = mid;
            }
            double measured = 0.5 * (low + high);
            Assert.That(Math.Abs(dc), Is.LessThan(0.01), "DC gain");
            Assert.That(Math.Abs(measured - cutoff) / cutoff, Is.LessThan(0.01), $"-3 dB at {measured:F2} Hz");
        }
    }
}
