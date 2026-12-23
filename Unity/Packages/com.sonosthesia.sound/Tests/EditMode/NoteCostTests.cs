// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §2.2 D13, M0 and M9).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The cost budgets of phase 6 (plan D13), offline, the best of interleaved runs in one session:
    /// eight notes of the wavetable instrument's Plain configuration and eight ladder notes of the
    /// subtractive synth, nobody addressing them (the baseline M0 took on this machine). Logged as
    /// <c>P6 cost</c> lines; explicit, since the figures are compared by hand across milestones.
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe class NoteCostTests
    {
        const int Sr = 48000;

        WavetableTestBank _bank;

        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        /// <summary>Nanoseconds per note-sample of eight notes, the best of three renders of <paramref name="seconds"/>.</summary>
        double WavetableNs(WavetableSynthTests.Setup setup, List<SynthEvent> events, int seconds = 4) =>
            WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, setup, events, seconds) * 1e9 / (8.0 * Sr);

        static double SubtractiveNs(List<SynthEvent> events) =>
            BlockCostTests.MicrosecondsPerBlock(events, 3, 2) * 1e3 / (256.0 * 8);

        /// <summary>The cases of the phase, by name; later milestones add theirs.</summary>
        IEnumerable<(string name, Func<double> cost)> Cases()
        {
            yield return ("wavetable Plain, 8 notes, nobody addresses them", () => WavetableNs(WavetableSynthTests.PlainSetup(), WavetableSynthTests.EightHeld()));
            yield return ("subtractive ladder, 8 notes, unison 1, nobody addresses them", () => SubtractiveNs(BlockCostTests.EightLadderNotes(1)));
            // M1 spike S3 (D13): the same notes with factors.
            yield return ("wavetable Plain, 8 notes, a shape of 24 factors with each", () => WavetableNs(WavetableSynthTests.PlainSetup(), WavetableShape()));
            yield return ("wavetable Plain, 8 notes, all 24 factors ramping on each", () => WavetableNs(WavetableSynthTests.PlainSetup(), WavetableMoving()));
            yield return ("wavetable Plain, 8 notes, 16 routes from the modulators to factors", () => WavetableNs(RoutedSetup(), WavetableSynthTests.EightHeld()));
            yield return ("subtractive ladder, 8 notes, unison 1, a shape of 8 factors with each", () => SubtractiveNs(SubtractiveShape()));
            yield return ("subtractive ladder, 8 notes, unison 1, 8 slots from LFO 2 to factors", () => SubtractiveNs(SubtractiveRouted()));
        }

        static float FactorValue(int factor, float sign) =>
            sign * (StageFactors.IsTime((StageFactor)factor) ? 0.5f : 0.3f);

        static List<SynthEvent> WavetableShape()
        {
            List<SynthEvent> e = WavetableSynthTests.EightHeld();
            for (int n = 0; n < 8; n++)
                for (int env = 0; env < 4; env++)
                    for (int f = 0; f < WavetableParameters.StageFactors; f++)
                        e.Add(WavetableEvents.Voice(n, n + 1, WavetableParameters.StageDestination(env, (StageFactor)f), FactorValue(f, 1f), 0));
            return e;
        }

        /// <summary>Every factor of every note sent again every 3200 frames, ramping over the interval (8 × 24 sends each time).</summary>
        static List<SynthEvent> WavetableMoving(int seconds = 4)
        {
            List<SynthEvent> e = WavetableSynthTests.EightHeld();
            int k = 0;
            for (long t = 3200; t < seconds * Sr; t += 3200, k++)
                for (int n = 0; n < 8; n++)
                    for (int env = 0; env < 4; env++)
                        for (int f = 0; f < WavetableParameters.StageFactors; f++)
                            e.Add(WavetableEvents.Voice(t, n + 1, WavetableParameters.StageDestination(env, (StageFactor)f), FactorValue(f, (k & 1) == 0 ? 1f : -1f), 3200));
            return e;
        }

        static WavetableSynthTests.Setup RoutedSetup()
        {
            WavetableSynthTests.Setup s = WavetableSynthTests.PlainSetup();
            for (int m = 0; m < 4; m++) s[WavetableParam.Modulator1Rate + (WavetableParam.Modulator2Kind - WavetableParam.Modulator1Kind) * m] = 2f + m;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                s[WavetableParameters.RouteSource(r)] = (int)WavetableSource.Modulator1 + r % 4;
                s[WavetableParameters.RouteSource(r) + 2] = (int)WavetableParameters.StageDestination(r / 4, (StageFactor)(r % 4));
                s[WavetableParameters.RouteSource(r) + 3] = 0.1f;
            }
            return s;
        }

        static readonly ModDestination[] SubtractiveFactors =
        {
            ModDestination.AmpAttack, ModDestination.AmpDecay, ModDestination.AmpRelease, ModDestination.AmpPeak,
            ModDestination.FilterAttack, ModDestination.FilterDecay, ModDestination.FilterRelease, ModDestination.FilterPeak,
        };

        static List<SynthEvent> SubtractiveShape()
        {
            List<SynthEvent> e = BlockCostTests.EightLadderNotes(1);
            for (int k = 0; k < 8; k++)
                foreach (ModDestination d in SubtractiveFactors)
                    e.Add(SynthEvent.VoiceParameter(k + 1, k + 1, d, d == ModDestination.AmpPeak || d == ModDestination.FilterPeak ? -0.2f : 0.5f, 0));
            return e;
        }

        static List<SynthEvent> SubtractiveRouted()
        {
            List<SynthEvent> e = BlockCostTests.EightLadderNotes(1);
            e.Insert(0, SynthEvent.SetParameter(0, SubtractiveParam.Lfo2RateHz, 3f));
            for (int slot = 0; slot < SubtractiveParameters.ModSlots; slot++)
            {
                e.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotSource(slot), (float)ModSource.Lfo2));
                e.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotDestination(slot), (float)SubtractiveFactors[slot]));
                e.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotAmount(slot), 0.1f));
            }
            return e;
        }

        [Test, Explicit, Category("SoundPerformance"), Timeout(1800000)]
        public void PhaseCosts()
        {
            var cases = new List<(string name, Func<double> cost)>(Cases());
            var best = new double[cases.Count];
            var all = new List<double>[cases.Count];
            for (int i = 0; i < best.Length; i++)
            {
                best[i] = double.MaxValue;
                all[i] = new List<double>();
            }
            // Interleaved rounds, so a slow moment of the machine does not fall on one case only.
            for (int round = 0; round < 5; round++)
                for (int i = 0; i < cases.Count; i++)
                {
                    double ns = cases[i].cost();
                    all[i].Add(ns);
                    best[i] = Math.Min(best[i], ns);
                }
            var lines = new List<string>();
            for (int i = 0; i < cases.Count; i++)
            {
                all[i].Sort();
                lines.Add(Inv($"{cases[i].name}: best {best[i]:F2} ns per note-sample, median {all[i][all[i].Count / 2]:F2}, worst {all[i][all[i].Count - 1]:F2}"));
            }
            Debug.Log("P6 cost:\n" + string.Join("\n", lines));
            Assert.That(best[0], Is.GreaterThan(0));
        }
    }
}
