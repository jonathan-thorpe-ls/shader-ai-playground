// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M10).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static System.FormattableString;
using Rig = Sonosthesia.Sound.Tests.SemiModularRig;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The semi-modular instrument's channels, slots and notes (phase 8, M10). Its modulation is in <see cref="SemiModularModulationTests"/>.</summary>
    public sealed unsafe class SemiModularTests
    {
        const int Sr = Rig.Sr;
        Rig.Sounds _sounds;

        [OneTimeSetUp]
        public void Load() => _sounds = new Rig.Sounds();

        [OneTimeTearDown]
        public void Unload() => _sounds?.Dispose();

        static double Hz(double note) => 440 * Math.Pow(2, (note - 69) / 12);
        static double Db(double x) => 20 * Math.Log10(Math.Max(1e-15, x));
        static float Peak(float[] y, int from = 0, int to = int.MaxValue) => y.Skip(from).Take(Math.Min(to, y.Length) - from).Max(Math.Abs);
        static double Rms(float[] y, int from, int to) => Math.Sqrt(y.Skip(from).Take(to - from).Average(v => (double)v * v));

        Rig New(params int[] held)
        {
            var rig = new Rig(_sounds);
            for (int k = 0; k < SemiModularParameters.Envelopes; k++) rig.Shape(k, Rig.Held());
            return rig;
        }

        /// <summary>A patch that uses every kind of slot.</summary>
        Rig Busy()
        {
            Rig rig = New();
            rig.Put("A", ModuleType.Fm, ("Index", 2f), ("Ratio", 2f), ("Unison", 1f)).Put("B", ModuleType.CycleGrains, ("Formant", 900f)).Put("C", ModuleType.Noise);
            rig.Set("B", "From", 1).Set("B", "Cross", 0.4f).Set("B", "Pitch", -12f).Set("C", "Level", 0.2f).Set("A", "Pan", -0.5f).Set("B", "Pan", 0.5f);
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 1500f)).Put("A2", ModuleType.TableShaper, ("Drive", 6f)).Put("B1", ModuleType.LoopFilter).Put("C1", ModuleType.Ladder);
            rig.Put("N1", ModuleType.InsertPhaser).Put("N2", ModuleType.Comb, ("Feedback", 0.5f));
            rig.Put("O1", ModuleType.FreqShift, ("Shift", 3f)).Put("O2", ModuleType.Chorus).Put("O3", ModuleType.Reverb);
            return rig;
        }

        [Test]
        public void ANewInstrumentPlaysOneWave()
        {
            using var rig = New();
            rig.On(0, 1, 69);
            float[] y = rig.Render(Sr);
            Assert.That(ToneCheck.Amplitude(y, 440, 4800), Is.EqualTo(1).Within(0.02));
            Assert.That(Db(ToneCheck.Without(y, 440, 4800)), Is.LessThan(-60), "the first table's first frame is a sine");
        }

        [Test]
        public void SoundsTheSameWhateverTheHostsBlock()
        {
            float[] Play(int piece)
            {
                using var rig = Busy();
                rig.On(0, 1, 57);
                rig.On(1000, 2, 64.3f, 0.6f);
                rig.Send(SemiModularEvents.Ramp(5000, rig.Parameter("A1", "Cutoff"), 6000, 9000));
                rig.Send(SemiModularEvents.Set(9111, rig.Parameter("B1", "Type"), Rig.Index("B1", ModuleType.Shaper)));
                rig.Off(14001, 1);
                rig.Send(SemiModularEvents.Set(17000, rig.Parameter("O2", "Type"), Rig.Index("O2", ModuleType.Phaser)));
                for (int i = 0; i < 9; i++) rig.On(20000 + 77 * i, 10 + i, 50 + 3 * i, 0.3f);
                rig.Send(SynthEvent.AllNotesOff(26000));
                return rig.Render(32000, piece);
            }
            float[] whole = Play(256);
            Assert.That(Peak(whole), Is.GreaterThan(0.05f));
            foreach (int piece in new[] { 37, 64, 1024, 32000 })
                Assert.That(Play(piece), Is.EqualTo(whole), Invariant($"{piece} frames"));
        }

        [Test]
        public void ANoteStartsIsReleasedAndEnds()
        {
            using var rig = New();
            rig.On(100, 7, 60, 0.5f);
            rig.Off(10000, 7);
            float[] y = rig.Render(Sr / 2);
            Assert.That(Peak(y, 0, 100), Is.Zero);
            Assert.That(Peak(y, 12000), Is.Zero, "it ends");
            Assert.That(rig.synth->ActiveVoices, Is.Zero);
            List<VoiceEvent> events = rig.Events();
            Assert.That(events.Select(e => e.kind), Is.EqualTo(new[] { VoiceEventKind.Started, VoiceEventKind.Released, VoiceEventKind.Ended }));
            Assert.That(events[0].frame, Is.EqualTo(100));
            Assert.That(events[1].frame, Is.EqualTo(10000));
            Assert.That(events[2].frame, Is.InRange(10400, 10700), "10 ms after its release");
        }

        [Test]
        public void ANoteWithNoSourceIsSilentAndEnds()
        {
            using var rig = New().Put("A", ModuleType.Off);
            rig.On(0, 1, 60);
            Assert.That(Peak(rig.Render(4800)), Is.Zero);
            Assert.That(rig.synth->ActiveVoices, Is.Zero);
        }

        [Test]
        public void EachChannelHasItsLevelPanAndInterval()
        {
            using var rig = New();
            rig.Put("B", ModuleType.Wave).Put("C", ModuleType.Wave);
            rig.Set("A", "Pan", -1).Set("B", "Pan", 1).Set("B", "Pitch", 7).Set("B", "Level", 0.5f).Set("C", "Pitch", 12).Set("C", "Level", 0.25f);
            rig.On(0, 1, 57);
            var (l, r) = rig.Stereo(Sr);
            Assert.That(ToneCheck.Amplitude(l, 220, 4800), Is.EqualTo(1).Within(0.02));
            Assert.That(ToneCheck.Amplitude(r, 220, 4800), Is.LessThan(1e-3));
            Assert.That(ToneCheck.Amplitude(r, Hz(64), 4800), Is.EqualTo(0.5).Within(0.02));
            Assert.That(ToneCheck.Amplitude(l, Hz(64), 4800), Is.LessThan(1e-3));
            Assert.That(ToneCheck.Amplitude(l, 440, 4800), Is.EqualTo(0.25).Within(0.01));
        }

        /// <summary>A sine an octave up that moves the phase of another by a tenth of a cycle: its sidebands, though the first is not heard itself.</summary>
        [TestCase("B", 1, "A"), TestCase("C", 1, "A"), TestCase("C", 2, "B")]
        public void AChannelIsMovedByAnother(string channel, int from, string other)
        {
            using var rig = New();
            rig.Put("A", ModuleType.Off).Put(other, ModuleType.Wave).Put(channel, ModuleType.Wave);
            rig.Set(other, "Level", 0).Set(other, "Pitch", 12).Set(channel, "From", from).Set(channel, "Cross", 0.1f);
            rig.On(0, 1, 57);
            float[] y = rig.Render(Sr);
            // Phase modulation of 2 pi x 0.1 radians, J1(0.628) = 0.2989; the second sideband below, at -660 Hz, folds onto it: J2 = 0.0478.
            Assert.That(ToneCheck.Amplitude(y, 660, 4800), Is.EqualTo(0.2511).Within(0.002));
            Assert.That(ToneCheck.Amplitude(y, 440, 4800), Is.LessThan(1e-3), "the one that moves it is silent");
        }

        [Test]
        public void InsertsAreHeardInTheirPlaces()
        {
            // A ring modulator at a fixed frequency in each place: its two tones instead of the note's.
            foreach (string slot in new[] { "A1", "A2", "N1", "N2", "O1", "O3" })
            {
                using var rig = New();
                rig.Put(slot, ModuleType.RingMod, ("Frequency", 1000f), ("KeyFollow", 0f)).Set(slot, "Mix", 1);
                rig.On(0, 1, 69);
                float[] y = rig.Render(Sr);
                Assert.That(ToneCheck.Amplitude(y, 1440, 9600), Is.EqualTo(ToneCheck.Amplitude(y, 560, 9600)).Within(0.03), slot);
                Assert.That(ToneCheck.Amplitude(y, 1440, 9600), Is.GreaterThan(0.3), slot);
                Assert.That(ToneCheck.Amplitude(y, 440, 9600), Is.LessThan(2e-3), slot);
            }
        }

        [Test]
        public void AnInsertHasALevelAMixAndASwitch()
        {
            double Level(params (string name, float value)[] settings)
            {
                using var rig = New();
                rig.Put("A1", ModuleType.Filter, ("Cutoff", 20000f), ("Resonance", 0f));
                foreach (var (name, value) in settings) rig.Set("A1", name, value);
                rig.On(0, 1, 57);
                return Db(ToneCheck.Amplitude(rig.Render(Sr / 2), 220, 4800));
            }
            Assert.That(Level(("Level", 6)), Is.EqualTo(6).Within(0.2));
            Assert.That(Level(("Level", 6), ("Mix", 0)), Is.EqualTo(0).Within(0.2));
            Assert.That(Level(("Level", 6), ("On", 0)), Is.EqualTo(0).Within(0.2));
        }

        /// <summary>
        /// Another module, off, on or another choice while a low sine sounds: nothing above 6 kHz
        /// louder than -60 dB, where a step would put a tenth of itself.
        /// </summary>
        [Test]
        public void NothingStepsWhenASlotChanges()
        {
            (string slot, ModuleType from, ModuleType to)[] changes =
            {
                ("A", ModuleType.Wave, ModuleType.Double), ("A", ModuleType.Wave, ModuleType.Off), ("B", ModuleType.Off, ModuleType.Wave),
                ("A1", ModuleType.Off, ModuleType.Filter), ("A1", ModuleType.Filter, ModuleType.Comb), ("A2", ModuleType.LoopFilter, ModuleType.Off),
                ("N1", ModuleType.Off, ModuleType.Ladder), ("N2", ModuleType.Filter, ModuleType.InsertPhaser), ("O1", ModuleType.Filter, ModuleType.Delay), ("O2", ModuleType.Off, ModuleType.Comb),
            };
            var over = new List<string>();
            foreach (var (slot, from, to) in changes)
            {
                using var rig = New();
                rig.Put(slot, from);
                rig.On(0, 1, 36);
                rig.Send(SemiModularEvents.Set(12011, rig.Parameter(slot, "Type"), Rig.Index(slot, to)));
                float[] y = rig.Render(24000);
                double high = Above6k(y, 11000, 16000), before = Above6k(y, 5000, 10000);
                if (Db(high) > -60) over.Add(Invariant($"{slot}: {from} to {to}: {Db(high):F1} dB ({Db(before):F1} before)"));
            }
            foreach (string slot in new[] { "A1", "N1", "O1" })
            {
                using var rig = New();
                rig.Put(slot, ModuleType.Filter, ("Cutoff", 300f));
                rig.On(0, 1, 36);
                rig.Send(SemiModularEvents.Set(8011, rig.Parameter(slot, "On"), 0));
                rig.Send(SemiModularEvents.Set(12011, rig.Parameter(slot, "On"), 1));
                rig.Send(SemiModularEvents.Set(16011, rig.Parameter(slot, "Response"), 3));
                double high = Above6k(rig.Render(24000), 7000, 20000);
                if (Db(high) > -60) over.Add(Invariant($"{slot}: switched: {Db(high):F1} dB"));
            }
            Assert.That(over, Is.Empty, string.Join("\n", over));
        }

        /// <summary>The peak of what is above 6 kHz, by two high-pass filters of the second order run once each.</summary>
        static double Above6k(float[] y, int from, int to)
        {
            var f = new StateVariableFilter { mode = SvfMode.HighPass };
            f.Init(Sr);
            f.SetCoefficients(6000, 0.7071f);
            var g = f;
            double most = 0;
            for (int i = 0; i < to; i++)
            {
                float v = g.Next(f.Next(y[i]));
                if (i >= from) most = Math.Max(most, Math.Abs(v));
            }
            return most;
        }

        [Test]
        public void ASlotsModuleBringsItsOwnDefaults()
        {
            using var rig = New();
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 300f)).Set("A1", "Mix", 0.2f);
            rig.Put("A1", ModuleType.Comb);
            Assert.That(rig.synth->Value(rig.Parameter("A1", "Frequency")), Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Comb, 0).defaultValue));
            Assert.That(rig.synth->Value(rig.Parameter("A1", "Mix")), Is.EqualTo(ModuleCatalogue.DefaultMix(ModuleType.Comb)));
            rig.Set("A1", "Type", Rig.Index("A1", ModuleType.Comb));
            rig.Set("A1", "Frequency", 500).Set("A1", "Type", Rig.Index("A1", ModuleType.Comb));
            Assert.That(rig.synth->Value(rig.Parameter("A1", "Frequency")), Is.EqualTo(500), "the same module again changes nothing");
        }

        [Test]
        public void EightNotesSoundAndANinthTakesTheOldest()
        {
            using var rig = New();
            for (int i = 0; i < 8; i++) rig.On(100 * i, i, 50 + i);
            rig.Off(1000, 5);
            rig.On(1100, 8, 70);
            rig.On(1200, 9, 71);
            rig.Render(1500, 100);
            List<VoiceEvent> stolen = rig.Events().Where(e => e.kind == VoiceEventKind.Stolen).ToList();
            Assert.That(stolen.Select(e => (e.voiceId, e.otherVoiceId)), Is.EqualTo(new[] { (5, 8), (0, 9) }), "the released one first, then the oldest");
            Assert.That(rig.Of(8), Is.Not.EqualTo(-1));
            Assert.That(rig.Of(9), Is.Not.EqualTo(-1));
            Assert.That(rig.synth->Steals, Is.EqualTo(2));
        }

        [Test]
        public void MonoReturnsToTheNoteHeldAndLegatoKeepsItsEnvelopes()
        {
            foreach (var mode in new[] { WavetableVoiceMode.Mono, WavetableVoiceMode.Legato })
            {
                using var rig = New();
                rig.Shape(0, Rig.Points(2, (0, 0), (0.002f, 1), (0.1f, 0.25f), (0.01f, 0))).Set(SemiModularParameters.VoiceMode, (float)mode);
                rig.On(0, 1, 57);
                rig.On(12000, 2, 69);
                rig.Off(24000, 2);
                rig.Off(36000, 1);
                float[] y = rig.Render(Sr);
                Assert.That(ToneCheck.Amplitude(y.Take(12000).ToArray(), 220, 6000), Is.EqualTo(0.25).Within(0.01), "the first");
                Assert.That(ToneCheck.Amplitude(y.Take(24000).ToArray(), 440, 18000), Is.EqualTo(0.25).Within(0.01), "the second");
                Assert.That(ToneCheck.Amplitude(y.Take(36000).ToArray(), 220, 30000), Is.EqualTo(0.25).Within(0.01), "back to the first");
                Assert.That(Peak(y, 12000, 13000), mode == WavetableVoiceMode.Mono ? Is.GreaterThan(0.9f) : Is.LessThan(0.26f), mode.ToString());
                Assert.That(Peak(y, 40000), Is.Zero);
            }
        }

        [Test]
        public void ANoteRingsOnInItsOwnSlotsAndThenEnds()
        {
            using var rig = New();
            rig.Put("N1", ModuleType.Comb, ("Feedback", 0.98f), ("Damping", 20000f));
            rig.On(0, 1, 60);
            rig.Off(4800, 1);
            float[] y = rig.Render(5 * Sr);
            Assert.That(Rms(y, 9600, 14400), Is.GreaterThan(0.01), "the comb rings after the envelope");
            Assert.That(rig.synth->ActiveVoices, Is.Zero, "and not for ever");
            VoiceEvent ended = rig.Events().Single(e => e.kind == VoiceEventKind.Ended);
            Assert.That(ended.frame, Is.InRange(Sr, (long)((SemiModularVoice.TailSeconds + 0.2f) * Sr)));
            Assert.That(Peak(y, (int)ended.frame), Is.Zero);
        }

        [Test]
        public void ResetSilencesAndThenItPlaysAsBefore()
        {
            using var rig = Busy();
            rig.On(0, 1, 60);
            rig.Render(9600);
            rig.synth->Reset();
            Assert.That(Peak(rig.Render(9600)), Is.LessThan(1e-12f), "but for what keeps the filters from denormal numbers");
            rig.On(0, 2, 60);
            Assert.That(Peak(rig.Render(9600)), Is.GreaterThan(0.05f));
            rig.synth->PoisonForTest();
            rig.synth->limiterOn = true;
            Assert.That(rig.Render(256).All(float.IsFinite), Is.False);
            rig.synth->Reset();
            Assert.That(rig.Render(9600).All(float.IsFinite), Is.True);
        }

        [Test]
        public void ItsMemoryIsWithinTheTarget()
        {
            double megabytes = SemiModularSynth.BytesFor(Sr) / (1024.0 * 1024.0);
            TestContext.WriteLine(Invariant($"P8M10 memory: {megabytes:F1} MB; parameters {SemiModularParameters.Count}, destinations {SemiModularParameters.DestinationCount}, a voice {sizeof(SemiModularVoice)} bytes"));
            Assert.That(megabytes, Is.LessThanOrEqualTo(32));
        }

        /// <summary>The numbers the enums and the constants say twice.</summary>
        [Test]
        public void ItsNumbersAgree()
        {
            Assert.That(SemiModularParameters.Slots, Is.EqualTo(Rig.SlotNames.Length));
            Assert.That(SemiModularParameters.Count, Is.LessThanOrEqualTo(EventQueue.Capacity / 2), "a patch fits in half of the queue");
            Assert.That(SemiModularParameters.VoiceDestinations, Is.LessThanOrEqualTo(64), "one bit each");
            Assert.That(Enum.GetValues(typeof(SemiModularSource)).Length, Is.EqualTo(SemiModularParameters.SourceCount));
            Assert.That(Enum.GetValues(typeof(SemiModularDestination)).Length, Is.EqualTo(SemiModularParameters.DestinationCount));
            for (int d = 1; d < SemiModularParameters.DestinationCount; d++)
            {
                string name = ((SemiModularDestination)d).ToString();
                bool cell = SemiModularParameters.CellOf(d, out int slot, out int k);
                Assert.That(cell, Is.EqualTo(name.Contains("Cell") || name.EndsWith("Mix")), name);
                if (!cell) continue;
                Assert.That(name, Is.EqualTo(Rig.SlotNames[slot] + (name.EndsWith("Mix") ? "Mix" : "Cell" + (k + 1))));
                Assert.That(SemiModularParameters.DestinationOf(slot, k), Is.EqualTo(d), name);
            }
        }
    }
}
