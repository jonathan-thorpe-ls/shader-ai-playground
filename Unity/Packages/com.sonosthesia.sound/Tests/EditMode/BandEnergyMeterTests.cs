// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M7).

using System;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary><see cref="BandEnergyMeter"/> against the analytic response of its filters (phase 4 plan §5.4, M7).</summary>
    public unsafe class BandEnergyMeterTests
    {
        const int Sr = 48000;

        /// <summary>|H|² of the band-pass scaled by 1 / Q, discretised by the prewarped bilinear transform: (w/Q)² / ((1 − w²)² + (w/Q)²).</summary>
        static double AnalyticGain(double centre, double f, double sampleRate)
        {
            double w = Math.Tan(Math.PI * f / sampleRate) / Math.Tan(Math.PI * centre / sampleRate);
            double a = w / BandEnergyMeter.Q;
            return a * a / ((1 - w * w) * (1 - w * w) + a * a);
        }

        /// <summary>The meter's eight readings over <paramref name="measure"/> samples of <paramref name="signal"/>, after <paramref name="settle"/> samples it does not count.</summary>
        static float[] Read(Func<int, float> signal, int settle, int measure, float sampleRate = Sr)
        {
            var meter = new BandEnergyMeter();
            meter.Init(sampleRate);
            var means = new float[BandEnergyMeter.Bands];
            var buffer = new float[256];
            fixed (float* b = buffer)
            fixed (float* m = means)
            {
                int i = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    int end = i + (pass == 0 ? settle : measure);
                    while (i < end)
                    {
                        int n = Math.Min(buffer.Length, end - i);
                        for (int k = 0; k < n; k++) b[k] = signal(i + k);
                        meter.Process(b, n);
                        i += n;
                    }
                    meter.Take(m);
                }
            }
            return means;
        }

        static double Db(double x) => 10 * Math.Log10(Math.Max(x, 1e-30));

        [Test, Category("P4M7")]
        public void SinesReadTheAnalyticResponse([Values(0, 1, 2, 3, 4, 5, 6, 7)] int band, [Values(-0.5, 0.0, 0.5)] double octaves)
        {
            const double amplitude = 0.5;
            double f = BandEnergyMeter.Centre(band) * Math.Pow(2, octaves);
            // One second after half a second: whole cycles of the lowest band to within a few per cent of one.
            float[] means = Read(i => (float)(amplitude * Math.Sin(2 * Math.PI * f * i / Sr)), Sr / 2, Sr);
            for (int b = 0; b < BandEnergyMeter.Bands; b++)
            {
                double expected = amplitude * amplitude / 2 * AnalyticGain(BandEnergyMeter.Centre(b), f, Sr);
                if (Db(expected) < Db(amplitude * amplitude / 2) - 40) continue;
                Assert.That(Db(means[b]) - Db(expected), Is.EqualTo(0).Within(1.0),
                    FormattableString.Invariant($"band {b} ({BandEnergyMeter.Centre(b)} Hz) for {f:F1} Hz: {Db(means[b]):F2} dB against {Db(expected):F2}"));
            }
        }

        [Test, Category("P4M7")]
        public void WhiteNoiseRisesThreeDecibelsAnOctave()
        {
            var noise = new WhiteNoise();
            noise.Init(7);
            float[] means = Read(_ => 0.5f * noise.Next(), Sr / 2, 8 * Sr);
            var steps = new double[BandEnergyMeter.Bands - 1];
            for (int b = 1; b < BandEnergyMeter.Bands; b++) steps[b - 1] = Db(means[b]) - Db(means[b - 1]);
            Debug.Log("P4 M7 white noise, dB per octave: " + string.Join(", ", Array.ConvertAll(steps, s => s.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))));
            foreach (double s in steps) Assert.That(s, Is.EqualTo(3.01).Within(1.5));
        }

        [Test, Category("P4M7")]
        public void SilenceReadsZero()
        {
            float[] means = Read(_ => 0f, 1000, 10000);
            Assert.That(means, Is.All.EqualTo(0f));
        }

        [Test, Category("P4M7")]
        public void ABandAbovePointFourFiveOfTheRateReadsZero()
        {
            var meter = new BandEnergyMeter();
            meter.Init(16000f);
            Assert.That(meter.ActiveBands, Is.EqualTo(7), "8 kHz is above 7.2 kHz");
            var noise = new WhiteNoise();
            noise.Init(3);
            float[] means = Read(_ => noise.Next(), 1000, 16000, 16000f);
            Assert.That(means[7], Is.EqualTo(0f));
            Assert.That(means[6], Is.GreaterThan(0f));
        }

        [Test, Category("P4M7")]
        public void TakeClearsTheSums()
        {
            var meter = new BandEnergyMeter();
            meter.Init(Sr);
            var buffer = new float[256];
            for (int i = 0; i < buffer.Length; i++) buffer[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / Sr);
            var means = new float[BandEnergyMeter.Bands];
            fixed (float* b = buffer)
            fixed (float* m = means)
            {
                meter.Process(b, buffer.Length);
                meter.Take(m);
                Assert.That(means[4], Is.GreaterThan(0f));
                meter.Take(m);
                Assert.That(means, Is.All.EqualTo(0f), "no sample since");
            }
        }

        /// <summary>The meter's cost per 256-frame block at 48 kHz, through Burst as the host runs it (target: under 1 % of a block, 53 µs).</summary>
        [Test, Category("P4M7"), Category("P4Cost")]
        public void CostPerBlock()
        {
            const int blocks = 4000;
            var meter = new BandEnergyMeter();
            meter.Init(Sr);
            var buffer = new float[256];
            var noise = new WhiteNoise();
            noise.Init(1);
            for (int i = 0; i < buffer.Length; i++) buffer[i] = noise.Next();
            double best = double.MaxValue;
            fixed (float* b = buffer)
            {
                for (int run = 0; run < 5; run++)
                {
                    var watch = Stopwatch.StartNew();
                    for (int k = 0; k < blocks; k++) BandEnergyMeterBurst.Process(&meter, b, buffer.Length);
                    watch.Stop();
                    best = Math.Min(best, watch.Elapsed.TotalMilliseconds * 1000.0 / blocks);
                }
            }
            double share = best / (256.0 / Sr * 1e6) * 100;
            Debug.Log(FormattableString.Invariant($"P4 cost: band meter {best:F2} us per 256-frame block ({share:F3} % of a block)"));
            Assert.That(share, Is.LessThan(1.0));
        }
    }
}
