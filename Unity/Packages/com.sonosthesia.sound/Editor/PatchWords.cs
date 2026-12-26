// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.3, M5).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using static System.FormattableString;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// What the macros of a patch do, measured: each at -1, 0 and 1 on the category's phrase, and all
    /// of the patch's words at 1 together. The renders run on every core, the instruments being made
    /// and freed on the calling thread.
    /// </summary>
    public static class PatchWords
    {
        /// <summary>A change this many times the smallest that counts says that a word does what it means.</summary>
        public const double Moves = 1;

        public sealed class Reading
        {
            public int macro;
            public string name;
            public SoundDescription down, rest, up;
            public bool IsWord => SoundWords.IsWord(name);
            /// <summary>How much more of its word the macro gives at 1 than at 0, and at -1 than at 0, in steps that count.</summary>
            public double Up => More(name, rest, up);
            public double Down => More(name, rest, down);
        }

        public sealed class PatchReading
        {
            public SynthPatch patch;
            public string phrase;
            public SoundDescription rest, together;
            public readonly List<Reading> macros = new List<Reading>();
        }

        static double Octaves(double from, double to) => Math.Log(Math.Max(to, 1) / Math.Max(from, 1), 2);
        static double Farther(double a, double b) => Math.Abs(a) >= Math.Abs(b) ? a : b;
        /// <summary>The first that counts, or the farthest when none does.</summary>
        static double First(double a, double b, double c) => Math.Abs(a) >= Moves ? a : Math.Abs(b) >= Moves ? b : Math.Abs(c) >= Moves ? c : Farther(Farther(a, b), c);
        /// <summary>A time that was never reached is the longest.</summary>
        static double Time(double ms) => ms < 0 ? StandardPhrases.Tail * 1000.0 / StandardPhrases.Sr : ms;

        /// <summary>
        /// How much more of a word one sound has than another, 1 being the smallest change that counts:
        /// a tenth of an octave of the centroid for brightness, and so on. 0 for a name that is no word.
        /// </summary>
        public static double More(string word, SoundDescription from, SoundDescription to)
        {
            double brighter = Octaves(from.centroidHz, to.centroidHz) / 0.1;
            switch (SoundWords.IndexOf(word))
            {
                case 0: return brighter;
                // Rougher, or brighter by the harmonics it adds: either will do, and on the way down neither may rise.
                case 1: return Math.Max((to.roughness - from.roughness) / 0.01, brighter);
                case 2: return Farther((to.motion - from.motion) / 0.05, (to.swayDb - from.swayDb) / 0.5);
                // The noise itself, not its share: a sound that is all noise can still have more of it.
                case 3: return (to.noiseDb + to.rmsDb - from.noiseDb - from.rmsDb) / 1.5;
                case 4: return (to.lowDb - from.lowDb) / 1;
                // How long it goes on is the plainest sign; the peak of a resonance next, and the tail when neither moved.
                case 5: return First(Octaves(Time(from.decayMs), Time(to.decayMs)) / 0.2, (to.resonanceDb - from.resonanceDb) / 1, (to.tailDb - from.tailDb) / 2);
                case 6: return Farther((to.tailDb - from.tailDb) / 2, (to.width - from.width) / 2);
                default: return 0;
            }
        }

        sealed class Job
        {
            public SynthPatch patch;
            public Phrase phrase;
            public List<SynthEvent> events;
            public Action<SoundDescription> done;
            public WavetablePlayer wavetable;
            public SemiModularPlayer semi;
        }

        static int MacroParameter(SynthPatch patch, int macro) => patch.IsSemiModular ? SemiModularParameters.Macro1 + macro : (int)WavetableParam.Macro1 + macro;

        public static List<PatchReading> Measure(IEnumerable<SynthPatch> patches, WavetableSet tables, SampleSet samples)
        {
            var readings = new List<PatchReading>();
            var jobs = new List<Job>();
            foreach (SynthPatch patch in patches)
            {
                Phrase phrase = StandardPhrases.ForCategory(patch.Category);
                var reading = new PatchReading { patch = patch, phrase = phrase.name };
                readings.Add(reading);

                void Add(Action<SoundDescription> done, params (int macro, float value)[] held)
                {
                    List<SynthEvent> events = phrase.Events();
                    foreach (var (macro, value) in held) events.Insert(0, SemiModularEvents.Set(0, MacroParameter(patch, macro), value));
                    jobs.Add(new Job { patch = patch, phrase = phrase, events = events, done = done });
                }

                Add(d => reading.rest = d);
                var words = new List<(int, float)>();
                for (int m = 0; m < 8; m++)
                {
                    string name = patch.MacroName(m);
                    if (name == null) continue;
                    var r = new Reading { macro = m, name = name };
                    reading.macros.Add(r);
                    Add(d => r.down = d, (m, -1f));
                    Add(d => r.rest = d, (m, 0f));
                    Add(d => r.up = d, (m, 1f));
                    if (r.IsWord) words.Add((m, 1f));
                }
                Add(d => reading.together = d, words.ToArray());
            }

            int batch = Math.Max(1, Environment.ProcessorCount - 1) * 2;
            for (int first = 0; first < jobs.Count; first += batch)
            {
                List<Job> now = jobs.GetRange(first, Math.Min(batch, jobs.Count - first));
                try
                {
                    foreach (Job j in now)
                        if (j.patch.IsSemiModular) j.semi = new SemiModularPlayer(j.patch, tables, samples);
                        else j.wavetable = new WavetablePlayer(j.patch, tables);
                    Parallel.ForEach(now, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, Run);
                }
                finally
                {
                    foreach (Job j in now)
                    {
                        j.semi?.Dispose();
                        j.wavetable?.Dispose();
                    }
                }
            }
            return readings;
        }

        static unsafe void Run(Job j)
        {
            var left = new float[j.phrase.frames];
            var right = new float[j.phrase.frames];
            if (j.semi != null) j.semi.Render(j.events, left, right);
            else j.wavetable.Render(j.events, left, right);
            j.done(SoundDescriptors.Describe(left, right, j.phrase.notes, PatchRenderer.SampleRate, j.semi != null ? j.semi.synth->LimitedFrames : j.wavetable.synth->LimitedFrames));
        }

        /// <summary>The readings as lines: for each macro how each of the seven words changes at 1 and at -1, in steps that count.</summary>
        public static IEnumerable<string> Lines(PatchReading p)
        {
            yield return Invariant($"## {p.patch.name} [{p.patch.Category}, {p.patch.Energy}] {p.phrase}: {p.rest}");
            foreach (Reading r in p.macros)
            {
                string Side(SoundDescription d) => string.Join(" ", SoundWords.All.Select(w => Invariant($"{w.Substring(0, 3)} {More(w, r.rest, d):+0.0;-0.0;0}"))) +
                                                   Invariant($" rms {d.rmsDb:F1} pk {d.peakDb:F1}{(d.limitedFrames > 0 ? " LIMITED" : "")}");
                yield return Invariant($"  {r.macro + 1} {r.name,-12} up: {Side(r.up)}");
                yield return Invariant($"  {"",-14} dn: {Side(r.down)}");
            }
            if (p.macros.Any(r => r.IsWord)) yield return Invariant($"  words together: rms {p.together.rmsDb:F1} dB, peak {p.together.peakDb:F1} dB, limited {p.together.limitedFrames}");
        }
    }
}
