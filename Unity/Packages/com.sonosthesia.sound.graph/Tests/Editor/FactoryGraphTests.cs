// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M12).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using static System.FormattableString;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.Editor.Tests
{
    /// <summary>
    /// The twelve factory graphs: their files are what the code draws, their patches fit them, and each
    /// is healthy, at a level, bounded, as loud whatever the host's blocks, and does what it is there for.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class FactoryGraphTests
    {
        const int Sr = PatchRenderer.SampleRate;

        WavetableSet _tables;
        SampleSet _samples;
        static readonly Dictionary<string, SoundProgram> Programs = new Dictionary<string, SoundProgram>();

        [OneTimeSetUp]
        public void Load()
        {
            Programs.Clear();
            _tables = FactoryWavetables.CreateInMemory();
            _samples = FactorySamples.CreateInMemory();
        }

        [OneTimeTearDown]
        public void Free()
        {
            Object.DestroyImmediate(_tables);
            Object.DestroyImmediate(_samples);
        }

        static IEnumerable<string> Names => FactoryGraphs.Names;
        static IEnumerable<string> Of(SoundGraphKind kind) => Names.Where(n => Program(n).kind == kind);
        static IEnumerable<string> Instruments => Of(SoundGraphKind.Instrument);
        static IEnumerable<string> Drones => Of(SoundGraphKind.Drone);
        static IEnumerable<string> Effects => Of(SoundGraphKind.Effect);
        static IEnumerable<string> WithoutNotes => Drones.Concat(Effects);

        static SoundProgram Program(string name) => Programs.TryGetValue(name, out SoundProgram p) ? p : Programs[name] = GraphRig.Compile(FactoryGraphs.Draw(name));

        /// <summary>The graph as it is, and each of its patches.</summary>
        static IEnumerable<SynthPatch> Settings(string name) => new[] { new SynthPatch { name = name } }.Concat(FactoryGraphs.PatchesOf(name));

        static SynthPatch With(string parameter, float value)
        {
            var p = new SynthPatch { name = parameter };
            p.SetEntry(parameter, value);
            return p;
        }

        static SynthPatch With(SynthPatch patch, string parameter, float value)
        {
            SynthPatch p = SynthPatch.FromJson(patch.ToJson());
            p.SetEntry(parameter, value);
            return p;
        }

        PatchRender Play(string name, SynthPatch patch, Phrase phrase, params SynthEvent[] also) => SoundGraphPlayer.Play(Program(name), patch, _tables, _samples, phrase, also);

        static Phrase Short(float pitch = 48f, float seconds = 1f, float velocity = 0.8f)
        {
            var p = new Phrase { name = "short", frames = (int)((seconds + 0.5f) * Sr) };
            p.notes.Add(new PhraseNote(1, 0, (int)(seconds * Sr), pitch, velocity));
            return p;
        }

        static Phrase Lasting(double seconds) => new Phrase { name = "lasting", frames = (int)(seconds * Sr) };

        static double Db(float[] x, double from, double to)
        {
            double sum = 0;
            int a = (int)(from * Sr), b = Math.Min(x.Length, (int)(to * Sr));
            for (int i = a; i < b; i++) sum += (double)x[i] * x[i];
            return 10 * Math.Log10(sum / Math.Max(1, b - a) + 1e-20);
        }

        static float[] Less(float[] a, float[] b) => a.Select((v, i) => v - b[i]).ToArray();

        /// <summary>How strong one frequency is in a stretch under a Hann window.</summary>
        static double Strength(float[] x, double from, double to, double hz)
        {
            int a = (int)(from * Sr), n = Math.Min(x.Length, (int)(to * Sr)) - a;
            double re = 0, im = 0;
            for (int i = 0; i < n; i++)
            {
                double w = x[a + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n)), t = 2 * Math.PI * hz * i / Sr;
                re += w * Math.Cos(t);
                im += w * Math.Sin(t);
            }
            return 4 * Math.Sqrt(re * re + im * im) / n;
        }

        // ------------------------------------------------------------------ files

        [Test]
        public void EachFileIsWhatTheCodeDrawsAndIsLaidOutToBeRead([ValueSource(nameof(Names))] string name)
        {
            SoundGraphAsset asset = FactoryGraphs.Load(name);
            Assert.That(asset, Is.Not.Null, "run Sonosthesia > Sound > Graphs > Write Factory Graphs");
            Assert.That(asset.Program, Is.Not.Null, asset.Messages);
            Assert.That(asset.Messages, Is.Empty, "a graph to learn from has no warning");
            SoundGraphDrawing drawing = SoundGraphFiles.Load(FactoryGraphs.PathOf(name));
            Assert.That(SoundGraphFiles.Same(SoundGraphConvert.ToModel(drawing, out _), FactoryGraphs.Draw(name)), Is.True, "run Sonosthesia > Sound > Graphs > Write Factory Graphs");
            Assert.That(SoundGraphLayout.Check(drawing), Is.Empty);
        }

        [Test]
        public void EachHasPatchesThatFitIt([ValueSource(nameof(Names))] string name)
        {
            SynthPatch[] written = FactoryGraphs.PatchesOf(name), files = FactoryGraphs.Patches(name);
            Assert.That(files.Select(p => p.ToJson()), Is.EquivalentTo(written.Select(p => p.ToJson())), "run Sonosthesia > Sound > Graphs > Write Factory Graphs");
            Assert.That(files.Length, Is.GreaterThanOrEqualTo(2));
            foreach (SynthPatch patch in files)
            {
                Assert.That(patch.Category, Is.Not.Empty, patch.name);
                Assert.That(patch.Energy, Is.Not.Empty, patch.name);
                Assert.That(patch.instrument, Is.EqualTo(GraphHost.InstrumentPrefix + name));
                using var player = new SoundGraphPlayer(Program(name), patch, _tables, _samples);
                Assert.That(player.problems, Is.Empty, patch.name);
            }
        }

        [Test]
        public void ThereAreTwelveAndTheyShowEachKind()
        {
            Assert.That(Names.Count(), Is.EqualTo(12));
            Assert.That((Instruments.Count(), Drones.Count(), Effects.Count()), Is.EqualTo((7, 2, 3)));
        }

        // ------------------------------------------------------------------ health and level

        static Phrase OwnPhrase(string graph, SynthPatch patch) =>
            patch.Category.Length > 0 ? StandardPhrases.ForCategory(patch.Category) : graph == "PluckedLoop" || graph == "StruckBody" ? StandardPhrases.P3() : StandardPhrases.P1();

        [Test]
        public void EachInstrumentIsHealthyAndAtItsLevel([ValueSource(nameof(Instruments))] string name)
        {
            foreach (SynthPatch patch in Settings(name))
            {
                string own = OwnPhrase(name, patch).name;
                foreach (Phrase phrase in FactoryGraphBounce.Phrases(SoundGraphKind.Instrument))
                {
                    PatchRender r = Play(name, patch, phrase);
                    SoundDescription d = r.description;
                    string at = patch.name + " " + phrase.name + ": " + d;
                    Assert.That(d.nonFinite, Is.Zero, at);
                    Assert.That(Math.Abs(d.dc), Is.LessThan(0.01), at);
                    Assert.That(d.limitedFrames, Is.Zero, "it does not lean on the limiter: " + at);
                    if (phrase.name != own) continue;
                    Report.Line("m12_level", at);
                    Assert.That(d.rmsDb, Is.InRange(-35.0, -20.0), at);
                    Assert.That(d.peakDb, Is.LessThan(-5.0), at);
                }
            }
        }

        [Test]
        public void EachDroneSoundsAndDoesNotGrow([ValueSource(nameof(Drones))] string name)
        {
            foreach (SynthPatch patch in Settings(name))
            {
                PatchRender r = Play(name, patch, Lasting(150));
                double early = Db(r.left, 20, 60), late = Db(r.left, 110, 150);
                string at = Invariant($"{patch.name}: {early:F1} dB from 20 to 60 s, {late:F1} dB from 110 to 150 s, {r.description}");
                Report.Line("m12_level", at);
                Assert.That(r.description.nonFinite, Is.Zero, at);
                Assert.That(r.description.limitedFrames, Is.Zero, at);
                Assert.That(r.description.peakDb, Is.LessThan(-3.0), at);
                Assert.That(early, Is.InRange(-36.0, -18.0), at);
                Assert.That(late, Is.InRange(early - 6, early + 6), at);
            }
        }

        [Test]
        public void EachEffectIsAsLoudAsWhatItIsGivenAndDiesAway([ValueSource(nameof(Effects))] string name)
        {
            float[] dry = SoundGraphPlayer.Beat(45 * Sr);
            foreach (SynthPatch patch in Settings(name))
            {
                PatchRender r = Play(name, patch, Lasting(45));
                double into = Db(dry, 1, 8), wet = 10 * Math.Log10(0.5 * (Math.Pow(10, Db(r.left, 1, 8) / 10) + Math.Pow(10, Db(r.right, 1, 8) / 10))), end = Db(r.left, 44, 45);
                string at = Invariant($"{patch.name}: {wet - into:+0.0;-0.0} dB, peak {r.description.peakDb:F1} dB, thirty-six seconds after its input {end - into:F0} dB");
                Report.Line("m12_level", at);
                Assert.That(r.description.nonFinite, Is.Zero, at);
                Assert.That(wet - into, Is.InRange(-4.0, 3.0), at);
                Assert.That(r.description.limitedFrames, Is.Zero, at);
                Assert.That(end - into, Is.LessThan(-60), at);
            }
        }

        [Test]
        public void EveryNoteEnds([ValueSource(nameof(Instruments))] string name)
        {
            foreach (SynthPatch patch in Settings(name))
            {
                using var player = new SoundGraphPlayer(Program(name), patch, _tables, _samples);
                var left = new float[2 * Sr];
                player.Render(new[] { SynthEvent.NoteOn(0, 1, 40f, 1f), SynthEvent.NoteOn(0, 2, 64f, 0.5f), SynthEvent.NoteOff(Sr, 1), SynthEvent.NoteOff(Sr, 2) }, left, new float[left.Length]);
                Assert.That(GraphRig.Peak(left), Is.GreaterThan(0.001f));
                // The longest release of a patch, and the longest tail of a graph.
                float[] rest = new float[12 * Sr];
                player.Render(null, rest, new float[rest.Length]);
                Assert.That(player.ActiveVoices, Is.Zero, patch.name);
            }
        }

        // ------------------------------------------------------------------ knobs

        [Test]
        public void EveryKnobIsHeardAndHoldsAtItsEnds([ValueSource(nameof(Names))] string name)
        {
            SoundProgram program = Program(name);
            bool notes = program.kind == SoundGraphKind.Instrument;
            var silent = new List<string>();
            foreach (SoundParameter p in program.parameters)
            {
                // A release and a damping need the end of the note, a drift needs time.
                Phrase phrase = notes ? Short(52f, 1f) : Lasting(program.kind == SoundGraphKind.Drone ? 8 : 5);
                // A finger is up, for those that say how much it does.
                var finger = new SynthEvent { time = 1, kind = SynthEventKind.NoteExpression, voiceId = 1, parameter = (int)NoteExpression.Y, value0 = 0.4f };
                PatchRender low = Play(name, With(p.name, p.min), phrase, finger), high = Play(name, With(p.name, p.max), phrase, finger);
                Assert.That(low.description.nonFinite + high.description.nonFinite, Is.Zero, p.name);
                Assert.That(Math.Max(low.description.peakDb, high.description.peakDb), Is.LessThanOrEqualTo(0.0), p.name);
                double apart = Math.Max(Db(Less(low.left, high.left), 0, 99), Db(Less(low.right, high.right), 0, 99)) - Math.Max(Db(low.left, 0, 99), Db(high.left, 0, 99));
                Report.Line("m12_knobs", Invariant($"{name}.{p.name}: {apart:F1} dB between its ends"));
                if (apart < -40) silent.Add(Invariant($"{p.name} ({apart:F0} dB)"));
            }
            Assert.That(silent, Is.Empty, "these change nothing that is heard");
        }

        [Test]
        public void ExtremesTogetherStayFinite([ValueSource(nameof(Names))] string name)
        {
            foreach (bool top in new[] { false, true })
            {
                var patch = new SynthPatch { name = top ? "all at the top" : "all at the bottom" };
                foreach (SoundParameter p in Program(name).parameters) patch.SetEntry(p.name, top ? p.max : p.min);
                PatchRender r = Play(name, patch, Program(name).kind == SoundGraphKind.Instrument ? StandardPhrases.P2() : Lasting(20));
                Assert.That(r.description.nonFinite, Is.Zero, patch.name);
                Assert.That(r.description.peakDb, Is.LessThanOrEqualTo(0.0), patch.name);
            }
        }

        [Test]
        public void EachInstrumentAnswersAFinger([ValueSource(nameof(Instruments))] string name)
        {
            foreach (NoteExpression e in new[] { NoteExpression.X, NoteExpression.Y })
            {
                PatchRender rest = Play(name, null, Short()), moved = Play(name, null, Short(), new SynthEvent { time = 1, kind = SynthEventKind.NoteExpression, voiceId = 1, parameter = (int)e, value0 = 0.8f });
                double apart = Db(Less(rest.left, moved.left), 0, 1) - Db(rest.left, 0, 1);
                Assert.That(apart, Is.GreaterThan(-20), e.ToString());
            }
        }

        [Test]
        public void TheOutputDoesNotDependOnTheHostsBlocks([ValueSource(nameof(Names))] string name)
        {
            SynthPatch patch = FactoryGraphs.PatchesOf(name)[0];
            SoundProgram program = Program(name);
            (float[] l, float[] r) Render(int block)
            {
                using var player = new SoundGraphPlayer(program, patch, _tables, _samples);
                float[] left = program.kind == SoundGraphKind.Effect ? SoundGraphPlayer.Beat(2 * Sr) : new float[2 * Sr], right = (float[])left.Clone();
                player.Render(program.kind == SoundGraphKind.Instrument ? new[] { SynthEvent.NoteOn(100, 1, 50f, 0.8f), SynthEvent.NoteOn(20011, 2, 57f, 0.6f), SynthEvent.NoteOff(60003, 1) } : null, left, right, block);
                return (left, right);
            }
            (float[] left, float[] right) = Render(256);
            foreach (int block in new[] { 37, 64, 1024 })
            {
                (float[] l, float[] r) = Render(block);
                Assert.That(l.SequenceEqual(left) && r.SequenceEqual(right), Is.True, "blocks of " + block);
            }
        }

        // ------------------------------------------------------------------ what each is there for

        [Test]
        public void TouchFmIsBrighterStruckHarderAndHeldHigher()
        {
            double Colour(float velocity, float y) => Play("TouchFm", null, Short(48f, 1f, velocity), new SynthEvent { time = 1, kind = SynthEventKind.NoteExpression, voiceId = 1, parameter = (int)NoteExpression.Y, value0 = y }).description.centroidHz;
            double soft = Colour(0.2f, 0f), hard = Colour(1f, 0f), held = Colour(0.2f, 1f);
            Report.Line("m12_claims", Invariant($"TouchFm centroid: soft {soft:F0} Hz, hard {hard:F0} Hz, soft with the finger up {held:F0} Hz"));
            Assert.That(hard, Is.GreaterThan(1.25 * soft));
            Assert.That(held, Is.GreaterThan(1.5 * soft));
        }

        /// <summary>The loudest frequency within a semitone of what is asked, in cents from it.</summary>
        static double Cents(float[] x, double from, double to, double hz)
        {
            double best = 0, strongest = 0;
            for (double c = -100; c <= 100; c += 2)
            {
                double s = Strength(x, from, to, hz * Math.Pow(2, c / 1200));
                if (s > strongest) (strongest, best) = (s, c);
            }
            return best;
        }

        [Test]
        public void ThePluckedStringIsInTune([Values(40f, 48f, 55f, 60f, 67f, 72f, 79f, 84f)] float pitch, [Values(2.5f, 4f, 5.5f)] float brightness)
        {
            // The body has pitches of its own, so it is left out.
            SynthPatch patch = With(With(With("Brightness", brightness), "BodyMix", 0f), "Space", 0f);
            double hz = 440 * Math.Pow(2, (pitch - 69) / 12), cents = Cents(Play("PluckedLoop", patch, Short(pitch, 1f)).left, 0.03, 0.6, hz);
            Report.Line("m12_claims", Invariant($"PluckedLoop pitch {pitch}, brightness {brightness}: {cents:+0;-0;0} cents"));
            // The highest notes have few samples in a round, and the filter there is later than the graph takes it to be.
            Assert.That(cents, Is.InRange(-15.0, pitch < 80 ? 8.0 : 15.0));
        }

        [Test]
        public void TheStruckBodyIsFoldedByAHardStrike()
        {
            double soft = Play("StruckBody", null, Short(48f, 1f, 0.2f)).description.centroidHz, hard = Play("StruckBody", null, Short(48f, 1f, 1f)).description.centroidHz;
            Report.Line("m12_claims", Invariant($"StruckBody centroid: soft {soft:F0} Hz, hard {hard:F0} Hz"));
            Assert.That(hard, Is.GreaterThan(1.25 * soft));
        }

        [Test]
        public void TheStepsAreHeardWhereTheyAreWritten()
        {
            // The noise and the echoes off: the tone's steps are 1 - - 0.6 - - 0.8 - 1 - 0.4 - 0.7 - - 0.5, a sixteenth each at 120 beats a minute.
            SynthPatch patch = With(With(With("Ticks", 0f), "Echo", 0f), "Length", 0.05f);
            float[] x = Play("StepGates", patch, Short(48f, 2f)).left;
            var heard = new List<int>();
            for (int s = 0; s < 16; s++) if (Db(x, s * 0.125 + 0.002, s * 0.125 + 0.04) > -60) heard.Add(s);
            Assert.That(heard, Is.EqualTo(new[] { 0, 3, 6, 8, 10, 12, 15 }));
        }

        [Test]
        public void TheDuckingDelayStepsBackWhileSomethingIsPlayed()
        {
            // The chord stops for the fourth second; without ducking the echoes only fall there.
            float[] dry = SoundGraphPlayer.Beat(4 * Sr);
            double Rise(float duck)
            {
                // No beat in the last second: what is there is echo.
                PatchRender r = Play("DuckingDelay", With("Duck", duck), Lasting(4));
                float[] echo = Less(r.left, dry);
                return Db(echo, 3.3, 3.45) - Db(echo, 2.0, 3.0);
            }
            double without = Rise(0f), with = Rise(1f);
            Report.Line("m12_claims", Invariant($"DuckingDelay, echoes in the gap over echoes under the chord: {without:F1} dB without ducking, {with:F1} dB with"));
            Assert.That(with, Is.GreaterThan(without + 6));
        }

        [Test]
        public void TheSpiralClimbsOnOneSideAndFallsOnTheOther()
        {
            using var player = new SoundGraphPlayer(Program("SpiralShift"), With(With("Shift", 50f), "Time", 0.2f), _tables, _samples);
            var left = new float[3 * Sr];
            for (int i = 0; i < left.Length; i++) left[i] = 0.1f * (float)Math.Sin(2 * Math.PI * 600 * i / Sr);
            var right = (float[])left.Clone();
            player.Render(null, left, right);
            double[] Series(float[] x) => new[] { 500, 550, 650, 700 }.Select(hz => 20 * Math.Log10(Strength(x, 1.5, 3, hz) + 1e-9)).ToArray();
            double[] l = Series(left), r = Series(right);
            Report.Line("m12_claims", Invariant($"SpiralShift at 500, 550, 650, 700 Hz: left {string.Join(", ", l.Select(v => Invariant($"{v:F0}")))} dB, right {string.Join(", ", r.Select(v => Invariant($"{v:F0}")))} dB"));
            for (int k = 0; k < 2; k++) Assert.That(l[2 + k] - l[k], Is.GreaterThan(30), "left climbs");
            for (int k = 0; k < 2; k++) Assert.That(r[k] - r[2 + k], Is.GreaterThan(30), "right falls");
        }

        [Test]
        public void TheRoomIsLargerAfterALoudSound()
        {
            double Falls(float level)
            {
                using var player = new SoundGraphPlayer(Program("BreathingRoom"), null, _tables, _samples);
                float[] left = SoundGraphPlayer.Beat(6 * Sr, 2.9).Select(v => level * v).ToArray(), right = (float[])left.Clone();
                player.Render(null, left, right);
                return Db(left, 3.0, 3.2) - Db(left, 4.0, 4.2);
            }
            double soft = Falls(0.05f), loud = Falls(1f);
            Report.Line("m12_claims", Invariant($"BreathingRoom falls in a second by {soft:F1} dB after a soft sound, {loud:F1} dB after a loud one"));
            Assert.That(soft, Is.GreaterThan(1.5 * loud));
        }

        // ------------------------------------------------------------------ cost, and the same from day to day

        [Test]
        public void EightNotesTakeAtMostAQuarterOfACore([ValueSource(nameof(Names))] string name)
        {
            SoundGraphCost cost = SoundGraphCost.Of(Program(name));
            double share = (Math.Min(8, cost.notes) * cost.note + cost.shared) * Sr * 1e-9;
            Report.Line("m12_cost", Invariant($"{name}: {FactoryGraphs.Draw(name).nodes.Count} nodes, {cost.note:F0} ns a note and {cost.shared:F0} ns shared, {100 * share:F1}% of a core at eight notes, {cost.bytes / 1048576.0:F1} MB"));
            Assert.That(share, Is.LessThan(0.25));
            Assert.That(cost.bytes, Is.LessThanOrEqualTo(32L << 20));
        }

        [Test, Explicit, Category("SoundPerformance")]
        public void EachPlaysAtLeastFourTimesFasterThanItSounds([ValueSource(nameof(Names))] string name)
        {
            foreach (SynthPatch patch in Settings(name))
            {
                using var player = new SoundGraphPlayer(Program(name), patch, _tables, _samples);
                float[] left = Program(name).kind == SoundGraphKind.Effect ? SoundGraphPlayer.Beat(4 * Sr) : new float[4 * Sr], right = (float[])left.Clone();
                player.Render(Enumerable.Range(0, 8).Select(k => SynthEvent.NoteOn(0, k + 1, 40 + 5 * k, 0.7f)), new float[Sr], new float[Sr]);
                var watch = Stopwatch.StartNew();
                player.Render(null, left, right);
                double times = 4 / watch.Elapsed.TotalSeconds;
                Report.Line("m12_speed", Invariant($"{name}, {patch.name}: {times:F0} times real time, {player.ActiveVoices} notes"));
                Assert.That(times, Is.GreaterThan(4));
            }
        }

        // Recorded on 2026-12-25 on arm64 macOS, Burst 2.0.0, Unity 6000.7.0f1.
        static readonly Dictionary<string, ulong> Golden = new Dictionary<string, ulong>
        {
            { "SubtractiveVoice", 0x3066418D4B4985EBUL },
            { "ModularVoice", 0xDBE84EAB6A685728UL },
            { "TouchFm", 0x31E61DEC1DEC4CD9UL },
            { "PluckedLoop", 0x054C7E929BA7993BUL },
            { "StruckBody", 0x4920BD2EF07DCF1BUL },
            { "CrossedChains", 0xAE640FE52315AC03UL },
            { "StepGates", 0xDD298DD910D5BE9FUL },
            { "SlowNetwork", 0x650E37BC45E50117UL },
            { "WindAndVoices", 0x6C6C04494CF9ED81UL },
            { "DuckingDelay", 0x82BAE8276F7D48C4UL },
            { "SpiralShift", 0x2C7F7B38A9D2B60EUL },
            { "BreathingRoom", 0x86F88248B0734EE0UL },
        };

        /// <summary>
        /// The graphs as they are: a note, or two seconds of a drone or an effect. A new hash is for a graph
        /// that was changed on purpose; when it was not, the engine or a module changed what it sounds like.
        /// </summary>
        [Test, Category("SoundGolden")]
        public void EachSoundsAsItWasRecorded([ValueSource(nameof(Names))] string name)
        {
            PatchRender r = Play(name, null, Program(name).kind == SoundGraphKind.Instrument ? Short(50f, 1.5f) : Lasting(2));
            ulong hash = GoldenRenderTests.Hash(r.left.Concat(r.right).ToArray());
            Report.Line("m12_golden", $"            {{ \"{name}\", 0x{hash:X16}UL }},");
            Assert.That(Golden.TryGetValue(name, out ulong was) ? was : 0UL, Is.EqualTo(hash));
        }
    }
}
