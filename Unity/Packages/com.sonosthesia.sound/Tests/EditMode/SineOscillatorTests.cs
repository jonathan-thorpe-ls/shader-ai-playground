// SPDX-License-Identifier: MIT

using NUnit.Framework;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Tests
{
    public class SineOscillatorTests
    {
        const int SampleRate = 48000;

        static unsafe float[] Render(float hz, int frames)
        {
            var osc = new SineOscillator();
            osc.Init(SampleRate);
            osc.SetFrequency(hz);
            var output = new float[frames];
            fixed (float* p = output) osc.Process(p, frames);
            return output;
        }

        [TestCase(55f)]
        [TestCase(440f)]
        [TestCase(7040f)]
        public void FrequencyWithinTolerance(float hz)
        {
            float[] signal = Render(hz, SampleRate);
            double measured = SignalAnalysis.EstimateFrequency(signal, SampleRate);
            Assert.That(System.Math.Abs(measured - hz) / hz, Is.LessThan(0.0005),
                $"requested {hz} Hz, measured {measured:F4} Hz");
        }

        [TestCase(55f)]
        [TestCase(440f)]
        [TestCase(7040f)]
        public void MeanNearZero(float hz)
        {
            float[] signal = Render(hz, SampleRate);
            Assert.That(System.Math.Abs(SignalAnalysis.Mean(signal)), Is.LessThan(1e-3));
        }

        [Test]
        public unsafe void PhaseContinuesAcrossUnevenCalls()
        {
            const int frames = SampleRate;
            float[] whole = Render(440f, frames);

            var osc = new SineOscillator();
            osc.Init(SampleRate);
            osc.SetFrequency(440f);
            var pieces = new float[frames];
            int[] lengths = { 1, 7, 37, 256, 1000, 3, 64 };
            int offset = 0, k = 0;
            fixed (float* p = pieces)
            {
                while (offset < frames)
                {
                    int n = System.Math.Min(lengths[k++ % lengths.Length], frames - offset);
                    osc.Process(p + offset, n);
                    offset += n;
                }
            }
            Assert.That(pieces, Is.EqualTo(whole));
        }
    }
}
