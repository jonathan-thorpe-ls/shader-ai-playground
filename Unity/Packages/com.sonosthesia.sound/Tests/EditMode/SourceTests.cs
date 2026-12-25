// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8): the tests every source passes, and what
// each one does.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    public unsafe class SourceTests
    {
        const int Sr = 48000;
        /// <summary>Slots of the test bank.</summary>
        const int Basics = 0, Vowels = 1, Glass = 2;

        WavetableTestBank _bank;
        SampleTestBank _samples;

        [OneTimeSetUp]
        public void SetUp()
        {
            _bank = new WavetableTestBank("Basics", "Vowels", "Glass");
            _samples = SampleTestBank.Usual();
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            _bank?.Dispose();
            _samples?.Dispose();
        }

        public static IEnumerable<ModuleType> Sources()
        {
            foreach (ModuleType t in Enum.GetValues(typeof(ModuleType)))
                if (ModuleCatalogue.IsSource(t)) yield return t;
        }

        /// <summary>What a source is asked to play.</summary>
        sealed class Play
        {
            public ModuleType type;
            public float[] cells, cellsTo, mod;
            public double hz = 220, hzTo;
            public float depth, modHz;
            public int frames = Sr, piece = 32, rate = Sr;
            public uint seed = 1;

            public Play(ModuleType type, params (string id, float value)[] cells)
            {
                this.type = type;
                this.cells = Enumerable.Range(0, ModuleContext.CellCount).Select(k => ModuleCatalogue.Cell(type, k).defaultValue).ToArray();
                foreach (var (id, value) in cells) this.cells[Cell(type, id)] = value;
            }
        }

        static int Cell(ModuleType type, string id)
        {
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
                if (ModuleInfo.Of(type).cells[k].id == id) return k;
            throw new ArgumentException($"{type} has no cell {id}");
        }

        float[] Render(Play p)
        {
            var y = new float[p.frames];
            using var state = new NativeFloats(ModuleCatalogue.SourceStateBytes(p.type) / sizeof(float) + 4);
            using var lines = new NativeFloats((int)ModuleCatalogue.SourceLineFloats(p.type, p.rate) + 4);
            ModuleCatalogue.InitSource(p.type, state.Pointer, lines.Pointer, p.rate);
            float[] to = p.cellsTo ?? p.cells;
            fixed (WavetableDescriptor* bank = _bank.Bank)
            fixed (float* output = y)
            fixed (float* a = p.cells)
            fixed (float* b = to)
            fixed (float* m = p.mod)
                ModulePrimitivesBurst.RunSource((int)p.type, state.Pointer, a, b, p.rate, (float)p.hz, (float)(p.hzTo > 0 ? p.hzTo : p.hz), bank, _bank.Bank.Length, _samples.Slots, _samples.Count,
                    p.mod != null ? m : null, p.depth, p.modHz, output, p.frames, p.piece, p.seed);
            return y;
        }

        static float[] Sine(double hz, int frames) => Enumerable.Range(0, frames).Select(i => (float)Math.Sin(2 * Math.PI * hz * i / Sr)).ToArray();

        static double Rms(float[] y, int from = 0) => Math.Sqrt(y.Skip(from).Average(v => (double)v * v));

        /// <summary>The amplitude of a component, through a Hann window over the whole of <paramref name="y"/> from a frame.</summary>
        static double Amplitude(float[] y, double hz, int from)
        {
            int n = y.Length - from;
            double re = 0, im = 0;
            for (int i = 0; i < n; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n), a = 2 * Math.PI * hz * i / Sr;
                re += y[from + i] * w * Math.Cos(a);
                im += y[from + i] * w * Math.Sin(a);
            }
            return 4 * Math.Sqrt(re * re + im * im) / n;
        }

        // ------------------------------------------------------------------ what every source passes

        static Play Moving(ModuleType type)
        {
            // Every cell on its way from one side to the other, the note too, and something at the input.
            var p = new Play(type) { hz = 180, hzTo = 700, mod = Sine(97, Sr), depth = 0.3f, modHz = 97 };
            p.cellsTo = (float[])p.cells.Clone();
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
            {
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                p.cells[k] = 0.2f * s.max + 0.8f * s.min;
                p.cellsTo[k] = 0.8f * s.max + 0.2f * s.min;
                // The tables there are; a copy count and a mode that stay.
                if (ModuleInfo.Of(type).cells[k].kind == ParamKind.Choice) p.cells[k] = p.cellsTo[k] = 1;
            }
            return p;
        }

        [Test]
        public void SoundsTheSameWhateverTheHostsBlock([ValueSource(nameof(Sources))] ModuleType type)
        {
            Play p = Moving(type);
            float[] reference = Render(p);
            Assert.That(Rms(reference), Is.GreaterThan(0.02), "it is silent");
            foreach (int piece in new[] { 1, 37, 256, 1024 })
            {
                p.piece = piece;
                Assert.That(FirstBitDifference(reference, Render(p)), Is.EqualTo(-1), $"pieces of {piece}");
            }
        }

        [Test]
        public void TheSameSeedGivesTheSameSound([ValueSource(nameof(Sources))] ModuleType type)
        {
            Play p = Moving(type);
            using var state = new NativeFloats(ModuleCatalogue.SourceStateBytes(type) / sizeof(float) + 4);
            Assert.That(FirstBitDifference(Render(p), Render(p)), Is.EqualTo(-1));
            // Again on a module that has played: what it played leaves nothing behind.
            using var lines = new NativeFloats((int)ModuleCatalogue.SourceLineFloats(type, Sr) + 4);
            ModuleCatalogue.InitSource(type, state.Pointer, lines.Pointer, Sr);
            float[] first = new float[Sr / 2], second = new float[Sr / 2];
            fixed (WavetableDescriptor* bank = _bank.Bank)
            fixed (float* a = p.cells)
            fixed (float* one = first)
            fixed (float* two = second)
            {
                ModulePrimitivesBurst.RunSource((int)type, state.Pointer, a, a, Sr, 220f, 220f, bank, _bank.Bank.Length, _samples.Slots, _samples.Count, null, 0f, 0f, one, first.Length, 32, 5);
                ModulePrimitivesBurst.RunSource((int)type, state.Pointer, a, a, Sr, 220f, 220f, bank, _bank.Bank.Length, _samples.Slots, _samples.Count, null, 0f, 0f, two, second.Length, 32, 5);
            }
            Assert.That(FirstBitDifference(first, second), Is.EqualTo(-1));
        }

        /// <summary>Rule 5: every corner of its cells, at a low, a middle and the highest note, with a whole modulation at the input.</summary>
        [Test]
        public void StaysBoundedAtItsExtremes([ValueSource(nameof(Sources))] ModuleType type)
        {
            int used = ModuleInfo.Of(type).cells.Count;
            float worst = 0f;
            string where = "";
            foreach (double hz in new[] { Hz(12), Hz(60), Hz(127) })
                for (int corner = 0; corner < 1 << used; corner++)
                {
                    var p = new Play(type) { hz = hz, frames = Sr / 8, mod = Sine(333, Sr / 8), depth = 1f, modHz = 333 };
                    for (int k = 0; k < used; k++)
                    {
                        ParamSpec s = ModuleCatalogue.Cell(type, k);
                        // Beyond the test's tables the slots are empty, and silent.
                        float most = s.max == ModuleCatalogue.TableSlots - 1 ? Glass : s.max;
                        p.cells[k] = (corner >> k & 1) == 0 ? s.min : most;
                    }
                    float[] y = Render(p);
                    Assert.That(y.All(float.IsFinite), "not finite, cells " + string.Join(", ", p.cells));
                    float peak = SignalAnalysis.Peak(y);
                    if (peak > worst) { worst = peak; where = Inv($"{hz:F0} Hz, ") + string.Join(", ", Enumerable.Range(0, used).Select(k => Inv($"{ModuleInfo.Of(type).cells[k].label} {p.cells[k]:G4}"))); }
                }
            Debug.Log(Inv($"P8M8 bounds {type}: largest output {worst:F2}, at {where}"));
            Assert.That(worst, Is.LessThan(4f), where);
        }

        [Test]
        public void NoTableIsSilence([ValueSource(nameof(Sources))] ModuleType type)
        {
            if (type == ModuleType.Noise) Assert.Ignore("noise reads no table");
            var p = new Play(type, (type == ModuleType.Sample || type == ModuleType.Grains ? "Sample" : "Table", 9f));
            if (type == ModuleType.Double) p.cells[Cell(type, "SecondTable")] = 9f;
            Assert.That(SignalAnalysis.Peak(Render(p)), Is.EqualTo(0f));
        }

        /// <summary>At its defaults a source is about as loud as a plain wave, so that changing one does not jump.</summary>
        [Test]
        public void EverySourceIsAboutAsLoudAsAPlainWave([ValueSource(nameof(Sources))] ModuleType type)
        {
            double wave = Rms(Render(new Play(ModuleType.Wave)), Sr / 10);
            double here = Rms(Render(new Play(type)), Sr / 10);
            Debug.Log(Inv($"P8M8 level {type}: {Db(here / wave):F1} dB beside Wave ({Db(wave):F1} dBFS)"));
            Assert.That(Db(here / wave), Is.InRange(-4.0, 4.0));
        }

        /// <summary>A cell streamed at 60 Hz against its straight lines is the instrument's work (M11); here, that a ramp is smooth.</summary>
        [Test]
        public void NothingStepsWhileACellMoves([ValueSource(nameof(Sources))] ModuleType type)
        {
            if (type == ModuleType.Noise) Assert.Ignore("noise is nothing but steps");
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
            {
                if (ModuleInfo.Of(type).cells[k].kind != ParamKind.Continuous) continue;
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                // On sines, whose bends are small: held at either end, and on the way between them.
                var p = new Play(type) { hz = 100, frames = Sr / 2 };
                p.cells[k] = s.min + 0.1f * (s.max - s.min);
                double low = Roughest(Render(p));
                p.cells[k] = s.min + 0.9f * (s.max - s.min);
                double high = Roughest(Render(p));
                p.cellsTo = (float[])p.cells.Clone();
                p.cells[k] = s.min + 0.1f * (s.max - s.min);
                double moving = Roughest(Render(p));
                // The way between can bend more than both ends do (a formant that passes through); a step would be ten times that.
                Assert.That(moving, Is.LessThan(2.5 * Math.Max(low, high) + 1e-3), Inv($"{ModuleInfo.Of(type).cells[k].id}: held {low:E1} and {high:E1}, moving {moving:E1}"));
            }
        }

        static double Roughest(float[] y)
        {
            double worst = 0;
            for (int i = 200; i < y.Length - 1; i++) worst = Math.Max(worst, Math.Abs(y[i - 1] - 2.0 * y[i] + y[i + 1]));
            return worst;
        }

        // ------------------------------------------------------------------ what each one does

        /// <summary>The Bessel functions of the first kind, by their series.</summary>
        static double J(int n, double x)
        {
            double term = 1, sum = 0;
            for (int k = 1; k <= n; k++) term *= x / 2 / k;
            for (int k = 0; k < 60; k++)
            {
                sum += term;
                term *= -(x / 2) * (x / 2) / ((k + 1.0) * (k + 1.0 + n));
            }
            return sum;
        }

        [Test]
        public void FmGivesTheBesselSidebands([Values(0.5f, 2f, 6f)] float index)
        {
            // Two sines, 1000 Hz moved at 100 Hz (a ratio under the least one is not to be had: 0.25 of 400).
            const double hz = 800, fm = 200;
            float[] y = Render(new Play(ModuleType.Fm, ("Index", index), ("Ratio", 0.25f)) { hz = hz, frames = Sr + 4800 });
            var lines = new List<string>();
            double worst = double.NegativeInfinity;
            for (int n = 0; n <= 3; n++)
            {
                double measured = Amplitude(y, hz + n * fm, 4800), expected = Math.Abs(J(n, index));
                // Sidebands that pass 0 Hz come back upon the others: from order 4 up here, at most J8 at the orders read.
                double folded = Math.Abs(J(n + 8, index)) + 2e-3;
                worst = Math.Max(worst, Math.Abs(measured - expected) - folded);
                lines.Add(Inv($"{n}: {measured:F4} ({expected:F4})"));
            }
            Debug.Log(Inv($"P8M8 FM at {index}: ") + string.Join(", ", lines));
            Assert.That(worst, Is.LessThan(0));
        }

        [Test]
        public void RingGivesTheSumAndTheDifference()
        {
            float[] y = Render(new Play(ModuleType.Ring, ("Amount", 1f), ("Ratio", 1.5f)) { hz = 400, frames = Sr + 4800 });
            double carrier = Amplitude(y, 400, 4800), low = Amplitude(y, 200, 4800), high = Amplitude(y, 1000, 4800);
            Debug.Log(Inv($"P8M8 ring: carrier {carrier:E1}, difference {low:F4}, sum {high:F4}"));
            Assert.That(carrier, Is.LessThan(1e-4));
            Assert.That(low, Is.EqualTo(Math.Sqrt(0.5)).Within(2e-3));
            Assert.That(high, Is.EqualTo(Math.Sqrt(0.5)).Within(2e-3));
        }

        [Test]
        public void DoubleHoldsItsInterval()
        {
            float[] y = Render(new Play(ModuleType.Double, ("Interval", 7f), ("Balance", 0.25f)) { hz = 400, frames = Sr + 4800 });
            double fifth = 400 * Math.Pow(2, 7 / 12.0);
            Assert.That(Amplitude(y, 400, 4800), Is.EqualTo(Math.Sqrt(0.75)).Within(2e-3));
            Assert.That(Amplitude(y, fifth, 4800), Is.EqualTo(0.5).Within(2e-3));
        }

        [Test]
        public void CascadeStacksItsCopies([Values(0, 1, 2)] int steps)
        {
            float[] y = Render(new Play(ModuleType.Cascade, ("Copies", 4f), ("Falloff", 6f), ("Steps", steps)) { hz = 300, frames = Sr + 4800 });
            double first = Amplitude(y, 300, 4800);
            for (int k = 1; k < 4; k++)
            {
                double db = Db(Amplitude(y, 300 * CascadeModule.Multiple(steps, k), 4800) / first);
                Assert.That(db, Is.EqualTo(-6.0 * k).Within(0.1), "copy " + (k + 1));
            }
            Assert.That(Amplitude(y, 300 * CascadeModule.Multiple(steps, 4), 4800), Is.LessThan(1e-4), "a copy too many");
        }

        /// <summary>The strongest component stays by the formant while the note goes up an octave and a half, and every component is the note's.</summary>
        [Test]
        public void CycleGrainsKeepTheirFormant([Values(100.0, 150.0, 240.0)] double hz)
        {
            const double Formant = 1200;
            float[] y = Render(new Play(ModuleType.CycleGrains, ("Formant", (float)Formant), ("Overlap", 2f)) { hz = hz, frames = Sr + 4800 });
            double best = 0, at = 0, between = 0;
            for (int n = 1; n * hz < 6000; n++)
            {
                double a = Amplitude(y, n * hz, 4800);
                if (a > best) { best = a; at = n * hz; }
                between = Math.Max(between, Amplitude(y, (n + 0.5) * hz, 4800));
            }
            Debug.Log(Inv($"P8M8 formant at a note of {hz} Hz: strongest {at:F0} Hz ({best:F3}), between the harmonics {Db(between / best):F0} dB"));
            Assert.That(Math.Abs(at - Formant), Is.LessThanOrEqualTo(0.5 * hz + 1));
            Assert.That(Db(between / best), Is.LessThan(-70));
        }

        [Test]
        public void VelvetIsSparse()
        {
            float[] y = Render(new Play(ModuleType.Noise, ("Kind", 1f), ("Density", 500f)) { frames = 4 * Sr });
            int impulses = y.Count(v => v != 0f);
            Assert.That(impulses, Is.EqualTo(2000).Within(20));
            Assert.That(y.Count(v => v > 0f), Is.EqualTo(impulses / 2).Within(150), "as many of either sign");
            // In each stretch of 96 frames, one.
            for (int s = 1; s < 1900; s++)
                Assert.That(Enumerable.Range(s * 96, 96).Count(i => y[i] != 0f), Is.LessThanOrEqualTo(2));
        }

        /// <summary>The noise's gains by formula are the ones phase 5 measures.</summary>
        [Test]
        public void TheQuickNoiseIsTheMeasuredOne()
        {
            var measured = new NoiseColour();
            var quick = new NoiseColour();
            measured.Init(Sr, 7);
            quick.InitQuick(Sr, 7);
            for (int i = 0; i < 20000; i++)
            {
                float colour = i / 10000f - 1f;
                Assert.That(quick.Next(colour), Is.EqualTo(measured.Next(colour)).Within(2e-5), "sample " + i);
            }
        }

        /// <summary>Phase modulation from another channel, a cycle at the whole amount.</summary>
        [Test]
        public void TheInputMovesThePhase()
        {
            float index = 1.5f;
            float[] mod = Sine(200, Sr + 4800);
            float[] y = Render(new Play(ModuleType.Wave) { hz = 1000, frames = Sr + 4800, mod = mod, depth = index / (2f * MathF.PI), modHz = 200 });
            for (int n = 0; n <= 2; n++)
                Assert.That(Amplitude(y, 1000 + 200 * n, 4800), Is.EqualTo(Math.Abs(J(n, index))).Within(3e-3), "sideband " + n);
        }

        // ------------------------------------------------------------------ aliasing

        /// <summary>The target of the plan's §7: −60 dB below 10 kHz up to note 84, as phase 5's warps.</summary>
        const double Target = -60;

        OversampledAliasing.Result Aliasing(Play p, double harmonicHz)
        {
            const int From = 9600;
            p.frames = From + Spectrum.AliasingFftSize;
            p.rate = Sr;
            float[] y = Render(p);
            p.frames = OversampledAliasing.ReferenceFrames(From + Spectrum.AliasingFftSize);
            p.rate = Sr * OversampledAliasing.Factor;
            float[] reference = Render(p);
            return OversampledAliasing.Measure(y, reference, From, harmonicHz);
        }

        static IEnumerable<(string what, Play play)> AliasingCases(ModuleType type)
        {
            // Bright frames: the end of Basics is a pulse, Glass a bell.
            switch (type)
            {
                case ModuleType.Fm:
                    foreach (float index in new[] { 0.5f, 2f, 5f, 10f })
                    foreach (float ratio in new[] { 1f, 2f, 5f })
                    foreach (float position in new[] { 0f, 1f })
                        yield return (Inv($"index {index}, ratio {ratio}, carrier {position}"), new Play(type, ("Index", index), ("Ratio", ratio), ("Position", position)));
                    foreach (float index in new[] { 1f, 5f })
                        yield return (Inv($"index {index}, ratio 1, both bright"), new Play(type, ("Index", index), ("Ratio", 1f), ("Position", 1f), ("ModulatorPosition", 1f)));
                    break;
                case ModuleType.Ring:
                    foreach (float amount in new[] { 0.3f, 1f })
                    foreach (float ratio in new[] { 1f, 2f, 7f })
                    foreach (float position in new[] { 0f, 1f })
                        yield return (Inv($"amount {amount}, ratio {ratio}, both {position}"), new Play(type, ("Amount", amount), ("Ratio", ratio), ("Position", position), ("SecondPosition", position)));
                    break;
                case ModuleType.Cascade:
                    foreach (int steps in new[] { 0, 1, 2 })
                    foreach (float position in new[] { 0f, 1f })
                        yield return (Inv($"steps {steps}, position {position}"), new Play(type, ("Copies", 6f), ("Falloff", 0f), ("Steps", steps), ("Position", position)));
                    break;
                case ModuleType.Sample:
                    yield return ("bright", new Play(type, ("Sample", SampleTestBank.Bright)));
                    break;
                case ModuleType.CycleGrains:
                    foreach (float formant in new[] { 300f, 1500f, 8000f })
                    foreach (float overlap in new[] { 2f, 8f })
                    foreach (float position in new[] { 0f, 1f })
                        yield return (Inv($"formant {formant}, overlap {overlap}, position {position}"), new Play(type, ("Formant", formant), ("Overlap", overlap), ("Position", position)));
                    break;
            }
        }

        [Test, Timeout(1800000)]
        public void FoldsUnderTheTarget([Values(ModuleType.Fm, ModuleType.Ring, ModuleType.Cascade, ModuleType.CycleGrains, ModuleType.Sample)] ModuleType type)
        {
            var lines = new List<string>();
            var over = new List<string>();
            foreach (int note in new[] { 36, 60, 84 })
                foreach (var (what, play) in AliasingCases(type))
                {
                    play.hz = Hz(note);
                    OversampledAliasing.Result r = Aliasing(play, play.hz);
                    lines.Add(Inv($"note {note}, {what}: {r}"));
                    if (r.below10kDb > Target) over.Add(lines[^1]);
                }
            Debug.Log($"P8M8 aliasing of {type}:\n" + string.Join("\n", lines));
            Assert.That(over, Is.Empty, string.Join("\n", over));
        }

        /// <summary>What each source costs, a sample, at its defaults and with four copies. Explicit.</summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)] // Phase 8, M8
        public void SourceCostCard()
        {
            double Cost(Play p)
            {
                p.frames = 4 * Sr;
                double best = double.MaxValue;
                for (int run = 0; run < 5; run++)
                {
                    var y = new float[p.frames];
                    using var state = new NativeFloats(ModuleCatalogue.SourceStateBytes(p.type) / sizeof(float) + 4);
                    using var memory = new NativeFloats((int)ModuleCatalogue.SourceLineFloats(p.type, Sr) + 4);
                    ModuleCatalogue.InitSource(p.type, state.Pointer, memory.Pointer, Sr);
                    fixed (WavetableDescriptor* bank = _bank.Bank)
                    fixed (float* output = y)
                    fixed (float* a = p.cells)
                    {
                        ModulePrimitivesBurst.RunSource((int)p.type, state.Pointer, a, a, Sr, (float)p.hz, (float)p.hz, bank, 3, _samples.Slots, _samples.Count, null, 0f, 0f, output, 64, 256, 1);
                        long start = Stopwatch.GetTimestamp();
                        ModulePrimitivesBurst.RunSource((int)p.type, state.Pointer, a, a, Sr, (float)p.hz, (float)p.hz, bank, 3, _samples.Slots, _samples.Count, null, 0f, 0f, output, p.frames, 256, 1);
                        best = Math.Min(best, (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / p.frames);
                    }
                }
                return best;
            }
            var lines = new List<string>();
            foreach (ModuleType t in Sources())
            {
                string line = Inv($"{ModuleInfo.Of(t).label}: {Cost(new Play(t)):F1} ns");
                if (ModuleInfo.Of(t).cells.Any(c => c.id == "Unison")) line += Inv($", four copies {Cost(new Play(t, ("Unison", 3f))):F1}");
                if (t == ModuleType.CycleGrains) line += Inv($", overlap 8 {Cost(new Play(t, ("Overlap", 8f))):F1}");
                if (t == ModuleType.Cascade) line += Inv($", six copies {Cost(new Play(t, ("Copies", 6f))):F1}");
                lines.Add(line);
            }
            Debug.Log("P8M8 source cost card, a mono sample:\n" + string.Join("\n", lines));
        }
    }
}
