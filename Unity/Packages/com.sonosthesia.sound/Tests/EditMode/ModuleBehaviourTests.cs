// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3 and M4): what each of the nine new
// effects does, measured against what its cells say. ModuleTests has what all modules must pass.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using C = Sonosthesia.Sound.Engine.EffectChainParameters;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    public class ModuleBehaviourTests
    {
        const int Sr = 48000;
        /// <summary>Where an impulse is put: well after the slot has opened.</summary>
        const int At = 4800;

        static (float[] left, float[] right) Run(ModuleType type, float[] left, float[] right, float mix, params (int cell, float value)[] cells) =>
            RunWith(type, left, right, mix, null, cells);

        static (float[] left, float[] right) RunWith(ModuleType type, float[] left, float[] right, float mix, (int, float)? also, params (int cell, float value)[] cells)
        {
            var setup = new List<(int, float)> { (C.Of(0, C.Type), (float)type), (C.Of(0, C.Mix), mix) };
            foreach (var (cell, value) in cells) setup.Add((C.Cell(0, cell), value));
            if (also.HasValue) setup.Add(also.Value);
            return EffectRenderer.Render(left, right, setup);
        }

        static float[] Impulse(int frames, float size = 0.5f)
        {
            var x = new float[frames];
            x[At] = size;
            return x;
        }

        static float[] Sine(int frames, double hz, float gain) => Enumerable.Range(0, frames).Select(i => gain * (float)Math.Sin(2 * Math.PI * hz * i / Sr)).ToArray();

        static float[] Noise(int frames, float gain, uint seed = 99)
        {
            var x = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                x[i] = gain * ((seed >> 8) * (2f / 16777216f) - 1f);
            }
            return x;
        }

        static float[] Part(float[] x, int from, int count) => x.Skip(from).Take(count).ToArray();

        /// <summary>The level at one frequency, in decibels, under a Hann window.</summary>
        static double LevelAt(float[] x, double hz)
        {
            double re = 0, im = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double w = (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / x.Length)) * x[i];
                re += w * Math.Cos(2 * Math.PI * hz * i / Sr);
                im += w * Math.Sin(2 * Math.PI * hz * i / Sr);
            }
            return 20 * Math.Log10(Math.Max(1e-12, 4 * Math.Sqrt(re * re + im * im) / x.Length));
        }

        [Test] // Phase 8, M3
        public void TheCompressorFollowsItsCurve()
        {
            float[] x = Sine(2 * Sr, 1000, 0.31623f); // -10 dB
            var held = Run(ModuleType.Compressor, x, x, 1f, (0, -30f), (1, 4f), (2, 0f), (3, 0.005f), (4, 0.3f), (5, 0f));
            Assert.That(Db(SignalAnalysis.Peak(Part(held.left, Sr, Sr))), Is.EqualTo(-25).Within(0.5), "20 dB over at 4 to 1");
            var under = Run(ModuleType.Compressor, x, x, 1f, (0, -5f), (1, 4f), (5, 0f));
            Assert.That(Db(SignalAnalysis.Peak(Part(under.left, Sr, Sr))), Is.EqualTo(-10).Within(0.05), "under the threshold");
            var raised = Run(ModuleType.Compressor, x, x, 1f, (0, -5f), (1, 4f), (2, 6f), (5, 0f));
            Assert.That(Db(SignalAnalysis.Peak(Part(raised.left, Sr, Sr))), Is.EqualTo(-4).Within(0.05), "make-up");
            // One gain for both sides: a loud left does not move the picture.
            var quiet = x.Select(v => 0.1f * v).ToArray();
            var both = Run(ModuleType.Compressor, x, quiet, 1f, (0, -30f), (1, 4f), (5, 0f));
            Assert.That(both.right[Sr + 12] / both.left[Sr + 12], Is.EqualTo(0.1f).Within(1e-4f));
        }

        [Test] // Phase 8, M3
        public void ThePlateDecaysInItsTimeAndIsWide([Values(0.6f, 1.5f, 4f)] float seconds)
        {
            int frames = At + (int)(1.3f * seconds * Sr);
            float[] x = Impulse(frames);
            var y = Run(ModuleType.Plate, x, x, 1f, (0, seconds), (1, 0f), (5, 20000f), (6, 0f));
            // Schroeder's backward integral, its slope between -5 and -35 dB.
            var energy = new double[frames];
            double sum = 0;
            for (int i = frames - 1; i >= At; i--) energy[i] = sum += y.left[i] * (double)y.left[i];
            int from = At, to = At;
            while (10 * Math.Log10(energy[from] / energy[At]) > -5) from++;
            while (10 * Math.Log10(energy[to] / energy[At]) > -35) to++;
            double measured = 2.0 * (to - from) / Sr;
            double lr = 0, ll = 0, rr = 0;
            for (int i = At + Sr / 10; i < frames; i++) { lr += y.left[i] * y.right[i]; ll += y.left[i] * y.left[i]; rr += y.right[i] * y.right[i]; }
            double alike = lr / Math.Sqrt(ll * rr);
            Debug.Log(Inv($"P8M3 plate, asked {seconds:F1} s: {measured:F2} s; its sides correlate {alike:F2}"));
            Assert.That(measured, Is.EqualTo(seconds).Within(0.2 * seconds));
            Assert.That(Math.Abs(alike), Is.LessThan(0.35), "the two sides");
        }

        [Test] // Phase 8, M3
        public void ThePhaserHasANotchForEachPairOfStages([Values(0, 1, 2, 3, 4, 5)] int choice)
        {
            // The impulse is in the middle of the analysis, whose window hides what is at its ends.
            float[] x = Impulse(At + 4096);
            var y = Run(ModuleType.Phaser, x, x, 0.5f, (0, 1000f), (1, 0f), (2, 0f), (4, choice), (5, 0f));
            double[] power = SignalAnalysis.PowerSpectrum(Part(y.left, At - 4096, 8192), 8192);
            var level = power.Select(p => 10 * Math.Log10(Math.Max(p, 1e-30))).ToArray();
            double top = level.Max();
            int notches = 0;
            for (int k = 4; k < level.Length - 4; k++)
                if (level[k] < top - 15 && level[k] == level.Skip(k - 4).Take(9).Min()) notches++;
            Assert.That(notches, Is.EqualTo(choice + 1));
        }

        [Test] // Phase 8, M3
        public void TheFlangerCombsAtItsDelay()
        {
            float[] x = Impulse(At + 16384);
            var y = Run(ModuleType.Flanger, x, x, 0.5f, (0, 0.002f), (1, 0f), (2, 0f));
            float[] z = Part(y.left, At - 100, 1024);
            Assert.That(Array.IndexOf(z, z.Max()), Is.EqualTo(100));
            Assert.That(z[100 + 96], Is.EqualTo(0.25f).Within(0.002f), "the copy, 2 ms later");
            Assert.That(z.Where((_, i) => i != 100 && Math.Abs(i - 196) > 2).Max(Math.Abs), Is.LessThan(0.002f), "and nothing else");
        }

        [Test] // Phase 8, M3
        public void TheEchoesFallWhereTheySay([Values(false, true)] bool beats)
        {
            // A quarter of a second: half a beat at 120.
            float[] x = Impulse(At + 2 * Sr);
            var y = RunWith(ModuleType.Echoes, x, x, 1f, (C.TempoBpm, 120f),
                (0, beats ? 0.5f : 0.25f), (1, 0.5f), (2, 0.5f), (3, 20f), (4, 20000f), (5, 1f), (6, 0f), (7, beats ? 1f : 0f));
            double Near(float[] side, double seconds) => SignalAnalysis.Peak(Part(side, At + (int)(seconds * Sr) - 30, 60));
            Assert.That(Near(y.left, 0.25), Is.GreaterThan(0.2), "the first, left");
            Assert.That(Near(y.right, 0.25), Is.LessThan(0.01), "the first, right");
            Assert.That(Near(y.right, 0.375), Is.GreaterThan(0.2), "the second, right");
            Assert.That(Near(y.left, 0.5), Is.GreaterThan(0.1), "the third");
            Assert.That(Near(y.left, 0.75) / Near(y.left, 0.25), Is.EqualTo(0.5).Within(0.1), "the pattern again, by the feedback");
            Assert.That(Near(y.left, 0.62), Is.LessThan(0.01), "and nothing between");
        }

        [Test] // Phase 8, M3
        public void TheCombBankRingsAsItsChord()
        {
            float[] x = Impulse(At + Sr);
            var y = Run(ModuleType.CombBank, x, x, 1f, (0, 60f), (1, 0.97f), (2, 0f), (3, 16000f), (4, 4f), (5, 0f));
            float[] z = Part(y.left, At, Sr / 2);
            // The three notes of the triad against the semitones around them.
            foreach (int interval in new[] { 0, 4, 7 })
            {
                double on = LevelAt(z, Hz(60 + interval)), off = Math.Max(LevelAt(z, Hz(60 + interval + 1.4)), LevelAt(z, Hz(60 + interval - 1.4)));
                Assert.That(on - off, Is.GreaterThan(10), Inv($"{interval} semitones over the tuning"));
            }
        }

        [Test] // Phase 8, M4
        public void TheTubeSoundsItsNoteAndAnOctaveLowerWithAnInvertedEnd([Values(82.4f, 220f, 659f)] float hz)
        {
            float[] x = Impulse(At + 2 * Sr);
            var open = Run(ModuleType.Tube, x, x, 1f, (0, hz), (1, 0.98f), (2, 12000f), (6, 0f));
            var closed = Run(ModuleType.Tube, x, x, 1f, (0, hz), (1, 0.98f), (2, 12000f), (6, 1f));
            float[] a = Part(open.left, At + 2400, 24000), b = Part(closed.left, At + 2400, 24000);
            double best = 0, bestLevel = -999;
            for (double cents = -60; cents <= 60; cents += 2)
            {
                double level = LevelAt(a, hz * Math.Pow(2, cents / 1200));
                if (level > bestLevel) { bestLevel = level; best = cents; }
            }
            Debug.Log(Inv($"P8M4 tube at {hz:F1} Hz: {best:F0} cents"));
            Assert.That(best, Is.EqualTo(0).Within(15), "its tuning, in cents");
            Assert.That(LevelAt(a, hz) - LevelAt(a, 0.5 * hz), Is.GreaterThan(20), "no octave below with both ends alike");
            Assert.That(LevelAt(b, 0.5 * hz) - LevelAt(b, hz), Is.GreaterThan(20), "one end inverted: half the frequency, and its odd harmonics alone");
            Assert.That(LevelAt(b, 1.5 * hz) - LevelAt(b, hz), Is.GreaterThan(10));
        }

        [Test] // Phase 8, M4
        public void TheTubesPickupsAreHeard()
        {
            float[] x = Impulse(At + Sr);
            // A pickup in the middle does not hear the even harmonics.
            var y = Run(ModuleType.Tube, x, x, 1f, (0, 200f), (1, 0.98f), (2, 14000f), (3, 0.13f), (4, 0.5f), (5, 0.21f));
            float[] middle = Part(y.left, At, Sr / 2), aside = Part(y.right, At, Sr / 2);
            double Second(float[] z) => LevelAt(z, 400) - LevelAt(z, 200);
            Assert.That(Second(aside) - Second(middle), Is.GreaterThan(12));
        }

        [Test] // Phase 8, M4
        public void TheBodiesRingAtTheirShapesRatios([Values(0, 1, 2)] int shape)
        {
            double[] ratio = { 2.0, 2.7565, 2.1152 };
            float[] x = Impulse(At + 2 * Sr);
            var y = Run(ModuleType.Bodies, x, x, 1f, (0, 200f), (1, 2f), (2, 1f), (3, shape), (4, 0f), (5, 0f));
            float[] z = Part(y.left, At + 100, Sr);
            foreach (double r in new[] { 1.0, ratio[shape] })
                Assert.That(LevelAt(z, 200 * r) - LevelAt(z, 200 * r * 1.15), Is.GreaterThan(20), Inv($"a mode at {r:F2}"));
            // 60 dB in the two seconds asked: 30 in one.
            Assert.That(LevelAt(Part(y.left, At + 4800, 24000), 200) - LevelAt(Part(y.left, At + 4800 + 48000, 24000), 200), Is.EqualTo(30).Within(3), "decay");
        }

        [Test] // Phase 8, M4
        public void TheGrainsTransposeAndWait([Values(-12f, 0f, 7f, 12f)] float semitones)
        {
            float[] x = Sine(3 * Sr, 440, 0.4f);
            var y = Run(ModuleType.GrainDelay, x, x, 1f, (0, 30f), (1, 0.12f), (2, semitones), (3, 0f), (4, 0.3f), (5, 0f), (6, 16000f), (7, 0f));
            float[] z = Part(y.left, Sr, Sr);
            double wanted = 440 * Math.Pow(2, semitones / 12.0);
            // Grains at an even rate make lines 30 Hz apart, wherever the input's phase puts them: the
            // energy of a band around the wanted pitch against that around the input's.
            double Around(double hz) => Enumerable.Range(-45, 91).Sum(k => Math.Pow(10, LevelAt(z, hz + k) / 10));
            if (semitones != 0f) Assert.That(10 * Math.Log10(Around(wanted) / Around(440)), Is.GreaterThan(15), "the pitch moved");
            Assert.That(10 * Math.Log10(Around(wanted)), Is.GreaterThan(-20), "and sounds");
            // A grain read faster than it was written catches up while it sounds.
            double first = 0.3 - 0.12 * Math.Max(0, wanted / 440 - 1);
            Assert.That(SignalAnalysis.Peak(Part(y.left, At, (int)((first - 0.01) * Sr) - At)), Is.LessThan(1e-3f), "nothing before the delay");
        }

        /// <summary>No effect at its defaults is a jump in loudness: a chain is made by trying things.</summary>
        [Test] // Phase 8, M4
        public void EachIsAboutAsLoudAsWhatItIsGiven()
        {
            // A chord of saws under a little noise: what an instrument gives.
            float[] x = Noise(4 * Sr, 0.02f);
            foreach (double hz in new[] { 130.8, 196.0, 311.1 })
                for (int i = 0; i < x.Length; i++) x[i] += (float)(0.12 * (2 * (hz * i / Sr % 1) - 1));
            double dry = Db(SignalAnalysis.Rms(Part(x, Sr, 3 * Sr)));
            var lines = new List<string>();
            var wrong = new List<string>();
            foreach (ModuleType t in ModuleTests.Effects())
            {
                float[] Loud(float mix) => Run(t, x, x, mix).left;
                double wet = Db(SignalAnalysis.Rms(Part(Loud(1f), Sr, 3 * Sr))) - dry, usual = Db(SignalAnalysis.Rms(Part(Loud(ModuleCatalogue.DefaultMix(t)), Sr, 3 * Sr))) - dry;
                string line = Inv($"{t}: alone {wet:+0.0;-0.0} dB, at its mix {usual:+0.0;-0.0} dB");
                lines.Add(line);
                if (wet < -12 || wet > 6 || usual < -6 || usual > 3) wrong.Add(line);
            }
            Debug.Log("P8M4 loudness against the input:\n" + string.Join("\n", lines));
            Assert.That(wrong, Is.Empty);
        }
    }
}
