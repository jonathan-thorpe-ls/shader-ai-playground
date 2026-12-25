// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 7 plan, M0).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// What eight held notes of each wavetable patch of the project cost (phase 7, M0): the cost
    /// that a scene pays, beside the made-up configurations of <c>ThreeBudgets</c>. The render
    /// calls alone, on one core, the best of three runs.
    /// </summary>
    public class PatchCostTests
    {
        /// <summary>The heaviest patch at eight notes renders at least this many times faster than real time (plan D5, on the Mac of D6).</summary>
        public const double MinTimesRealTime = 4;

        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)]
        public void EightNotesOfEveryPatch()
        {
            var rows = new List<(string name, double first, double held)>();
            WithTables((set, tables) =>
            {
                List<SynthEvent> eight = WavetableSynthTests.EightHeld();
                WavetableSynthTests.EngineSecondsPerSecond(tables, WavetableSynthTests.PlainSetup(), eight, 2);
                foreach (SynthPatch patch in Patches())
                {
                    float[] values = patch.ResolveWavetable(set, out _, out _);
                    var setup = new WavetableSynthTests.Setup();
                    for (int p = 0; p < WavetableParameters.Count; p++) setup[(WavetableParam)p] = values[p];
                    // The first second has all eight notes sounding, also for a patch whose notes die away.
                    rows.Add((patch.name, WavetableSynthTests.EngineSecondsPerSecond(tables, setup, eight, 1),
                        WavetableSynthTests.EngineSecondsPerSecond(tables, setup, eight, 5)));
                }
            });

            var text = new StringBuilder("patch\tns per note-sample, first second\ttimes real time\tns, five seconds\ttimes real time\n");
            foreach (var (name, first, held) in rows.OrderByDescending(r => r.first))
                text.AppendLine(Inv($"{name}\t{first * 1e9 / 48000 / 8:F1}\t{1 / first:F1}\t{held * 1e9 / 48000 / 8:F1}\t{1 / held:F1}"));
            Directory.CreateDirectory("Temp/SoundPerformance");
            File.WriteAllText("Temp/SoundPerformance/patch_costs.tsv", text.ToString());
            Debug.Log("Cost of eight notes of every wavetable patch\n" + text);
            Assert.That(rows.Count, Is.GreaterThanOrEqualTo(32));
            var (slowest, cost, _) = rows.OrderByDescending(r => r.first).First();
            Assert.That(1 / cost, Is.GreaterThanOrEqualTo(MinTimesRealTime), slowest);
        }

        /// <summary>
        /// The same for the semi-modular instrument (phase 8 plan §7): eight held notes of each of
        /// its patches, in the first second and in the tenth, when all that enters slowly has entered.
        /// </summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(1200000)]
        public void EightNotesOfEverySemiModularPatch()
        {
            WavetableSet set = FactoryWavetables.CreateInMemory();
            SampleSet samples = FactorySamples.CreateInMemory();
            var rows = new List<(string name, double first, double tenth)>();
            try
            {
                foreach (var (_, patch) in FactoryWavetables.FactoryPatches(SynthPatch.SemiModularInstrument))
                {
                    double first = double.MaxValue, tenth = double.MaxValue;
                    var l = new float[PatchRenderer.SampleRate];
                    var r = new float[PatchRenderer.SampleRate];
                    for (int run = 0; run < 3; run++)
                    {
                        using var player = new SemiModularPlayer(patch, set, samples);
                        for (int second = 0; second < 10; second++)
                        {
                            List<SynthEvent> events = second == 0 ? WavetableSynthTests.EightHeld() : new List<SynthEvent>();
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            player.Render(events, l, r);
                            double s = watch.Elapsed.TotalSeconds;
                            if (second == 0) first = Math.Min(first, s);
                            if (second == 9) tenth = Math.Min(tenth, s);
                        }
                    }
                    rows.Add((patch.name, first, tenth));
                }
            }
            finally
            {
                Object.DestroyImmediate(set);
                Object.DestroyImmediate(samples);
            }
            var text = new StringBuilder("patch\tns per note-sample, first second\ttimes real time\tns, tenth second\ttimes real time\n");
            foreach (var (name, first, tenth) in rows.OrderByDescending(r => Math.Max(r.first, r.tenth)))
                text.AppendLine(Inv($"{name}\t{first * 1e9 / 48000 / 8:F1}\t{1 / first:F1}\t{tenth * 1e9 / 48000 / 8:F1}\t{1 / tenth:F1}"));
            Directory.CreateDirectory("Temp/SoundPerformance");
            File.WriteAllText("Temp/SoundPerformance/semi_modular_patch_costs.tsv", text.ToString());
            Debug.Log("Cost of eight notes of every semi-modular patch\n" + text);
            var (slowest, a, b) = rows.OrderByDescending(r => Math.Max(r.first, r.tenth)).First();
            Assert.That(1 / Math.Max(a, b), Is.GreaterThanOrEqualTo(MinTimesRealTime), slowest);
        }

        /// <summary>
        /// Where the cost of the four heaviest patches goes (phase 7, M5): each without its
        /// oscillators, without its filters, and without both. Rendering the unison parts in four
        /// lanes could at most take three quarters of what is left without oscillators, whose
        /// table reads stay one by one; the plan (§7.4) drops it under a quarter of the whole.
        /// </summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)]
        public void WhereTheHeaviestPatchesSpend()
        {
            var lines = new List<string>();
            WithTables((set, tables) =>
            {
                List<SynthEvent> eight = WavetableSynthTests.EightHeld();
                double Ns(WavetableSynthTests.Setup setup) =>
                    Enumerable.Range(0, 3).Min(_ => WavetableSynthTests.EngineSecondsPerSecond(tables, setup, eight, 1)) * 1e9 / 48000 / 8;
                WavetableSynthTests.EngineSecondsPerSecond(tables, WavetableSynthTests.PlainSetup(), eight, 2);
                foreach (SynthPatch patch in Patches().Where(p => p.name is "Drift Strings" or "Metal Swarm" or "Vowel Pad" or "Noise Pad"))
                {
                    WavetableSynthTests.Setup Without(bool oscillators, bool filters)
                    {
                        float[] values = patch.ResolveWavetable(set, out _, out _);
                        var setup = new WavetableSynthTests.Setup();
                        for (int p = 0; p < WavetableParameters.Count; p++) setup[(WavetableParam)p] = values[p];
                        if (oscillators) setup[WavetableParam.Osc1Level] = setup[WavetableParam.Osc2Level] = setup[WavetableParam.Osc3Level] = 0f;
                        if (filters) setup[WavetableParam.Filter1Type] = setup[WavetableParam.Filter2Type] = (int)WavetableFilterType.Off;
                        return setup;
                    }
                    double whole = Ns(Without(false, false)), noOscillators = Ns(Without(true, false));
                    double noFilters = Ns(Without(false, true)), neither = Ns(Without(true, true));
                    lines.Add(Inv($"{patch.name}: {whole:F1} ns; no oscillators {noOscillators:F1}; no filters {noFilters:F1}; neither {neither:F1}; four lanes save at most {75 * noOscillators / whole:F0} %"));
                }
            });
            Debug.Log("P7M5 the heaviest patches (ns per note-sample, eight notes):\n" + string.Join("\n", lines));
            Assert.That(lines.Count, Is.EqualTo(4));
        }

        delegate void TablesUser(WavetableSet set, WavetableDescriptor[] tables);

        /// <summary>Runs <paramref name="use"/> with the factory tables loaded.</summary>
        static void WithTables(TablesUser use)
        {
            WavetableSet set = FactoryWavetables.CreateInMemory();
            var acquired = new List<WavetableAsset>();
            try
            {
                var tables = new WavetableDescriptor[Math.Min(set.Count, WavetableParameters.TableSlots)];
                for (int i = 0; i < tables.Length; i++)
                    if (set.tables[i] != null && WavetableStore.Acquire(set.tables[i], out WavetableDescriptor d))
                    {
                        tables[i] = d;
                        acquired.Add(set.tables[i]);
                    }
                use(set, tables);
            }
            finally
            {
                foreach (WavetableAsset a in acquired) WavetableStore.Release(a);
                Object.DestroyImmediate(set);
            }
        }

        /// <summary>Every patch of the wavetable instrument under <c>Assets</c> and the packages, the factory's and other sections'.</summary>
        static IEnumerable<SynthPatch> Patches()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:TextAsset"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".json") || !path.Contains("/Patches/")) continue;
                SynthPatch patch = null;
                try { patch = SynthPatch.FromJson(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text); }
                catch (Exception) { /* another section's JSON */ }
                if (patch != null && patch.instrument == SynthPatch.WavetableInstrument) yield return patch;
            }
        }
    }
}
