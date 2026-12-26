// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.11, S1 and S3).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// What a note's own amounts of the macros cost (S1), and whether the path to the audio thread
    /// carries forty contributions a frame beside eight notes that stream all their macros (S3).
    /// Explicit: the figures are read by hand, and are in the Design of Virtual Instrument.
    /// </summary>
    public class VoiceMacroSpikes
    {
        const int Seconds = 3, Interval = 800;

        static SynthEvent Own(long time, int id, int macro, float amount, int ramp) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = id, parameter = VoiceMacros.FirstDestination + macro, value0 = amount, value1 = ramp };

        /// <summary>The notes with every macro of their own: held (sent once), or sent again every frame of 60 a second and ramping all the time.</summary>
        static List<SynthEvent> With(IEnumerable<SynthEvent> notes, int macros, bool moving)
        {
            var e = new List<SynthEvent>(notes);
            for (int n = 0; n < 8; n++)
                for (int m = 0; m < macros; m++) e.Add(Own(n + 1, n + 1, m, 0.2f, 0));
            for (long t = Interval; moving && t < Seconds * PatchRenderer.SampleRate; t += Interval)
                for (int n = 0; n < 8; n++)
                    for (int m = 0; m < macros; m++) e.Add(Own(t, n + 1, m, t / Interval % 2 == 0 ? 0.2f : -0.2f, Interval));
            return e;
        }

        /// <summary>Nanoseconds per note-sample of a player's render, its making left out.</summary>
        static double Ns(IDisposable player, Action<IEnumerable<SynthEvent>, float[], float[]> render, IEnumerable<SynthEvent> events)
        {
            using (player)
            {
                var l = new float[Seconds * PatchRenderer.SampleRate];
                var r = new float[l.Length];
                var watch = Stopwatch.StartNew();
                render(events, l, r);
                return watch.Elapsed.TotalMilliseconds * 1e6 / (8.0 * l.Length);
            }
        }

        [Test, Explicit, Category("SoundPerformance"), Timeout(1200000)] // Virtual Instrument phase 4, S1
        public void WhatANotesOwnMacrosCost()
        {
            WavetableSet set = FactoryWavetables.CreateInMemory();
            SampleSet samples = FactorySamples.CreateInMemory();
            var cases = new List<(string name, Func<List<SynthEvent>, double> cost, List<SynthEvent> notes, int macros)>();
            try
            {
                SynthPatch Factory(string instrument, string name) => FactoryWavetables.FactoryPatches(instrument).First(p => p.patch.name == name).patch;
                foreach (string name in new[] { "Drift Strings", "Glass Lead", "Fold Bass" })
                {
                    SynthPatch patch = Factory(SynthPatch.WavetableInstrument, name);
                    cases.Add(("wavetable, " + name, e => { var p = new WavetablePlayer(patch, set); return Ns(p, p.Render, e); }, WavetableSynthTests.EightHeld(), WavetableParameters.Macros));
                }
                foreach (string name in new[] { "Bell Jar", "Broken Radio", "Machine Song" })
                {
                    SynthPatch patch = Factory(SynthPatch.SemiModularInstrument, name);
                    cases.Add(("semi-modular, " + name, e => { var p = new SemiModularPlayer(patch, set, samples); return Ns(p, p.Render, e); }, WavetableSynthTests.EightHeld(), SemiModularParameters.Macros));
                }
                List<SynthEvent> ladder = BlockCostTests.EightLadderNotes(1);
                for (int k = 0; k < SubtractiveParameters.Macros; k++)
                {
                    ladder.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotSource(k), (float)(ModSource.Macro1 + k)));
                    ladder.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotDestination(k), (float)ModDestination.Cutoff));
                    ladder.Insert(0, SynthEvent.SetParameter(0, SubtractiveParameters.SlotAmount(k), 0.1f));
                }
                cases.Add(("subtractive, ladder, four slots", e => BlockCostTests.MicrosecondsPerBlock(e, Seconds, 1) * 1e3 / (256.0 * 8), ladder, SubtractiveParameters.Macros));

                var best = new double[cases.Count, 3];
                for (int i = 0; i < cases.Count; i++)
                    for (int k = 0; k < 3; k++) best[i, k] = double.MaxValue;
                // Interleaved rounds, so a slow moment of the machine does not fall on one case only.
                for (int round = 0; round < 5; round++)
                    for (int i = 0; i < cases.Count; i++)
                        for (int k = 0; k < 3; k++)
                            best[i, k] = Math.Min(best[i, k], cases[i].cost(k == 0 ? new List<SynthEvent>(cases[i].notes) : With(cases[i].notes, cases[i].macros, k == 2)));
                var text = new System.Text.StringBuilder("ns per note-sample, best of 5\tnone\theld\tmoving\n");
                for (int i = 0; i < cases.Count; i++)
                    text.AppendLine(Inv($"{cases[i].name} ({cases[i].macros} macros)\t{best[i, 0]:F1}\t{best[i, 1]:F1} ({100 * (best[i, 1] / best[i, 0] - 1):+0.0;-0.0} %)\t{best[i, 2]:F1} ({100 * (best[i, 2] / best[i, 0] - 1):+0.0;-0.0} %)"));
                Directory.CreateDirectory("Temp/SoundPerformance");
                File.WriteAllText("Temp/SoundPerformance/voice_macros.tsv", text.ToString());
                Debug.Log("P4 S1, a note's own macros\n" + text);
            }
            finally
            {
                Object.DestroyImmediate(set);
                Object.DestroyImmediate(samples);
            }
        }

        [UnityTest, Explicit, Category("SoundPerformance"), Timeout(600000)] // Virtual Instrument phase 4, S3
        public IEnumerator FortyContributionsAFrameBesideEightStreamedVoices()
        {
            const int contributions = 40;
            var results = new List<StreamCapacityTests.Level>();
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            int[] shared = null;
            int perVoice = SubtractiveParameters.Macros + SubtractiveVoice.OffsetCount;
            // Every frame: each of the eight notes its macros and all its offsets, then the shared parameters.
            yield return StreamCapacityTests.Run(new[] { 8 * perVoice, 8 * perVoice + contributions }, 8f, results, sender => sender.send = (s, id, k, v) =>
            {
                if (k < SubtractiveParameters.Macros) s.StreamVoiceMacro(id, k, 0.2f * v);
                else if (k < perVoice) s.StreamVoiceParameter(id, (ModDestination)(1 + k - SubtractiveParameters.Macros), 0.1f * v);
                else
                {
                    shared ??= Enumerable.Range(0, s.SharedParameterCount).Where(s.CanContribute).Where(p => p != (int)P.MasterGainDb).Take(contributions).ToArray();
                    int at = (k - perVoice) * 8 + Array.IndexOf(sender.voices, id);
                    s.StreamContribution(shared[at], 0.1f * v);
                }
            });
            yield return new ExitPlayMode();
            Assert.That(shared, Has.Length.EqualTo(contributions));
            foreach (StreamCapacityTests.Level r in results)
            {
                Debug.Log("P4 S3: " + r);
                Assert.That(r.events, Is.GreaterThan(r.perFrame * 200), r.ToString());
                Assert.That(r.refused + r.dropped + r.late, Is.EqualTo(0), r.ToString());
            }
        }
    }
}
