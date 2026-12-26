// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.10, M11): the descriptor harness over the factory patches.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The factory patches measured (phase 5 plan §5.10, M11): every wavetable patch is healthy, at
    /// its level, inside its category's window and its energy band, routes note X and note Y,
    /// names at least four macros that each change a descriptor of P5, and is not too near
    /// another. The thresholds below were fixed at M11 on the first eight patches.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class FactoryPatchTests
    {
        // ---------------------------------------------------------------- thresholds (fixed at M11)

        /// <summary>Held RMS on the category's phrase, dBFS.</summary>
        public const double MinRmsDb = -30, MaxRmsDb = -20;
        public const double MaxPeakDb = -6, MaxSweepPeakDb = -3;
        /// <summary>Energy bands on P1: calm under this roughness (and at most 1500 Hz), charged over the other (or at least 3000 Hz).</summary>
        public const double CalmRoughness = 0.01, ChargedRoughness = 0.04;
        public const double CalmMaxCentroidHz = 1500, ChargedMinCentroidHz = 3000;
        /// <summary>A macro must change one descriptor of P5 by at least this much against the macro held at 0.</summary>
        public const double MacroCentroidOctaves = 0.1, MacroMotionOctaves = 0.05, MacroRmsDb = 1.0, MacroWidthDb = 2.0, MacroRoughness = 0.01, MacroLowShare = 0.05;
        /// <summary>The nearest two patches' distance on the normalised descriptors of P1.</summary>
        public const double MinDistance = 0.5;
        public const double MaxDc = 0.01;

        /// <summary>
        /// A note held 24 s must, after ten, come to a colour this far (dB) from any it had before, to
        /// count as evolving; and at least this many of the 32 semi-modular patches do (phase 8 plan §5.7).
        /// </summary>
        public const double NewColourDb = 3;

        /// <summary>
        /// With a macro at -1 a patch may be this quiet and no quieter (Virtual Instrument phase 4 plan §5.3, M5): 12 dB under
        /// the window it is held to at rest.
        /// </summary>
        public const double MinRmsBelowRestDb = MinRmsDb - 12;
        /// <summary>The words a patch has beside <c>brightness</c>, at least (that plan's D11).</summary>
        public const int MinOtherWords = 2;
        public const int MinEvolving = 10;

        WavetableSet _set;
        SampleSet _samples;

        [OneTimeSetUp]
        public void LoadSet()
        {
            _set = FactoryWavetables.CreateInMemory();
            _samples = FactorySamples.CreateInMemory();
        }

        [OneTimeTearDown]
        public void FreeSet()
        {
            if (_set != null) Object.DestroyImmediate(_set);
            if (_samples != null) Object.DestroyImmediate(_samples);
        }

        // ---------------------------------------------------------------- measuring

        /// <summary>What the harness measured of one patch.</summary>
        public sealed class Measured
        {
            public string name, category, energy, measuredEnergy;
            public SoundDescription p1, own;
            public readonly List<string> failures = new List<string>();
            public readonly List<string> macros = new List<string>();
            public double[] vector;
            public string window;
            public string evolution = "";
            public bool evolves;

            public string Line() => Inv($"{name} [{category}, {energy}, measured {measuredEnergy}]: own phrase {own}; P1 {p1}; window {window};{evolution} macros {string.Join(", ", macros)}") +
                                    (failures.Count > 0 ? " FAILS: " + string.Join("; ", failures) : "");
        }

        static Phrase Spaced(string name, float[] pitches, int spacing, int hold)
        {
            var p = new Phrase { name = name, frames = StandardPhrases.Lead + pitches.Length * spacing + StandardPhrases.Tail };
            for (int k = 0; k < pitches.Length; k++)
            {
                long start = StandardPhrases.Lead + (long)k * spacing;
                p.notes.Add(new PhraseNote(k + 1, start, start + hold, pitches[k], 0.8f));
            }
            return p;
        }

        static readonly float[] LinePitches = { 48, 51, 55, 58, 60, 63, 67, 72 };

        /// <summary>For each note, its envelope's level <paramref name="afterMs"/> after its start under its peak (dB, positive).</summary>
        static double[] DropsAfter(PatchRender r, Phrase phrase, int afterMs)
        {
            var mid = new float[r.left.Length];
            for (int i = 0; i < mid.Length; i++) mid[i] = 0.5f * (r.left[i] + r.right[i]);
            double[] env = SoundDescriptors.Envelope(mid, PatchRenderer.SampleRate, out int hop);
            var drops = new double[phrase.notes.Count];
            for (int k = 0; k < phrase.notes.Count; k++)
            {
                int s = (int)(phrase.notes[k].start / hop);
                double peak = 0;
                for (int i = s; i < Math.Min(env.Length, s + 100); i++) peak = Math.Max(peak, env[i]);
                int at = Math.Min(env.Length - 1, s + afterMs);
                drops[k] = 20 * Math.Log10(Math.Max(peak, 1e-12) / Math.Max(env[at], 1e-12));
            }
            return drops;
        }

        static string Classify(SoundDescription d)
        {
            if (d.roughness > ChargedRoughness || d.centroidHz >= ChargedMinCentroidHz) return "Charged";
            if (d.roughness < CalmRoughness && d.centroidHz <= CalmMaxCentroidHz) return "Calm";
            return "Flowing";
        }

        PatchPlayer Player(SynthPatch patch) => patch.IsSemiModular ? new SemiModularPatchPlayer(patch, _set, _samples) : new WavetablePatchPlayer(patch, _set);

        Measured Measure(SynthPatch patch, PatchWords.PatchReading reading)
        {
            PatchPlayer player = Player(patch);
            var m = new Measured { name = patch.name, category = patch.Category, energy = patch.Energy };
            m.failures.AddRange(player.problems);
            if (m.category == "") m.failures.Add("no category tag");
            if (m.energy == "") m.failures.Add("no energy tag");

            // Playable in real time: note X and Y routed, at least four named macros, each routed.
            if (!player.NoteXMoves) m.failures.Add("note X not routed");
            if (!player.NoteYMoves) m.failures.Add("note Y not routed");
            var named = new List<int>();
            for (int k = 0; k < PatchPlayer.Macros; k++)
                if (patch.MacroName(k) != null) named.Add(k);
            if (named.Count < 4) m.failures.Add(Inv($"{named.Count} named macros"));
            CheckWords(m, patch, reading);

            Phrase own = StandardPhrases.ForCategory(m.category);
            PatchRender ownRender = player.Render(own);
            PatchRender p1 = own.name == "P1" ? ownRender : player.Render(StandardPhrases.P1());
            m.own = ownRender.description;
            m.p1 = p1.description;
            // Energy on P1, a held note, except for percussion: its hit is over long before P1's
            // note ends, so P1 measures mostly silence; its own phrase (P3) is the one heard (M11).
            m.measuredEnergy = Classify(m.category == "Percussion" ? m.own : m.p1);

            // Health and level.
            foreach (PatchRender r in new[] { ownRender, p1 })
            {
                if (r.description.nonFinite > 0) m.failures.Add(Inv($"{r.phrase}: {r.description.nonFinite} non-finite"));
                if (Math.Abs(r.description.dc) > MaxDc) m.failures.Add(Inv($"{r.phrase}: dc {r.description.dc:E1}"));
            }
            if (m.own.rmsDb < MinRmsDb || m.own.rmsDb > MaxRmsDb) m.failures.Add(Inv($"{own.name} RMS {m.own.rmsDb:F1} dB"));
            if (m.own.peakDb > MaxPeakDb) m.failures.Add(Inv($"{own.name} peak {m.own.peakDb:F1} dB"));
            if (m.measuredEnergy != m.energy) m.failures.Add(Inv($"energy measured {m.measuredEnergy}, tagged {m.energy}"));

            // The category's window.
            SoundDescription d = m.own;
            switch (m.category)
            {
                case "Bass":
                {
                    m.window = Inv($"low share {d.lowShare:F2}, attack {d.attackMs:F1} ms, {(player.IsPoly ? "poly" : "one note at a time")}");
                    if (d.lowShare < 0.5 || d.attackMs < 0 || d.attackMs > 30 || player.IsPoly) m.failures.Add("outside the Bass window");
                    break;
                }
                case "Lead":
                {
                    bool bends = player.NoteXBends;
                    m.window = Inv($"attack {d.attackMs:F1} ms, centroid {d.centroidHz:F0} Hz, note X bends {bends}");
                    if (d.attackMs < 0 || d.attackMs > 30 || d.centroidHz < 1000 || !bends) m.failures.Add("outside the Lead window");
                    break;
                }
                case "Pad":
                    m.window = Inv($"attack {d.attackMs:F0} ms, release {d.releaseMs:F0} ms, width {d.width:F1} dB");
                    if (d.attackMs < 150 || d.releaseMs < 500 || d.width <= -12) m.failures.Add("outside the Pad window");
                    break;
                case "Pluck":
                {
                    // Held or not: the line with each note held up to the next, and with the notes short.
                    Phrase held = Spaced("P3 held", LinePitches, StandardPhrases.Sr / 2, StandardPhrases.Sr / 2 - 1);
                    double[] dropsHeld = DropsAfter(player.Render(held), held, 480);
                    double[] dropsShort = DropsAfter(ownRender, own, 480);
                    double least = Math.Min(dropsHeld.Min(), dropsShort.Min());
                    m.window = Inv($"attack {d.attackMs:F1} ms, least drop at 480 ms {least:F1} dB (held {dropsHeld.Min():F1}, short {dropsShort.Min():F1})");
                    if (d.attackMs < 0 || d.attackMs > 15 || least < 12) m.failures.Add("outside the Pluck window");
                    break;
                }
                case "Motion":
                {
                    bool source = player.HasRhythm;
                    m.window = Inv($"motion {m.p1.motion:F3} oct, from steps or a looping envelope {source}");
                    if (m.p1.motion < 0.4 || !source) m.failures.Add("outside the Motion window");
                    break;
                }
                case "Drone":
                {
                    Phrase long20 = StandardPhrases.Held("P1 20 s", 48f, 20 * StandardPhrases.Sr);
                    PatchRender r = player.Render(long20);
                    long end = long20.notes[0].end;
                    double[] track = SoundDescriptors.CentroidTrack(r.left, r.right, end - 5 * StandardPhrases.Sr, end, PatchRenderer.SampleRate);
                    double[] oct = track.Where(c => !double.IsNaN(c)).Select(c => Math.Log(c, 2)).ToArray();
                    double mean = oct.Length > 0 ? oct.Average() : 0;
                    double sd = oct.Length > 0 ? Math.Sqrt(oct.Sum(x => (x - mean) * (x - mean)) / oct.Length) : 0;
                    int crossings = 0;
                    for (int i = 1; i < oct.Length; i++)
                        if (Math.Sign(oct[i] - mean) != Math.Sign(oct[i - 1] - mean)) crossings++;
                    // Crossing the mean at most five times in five seconds: slower than 0.5 Hz.
                    m.window = Inv($"last 5 s of 20: centroid sd {sd:F3} oct, {crossings} crossings of its mean");
                    if (sd < 0.02 || crossings > 5) m.failures.Add("outside the Drone window");
                    break;
                }
                case "Percussion":
                {
                    Phrase hits = Spaced("P3 spaced", LinePitches, StandardPhrases.Sr, StandardPhrases.Sr / 4);
                    double[] drops = DropsAfter(player.Render(hits), hits, 600);
                    m.window = Inv($"least drop at 600 ms {drops.Min():F1} dB");
                    if (drops.Min() < 40) m.failures.Add("outside the Percussion window");
                    break;
                }
                default:
                    m.window = "free";
                    break;
            }

            // Macros: each named macro, at 1 against 0, moves a descriptor of the category's phrase
            // (M11: on P5, a sweep under one held note, a percussive patch's note is gone before the
            // macro moves); P5 itself must stay under its peak with the limiter idle.
            foreach (int k in named)
            {
                if (!player.MacroMoves(k)) m.failures.Add($"macro {k + 1} not routed");
                PatchRender swept = player.Render(StandardPhrases.P5(k));
                PatchWords.Reading atEnds = reading.macros.Find(x => x.macro == k);
                SoundDescription a = atEnds.rest, b = atEnds.up, s5 = swept.description;
                double dc = Math.Abs(Math.Log(Math.Max(b.centroidHz, 1) / Math.Max(a.centroidHz, 1), 2));
                double dm = Math.Abs(b.motion - a.motion), dr = Math.Abs(b.rmsDb - a.rmsDb), dw = Math.Abs(b.width - a.width);
                double dq = Math.Abs(b.roughness - a.roughness), dl = Math.Abs(b.lowShare - a.lowShare);
                bool moves = dc >= MacroCentroidOctaves || dm >= MacroMotionOctaves || dr >= MacroRmsDb || dw >= MacroWidthDb || dq >= MacroRoughness || dl >= MacroLowShare
                             // These six do not see a decay or a resonance: a word that moves what it names has moved something.
                             || (atEnds.IsWord && atEnds.Up >= PatchWords.Moves);
                m.macros.Add(Inv($"{k + 1} {patch.MacroName(k)}: centroid {dc:F2} oct, motion {dm:F3}, rms {dr:F1} dB, width {dw:F1} dB, roughness {dq:F3}, low {dl:F2}; P5 peak {s5.peakDb:F1} dB, limited {s5.limitedFrames}"));
                if (!moves) m.failures.Add($"macro {k + 1} ({patch.MacroName(k)}) changes nothing measured");
                if (s5.peakDb > MaxSweepPeakDb || s5.limitedFrames > 0) m.failures.Add(Inv($"P5.{k + 1} peak {s5.peakDb:F1} dB, limited {s5.limitedFrames}"));
            }

            // What a held note becomes: what this instrument is for (phase 8 plan §5.7).
            if (patch.IsSemiModular)
            {
                Phrase held = StandardPhrases.Long();
                PatchRender r = player.Render(held);
                double[][] colours = SoundDescriptors.Colours(r.left, r.right, held.notes[0].start, held.notes[0].end, PatchRenderer.SampleRate);
                double fresh = SoundDescriptors.NewColour(colours, 10);
                m.evolves = fresh >= NewColourDb;
                m.evolution = Inv($" held 24 s: colour travels {SoundDescriptors.ColourTravel(colours):F1} dB, new after ten seconds {fresh:F1} dB;");
            }

            m.vector = Vector(m.p1);
            return m;
        }

        /// <summary>
        /// The common words (Virtual Instrument phase 4 plan §5.3, M5): no name twice; <c>brightness</c> and at least two more;
        /// at 1 each word gives more of what it names, and at -1 the opposite or nothing; and with any macro at -1 the patch is
        /// healthy, not silent, and as far from clipping as in a sweep.
        /// </summary>
        static void CheckWords(Measured m, SynthPatch patch, PatchWords.PatchReading reading)
        {
            string twice = SoundWords.FindDuplicate(PatchPlayer.Macros, patch.MacroName);
            if (twice != null) m.failures.Add($"two macros are named {twice}");
            if (SoundWords.Find(SoundWords.Brightness, PatchPlayer.Macros, patch.MacroName) < 0) m.failures.Add("no brightness");
            int others = reading.macros.Count(r => r.IsWord) - 1;
            if (others < MinOtherWords) m.failures.Add(Inv($"{others} words beside brightness"));
            foreach (PatchWords.Reading r in reading.macros)
            {
                if (r.IsWord && r.Up < PatchWords.Moves) m.failures.Add(Inv($"{r.name} at 1 gives {r.Up:F1} steps of it"));
                if (r.IsWord && r.Down >= PatchWords.Moves) m.failures.Add(Inv($"{r.name} at -1 gives {r.Down:F1} steps more of it"));
                SoundDescription d = r.down;
                if (d.nonFinite > 0 || Math.Abs(d.dc) > MaxDc) m.failures.Add(Inv($"{r.name} at -1: {d.nonFinite} non-finite, dc {d.dc:E1}"));
                if (d.rmsDb < MinRmsBelowRestDb || d.peakDb > MaxSweepPeakDb || d.limitedFrames > 0) m.failures.Add(Inv($"{r.name} at -1: RMS {d.rmsDb:F1} dB, peak {d.peakDb:F1} dB, limited {d.limitedFrames}"));
            }
        }

        /// <summary>The normalised descriptors of P1 (plan §5.10): centroid in octaves, attack and release in log time, motion, width, roughness.</summary>
        public static double[] Vector(SoundDescription d) => new[]
        {
            Math.Log(Math.Max(d.centroidHz, 20) / 1000, 2),
            Math.Log10(Math.Max(d.attackMs, 0) + 1),
            Math.Log10(Math.Max(d.releaseMs, 0) + 1),
            d.motion / 0.25,
            Math.Max(d.width, -40) / 12,
            d.roughness / 0.02,
        };

        static double Distance(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Sum());

        List<Measured> MeasureAll(string instrument, out List<string> distanceFailures, out string nearest)
        {
            var all = new List<Measured>();
            List<PatchWords.PatchReading> readings = PatchWords.Measure(FactoryWavetables.FactoryPatches(instrument).Select(p => p.patch), _set, _samples);
            Directory.CreateDirectory("Temp/SoundPatches");
            File.WriteAllLines("Temp/SoundPatches/" + instrument + "-words.txt", readings.SelectMany(PatchWords.Lines));
            foreach (PatchWords.PatchReading reading in readings) all.Add(Measure(reading.patch, reading));
            distanceFailures = new List<string>();
            nearest = "none";
            double best = double.MaxValue;
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    double dist = Distance(all[i].vector, all[j].vector);
                    if (dist < best)
                    {
                        best = dist;
                        nearest = Inv($"{all[i].name} and {all[j].name}, {dist:F2}");
                    }
                    if (dist < MinDistance) distanceFailures.Add(Inv($"{all[i].name} and {all[j].name} are {dist:F2} apart"));
                }
            return all;
        }

        /// <summary>The semi-modular instrument's patches, held to the same windows, and to going on for longer than ten seconds.</summary>
        [Test, Timeout(1800000)] // Phase 8, M15
        public void SemiModularPatchesMeetTheirWindows()
        {
            List<Measured> all = CheckPatches(SynthPatch.SemiModularInstrument, "P8M15");
            int evolving = all.Count(m => m.evolves);
            Debug.Log(Inv($"P8M15 evolving after ten seconds: {evolving} of {all.Count}: {string.Join(", ", all.Where(m => m.evolves).Select(m => m.name))}"));
            if (all.Count >= 32) Assert.That(evolving, Is.GreaterThanOrEqualTo(MinEvolving), "patches that evolve for longer than ten seconds");
        }

        [Test, Timeout(1800000)] // Phase 5, M11
        public void WavetablePatchesMeetTheirWindows() => CheckPatches(SynthPatch.WavetableInstrument, "P5M11");

        List<Measured> CheckPatches(string instrument, string label)
        {
            List<Measured> all = MeasureAll(instrument, out List<string> distanceFailures, out string nearest);
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(8), "the factory patches of " + instrument);
            var lines = all.Select(m => m.Line()).ToList();
            lines.Add("nearest pair: " + nearest);
            Debug.Log(label + " factory patches:\n" + string.Join("\n", lines));
            Directory.CreateDirectory("Temp/SoundPatches");
            File.WriteAllLines("Temp/SoundPatches/" + instrument + ".txt", lines);
            var failures = all.SelectMany(m => m.failures.Select(f => m.name + ": " + f)).Concat(distanceFailures).ToList();
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            foreach (string c in SynthPatch.Categories.Take(all.Count >= 32 ? 8 : 0))
                Assert.That(all.Any(m => m.category == c), Is.True, "a patch in " + c);
            // M14: with the whole set, at least eight patches in each energy band (plan §5.10).
            if (all.Count >= 32)
                foreach (string band in SynthPatch.Energies)
                    Assert.That(all.Count(m => m.energy == band), Is.GreaterThanOrEqualTo(MinPerEnergyBand), "patches in the band " + band);
            return all;
        }

        // ---------------------------------------------------------------- the other instruments (M14)

        /// <summary>At least this many of the 32 wavetable patches in each energy band (plan §5.10).</summary>
        public const int MinPerEnergyBand = 8;

        /// <summary>A new resonator patch's scrape (R2) peaks at least this loud, and at most at <see cref="MaxPeakDb"/> (M14).</summary>
        public const double MinScrapePeakDb = -18;

        /// <summary>
        /// The factory patches of phases 2 to 4, whose files have no texts and no tags. Since phase 7
        /// they are held to the level windows as the others are, except where
        /// <see cref="WindowOf"/> gives one its own.
        /// </summary>
        static readonly HashSet<string> EarlierPatches = new HashSet<string>
        {
            "Init", "Ladder Bass", "Slow Pad", "Pulse Lead", "Noise Pluck", "Touch Lead",
            "Steel String", "Wooden Bar", "Bronze Plate",
        };

        /// <summary>A patch's level windows: its lowest and highest held RMS, its largest DC and, for a resonator, its lowest scrape peak.</summary>
        static (double minRmsDb, double maxRmsDb, double maxDc, double minScrapePeakDb) WindowOf(string patch) => patch switch
        {
            // Made before the windows, and kept as they sound at the owner's word (phase 7, D9).
            "Noise Pluck" => (-40, MaxRmsDb, MaxDc, MinScrapePeakDb),
            "Pulse Lead" => (MinRmsDb, -17, 0.035, MinScrapePeakDb),
            "Bronze Plate" => (MinRmsDb, MaxRmsDb, MaxDc, -24),
            _ => (MinRmsDb, MaxRmsDb, MaxDc, MinScrapePeakDb),
        };

        /// <summary>
        /// The subtractive and resonator factory patches (M14): every render finite,
        /// with no DC above <see cref="MaxDc"/> and every peak at most -6 dBFS with the limiter idle. A
        /// subtractive patch is measured on its category's phrase (P3 with none), its held RMS in the
        /// window; a resonator on its three phrases, its scrape (R2) peaking at
        /// <see cref="MinScrapePeakDb"/> or more (<see cref="WindowOf"/>).
        /// </summary>
        [Test, Timeout(1800000)] // Phase 5, M14
        public void OtherInstrumentsPatchesMeetHealthAndLevel()
        {
            var lines = new List<string>();
            var failures = new List<string>();
            int newSubtractive = 0, newResonator = 0;
            foreach (var (_, patch) in FactoryWavetables.FactoryPatches(SynthPatch.SubtractiveInstrument))
            {
                bool isNew = !EarlierPatches.Contains(patch.name);
                if (isNew) newSubtractive++;
                Phrase phrase = StandardPhrases.ForCategory(patch.Category);
                PatchRender r = PatchRenderer.Subtractive(patch, phrase);
                SoundDescription d = r.description;
                lines.Add(Inv($"Subtractive {patch.name} [{(patch.Category == "" ? "none" : patch.Category)}{(isNew ? "" : ", earlier")}] {phrase.name}: {d}"));
                CheckHealthAndLevel(patch.name, phrase.name, d, d.rmsDb, failures);
            }
            foreach (var (_, patch) in FactoryWavetables.FactoryPatches(SynthPatch.ResonatorInstrument))
            {
                bool isNew = !EarlierPatches.Contains(patch.name);
                if (isNew) newResonator++;
                ResonatorPhrase[] phrases = StandardPhrases.ResonatorPhrases();
                PatchRender[] renders = phrases.Select(p => PatchRenderer.Resonator(patch, p)).ToArray();
                for (int k = 0; k < renders.Length; k++)
                {
                    SoundDescription d = renders[k].description;
                    lines.Add(Inv($"Resonator {patch.name}{(isNew ? "" : " [earlier]")} {phrases[k].name}: {d}"));
                    CheckHealthAndLevel(patch.name, phrases[k].name, d, null, failures);
                    // A struck body's level is its scrape's peak: R2 is its loudest phrase and the one a
                    // touch plays; strikes sound 15 to 20 dB under it, and an RMS over a decay says little.
                    double lowest = WindowOf(patch.name).minScrapePeakDb;
                    if (k == 1 && d.peakDb < lowest) failures.Add(Inv($"{patch.name} R2: peak {d.peakDb:F1} dB, under {lowest} dB"));
                }
            }
            Debug.Log("P5M14 other instruments:\n" + string.Join("\n", lines));
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            Assert.That(newSubtractive, Is.GreaterThanOrEqualTo(6), "new subtractive patches");
            Assert.That(newResonator, Is.GreaterThanOrEqualTo(6), "new resonator patches");
        }

        static void CheckHealthAndLevel(string name, string phrase, SoundDescription d, double? rmsDb, List<string> failures)
        {
            if (d.nonFinite > 0) failures.Add(Inv($"{name} {phrase}: {d.nonFinite} non-finite"));
            var (minRmsDb, maxRmsDb, maxDc, _) = WindowOf(name);
            if (Math.Abs(d.dc) > maxDc) failures.Add(Inv($"{name} {phrase}: dc {d.dc:E1}"));
            if (rmsDb.HasValue && (rmsDb < minRmsDb || rmsDb > maxRmsDb)) failures.Add(Inv($"{name} {phrase}: RMS {rmsDb:F1} dB"));
            if (d.peakDb > MaxPeakDb || d.limitedFrames > 0) failures.Add(Inv($"{name} {phrase}: peak {d.peakDb:F1} dB, limited {d.limitedFrames}"));
        }

        // ---------------------------------------------------------------- the patch file

        [Test] // Phase 5, M11
        public void EarlierPatchFilesLoadAsBefore()
        {
            int count = 0;
            foreach (string file in Directory.GetFiles(FactoryWavetables.PatchFolder, "*.json"))
            {
                string json = File.ReadAllText(file);
                SynthPatch patch = SynthPatch.FromJson(json);
                Assert.That(patch, Is.Not.Null, file);
                Assert.That(patch.texts, Is.Not.Null, file);
                Assert.That(patch.tags, Is.Not.Null, file);
                // The files written before M11 have no texts and no tags; M14's subtractive patches carry a category.
                if (EarlierPatches.Contains(patch.name))
                {
                    Assert.That(patch.texts, Is.Empty, file);
                    Assert.That(patch.tags, Is.Empty, file);
                    Assert.That(patch.Category, Is.EqualTo(""), file);
                }
                int unknown;
                if (patch.IsResonator) patch.ResolveResonator(out unknown);
                else patch.Resolve(out unknown);
                Assert.That(unknown, Is.EqualTo(0), file + ": every entry names a parameter");
                // The entries are those of the file: one per "id" in it.
                int ids = 0;
                for (int i = json.IndexOf("\"id\"", StringComparison.Ordinal); i >= 0; i = json.IndexOf("\"id\"", i + 1, StringComparison.Ordinal)) ids++;
                Assert.That(patch.entries.Count, Is.EqualTo(ids), file);
                count++;
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(8));
        }

        [Test] // Phase 5, M11
        public void TextsAndTagsSurviveARoundTrip()
        {
            SynthPatch patch = SynthPatch.CreateWavetableDefault("Round Trip");
            patch.SetText("Osc1Table", "Vowels");
            patch.SetText(SynthPatch.MacroNameId(2), "Air");
            patch.tags.Add("Pad");
            patch.tags.Add("Calm");
            SynthPatch back = SynthPatch.FromJson(patch.ToJson());
            Assert.That(back.TryGetText("Osc1Table", out string table), Is.True);
            Assert.That(table, Is.EqualTo("Vowels"));
            Assert.That(back.MacroName(2), Is.EqualTo("Air"));
            Assert.That(back.MacroName(0), Is.Null);
            Assert.That(back.Category, Is.EqualTo("Pad"));
            Assert.That(back.Energy, Is.EqualTo("Calm"));
            SynthPatch clone = back.Clone();
            clone.SetText("Osc1Table", null);
            Assert.That(back.TryGetText("Osc1Table", out _), Is.True, "a clone's texts are its own");
            Assert.That(back.ResolveWavetable(_set, out _, out string unknown)[(int)W.Osc1Table], Is.EqualTo(_set.IndexOf("Vowels")));
            Assert.That(unknown, Is.Null);
        }

        [Test] // Phase 5, M11
        public void AnUnknownTableNameGivesTheFirstTableAndAWarning()
        {
            var go = new GameObject("Wavetable");
            go.SetActive(false);
            try
            {
                var synth = go.AddComponent<WavetableSynthGenerator>();
                synth.tables = _set;
                SynthPatch patch = SynthPatch.CreateWavetableDefault("Missing");
                patch.SetEntry("Osc1Table", 5f);
                patch.SetText("Osc1Table", "No Such Table");
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("No Such Table"));
                Assert.That(synth.ApplyPatch(patch), Is.True);
                Assert.That(synth.GetParameterTarget(W.Osc1Table), Is.EqualTo(0f));
                // A table chosen by index is named in the patch, so it is the one captured.
                synth.SetParameter(W.Osc1Table, _set.IndexOf("Bell"));
                SynthPatch captured = synth.CapturePatch("Captured");
                Assert.That(captured.TryGetText("Osc1Table", out string name) ? name : null, Is.EqualTo("Bell"));
                Assert.That(synth.ApplyPatch(captured), Is.True);
                Assert.That(synth.GetParameterTarget(W.Osc1Table), Is.EqualTo(_set.IndexOf("Bell")));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test] // Phase 5, M11
        public void AnotherInstrumentsPatchIsRefused()
        {
            var go = new GameObject("Wavetable");
            go.SetActive(false);
            try
            {
                var synth = go.AddComponent<WavetableSynthGenerator>();
                var subtractive = go.AddComponent<SubtractiveSynthGenerator>();
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("subtractive"));
                Assert.That(synth.ApplyPatch(SynthPatch.CreateDefault("Old")), Is.False);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("resonator"));
                Assert.That(synth.ApplyPatch(SynthPatch.CreateResonatorDefault("Old")), Is.False);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("wavetable"));
                Assert.That(subtractive.ApplyPatch(SynthPatch.CreateWavetableDefault("New")), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test] // Phase 5, M11
        public void TheLibraryFiltersByCategory()
        {
            var json = FactoryWavetables.FactoryPatches(SynthPatch.WavetableInstrument).Select(p => p.patch.ToJson()).ToList();
            string folder = Path.Combine(Application.temporaryCachePath, "P5M11Library");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            var library = new SynthPresetLibrary(folder, json, SynthPatch.WavetableInstrument);
            Assert.That(library.Categories, Is.Not.Empty);
            SynthPatch user = SynthPatch.CreateWavetableDefault("Mine");
            user.tags.Add("Bass");
            Assert.That(library.Save(user, "Mine", out int mine, out string error), Is.True, error);
            Assert.That(library.Entries[mine].category, Is.EqualTo("Bass"), "a user patch's category is read from its file");
            foreach (string c in library.Categories)
            {
                int first = library.Step(-1, 1, c);
                Assert.That(first, Is.GreaterThanOrEqualTo(0), c);
                int i = first, seen = 0;
                do
                {
                    Assert.That(library.Entries[i].category, Is.EqualTo(c));
                    i = library.Step(i, 1, c);
                    seen++;
                } while (i != first && seen < 100);
                Assert.That(seen, Is.EqualTo(library.Entries.Count(e => e.category == c)), c);
            }
            Assert.That(library.Step(0, 1, "No Such Category"), Is.EqualTo(-1));
            Directory.Delete(folder, true);
        }

        [Test] // Phase 5, M11
        public void TheAuditionPhraseIsTheCategorysPhrase()
        {
            List<SequenceNote> notes = SynthPresets.SequenceOf(StandardPhrases.ForCategory("Pluck"), out float seconds);
            Assert.That(notes.Count, Is.EqualTo(8));
            Assert.That(notes[1].start, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(notes[0].duration, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(seconds, Is.EqualTo(3.75f).Within(1e-6f));
            Assert.That(StandardPhrases.ForCategory("Bass").name, Is.EqualTo("P4"));
            Assert.That(StandardPhrases.ForCategory("Pad").name, Is.EqualTo("P2"));
            Assert.That(StandardPhrases.ForCategory("").name, Is.EqualTo("P3"));
        }

        [Test, Timeout(1800000)] // Phase 5, M11
        public void TheBounceWritesItsFilesAndDescriptors()
        {
            string root = Path.Combine(Application.temporaryCachePath, "P5M11Bounce");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            string summary = PatchBounce.Bounce(root);
            Debug.Log("P5M11 bounce: " + summary);
            foreach (string instrument in new[] { "Subtractive", "Wavetable", "Resonator" })
            {
                string folder = Path.Combine(root, instrument);
                string[] wavs = Directory.GetFiles(folder, "*.wav");
                string[] lines = File.ReadAllLines(Path.Combine(folder, "descriptors.txt"));
                Assert.That(wavs.Length, Is.GreaterThan(0), instrument);
                Assert.That(lines.Length, Is.EqualTo(wavs.Length), instrument);
                foreach (string wav in wavs)
                {
                    byte[] head = new byte[44];
                    using (FileStream f = File.OpenRead(wav)) f.Read(head, 0, 44);
                    Assert.That(System.Text.Encoding.ASCII.GetString(head, 0, 4), Is.EqualTo("RIFF"), wav);
                    Assert.That(BitConverter.ToInt16(head, 20), Is.EqualTo(3), "IEEE float");
                    Assert.That(BitConverter.ToInt32(head, 24), Is.EqualTo(48000));
                }
            }
            Directory.Delete(root, true);
        }
    }
}
