// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1, M2): the tests every module passes, whatever
// it does. A module that is in ModuleType and not in the catalogue, or the reverse, fails here.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using C = Sonosthesia.Sound.Engine.EffectChainParameters;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    [NoAutoStaticsCleanup]
    public unsafe class ModuleTests
    {
        const int Sr = 48000, Block = EngineLimits.ControlBlockFrames;

        public static IEnumerable<ModuleType> Effects()
        {
            foreach (ModuleType t in Enum.GetValues(typeof(ModuleType)))
                if (t != ModuleType.Off && t <= ModuleCatalogue.LastEffect) yield return t;
        }

        public static IEnumerable<ModuleType> Everything() => Effects().Concat(SourceTests.Sources()).Concat(InsertTests.Inserts());

        /// <summary>Noise and two sines, different on each side, for <paramref name="frames"/>, then silence.</summary>
        static (float[] left, float[] right) Signal(int total, int frames, float gain = 0.25f, bool noisy = true)
        {
            float[] l = new float[total], r = new float[total];
            uint x = 12345;
            for (int i = 0; i < frames; i++)
            {
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                float noise = noisy ? (x >> 8) * (2f / 16777216f) - 1f : 0f;
                l[i] = gain * (0.4f * noise + 0.6f * (float)Math.Sin(2 * Math.PI * 220 * i / Sr));
                r[i] = gain * (0.3f * noise + 0.7f * (float)Math.Sin(2 * Math.PI * 331 * i / Sr));
            }
            return (l, r);
        }

        static List<(int, float)> Slot(ModuleType type, params (int cell, float value)[] cells)
        {
            var setup = new List<(int, float)> { (C.Of(0, C.Type), (float)type) };
            foreach (var (cell, value) in cells) setup.Add((C.Cell(0, cell), value));
            return setup;
        }

        static List<(int, float)> Wet(ModuleType type, params (int cell, float value)[] cells)
        {
            List<(int, float)> setup = Slot(type, cells);
            setup.Insert(1, (C.Of(0, C.Mix), 1f));
            return setup;
        }

        static IEnumerable<int> UsedCells(ModuleType type) => Enumerable.Range(0, ModuleInfo.Of(type).cells.Count);

        static SynthEvent Set(long time, int parameter, float value, int ramp = 0) => new SynthEvent
        {
            time = time, kind = ramp > 0 ? SynthEventKind.RampParameter : SynthEventKind.SetParameter, parameter = parameter, value0 = value, value1 = ramp,
        };

        static float Peak(float[] a, float[] b) => Math.Max(SignalAnalysis.Peak(a), SignalAnalysis.Peak(b));

        [Test]
        public void EveryModuleIsInTheCatalogueAndInTheList()
        {
            int count = Enum.GetValues(typeof(ModuleType)).Length;
            Assert.That(ModuleInfo.Count, Is.EqualTo(count), "ModuleInfo");
            Assert.That(ModuleCatalogue.EffectCount + ModuleCatalogue.SourceCount + ModuleCatalogue.InsertCount, Is.EqualTo(count - 1), "the catalogue");
            foreach (ModuleType t in Everything())
            {
                ModuleInfo info = ModuleInfo.Of(t);
                Assert.That(info.label, Is.Not.Empty);
                Assert.That(info.summary, Does.EndWith("."), t + "'s summary");
                Assert.That(ModuleCatalogue.IsSource(t) ? ModuleCatalogue.SourceStateBytes(t) : ModuleCatalogue.IsInsert(t) ? ModuleCatalogue.InsertStateBytes(t) : ModuleCatalogue.StateBytes(t), Is.GreaterThan(0), t + " has no state");
                Assert.That(info.cells.Count, Is.InRange(1, ModuleContext.CellCount));
                Assert.That(info.cells.Select(c => c.id).Distinct().Count(), Is.EqualTo(info.cells.Count), t + " names two cells alike");
                for (int k = 0; k < ModuleContext.CellCount; k++)
                {
                    ParamSpec spec = ModuleCatalogue.Cell(t, k);
                    bool used = k < info.cells.Count;
                    Assert.That(spec.max > spec.min, Is.EqualTo(used), $"{t} cell {k}: labelled and in the catalogue, or neither");
                    if (!used) continue;
                    ModuleCellInfo c = info.cells[k];
                    Assert.That(spec.Clamp(spec.defaultValue), Is.EqualTo(spec.defaultValue), $"{t}.{c.id}: the default is out of range");
                    if (c.taper == ParamTaper.Exponential) Assert.That(spec.min, Is.GreaterThan(0f), $"{t}.{c.id}: an exponential range from 0");
                    if (c.kind == ParamKind.Choice)
                    {
                        Assert.That(c.choices.Length, Is.EqualTo((int)spec.max + 1), $"{t}.{c.id}: choices");
                        Assert.That(spec.smoothingSeconds, Is.EqualTo(0f), $"{t}.{c.id}: a choice is not smoothed");
                    }
                    if (c.kind == ParamKind.Continuous) Assert.That(spec.smoothingSeconds, Is.GreaterThan(0f), $"{t}.{c.id}: a value that is not smoothed");
                }
            }
        }

        [Test]
        public void SoundsTheSameWhateverTheHostsBlock([ValueSource(nameof(Effects))] ModuleType type)
        {
            var (l, r) = Signal(Sr, Sr / 2);
            var events = new List<SynthEvent>();
            // Every cell moves, at frames that no block starts on; the slot closes and opens.
            foreach (int k in UsedCells(type))
            {
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                events.Add(Set(7013 + 1777 * k, C.Cell(0, k), 0.3f * s.min + 0.7f * s.max));
                events.Add(Set(12017 + 1311 * k, C.Cell(0, k), 0.6f * s.min + 0.4f * s.max, 800));
            }
            events.Add(Set(30011, C.Of(0, C.On), 0f));
            events.Add(Set(33333, C.Of(0, C.On), 1f));
            var reference = EffectRenderer.Render(l, r, Wet(type), events, 256);
            foreach (int hostBlock in new[] { 37, 64, 1024 })
            {
                var other = EffectRenderer.Render(l, r, Wet(type), events, hostBlock);
                Assert.That(FirstBitDifference(reference.left, other.left), Is.EqualTo(-1), $"left, blocks of {hostBlock}");
                Assert.That(FirstBitDifference(reference.right, other.right), Is.EqualTo(-1), $"right, blocks of {hostBlock}");
            }
        }

        [Test]
        public void SilenceStaysSilentAndATailEnds([ValueSource(nameof(Effects))] ModuleType type)
        {
            var silent = EffectRenderer.Render(new float[Sr], new float[Sr], Wet(type));
            Assert.That(Peak(silent.left, silent.right), Is.LessThan(1e-9f), "sound out of silence");
            const int Seconds = 14;
            var (l, r) = Signal(Seconds * Sr, Sr);
            var tail = EffectRenderer.Render(l, r, Wet(type));
            float during = Peak(tail.left.Take(Sr).ToArray(), tail.right.Take(Sr).ToArray());
            float after = Peak(tail.left.Skip((Seconds - 1) * Sr).ToArray(), tail.right.Skip((Seconds - 1) * Sr).ToArray());
            Assert.That(during, Is.GreaterThan(1e-3f), "no sound at the defaults");
            Assert.That(after, Is.LessThan(1e-3f * during), "at its defaults it still sounds twelve seconds after its input ended");
        }

        /// <summary>Rule 5: every corner of its cells, and every choice, on a full-scale input held for a second and a half.</summary>
        [Test]
        public void StaysBoundedAtItsExtremes([ValueSource(nameof(Effects))] ModuleType type)
        {
            // The chain ends in a limiter, which would hide a loop that grows: the module is run bare.
            int[] used = UsedCells(type).ToArray();
            var (l, r) = Signal(Sr * 3 / 2, Sr * 3 / 2, 1f);
            float worst = 0f;
            string where = "";
            using var bare = new BareModule(type);
            for (int corner = 0; corner < 1 << used.Length; corner++)
            {
                float[] cells = new float[ModuleContext.CellCount];
                foreach (int k in used)
                {
                    ParamSpec s = ModuleCatalogue.Cell(type, k);
                    cells[k] = (corner >> k & 1) == 0 ? s.min : s.max;
                }
                var (ol, or) = bare.Render(l, r, cells);
                for (int i = 0; i < ol.Length; i++)
                    if (!float.IsFinite(ol[i]) || !float.IsFinite(or[i])) Assert.Fail($"not finite at frame {i}, cells {string.Join(", ", cells)}");
                float peak = Peak(ol, or);
                if (peak > worst) { worst = peak; where = string.Join(", ", used.Select(k => Inv($"{ModuleInfo.Of(type).cells[k].label} {cells[k]:G4}"))); }
            }
            Debug.Log(Inv($"P8 bounds {type}: largest output {worst:F2} for an input of 1, at {where}"));
            Assert.That(worst, Is.LessThan(LargestGain), "louder than any module may be: " + where);
        }

        /// <summary>The most any module may give for a full-scale input, 36 dB over it, at the worst corner of its cells. The hosts' limiter takes it from there.</summary>
        const float LargestGain = 64f;

        [Test]
        public void ResetIsANewInstance([ValueSource(nameof(Effects))] ModuleType type)
        {
            var (l, r) = Signal(Sr / 2, Sr / 2);
            using var bare = new BareModule(type);
            float[] cells = Enumerable.Range(0, ModuleContext.CellCount).Select(k => ModuleCatalogue.Cell(type, k).defaultValue).ToArray();
            var first = bare.Render(l, r, cells);
            var again = bare.Render(l, r, cells);
            Assert.That(FirstBitDifference(first.left, again.left), Is.EqualTo(-1), "left");
            Assert.That(FirstBitDifference(first.right, again.right), Is.EqualTo(-1), "right");
        }

        static readonly HashSet<(ModuleType, string)> LongDelays = new HashSet<(ModuleType, string)>
        {
            (ModuleType.Delay, "Time"), (ModuleType.Plate, "Size"), (ModuleType.Echoes, "Time"), (ModuleType.GrainDelay, "Delay"),
        };

        /// <summary>
        /// A cell streamed at 60 Hz against the straight lines between the same points, sent every
        /// control block: what a stream adds to the floor of linear ramps (phase 4, D2).
        /// </summary>
        [Test]
        public void AStreamedCellFollowsItsLines([ValueSource(nameof(Effects))] ModuleType type)
        {
            // From a frame at which the slot has opened: until then a value is taken at once.
            const int Interval = 800, From = 3200;
            var broad = Signal(2 * Sr, 2 * Sr);
            var tones = Signal(2 * Sr, 2 * Sr, 0.25f, false);
            foreach (int k in UsedCells(type))
            {
                if (ModuleInfo.Of(type).cells[k].kind != ParamKind.Continuous) continue;
                // A float holds a delay of a second or two to some 0.005 of a sample, whose rounding alone is -40 dB
                // of white noise: the cells that set a long delay are heard on the tones.
                var (l, r) = LongDelays.Contains((type, ModuleInfo.Of(type).cells[k].id)) ? tones : broad;
                ParamSpec s = ModuleCatalogue.Cell(type, k);
                float middle = 0.5f * (s.min + s.max), half = 0.3f * (s.max - s.min);
                float At(int point) => middle + half * (float)Math.Sin(2 * Math.PI * 0.8 * point * Interval / Sr);
                var stream = new List<SynthEvent>();
                var lines = new List<SynthEvent>();
                for (int point = 0; From + (point + 1) * Interval < 2 * Sr; point++)
                {
                    stream.Add(Set(From + point * Interval, C.Cell(0, k), At(point + 1), Interval));
                    for (int b = 0; b < Interval / Block; b++)
                        lines.Add(Set(From + point * Interval + b * Block, C.Cell(0, k), At(point) + (At(point + 1) - At(point)) * (b + 1) * Block / Interval, Block));
                }
                List<(int, float)> setup = Wet(type, (k, At(0)));
                var a = EffectRenderer.Render(l, r, setup, stream);
                var b2 = EffectRenderer.Render(l, r, setup, lines);
                double difference = 0, level = 0;
                for (int i = 0; i < l.Length; i++)
                {
                    difference += Math.Pow(a.left[i] - b2.left[i], 2);
                    level += Math.Pow(b2.left[i], 2);
                }
                Assert.That(10 * Math.Log10(Math.Max(difference, 1e-30) / level), Is.LessThan(-50), $"{type}.{ModuleInfo.Of(type).cells[k].id}");
            }
        }

        [Test]
        public void OffIsBitForBit()
        {
            var (l, r) = Signal(Sr / 4, Sr / 4, 1.7f); // Over the limiter's ceiling.
            var empty = EffectRenderer.Render(l, r, null);
            Assert.That(FirstBitDifference(l, empty.left), Is.EqualTo(-1), "an empty chain");
            Assert.That(FirstBitDifference(r, empty.right), Is.EqualTo(-1), "an empty chain, right");
            var setup = new List<(int, float)>();
            for (int slot = 0; slot < C.Slots; slot++)
            {
                setup.Add((C.Of(slot, C.Type), 1 + slot % ModuleCatalogue.EffectCount));
                setup.Add((C.Of(slot, C.On), 0f));
            }
            var off = EffectRenderer.Render(l, r, setup);
            Assert.That(FirstBitDifference(l, off.left), Is.EqualTo(-1), "four effects switched off");
        }

        /// <summary>
        /// Rule 4: a slot that changes module, closes or opens while a sine passes adds no step: the
        /// output's second difference stays near the sine's own.
        /// </summary>
        [Test]
        public void ChangingAModuleDoesNotClick([ValueSource(nameof(Effects))] ModuleType type)
        {
            float[] l = new float[Sr], r = new float[Sr];
            for (int i = 0; i < Sr; i++) l[i] = r[i] = 0.25f * (float)Math.Sin(2 * Math.PI * 200 * i / Sr);
            ModuleType other = type == ModuleType.Equaliser ? ModuleType.Chorus : ModuleType.Equaliser;
            var events = new List<SynthEvent>
            {
                Set(24007, C.Of(0, C.Type), (float)other), Set(30011, C.Of(0, C.Type), (float)type), Set(36013, C.Of(0, C.On), 0f), Set(40009, C.Of(0, C.On), 1f),
            };
            // At the module's own mix, as a change made in a panel.
            var y = EffectRenderer.Render(l, r, Slot(type), events);
            double steady = Roughest(y.left, 16000, 24000), moving = 0;
            foreach (int at in new[] { 24007, 30011, 36013, 40009 }) moving = Math.Max(moving, Roughest(y.left, at - 10, at + 600));
            // A smooth fade of 240 samples bends a sine of 0.25 by at most 0.25 × (6 / 240² + 2 × 0.026 × 1.5 / 240): 1.1E-4;
            // twice, for the way in and the way out.
            Assert.That(moving, Is.LessThan(2 * steady + 2.5e-4), Inv($"steady {steady:E1}, at a change {moving:E1}"));
        }

        static double Roughest(float[] y, int from, int to)
        {
            double worst = 0;
            for (int i = from + 1; i < to - 1; i++) worst = Math.Max(worst, Math.Abs(y[i - 1] - 2.0 * y[i] + y[i + 1]));
            return worst;
        }

        /// <summary>What was set after a change of module is the new module's, clamped to its ranges; what was not set is at its defaults.</summary>
        [Test]
        public void ANewModuleStartsAtItsOwnValues()
        {
            EffectChain* chain = EffectChain.Create(Sr);
            var l = new NativeFloats(256);
            var r = new NativeFloats(256);
            try
            {
                chain->Set(C.Of(0, C.Type), (float)ModuleType.Delay);
                chain->Set(C.Cell(0, 0), 1.5f);
                chain->Set(C.Cell(0, 1), 0.9f);
                for (int b = 0; b < 8; b++) EffectChainBurst.Process(chain, l.Pointer, r.Pointer, 256);
                Assert.That(chain->ModuleIn(0), Is.EqualTo(ModuleType.Delay));
                Assert.That(chain->Target(C.Cell(0, 0)), Is.EqualTo(1.5f));
                chain->Set(C.Of(0, C.Type), (float)ModuleType.Reverb);
                chain->Set(C.Cell(0, 0), 99f);
                Assert.That(chain->ModuleIn(0), Is.EqualTo(ModuleType.Delay), "it goes on until it has faded out");
                for (int b = 0; b < 8; b++) EffectChainBurst.Process(chain, l.Pointer, r.Pointer, 256);
                Assert.That(chain->ModuleIn(0), Is.EqualTo(ModuleType.Reverb));
                Assert.That(chain->Target(C.Cell(0, 0)), Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Reverb, 0).max));
                Assert.That(chain->Target(C.Cell(0, 1)), Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Reverb, 1).defaultValue));
                Assert.That(chain->Target(C.Of(0, C.Mix)), Is.EqualTo(ModuleCatalogue.DefaultMix(ModuleType.Reverb)));
            }
            finally
            {
                l.Dispose();
                r.Dispose();
                EffectChain.Destroy(chain);
            }
        }

        /// <summary>The four effects of phases 2 and 5 are their primitives, sample for sample.</summary>
        [Test]
        public void TheFirstFourAreTheirPrimitives([Values(ModuleType.Chorus, ModuleType.Delay, ModuleType.Reverb, ModuleType.Equaliser)] ModuleType type)
        {
            var (l, r) = Signal(Sr, Sr);
            using var bare = new BareModule(type);
            float[] cells = { type == ModuleType.Chorus ? 1.3f : type == ModuleType.Delay ? 0.12f : type == ModuleType.Reverb ? 1.5f : 6f, type == ModuleType.Equaliser ? 900f : 0.6f, -9f, 4f, 0f, 0f, 0f, 0f };
            var module = bare.Render(l, r, cells);
            using var lines = new NativeFloats((int)ModuleCatalogue.LineFloats(type, Sr));
            using var output = new NativeFloats(2 * Sr);
            for (int i = 0; i < Sr; i++) { output.Pointer[i] = l[i]; output.Pointer[Sr + i] = r[i]; }
            ModulePrimitivesBurst.Process((int)type, lines.Pointer, output.Pointer, output.Pointer + Sr, Sr, Sr, cells[0], cells[1], cells[2], cells[3]);
            for (int i = 0; i < Sr; i++)
                if (output.Pointer[i] != module.left[i] || output.Pointer[Sr + i] != module.right[i]) Assert.Fail(Inv($"frame {i}: {output.Pointer[i]:R} and {module.left[i]:R}"));
        }

        /// <summary>What each module costs, for the cost card (Design §10.27). Explicit; compare the figures of one run only.</summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)] // Phase 8, M2
        public void EffectCostCard()
        {
            const int Seconds = 4;
            var (l, r) = Signal(Sr, Sr);
            using var left = new NativeFloats(256);
            using var right = new NativeFloats(256);
            double Cost(List<(int, float)> setup)
            {
                double best = double.MaxValue;
                for (int run = 0; run < 4; run++)
                {
                    EffectChain* chain = EffectChain.Create(Sr);
                    foreach (var (p, v) in setup) chain->Set(p, v);
                    double ticks = 0;
                    var watch = new Stopwatch();
                    for (int f = 0; f + 256 <= Seconds * Sr; f += 256)
                    {
                        for (int i = 0; i < 256; i++) { left.Pointer[i] = l[(f + i) % Sr]; right.Pointer[i] = r[(f + i) % Sr]; }
                        watch.Restart();
                        EffectChainBurst.Process(chain, left.Pointer, right.Pointer, 256);
                        ticks += watch.Elapsed.TotalSeconds;
                    }
                    best = Math.Min(best, ticks);
                    EffectChain.Destroy(chain);
                }
                return best * 1e9 / (Seconds * Sr);
            }
            var nothing = new List<(int, float)>();
            Cost(nothing);
            double empty = Cost(nothing);
            var lines = new List<string> { Inv($"an empty chain: {empty:F2} ns per stereo sample") };
            foreach (ModuleType t in Effects())
            {
                double cost = Cost(Wet(t)) - empty;
                lines.Add(Inv($"{ModuleInfo.Of(t).label}: {cost:F1} ns ({cost * Sr * 1e-7:F2} % of a core){(cost > 100 ? " OVER the 100 ns of the plan" : "")}"));
            }
            Debug.Log("P8 effect cost card (slot, mix and limiter included):\n" + string.Join("\n", lines));
        }

        /// <summary>One module alone, through the catalogue, from a reset, its cells held.</summary>
        sealed class BareModule : IDisposable
        {
            readonly ModuleType _type;
            readonly NativeFloats _state, _lines;

            public BareModule(ModuleType type)
            {
                _type = type;
                _state = new NativeFloats(ModuleCatalogue.StateBytes(type) / sizeof(float) + 4);
                _lines = new NativeFloats((int)ModuleCatalogue.LineFloats(type, Sr));
                ModuleCatalogue.Init(type, _state.Pointer, _lines.Pointer, Sr);
            }

            public (float[] left, float[] right) Render(float[] l, float[] r, float[] cells)
            {
                float[] left = (float[])l.Clone(), right = (float[])r.Clone();
                fixed (float* a = left)
                fixed (float* b = right)
                fixed (float* c = cells)
                    ModulePrimitivesBurst.RunModule((int)_type, _state.Pointer, c, Sr, a, b, left.Length);
                return (left, right);
            }

            public void Dispose()
            {
                _state.Dispose();
                _lines.Dispose();
            }
        }
    }
}
