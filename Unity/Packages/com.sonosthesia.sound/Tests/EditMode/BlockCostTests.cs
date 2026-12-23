// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §3, rule 3).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The block cost of eight ladder notes (phase 4 plan §3, rule 3): a voice nobody addresses
    /// costs nothing new. Rendered offline through the Burst entry point in 256-frame host blocks,
    /// the best of several runs, interleaved, in microseconds per block. Each engine milestone runs
    /// it and compares with the figure M0 recorded. Logged as <c>P4 cost</c> lines; it asserts only
    /// that the render is faster than real time, since the figure varies from run to run.
    /// </summary>
    public unsafe class BlockCostTests
    {
        const int Sr = 48000;
        const int HostBlock = 256;

        static SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);

        /// <summary>Eight held ladder notes, as phase 3's speed cases (M14), at a unison count.</summary>
        public static List<SynthEvent> EightLadderNotes(int unison)
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, (float)SynthFilterType.LadderLowPass),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f),
                Set(P.UnisonVoices, unison), Set(P.UnisonDetuneCents, 20f), Set(P.UnisonSpread, 0.7f),
            };
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            return events;
        }

        /// <summary>Microseconds per host block, the best of <paramref name="runs"/> renders of <paramref name="seconds"/>.</summary>
        public static double MicrosecondsPerBlock(List<SynthEvent> events, int seconds = 5, int runs = 5)
        {
            int frames = seconds * Sr;
            var l = new float[frames];
            var r = new float[frames];
            double best = double.MaxValue;
            for (int run = 0; run <= runs; run++)
            {
                SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
                try
                {
                    var watch = Stopwatch.StartNew();
                    fixed (float* pl = l)
                    fixed (float* pr = r)
                        OfflineRenderer.RenderStereo(synth, events, pl, pr, frames, HostBlock);
                    double elapsed = watch.Elapsed.TotalSeconds;
                    // The first run warms the code up and is not counted.
                    if (run > 0) best = Math.Min(best, elapsed);
                }
                finally { SubtractiveSynth.Destroy(synth); }
            }
            return best * 1e6 / (frames / (double)HostBlock);
        }

        /// <summary>The cases each milestone measures: eight ladder notes at unison 1 and 4 with nobody addressing them.</summary>
        public static IEnumerable<(string name, List<SynthEvent> events)> Cases()
        {
            yield return ("8 ladder notes, unison 1", EightLadderNotes(1));
            yield return ("8 ladder notes, unison 4", EightLadderNotes(4));
        }

        [Test, Category("SoundPerformance")]
        public void EightLadderNotes()
        {
            double blockUs = HostBlock * 1e6 / Sr;
            var lines = new List<string>();
            var cases = new List<(string name, List<SynthEvent> events)>(Cases());
            var best = new double[cases.Count];
            for (int i = 0; i < best.Length; i++) best[i] = double.MaxValue;
            // Interleaved rounds, so a slow moment of the machine does not fall on one case only.
            for (int round = 0; round < 3; round++)
                for (int i = 0; i < cases.Count; i++)
                    best[i] = Math.Min(best[i], MicrosecondsPerBlock(cases[i].events, 3, 2));
            for (int i = 0; i < cases.Count; i++)
                lines.Add(FormattableString.Invariant($"{cases[i].name}: {best[i]:F1} us per 256-frame block ({100 * best[i] / blockUs:F2} % of a block)"));
            Debug.Log("P4 cost: " + string.Join("; ", lines));
            foreach (double b in best) Assert.That(b, Is.LessThan(blockUs));
        }

        /// <summary>
        /// What addressing costs (phase 4, M3): eight notes of a busy patch (pulse, ladder, a slot on
        /// the cutoff), without offsets and with all ten offsets moving every 800 frames, interleaved.
        /// </summary>
        [Test, Category("SoundPerformance")]
        public void TenOffsetsMoving()
        {
            double blockUs = HostBlock * 1e6 / Sr;
            var cases = new List<(string name, List<SynthEvent> events)>
            {
                ("busy patch, unison 1, no offsets", VoiceParameterTests.Streamed(1, 8, 3 * Sr, offsets: false)),
                ("busy patch, unison 1, ten offsets moving", VoiceParameterTests.Streamed(1, 8, 3 * Sr)),
                ("busy patch, unison 4, no offsets", VoiceParameterTests.Streamed(4, 8, 3 * Sr, offsets: false)),
                ("busy patch, unison 4, ten offsets moving", VoiceParameterTests.Streamed(4, 8, 3 * Sr)),
            };
            var best = new double[cases.Count];
            for (int i = 0; i < best.Length; i++) best[i] = double.MaxValue;
            for (int round = 0; round < 3; round++)
                for (int i = 0; i < cases.Count; i++)
                    best[i] = Math.Min(best[i], MicrosecondsPerBlock(cases[i].events, 3, 2));
            var lines = new List<string>();
            for (int i = 0; i < cases.Count; i++)
                lines.Add(FormattableString.Invariant($"{cases[i].name}: {best[i]:F1} us per 256-frame block ({100 * best[i] / blockUs:F2} % of a block)"));
            Debug.Log("P4 cost: " + string.Join("; ", lines));
            foreach (double b in best) Assert.That(b, Is.LessThan(blockUs));
        }
    }
}
