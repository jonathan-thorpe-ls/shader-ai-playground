// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9): the tests every insert passes, and what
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
    public unsafe class InsertTests
    {
        const int Sr = 48000;
        const int Glass = 2;

        WavetableTestBank _bank;

        [OneTimeSetUp]
        public void SetUp() => _bank = new WavetableTestBank("Basics", "Vowels", "Glass");

        [OneTimeTearDown]
        public void TearDown() => _bank?.Dispose();

        public static IEnumerable<ModuleType> Inserts()
        {
            foreach (ModuleType t in Enum.GetValues(typeof(ModuleType)))
                if (ModuleCatalogue.IsInsert(t)) yield return t;
        }

        sealed class Pass
        {
            public ModuleType type;
            public float[] cells, cellsTo;
            public double hz = 220, hzTo;
            public float mix = 1f;
            public int piece = 64, rate = Sr;

            public Pass(ModuleType type, params (string id, float value)[] cells)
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

        float[] Run(Pass p, float[] x)
        {
            var y = (float[])x.Clone();
            using var state = new NativeFloats(ModuleCatalogue.InsertStateBytes(p.type) / sizeof(float) + 4);
            using var lines = new NativeFloats((int)ModuleCatalogue.InsertLineFloats(p.type) + 4);
            ModuleCatalogue.InitInsert(p.type, state.Pointer, lines.Pointer, p.rate);
            fixed (WavetableDescriptor* bank = _bank.Bank)
            fixed (float* io = y)
            fixed (float* a = p.cells)
            fixed (float* b = p.cellsTo ?? p.cells)
                ModulePrimitivesBurst.RunInsert((int)p.type, state.Pointer, a, b, p.rate, (float)p.hz, (float)(p.hzTo > 0 ? p.hzTo : p.hz), bank, _bank.Bank.Length, p.mix, io, y.Length, p.piece);
            return y;
        }

        static float[] Sine(double hz, int frames, double amplitude = 1, int rate = Sr) =>
            Enumerable.Range(0, frames).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / rate))).ToArray();

        /// <summary>A tone rich in harmonics, to 12 kHz, at the level of a sine of amplitude 1.</summary>
        static float[] Rich(double hz, int frames, double amplitude = 1)
        {
            var y = new float[frames];
            for (int h = 1; h * hz < 12000; h++)
                for (int i = 0; i < frames; i++) y[i] += (float)(0.78 * amplitude / h * Math.Sin(2 * Math.PI * h * hz * i / Sr));
            return y;
        }

        static double Rms(float[] y, int from = 0) => Math.Sqrt(y.Skip(from).Average(v => (double)v * v));

        // ------------------------------------------------------------------ what every insert passes

        static Pass Moving(ModuleType type)
        {
            var p = new Pass(type) { hz = 180, hzTo = 700, mix = 0.7f };
            p.cellsTo = (float[])p.cells.Clone();
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
            {
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                p.cells[k] = 0.2f * s.max + 0.8f * s.min;
                p.cellsTo[k] = 0.8f * s.max + 0.2f * s.min;
                if (ModuleInfo.Of(type).cells[k].kind == ParamKind.Choice) p.cells[k] = p.cellsTo[k] = 1;
            }
            return p;
        }

        /// <summary>Each choice of an insert, the others at their defaults.</summary>
        static IEnumerable<(int cell, int value)> Choices(ModuleType type)
        {
            yield return (-1, 0);
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
                if (ModuleInfo.Of(type).cells[k].kind == ParamKind.Choice)
                    for (int v = 0; v <= Math.Min(Most(type, k), 15); v++) yield return (k, v);
        }

        static float Most(ModuleType type, int cell) => ModuleInfo.Of(type).cells[cell].id == "Table" ? Glass : ModuleCatalogue.Cell(type, cell).max;

        [Test]
        public void SoundsTheSameWhateverTheHostsBlock([ValueSource(nameof(Inserts))] ModuleType type)
        {
            float[] x = Rich(180, Sr / 2);
            foreach (var (cell, value) in Choices(type))
            {
                Pass p = Moving(type);
                if (cell >= 0) p.cells[cell] = p.cellsTo[cell] = value;
                float[] reference = Run(p, x);
                Assert.That(Rms(reference), Is.GreaterThan(1e-3), "it is silent");
                foreach (int piece in new[] { 1, 37, 256, 1024 })
                {
                    p.piece = piece;
                    Assert.That(FirstBitDifference(reference, Run(p, x)), Is.EqualTo(-1), $"cell {cell} at {value}, pieces of {piece}");
                }
            }
        }

        [Test]
        public void SilenceStaysSilentAndATailEnds([ValueSource(nameof(Inserts))] ModuleType type)
        {
            foreach (var (cell, value) in Choices(type))
            {
                var p = new Pass(type);
                if (cell >= 0) p.cells[cell] = value;
                Assert.That(SignalAnalysis.Peak(Run(p, new float[Sr])), Is.LessThan(1e-9f), "sound out of silence");
                float[] x = new float[4 * Sr];
                Rich(220, Sr / 2).CopyTo(x, 0);
                float[] y = Run(p, x);
                float during = SignalAnalysis.Peak(y.Take(Sr / 2).ToArray()), after = SignalAnalysis.Peak(y.Skip(3 * Sr).ToArray());
                Assert.That(after, Is.LessThan(1e-3f * during), $"cell {cell} at {value}: it still sounds two and a half seconds after its input ended");
            }
        }

        /// <summary>Rule 5: every corner of its cells, on a full-scale input at a low, a middle and a high note.</summary>
        [Test]
        public void StaysBoundedAtItsExtremes([ValueSource(nameof(Inserts))] ModuleType type)
        {
            int used = ModuleInfo.Of(type).cells.Count;
            float worst = 0f;
            string where = "";
            foreach (double hz in new[] { Hz(24), Hz(60), Hz(100) })
            {
                float[] x = Rich(hz, Sr / 4);
                float peak = SignalAnalysis.Peak(x);
                for (int corner = 0; corner < 1 << used; corner++)
                {
                    var p = new Pass(type) { hz = hz };
                    for (int k = 0; k < used; k++) p.cells[k] = (corner >> k & 1) == 0 ? ModuleCatalogue.Cell(type, k).min : Most(type, k);
                    float[] y = Run(p, x);
                    Assert.That(y.All(float.IsFinite), "not finite, cells " + string.Join(", ", p.cells));
                    float g = SignalAnalysis.Peak(y) / peak;
                    if (g > worst) { worst = g; where = Inv($"{hz:F0} Hz, ") + string.Join(", ", Enumerable.Range(0, used).Select(k => Inv($"{ModuleInfo.Of(type).cells[k].label} {p.cells[k]:G4}"))); }
                }
            }
            Debug.Log(Inv($"P8M9 bounds {type}: {worst:F1} times its input, at {where}"));
            Assert.That(worst, Is.LessThan(30f), where);
        }

        /// <summary>At its defaults and usual mix an insert neither hides a sound nor makes it jump.</summary>
        [Test]
        public void KeepsTheLevelOfASound([ValueSource(nameof(Inserts))] ModuleType type)
        {
            float mix = ModuleCatalogue.DefaultMix(type);
            var lines = new List<string>();
            foreach (double hz in new[] { Hz(45), Hz(69) })
            {
                float[] x = Rich(hz, Sr), y = Run(new Pass(type) { hz = hz, mix = mix }, x);
                if (!ModuleCatalogue.MixesItself(type)) y = y.Zip(x, (wet, dry) => dry + mix * (wet - dry)).ToArray();
                double db = Db(Rms(y, Sr / 10) / Rms(x, Sr / 10));
                lines.Add(Inv($"{hz:F0} Hz {db:F1} dB"));
                Assert.That(db, Is.InRange(-6.0, 5.0), lines[^1]);
            }
            Debug.Log($"P8M9 level {type}: " + string.Join(", ", lines));
        }

        [Test]
        public void NothingStepsWhileACellMoves([ValueSource(nameof(Inserts))] ModuleType type)
        {
            float[] x = Sine(100, Sr / 2, 0.5);
            for (int k = 0; k < ModuleInfo.Of(type).cells.Count; k++)
            {
                if (ModuleInfo.Of(type).cells[k].kind != ParamKind.Continuous) continue;
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                float low = s.min + 0.1f * (s.max - s.min), high = s.min + 0.9f * (s.max - s.min);
                double Held(float at)
                {
                    var q = new Pass(type);
                    q.cells[k] = at;
                    return Roughest(Run(q, x));
                }
                double held = Math.Max(Held(0.5f * (low + high)), Math.Max(Held(low), Held(high)));
                var p = new Pass(type);
                p.cells[k] = low;
                p.cellsTo = (float[])p.cells.Clone();
                p.cellsTo[k] = high;
                double moving = Roughest(Run(p, x));
                Assert.That(moving, Is.LessThan(2.5 * held + 1e-3), Inv($"{ModuleInfo.Of(type).cells[k].id}: held {held:E1}, moving {moving:E1}"));
            }
        }

        static double Roughest(float[] y)
        {
            double worst = 0;
            for (int i = 2400; i < y.Length - 1; i++) worst = Math.Max(worst, Math.Abs(y[i - 1] - 2.0 * y[i] + y[i + 1]));
            return worst;
        }

        /// <summary>
        /// An insert that delays a sound mixes its own dry part: half of each is never thinner than the
        /// thinner of the two. The curve alone loses 1.1 dB at 15 kHz, to its own smoothing.
        /// </summary>
        [Test]
        public void ItsOwnMixHasNoNotch([Values(500.0, 6000.0, 15000.0)] double hz)
        {
            // No shift, and a curve too shallow to bend anything: wet and dry are the same sound.
            float[] x = Sine(hz, Sr, 0.01);
            foreach (var p in new[] { new Pass(ModuleType.FreqShift, ("Shift", 0f)) { mix = 0.5f }, new Pass(ModuleType.Shaper, ("Drive", 0f)) { mix = 0.5f } })
            {
                double Level(float mix)
                {
                    p.mix = mix;
                    return Db(ToneCheck.Amplitude(Run(p, x), hz, 4800) / 0.01);
                }
                double wet = Level(1), dry = Level(0), half = Level(0.5f);
                Assert.That(dry, Is.EqualTo(0).Within(0.2), p.type.ToString());
                Assert.That(wet, Is.GreaterThan(-1.2), p.type.ToString());
                Assert.That(half, Is.InRange(Math.Min(wet, dry) - 0.05, Math.Max(wet, dry) + 0.05), Inv($"{p.type}: wet {wet:F2} dB, dry {dry:F2} dB"));
            }
        }

        // ------------------------------------------------------------------ what each one does

        double Gain(Pass p, double hz, double amplitude = 0.01) => Db(ToneCheck.Amplitude(Run(p, Sine(hz, Sr, amplitude)), hz, 9600) / amplitude);

        [TestCase(0, 0.0, -24.1), TestCase(1, 0.0, -48.2), TestCase(3, -24.1, 0.0), TestCase(4, -48.2, 0.0)]
        public void TheFilterFallsAsItsNameSays(int response, double below, double above)
        {
            // Two octaves either side of 1 kHz, with no resonance.
            var p = new Pass(ModuleType.Filter, ("Cutoff", 1000f), ("Resonance", 0f), ("Response", response));
            Assert.That(Gain(p, 250), Is.EqualTo(below).Within(1.0), "at 250 Hz");
            Assert.That(Gain(p, 4000), Is.EqualTo(above).Within(1.6), "at 4 kHz");
            Assert.That(Gain(p, 1000), Is.EqualTo(-3.0).Within(0.1), "at its cutoff");
        }

        [Test]
        public void TheNotchIsAtItsCutoffAndTheKeyMovesIt()
        {
            var p = new Pass(ModuleType.Filter, ("Cutoff", 1000f), ("Response", 5f));
            Assert.That(Gain(p, 1000), Is.LessThan(-60));
            Assert.That(Gain(p, 250), Is.EqualTo(0).Within(0.5));
            p = new Pass(ModuleType.Filter, ("Cutoff", 1000f), ("Response", 5f), ("KeyFollow", 1f)) { hz = 2 * InsertTuning.ReferenceHz };
            Assert.That(Gain(p, 2000), Is.LessThan(-60), "an octave above middle C it is an octave higher");
            p.hz = 0;
            Assert.That(Gain(p, 1000), Is.LessThan(-60), "with no note it stays");
        }

        [Test]
        public void TheCombRingsOnTheNote()
        {
            var p = new Pass(ModuleType.Comb, ("Feedback", 0.9f), ("Damping", 20000f)) { hz = 330 };
            double on = Gain(p, 330), second = Gain(p, 660), between = Gain(p, 495);
            Debug.Log(Inv($"P8M9 comb: on the note {on:F1} dB, its octave {second:F1}, between {between:F1}"));
            Assert.That(on - between, Is.EqualTo(Db(1.882 / 0.118)).Within(0.7));
            Assert.That(second - between, Is.GreaterThan(20));
        }

        /// <summary>The loop comes round in phase at the cutoff, at any cutoff: the peak is there.</summary>
        [Test]
        public void TheLoopFilterResonatesAtItsCutoff([Values(200f, 1500f, 7000f)] float cutoff)
        {
            var p = new Pass(ModuleType.LoopFilter, ("Cutoff", cutoff), ("Feedback", 0.95f));
            double best = double.MinValue, at = 0;
            for (double ratio = 0.8; ratio <= 1.25; ratio *= 1.01)
            {
                double g = Gain(p, cutoff * ratio, 1e-4);
                if (g > best) { best = g; at = cutoff * ratio; }
            }
            Debug.Log(Inv($"P8M9 loop filter at {cutoff} Hz: peak at {at:F0} Hz, {best:F1} dB"));
            Assert.That(at / cutoff, Is.EqualTo(1).Within(0.03));
            Assert.That(best, Is.GreaterThan(10));
        }

        [Test]
        public void RingModulationSplitsATone()
        {
            float[] y = Run(new Pass(ModuleType.RingMod, ("Frequency", 300f), ("KeyFollow", 0f)), Sine(1000, Sr + 4800));
            Assert.That(ToneCheck.Amplitude(y, 1000, 4800), Is.LessThan(1e-4));
            Assert.That(ToneCheck.Amplitude(y, 700, 4800), Is.EqualTo(Math.Sqrt(0.5)).Within(2e-3));
            Assert.That(ToneCheck.Amplitude(y, 1300, 4800), Is.EqualTo(Math.Sqrt(0.5)).Within(2e-3));
        }

        [Test]
        public void AShiftMovesEveryToneByAsMuch([Values(-150f, 37f, 1200f)] float shift, [Values(60.0, 1000.0, 9000.0)] double hz)
        {
            float[] y = Run(new Pass(ModuleType.FreqShift, ("Shift", shift)), Sine(hz, 2 * Sr));
            double wanted = ToneCheck.Amplitude(y, Math.Abs(hz + shift), Sr), other = ToneCheck.Without(y, Math.Abs(hz + shift), Sr);
            Debug.Log(Inv($"P8M9 shift of {shift} Hz on {hz} Hz: {Db(wanted):F2} dB, everything else {Db(other):F0} dB"));
            Assert.That(Db(wanted), Is.EqualTo(0).Within(0.1));
            Assert.That(Db(other), Is.LessThan(-55));
        }

        [Test]
        public void ATableOfASineBendsASine()
        {
            // The curve is sin(pi u): a soft sound passes as a line of slope pi/2 or so, a loud one folds into odd harmonics.
            var p = new Pass(ModuleType.TableShaper, ("Table", 0f), ("Position", 0f), ("Detail", 1f));
            float[] soft = Run(p, Sine(500, Sr, 0.01)), loud = Run(p, Sine(500, Sr, 2));
            Assert.That(Db(ToneCheck.Amplitude(soft, 1500, 4800) / ToneCheck.Amplitude(soft, 500, 4800)), Is.LessThan(-60), "soft");
            Assert.That(Db(ToneCheck.Amplitude(loud, 1500, 4800) / ToneCheck.Amplitude(loud, 500, 4800)), Is.GreaterThan(-20), "loud");
            Assert.That(Math.Abs(loud.Skip(Sr / 2).Average()), Is.LessThan(5e-3), "an offset");
        }

        // ------------------------------------------------------------------ aliasing and cost

        /// <summary>The curves behind a low-pass, as phase 5 measured its drive insert: −60 dB below 10 kHz.</summary>
        [Test, Timeout(600000)]
        public void CurvesFoldUnderTheTarget([Values(ModuleType.TableShaper, ModuleType.Shaper, ModuleType.Drive)] ModuleType type)
        {
            const int From = 9600;
            var over = new List<string>();
            var lines = new List<string>();
            foreach (double hz in new[] { Hz(60), Hz(84) })
            foreach (float detail in type == ModuleType.TableShaper ? new[] { 0f, 0.5f, 1f } : new[] { 0f })
            {
                Pass p = type == ModuleType.TableShaper ? new Pass(type, ("Table", Glass), ("Position", 1f), ("Detail", detail))
                    : type == ModuleType.Shaper ? new Pass(type, ("Drive", 12f)) : new Pass(type);
                float[] Behind(int rate, int frames)
                {
                    p.rate = rate;
                    float[] x = Sine(hz, frames, 0.8, rate);
                    return Run(p, Run(new Pass(ModuleType.Filter, ("Cutoff", 2000f)) { rate = rate }, x));
                }
                float[] y = Behind(Sr, From + Spectrum.AliasingFftSize);
                float[] reference = Behind(Sr * OversampledAliasing.Factor, OversampledAliasing.ReferenceFrames(From + Spectrum.AliasingFftSize));
                OversampledAliasing.Result r = OversampledAliasing.Measure(y, reference, From, hz);
                lines.Add(Inv($"{hz:F0} Hz, detail {detail}: {r}"));
                if (r.below10kDb > -60) over.Add(lines[^1]);
            }
            Debug.Log($"P8M9 aliasing of {type}:\n" + string.Join("\n", lines));
            Assert.That(over, Is.Empty, string.Join("\n", over));
        }

        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)] // Phase 8, M9
        public void InsertCostCard()
        {
            float[] x = Rich(220, 4 * Sr, 0.5);
            var lines = new List<string>();
            foreach (ModuleType t in Inserts())
            {
                var costs = new List<string>();
                foreach (var (cell, value) in Choices(t))
                {
                    if (cell >= 0 && (value == 0 || ModuleInfo.Of(t).cells[cell].id == "Table" || ModuleInfo.Of(t).cells[cell].id == "Stages" && value != 5)) continue;
                    var p = new Pass(t);
                    if (cell >= 0) p.cells[cell] = value;
                    double best = double.MaxValue;
                    for (int run = 0; run < 5; run++)
                    {
                        long start = Stopwatch.GetTimestamp();
                        Run(p, x);
                        best = Math.Min(best, (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / x.Length);
                    }
                    costs.Add(Inv($"{(cell < 0 ? "" : ModuleInfo.Of(t).cells[cell].choices[value] + " ")}{best:F1}"));
                }
                lines.Add($"{ModuleInfo.Of(t).label}: " + string.Join(", ", costs));
            }
            Debug.Log("P8M9 insert cost card, ns a mono sample:\n" + string.Join("\n", lines));
        }
    }
}
