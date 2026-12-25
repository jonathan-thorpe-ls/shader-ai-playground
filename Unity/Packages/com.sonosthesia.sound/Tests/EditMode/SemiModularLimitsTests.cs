// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M12).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static System.FormattableString;
using Rig = Sonosthesia.Sound.Tests.SemiModularRig;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>What the semi-modular instrument costs, that nothing it can be set to breaks it, and its golden render (phase 8, M12).</summary>
    public sealed unsafe class SemiModularLimitsTests
    {
        const int Sr = Rig.Sr;
        Rig.Sounds _sounds;

        [OneTimeSetUp]
        public void Load() => _sounds = new Rig.Sounds();

        [OneTimeTearDown]
        public void Unload() => _sounds?.Dispose();

        // ------------------------------------------------------------------ bounds

        /// <summary>
        /// Every parameter at one of its ends or anywhere between, every module, routes and envelopes
        /// at random, changed twice while notes come and go: finite, and within the limiter.
        /// </summary>
        [Test]
        public void NothingItCanBeSetToBreaksIt([Range(0, 7)] int part)
        {
            var broken = new List<string>();
            for (int seed = part * 12; seed < part * 12 + 12; seed++)
            {
                var random = new Random(seed);
                using var rig = new Rig(_sounds, (uint)seed + 1);
                rig.synth->limiterOn = true;
                float Any(in ParamSpec spec) => random.Next(4) switch
                {
                    0 => spec.min,
                    1 => spec.max,
                    2 => spec.defaultValue,
                    _ => spec.min + (spec.max - spec.min) * (float)random.NextDouble()
                };
                void All(Action<int, float> set)
                {
                    // The modules first: they say what the cells are.
                    for (int s = 0; s < SemiModularParameters.Slots; s++)
                        set(SemiModularParameters.Of(s, SemiModularParameters.Type), random.Next(SemiModularParameters.ModuleCount(SemiModularParameters.KindOf(s))));
                    var modules = new ModuleType[SemiModularParameters.Slots];
                    for (int s = 0; s < modules.Length; s++) modules[s] = rig.synth->Module(s);
                    for (int p = 0; p < SemiModularParameters.Count; p++)
                    {
                        int slot = p < SemiModularParameters.LevelA ? p / SemiModularParameters.PerSlot : -1;
                        if (slot >= 0 && p % SemiModularParameters.PerSlot == SemiModularParameters.Type) continue;
                        set(p, Any(SemiModularParameters.Spec(p, slot >= 0 ? modules[slot] : ModuleType.Off)));
                    }
                }
                All((p, v) => rig.Set(p, v));
                EnvelopeShape Shape()
                {
                    var shape = new EnvelopeShape { count = random.Next(1, 65), sustain = random.Next(-1, 64), loopStart = random.Next(-1, 64), loopEnd = random.Next(-1, 64), beats = random.Next(2) == 0, retriggerBeats = random.Next(3) == 0 ? 0.25f : 0f };
                    for (int i = 0; i < shape.count; i++) shape.SetPoint(i, random.Next(3) == 0 ? 0f : 0.2f * (float)random.NextDouble(), (float)random.NextDouble(), 20f * (float)random.NextDouble() - 10f);
                    return shape;
                }
                for (int k = 0; k < SemiModularParameters.Envelopes; k++) rig.Shape(k, Shape());
                for (int i = 0; i < 12; i++)
                {
                    rig.On(1200 * i + random.Next(300), i, random.Next(0, 128), (float)random.NextDouble());
                    rig.Send(SynthEvent.VoiceValue(1200 * i + 600, i, random.Next(1, SemiModularParameters.VoiceDestinations), random.Next(3) == 0 ? 1e6f : (float)random.NextDouble(), 0));
                    rig.Send(SemiModularEvents.Voice(1200 * i + 700, i, (SemiModularDestination)random.Next(1, SemiModularParameters.VoiceDestinations), random.Next(3) == 0 ? -1e6f : 4f * (float)random.NextDouble() - 2f, 300));
                    if (i % 2 == 0) rig.Off(1200 * i + 5000, i);
                }
                float worst = 0;
                bool finite = true;
                for (int round = 0; round < 3; round++)
                {
                    float[] y = rig.Render(12000);
                    finite &= y.All(float.IsFinite);
                    worst = Math.Max(worst, y.Max(Math.Abs));
                    All((p, v) => rig.Send(SemiModularEvents.Set(0, p, v)));
                }
                if (!finite || worst > 1.001f) broken.Add(Invariant($"seed {seed}: finite {finite}, peak {worst}; {string.Join(", ", Enumerable.Range(0, SemiModularParameters.Slots).Select(s => Rig.SlotNames[s] + " " + rig.synth->Module(s)))}"));
            }
            Assert.That(broken, Is.Empty, string.Join("\n", broken));
        }

        // ------------------------------------------------------------------ cost

        static Rig Notes(Rig rig)
        {
            for (int k = 0; k < SemiModularParameters.Envelopes; k++) rig.Shape(k, Rig.Held());
            return rig;
        }

        /// <summary>Three double oscillators, two inserts a channel, one note slot and a reverb: the plan's typical patch.</summary>
        Rig Typical()
        {
            Rig rig = Notes(new Rig(_sounds));
            foreach (string c in new[] { "A", "B", "C" }) rig.Put(c, ModuleType.Double).Put(c + "1", ModuleType.Filter, ("Cutoff", 1500f)).Put(c + "2", ModuleType.Drive);
            rig.Put("N1", ModuleType.InsertPhaser).Put("O1", ModuleType.Reverb);
            for (int k = 0; k < 8; k++) rig.Route(SemiModularSource.Envelope1 + k, SemiModularDestination.A1Cell1 + k, 0.1f);
            return rig;
        }

        double TimesRealTime(Func<Rig> make, int notes = 8)
        {
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                using Rig rig = make();
                for (int i = 0; i < notes; i++) rig.On(0, i, 45 + 5 * i);
                rig.Render(4800);
                var watch = Stopwatch.StartNew();
                rig.Render(Sr);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            return 1 / best;
        }

        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)]
        public void CostCard()
        {
            void Row(string name, double times) => UnityEngine.Debug.Log(Invariant($"P8M12 cost {name}: {times:F1} times real time, {1e9 / times / Sr / 8:F1} ns a note-sample"));
            Row("one Wave", TimesRealTime(() => Notes(new Rig(_sounds))));
            Row("three Wave", TimesRealTime(() => Notes(new Rig(_sounds)).Put("B", ModuleType.Wave).Put("C", ModuleType.Wave)));
            double typical = TimesRealTime(Typical);
            Row("typical", typical);
            // The dearest of each kind of slot, by the cards of M8 and M9 and the effects' own.
            Rig Dearest(int unison)
            {
                Rig rig = Notes(new Rig(_sounds));
                foreach (string c in new[] { "A", "B", "C" })
                {
                    rig.Put(c, ModuleType.Fm, ("Unison", unison)).Put(c + "1", ModuleType.Ladder).Put(c + "2", ModuleType.InsertPhaser);
                    rig.Set(rig.Parameter(c + "2", "Stages"), 5);
                }
                rig.Put("N1", ModuleType.Ladder).Put("N2", ModuleType.Ladder).Put("O1", ModuleType.CombBank).Put("O2", ModuleType.GrainDelay).Put("O3", ModuleType.Plate);
                for (int r = 0; r < SemiModularParameters.Routes; r++) rig.Route(SemiModularSource.Envelope1 + r % 8, SemiModularDestination.ACell1 + r, 0.01f);
                return rig;
            }
            Row("every slot at its dearest, unison 1", TimesRealTime(() => Dearest(1)));
            Row("every slot at its dearest, unison 4", TimesRealTime(() => Dearest(4)));
            Assert.That(typical, Is.GreaterThanOrEqualTo(8), "the plan's target for a typical patch");
        }

        // ------------------------------------------------------------------ the golden render

        /// <summary>Recorded on 2026-12-25 (Burst as resolved in 6000.7.0f1, arm64 macOS). A change that needs another value is the owner's decision, as for the other instruments.</summary>
        const ulong GoldenHash = 0x1C61A89CA31108C0UL;

        [Test, Category("SoundGolden")]
        public void TheGoldenRenderIsUnchanged()
        {
            using var rig = Notes(new Rig(_sounds, 7));
            rig.Put("A", ModuleType.Fm, ("Index", 2f)).Put("B", ModuleType.CycleGrains).Put("C", ModuleType.Grains);
            rig.Set("B", "From", 1).Set("B", "Cross", 0.2f).Set("C", "Level", 0.4f).Set("A", "Pan", -0.4f).Set("B", "Pan", 0.4f);
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 1200f)).Put("A2", ModuleType.Drive).Put("B1", ModuleType.LoopFilter).Put("B2", ModuleType.TableShaper).Put("C1", ModuleType.Ladder).Put("C2", ModuleType.Comb);
            rig.Put("N1", ModuleType.InsertPhaser).Put("N2", ModuleType.FreqShift).Put("O1", ModuleType.Chorus).Put("O2", ModuleType.Echoes).Put("O3", ModuleType.Reverb);
            rig.Shape(0, Rig.Points(3, (0, 0), (0.05f, 1), (0.4f, 0.3f), (0.5f, 0.8f), (0.3f, 0)));
            rig.Route(SemiModularSource.Envelope1, SemiModularDestination.A1Cell1, 0.5f).Route(SemiModularSource.Modulator1, SemiModularDestination.PanB, 0.3f)
                .Route(SemiModularSource.Random, SemiModularDestination.B1Cell1, 0.2f).Route(SemiModularSource.Macro1, SemiModularDestination.O2Mix, 0.5f);
            rig.synth->limiterOn = true;
            for (int i = 0; i < 12; i++)
            {
                rig.On(9000 * i, i, 40 + 7 * i % 30, 0.5f + 0.04f * i);
                rig.Off(9000 * i + 20000, i);
            }
            rig.Send(SemiModularEvents.Ramp(20000, SemiModularParameters.Macro1, 1, 30000));
            rig.Send(SemiModularEvents.Set(60000, rig.Parameter("A2", "Type"), Rig.Index("A2", ModuleType.Shaper)));
            rig.SendShape(70000, 1, Rig.Points(1, (0, 0), (0.2f, 0.7f), (0.4f, 0)));
            var (l, r) = rig.Stereo(3 * Sr);
            Assert.That(l.Max(Math.Abs), Is.InRange(0.05f, 1.001f));
            ulong h = 14695981039346656037UL;
            foreach (float[] side in new[] { l, r })
                foreach (float s in side)
                {
                    uint bits = (uint)BitConverter.SingleToInt32Bits(s);
                    for (int b = 0; b < 4; b++) h = (h ^ ((bits >> (8 * b)) & 0xFF)) * 1099511628211UL;
                }
            Assert.That(h, Is.EqualTo(GoldenHash), Invariant($"rendered 0x{h:X16}UL"));
        }
    }
}
