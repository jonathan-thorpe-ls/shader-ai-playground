// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9): the levels and the loop of a
// sample, and what the two sources that read one do. What every source passes is in SourceTests.

using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    public unsafe class SampleTests
    {
        const int Sr = SampleTestBank.Rate;

        static float[] Render(SampleTestBank bank, ModuleType type, double hz, int frames, params (int cell, float value)[] cells)
        {
            var y = new float[frames];
            var c = Enumerable.Range(0, ModuleContext.CellCount).Select(k => ModuleCatalogue.Cell(type, k).defaultValue).ToArray();
            foreach (var (cell, value) in cells) c[cell] = value;
            using var state = new NativeFloats(ModuleCatalogue.SourceStateBytes(type) / sizeof(float) + 4);
            using var lines = new NativeFloats((int)ModuleCatalogue.SourceLineFloats(type, Sr) + 4);
            ModuleCatalogue.InitSource(type, state.Pointer, lines.Pointer, Sr);
            fixed (float* output = y)
            fixed (float* a = c)
                ModulePrimitivesBurst.RunSource((int)type, state.Pointer, a, a, Sr, (float)hz, (float)hz, null, 0, bank.Slots, bank.Count, null, 0f, 0f, output, frames, 64, 1);
            return y;
        }

        static float[] Sine(double hz, int frames, double phase = 0) => Enumerable.Range(0, frames).Select(i => (float)Math.Sin(2 * Math.PI * (hz * i / Sr + phase))).ToArray();

        [Test]
        public void EachLevelIsTheSoundAtHalfTheRate()
        {
            // 300 Hz is in every level; 9 kHz only in the first two (the second's top is 12 kHz).
            SampleData s = SampleBuilder.Build(Sine(300, Sr).Zip(Sine(9000, Sr), (a, b) => 0.5f * (a + b)).ToArray(), Sr, 261.6f);
            using var bank = new SampleTestBank(s);
            for (int level = 0; level < SampleDescriptor.LevelCount; level++)
            {
                float* x = bank.Slots[0].Level(level);
                int step = 1 << level;
                double worst = 0;
                for (int i = 4000 / step; i < 40000 / step; i++)
                {
                    double t = (double)i * step / Sr, want = 0.5 * Math.Sin(2 * Math.PI * 300 * t) + (level <= 1 ? 0.5 * Math.Sin(2 * Math.PI * 9000 * t) : 0);
                    worst = Math.Max(worst, Math.Abs(x[i] - want));
                }
                Debug.Log(Inv($"P8M9 level {level}: worst error {Db(worst):F0} dB"));
                Assert.That(Db(worst), Is.LessThan(-60), "level " + level);
            }
        }

        [Test]
        public void ASampleIsInTuneWithTheNote([Values(0.25, 1.0, 1.5, 3.0, 11.0)] double ratio)
        {
            using var bank = SampleTestBank.Usual();
            double hz = ratio * SampleTestBank.RootHz;
            float[] y = Render(bank, ModuleType.Sample, hz, Sr + 4800);
            double level = ToneCheck.Amplitude(y, hz, 4800), left = ToneCheck.Without(y, hz, 4800);
            Debug.Log(Inv($"P8M9 a sine sampled at {SampleTestBank.RootHz:F1} Hz and played at {hz:F1}: level {Db(level):F2} dB, everything else {Db(left):F0} dB"));
            Assert.That(Db(level), Is.EqualTo(0).Within(0.1));
            Assert.That(Db(left), Is.LessThan(-60));
        }

        [Test]
        public void AKeyFollowOfZeroPlaysTheRecordingAsItIs()
        {
            using var bank = SampleTestBank.Usual();
            float[] y = Render(bank, ModuleType.Sample, 900, Sr, (1, 0f));
            Assert.That(ToneCheck.Amplitude(y, SampleTestBank.RootHz, 4800), Is.EqualTo(1).Within(0.01));
        }

        /// <summary>A loop cut anywhere in a tone, joined over a crossfade: no step, and the level holds.</summary>
        [Test]
        public void ALoopHasNoSeam([Values(0.02f, 0.1f)] float crossfade)
        {
            using var bank = new SampleTestBank(SampleBuilder.Build(Sine(220, Sr), Sr, 220, 20011, 41017, crossfade));
            float[] y = Render(bank, ModuleType.Sample, 220, 4 * Sr);
            double bend = 0, expected = Math.Pow(2 * Math.PI * 220 / Sr, 2);
            for (int i = 1; i < y.Length - 1; i++) bend = Math.Max(bend, Math.Abs(y[i - 1] - 2.0 * y[i] + y[i + 1]));
            double least = double.MaxValue, most = 0;
            for (int i = 0; i + 1200 < y.Length; i += 600)
            {
                double p = y.Skip(i).Take(1200).Max(Math.Abs);
                least = Math.Min(least, p);
                most = Math.Max(most, p);
            }
            Debug.Log(Inv($"P8M9 a loop joined over {crossfade} s: bend {bend / expected:F2} times the tone's, peaks {least:F3} to {most:F3}"));
            Assert.That(bend, Is.LessThan(2 * expected));
            Assert.That(least, Is.GreaterThan(0.7));
            Assert.That(most, Is.LessThan(1.15));
        }

        [Test]
        public void PlayedOnceItEnds()
        {
            using var bank = SampleTestBank.Usual();
            int frames = bank.Slots[0].frames;
            float[] y = Render(bank, ModuleType.Sample, SampleTestBank.RootHz, frames + Sr, (3, 1f));
            Assert.That(SignalAnalysis.Peak(y.Take(frames - 100).ToArray()), Is.GreaterThan(0.9f));
            Assert.That(SignalAnalysis.Peak(y.Skip(frames + 16).ToArray()), Is.EqualTo(0f));
        }

        [Test]
        public void GrainsHoldAMomentOrMoveOn()
        {
            // A second at 300 Hz, then a second at 700.
            using var bank = new SampleTestBank(SampleBuilder.Build(Sine(300, Sr).Concat(Sine(700, Sr)).ToArray(), Sr, 440));
            double Share(float[] y, int from, double hz)
            {
                float[] part = y.Skip(from).Take(Sr).ToArray();
                double low = SpectrumAround(part, 300), high = SpectrumAround(part, 700);
                return (hz == 300 ? low : high) / (low + high);
            }
            Assert.That(Share(Render(bank, ModuleType.Grains, 440, 8 * Sr, (0, 0.25f)), 6 * Sr, 300), Is.GreaterThan(0.99), "held at a quarter");
            Assert.That(Share(Render(bank, ModuleType.Grains, 440, 8 * Sr, (0, 0.75f)), 6 * Sr, 700), Is.GreaterThan(0.99), "held at three quarters");
            float[] moving = Render(bank, ModuleType.Grains, 440, 8 * Sr, (0, 0.1f), (1, 0.25f));
            // At a quarter of its speed: a tenth is 0.2 s in, and the change of tone comes 3.2 s later.
            Assert.That(Share(moving, Sr, 300), Is.GreaterThan(0.99), "before");
            Assert.That(Share(moving, 5 * Sr, 700), Is.GreaterThan(0.99), "after");
        }

        /// <summary>The power within 60 Hz of a frequency.</summary>
        static double SpectrumAround(float[] y, double hz)
        {
            double sum = 0;
            for (double f = hz - 60; f <= hz + 60; f += 1) sum += Math.Pow(ToneCheck.Amplitude(y, f, 0), 2);
            return sum;
        }

        [Test]
        public void ABadLoopIsRefused()
        {
            Assert.Throws<ArgumentException>(() => SampleBuilder.Build(new float[1000], Sr, 440, 900, 1001));
            Assert.Throws<ArgumentException>(() => SampleBuilder.Build(new float[1000], Sr, 440, 500, 505));
            Assert.Throws<ArgumentException>(() => SampleBuilder.Build(new float[0], Sr, 440));
            Assert.Throws<ArgumentException>(() => SampleBuilder.Build(new float[1000], Sr, 0));
        }
    }

    /// <summary>A tone in a rendered sound.</summary>
    static class ToneCheck
    {
        /// <summary>Its amplitude, through a Hann window over the whole of <paramref name="y"/> from a frame.</summary>
        public static double Amplitude(float[] y, double hz, int from)
        {
            Project(y, hz, from, out double re, out double im);
            return 2 * Math.Sqrt(re * re + im * im);
        }

        static void Project(float[] y, double hz, int from, out double re, out double im)
        {
            int n = y.Length - from;
            re = im = 0;
            for (int i = 0; i < n; i++)
            {
                double w = (1 - Math.Cos(2 * Math.PI * i / n)) / n, a = 2 * Math.PI * hz * i / 48000;
                re += y[from + i] * w * Math.Cos(a);
                im += y[from + i] * w * Math.Sin(a);
            }
        }

        /// <summary>The level of what is left without it, as a sine's amplitude, under the same window.</summary>
        public static double Without(float[] y, double hz, int from)
        {
            Project(y, hz, from, out double re, out double im);
            int n = y.Length - from;
            double sum = 0, weight = 0;
            for (int i = 0; i < n; i++)
            {
                double w = 1 - Math.Cos(2 * Math.PI * i / n), a = 2 * Math.PI * hz * i / 48000;
                double r = y[from + i] - 2 * (re * Math.Cos(a) + im * Math.Sin(a));
                sum += w * r * r;
                weight += w;
            }
            return Math.Sqrt(2 * sum / weight);
        }
    }
}
