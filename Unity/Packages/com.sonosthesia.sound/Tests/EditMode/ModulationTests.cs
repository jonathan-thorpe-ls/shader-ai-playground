// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Note expressions and the modulation matrix (phase 2 plan M12). Offline, through the Burst-compiled renderer.</summary>
    public unsafe class ModulationTests
    {
        const int Sr = 48000;
        /// <summary>Notes start here, once parameters set at frame 0 have finished their glide from the defaults.</summary>
        const long Start = 4800;
        const double From = 0.3, To = 0.8;

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>A sine at full gain, open filter, instant attack and release, sustain 1; then the overrides.</summary>
        static List<SynthEvent> Plain(params (P p, float v)[] overrides)
        {
            var events = new List<SynthEvent>
            {
                Set(P.MasterGainDb, 0f), Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f), Set(P.AmpRelease, 0f),
                Set(P.CutoffHz, 20000f), Set(P.FilterSustain, 0f), Set(P.Osc1Shape, 3f), Set(P.Osc1Level, 0.5f),
            };
            foreach (var (p, v) in overrides) events.Add(Set(p, v));
            return events;
        }

        static List<SynthEvent> Slot(List<SynthEvent> events, int slot, ModSource source, ModDestination destination, float amount)
        {
            events.Add(Set(SubtractiveParameters.SlotSource(slot), (float)source));
            events.Add(Set(SubtractiveParameters.SlotDestination(slot), (float)destination));
            events.Add(Set(SubtractiveParameters.SlotAmount(slot), amount));
            return events;
        }

        static (float[] l, float[] r) Note(List<SynthEvent> events, float pitch = 69f, float velocity = 1f, double seconds = 1.0, int hostBlock = 256)
        {
            events.Add(SynthEvent.NoteOn(Start, 1, pitch, velocity));
            return OfflineRenderer.RenderStereo(events, (int)(seconds * Sr), hostBlock);
        }

        static ReadOnlySpan<float> Window(float[] s, double from = From, double to = To) =>
            new ReadOnlySpan<float>(s, (int)(from * Sr), (int)((to - from) * Sr));

        /// <summary>The sounding pitch in MIDI note units, from the zero crossings of the left channel.</summary>
        static double MeasuredPitch(float[] s) => 69.0 + 12.0 * Math.Log(SignalAnalysis.EstimateFrequency(Window(s), Sr) / 440.0, 2.0);

        static double Pitch(List<SynthEvent> events, float pitch = 69f, float velocity = 1f) => MeasuredPitch(Note(events, pitch, velocity).l);

        static double MaxDifference(float[] a, float[] b, double from = From, double to = To)
        {
            double m = 0;
            for (int i = (int)(from * Sr); i < (int)(to * Sr); i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
            return m;
        }

        /// <summary>Renders the events and copies one slot's own output (before pan) to the returned array.</summary>
        static float[] Tap(List<SynthEvent> events, int frames, int slot)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var tap = new float[frames];
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* t = tap)
                fixed (float* l = left)
                fixed (float* r = right)
                {
                    synth->tapSlot = slot;
                    synth->tap = t;
                    synth->tapLength = frames;
                    OfflineRenderer.RenderStereo(synth, events, l, r, frames, 256);
                    synth->tap = null;
                }
                return tap;
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        // ---------------------------------------------------------------- expressions

        [Test]
        public void AnExpressionReachesOnlyTheNoteWithThatIdentifier()
        {
            // Two notes on the same key; X routed to pitch, an octave per unit; X = 1 sent to the second only.
            List<SynthEvent> Events()
            {
                List<SynthEvent> e = Slot(Plain(), 0, ModSource.NoteX, ModDestination.Pitch, 0.5f);
                e.Add(SynthEvent.NoteOn(Start, 1, 60, 1f));
                e.Add(SynthEvent.NoteOn(Start, 2, 60, 1f));
                e.Add(SynthEvent.Expression(Start + 100, 2, NoteExpression.X, 1f));
                return e;
            }
            float[] first = Tap(Events(), Sr, 0), second = Tap(Events(), Sr, 1);
            double f1 = SignalAnalysis.EstimateFrequency(Window(first), Sr), f2 = SignalAnalysis.EstimateFrequency(Window(second), Sr);
            Debug.Log($"M12 two notes on key 60, X = 1 to the second: {f1:F2} Hz and {f2:F2} Hz");
            Assert.That(f1, Is.EqualTo(261.626).Within(0.05), "the first note keeps its pitch");
            Assert.That(f2, Is.EqualTo(523.251).Within(0.1), "the second note moves an octave");

            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var l = new float[Sr / 2];
                var r = new float[Sr / 2];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(synth, Events(), pl, pr, l.Length, 256);
                Assert.That(synth->Voice(0).Expression(NoteExpression.X), Is.EqualTo(0f));
                Assert.That(synth->Voice(1).Expression(NoteExpression.X), Is.EqualTo(1f));
                Assert.That(synth->Voice(1).Expression(NoteExpression.Y), Is.EqualTo(0f));
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test]
        public void AnExpressionReachesItsValueIn20Milliseconds()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var l = new float[Sr];
                var r = new float[Sr];
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    var events = Plain();
                    events.Add(SynthEvent.NoteOn(Start, 1, 60, 1f));
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, (int)Start + 960, 256);
                    // The note updates every 32 frames from its start: send the expression on one of those frames.
                    long at = synth->Frame;
                    var change = new List<SynthEvent> { SynthEvent.Expression(at, 1, NoteExpression.Y, -0.8f) };
                    OfflineRenderer.RenderStereo(synth, change, pl, pr, 480 + 32, 256);
                    float half = synth->Voice(0).Expression(NoteExpression.Y);
                    OfflineRenderer.RenderStereo(synth, new List<SynthEvent>(), pl, pr, 480 - 64, 256);
                    float almost = synth->Voice(0).Expression(NoteExpression.Y);
                    OfflineRenderer.RenderStereo(synth, new List<SynthEvent>(), pl, pr, 32, 256);
                    float done = synth->Voice(0).Expression(NoteExpression.Y);
                    Debug.Log($"M12 expression to -0.8: {half:F4} after 10 ms, {almost:F4} one control block before 20 ms, {done:F4} at 20 ms");
                    Assert.That(half, Is.EqualTo(-0.4f).Within(0.03f), "halfway at 10 ms");
                    Assert.That(almost, Is.GreaterThan(-0.8f), "not yet there before 20 ms");
                    Assert.That(done, Is.EqualTo(-0.8f).Within(1e-6f), "there at 20 ms");
                }
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test]
        public void AnExpressionSentDuringAStealFadeIsKeptForTheNote()
        {
            // Ten notes: the ninth starts at once in the spare slot (phase 3, M11) while note 1 fades in slot 0; the
            // tenth, 5 frames later, finds no free slot and waits 5 ms in slot 1 (note 2's); its X arrives while it waits.
            var events = Slot(Plain(), 0, ModSource.NoteX, ModDestination.Pitch, 0.5f);
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(Start, k + 1, 48 + k, 1f));
            events.Add(SynthEvent.NoteOn(Start + 4800, 9, 59, 1f));
            events.Add(SynthEvent.NoteOn(Start + 4805, 10, 60, 1f));
            events.Add(SynthEvent.Expression(Start + 4810, 10, NoteExpression.X, 1f));
            float[] tap = Tap(events, Sr, 1);
            double f = SignalAnalysis.EstimateFrequency(Window(tap, 0.5, 0.9), Sr);
            Assert.That(f, Is.EqualTo(523.251).Within(0.1), "the stolen slot plays the tenth note an octave up");
        }

        // ---------------------------------------------------------------- sources

        [Test]
        public void EachSourceMovesPitchByItsValue([Values(ModSource.Velocity, ModSource.Key, ModSource.AmpEnvelope,
            ModSource.FilterEnvelope, ModSource.NoteX, ModSource.NoteY)] ModSource source)
        {
            // One unit of amount to pitch is 24 semitones; amount 0.5 gives 12 semitones per unit of source.
            var events = Slot(Plain((P.FilterAttack, 0f), (P.FilterSustain, 1f)), 0, source, ModDestination.Pitch, 0.5f);
            float pitch = 69f, velocity = 1f;
            double expected;
            switch (source)
            {
                case ModSource.Velocity: velocity = 0.25f; expected = 69 + 12 * 0.25; break;
                case ModSource.Key: pitch = 72f; expected = 72 + 12 * 0.2; break;
                case ModSource.NoteX:
                case ModSource.NoteY:
                    // One frame after the note starts: an expression for a note that does not exist yet is dropped.
                    events.Add(SynthEvent.Expression(Start + 1, 1, source == ModSource.NoteX ? NoteExpression.X : NoteExpression.Y, -0.5f));
                    expected = 69 - 6;
                    break;
                default: expected = 69 + 12; break; // the envelopes sit at sustain 1
            }
            double measured = Pitch(events, pitch, velocity);
            Debug.Log($"M12 {source} to pitch: {measured:F3}, expected {expected:F3}");
            Assert.That(measured, Is.EqualTo(expected).Within(0.01));
        }

        [Test]
        public void Lfo1AsASourceSweepsPitchByItsDepth()
        {
            var events = Slot(Plain((P.LfoRateHz, 2f)), 0, ModSource.Lfo1, ModDestination.Pitch, 1f / 24f);
            var f = EffectTests.CycleFrequencies(Note(events, 69, 1, 2.2).l, 0.2, 2.2);
            double ratio = f.Max(x => x.hz) / f.Min(x => x.hz);
            Assert.That(12 * Math.Log(ratio, 2), Is.EqualTo(2.0).Within(0.05), "±1 semitone");
            Assert.That(EffectTests.ModulationRate(f), Is.EqualTo(2.0).Within(0.06));
        }

        [Test]
        public void Lfo2RateHzSetsTheRateOfTheNoteLfo([Values(1f, 4f)] float rate)
        {
            var events = Slot(Plain((P.Lfo2RateHz, rate)), 0, ModSource.Lfo2, ModDestination.Pitch, 1f / 24f);
            var f = EffectTests.CycleFrequencies(Note(events, 69, 1, 2.2).l, 0.2, 2.2);
            double measured = EffectTests.ModulationRate(f);
            Assert.That(measured, Is.EqualTo(rate).Within(0.03 * rate), $"{measured:F3} Hz");
        }

        [Test]
        public void Lfo2RestartsAtEachNoteStart()
        {
            // The note LFO is the only thing moving; two notes started 0.37 s apart play the same samples from their starts.
            const int offset = 17760; // 0.37 s
            var events = Slot(Plain((P.Lfo2RateHz, 3f)), 0, ModSource.Lfo2, ModDestination.Pitch, 0.1f);
            events.Add(SynthEvent.NoteOn(Start, 1, 60, 1f));
            events.Add(SynthEvent.NoteOn(Start + offset, 2, 60, 1f));
            float[] a = Tap(events, 2 * Sr, 0), b = Tap(events, 2 * Sr, 1);
            double m = 0;
            for (int i = 0; i < Sr; i++) m = Math.Max(m, Math.Abs(a[Start + i] - b[Start + offset + i]));
            Assert.That(m, Is.LessThan(1e-6), "the second note's LFO started at its own start");
        }

        [Test]
        public void ModWheelIsASourceForTheSlots()
        {
            var events = Slot(Plain((P.ModWheel, 0.5f)), 0, ModSource.ModWheel, ModDestination.Pitch, 0.5f);
            Assert.That(Pitch(events), Is.EqualTo(69 + 6).Within(0.01));
            Assert.That(SubtractiveParameters.Info(P.ModWheel).persist, Is.False, "a performance value");
        }

        static void AssertMacroMovesPitch(P macro, ModSource source)
        {
            var events = Slot(Plain((macro, 0.75f)), 0, source, ModDestination.Pitch, 1f / 3f);
            Assert.That(Pitch(events), Is.EqualTo(69 + 6).Within(0.01), $"{macro} at 0.75, one third of the range: 6 semitones");
        }

        [Test] public void Macro1IsASourceForTheSlots() => AssertMacroMovesPitch(P.Macro1, ModSource.Macro1);
        [Test] public void Macro2IsASourceForTheSlots() => AssertMacroMovesPitch(P.Macro2, ModSource.Macro2);
        [Test] public void Macro3IsASourceForTheSlots() => AssertMacroMovesPitch(P.Macro3, ModSource.Macro3);
        [Test] public void Macro4IsASourceForTheSlots() => AssertMacroMovesPitch(P.Macro4, ModSource.Macro4);

        // ---------------------------------------------------------------- destinations

        [Test]
        public void EachDestinationMovesWhatItNames([Values] ModDestination destination)
        {
            if (destination == ModDestination.None) return;
            // The stage times and the filter envelope's peak do not act on this held note (instant attack,
            // no release, no filter envelope): StageFactorTests cover them (sound phase 6).
            if (destination >= ModDestination.AmpAttack && destination != ModDestination.AmpPeak) return;
            // From velocity 1 with amount 0.25: compared with a render that sets the moved value directly.
            (P, float)[] common = { (P.Osc2Shape, 3f), (P.CutoffHz, 1000f), (P.Resonance, 0.2f), (P.Osc1Shape, 1f) };
            var modulated = Slot(Plain(common), 0, ModSource.Velocity, destination, 0.25f);
            List<SynthEvent> reference;
            float pitch = 57f;
            switch (destination)
            {
                case ModDestination.Pitch: reference = Plain(common); pitch = 57 + 6; break;
                case ModDestination.Osc2Pitch: reference = Plain(common.Append((P.Osc2Level, 0.5f)).Append((P.Osc2Semitones, 6f)).ToArray()); modulated.Add(Set(P.Osc2Level, 0.5f)); break;
                case ModDestination.PulseWidth: reference = Plain(common.Append((P.PulseWidth, 0.5f + 0.49f * 0.25f)).ToArray()); break;
                case ModDestination.Osc1Level: reference = Plain(common.Append((P.Osc1Level, 0.75f)).ToArray()); break;
                case ModDestination.Osc2Level: reference = Plain(common.Append((P.Osc2Level, 0.25f)).ToArray()); break;
                case ModDestination.NoiseLevel: reference = Plain(common.Append((P.NoiseLevel, 0.25f)).ToArray()); break;
                case ModDestination.Cutoff: reference = Plain(common.Append((P.CutoffHz, 4000f)).ToArray()); break;
                case ModDestination.Resonance: reference = Plain(common.Append((P.Resonance, 0.45f)).ToArray()); break;
                case ModDestination.Level: reference = Plain(common.Append((P.Osc1Level, 0.5f * 1.25f)).ToArray()); break;
                // The amplitude envelope's peak is added to Level (sound phase 6).
                case ModDestination.AmpPeak: reference = Plain(common.Append((P.Osc1Level, 0.5f * 1.25f)).ToArray()); break;
                default: reference = Plain(common); break; // Pan
            }
            var (ml, mr) = Note(modulated, 57);
            var (rl, rr) = Note(reference, pitch);
            if (destination == ModDestination.Pan)
            {
                // Pan 0.25: the left gain falls to 0.75, the right stays at 1.
                Assert.That(MaxDifference(mr, rr), Is.LessThan(1e-6), "right unchanged");
                double m = 0;
                for (int i = (int)(From * Sr); i < (int)(To * Sr); i++) m = Math.Max(m, Math.Abs(ml[i] - 0.75f * rl[i]));
                Assert.That(m, Is.LessThan(1e-6), "left at 0.75");
                return;
            }
            double rms = SignalAnalysis.Rms(Window(rl));
            double difference = MaxDifference(ml, rl);
            Debug.Log($"M12 destination {destination}: largest difference from the direct setting {difference:E2} (signal RMS {rms:F4})");
            Assert.That(rms, Is.GreaterThan(0.01));
            Assert.That(difference, Is.LessThan(1e-4), $"{destination} from velocity 1 at amount 0.25");
            Assert.That(MaxDifference(ml, Note(Plain(common), 57).l), Is.GreaterThan(1e-3), "and it differs from no route");
        }

        [Test]
        public void EightSlotsOnOneDestinationAdd()
        {
            var events = Plain();
            for (int k = 0; k < SubtractiveParameters.ModSlots; k++) Slot(events, k, ModSource.Velocity, ModDestination.Pitch, 1f / 24f);
            Assert.That(Pitch(events), Is.EqualTo(69 + 8).Within(0.01));
        }

        [Test]
        public void ModulatedValuesClampAtTheParameterRanges()
        {
            // Level 0.5 + 1 is 1; cutoff 4 kHz up 8 octaves is 20 kHz; resonance 0.5 - 1 is 0.
            var common = new[] { (P.Osc1Shape, 0f), (P.CutoffHz, 4000f), (P.Resonance, 0.5f) };
            var modulated = Plain(common);
            Slot(modulated, 0, ModSource.Velocity, ModDestination.Osc1Level, 1f);
            Slot(modulated, 1, ModSource.Velocity, ModDestination.Cutoff, 1f);
            Slot(modulated, 2, ModSource.Velocity, ModDestination.Resonance, -1f);
            var reference = Plain(common.Concat(new[] { (P.Osc1Level, 1f), (P.CutoffHz, 20000f), (P.Resonance, 0f) }).ToArray());
            Assert.That(MaxDifference(Note(modulated).l, Note(reference).l), Is.LessThan(1e-4));
        }

        [Test]
        public void LevelCannotGoBelowSilence()
        {
            var events = Slot(Plain(), 0, ModSource.Velocity, ModDestination.Level, -1f);
            Slot(events, 1, ModSource.Velocity, ModDestination.Level, -1f);
            Assert.That(SignalAnalysis.Peak(Window(Note(events).l)), Is.EqualTo(0f));
        }

        // ---------------------------------------------------------------- timing

        static List<SynthEvent> ModulatedSequence()
        {
            List<SynthEvent> e = SubtractiveSynthTests.Sequence();
            Slot(e, 0, ModSource.NoteX, ModDestination.Pitch, 0.1f);
            Slot(e, 1, ModSource.NoteY, ModDestination.Cutoff, 0.3f);
            Slot(e, 2, ModSource.Lfo2, ModDestination.Pan, 0.8f);
            Slot(e, 3, ModSource.Velocity, ModDestination.Level, -0.3f);
            Slot(e, 4, ModSource.ModWheel, ModDestination.PulseWidth, 0.5f);
            e.Add(Set(P.ModWheel, 0.7f, 30011));
            e.Add(Set(P.Lfo2RateHz, 3.3f, 777));
            for (int k = 0; k < 40; k++)
            {
                long t = 1000 + 5003L * k;
                for (int id = 1; id <= 12; id++)
                {
                    e.Add(SynthEvent.Expression(t + id, id, NoteExpression.X, (float)Math.Sin(0.3 * k + id)));
                    e.Add(SynthEvent.Expression(t + 2 * id, id, NoteExpression.Y, (float)Math.Cos(0.2 * k * id)));
                }
            }
            return e;
        }

        [Test]
        public void RenderingWithSlotsAndExpressionsDoesNotDependOnHostBlockSize()
        {
            var (refL, refR) = OfflineRenderer.RenderStereo(ModulatedSequence(), 5 * Sr, 256);
            Assert.That(FirstBitDifference(refL, refR), Is.Not.EqualTo(-1), "the pan route makes the channels differ");
            var (plainL, _) = OfflineRenderer.RenderStereo(SubtractiveSynthTests.Sequence(), 5 * Sr, 256);
            Assert.That(FirstBitDifference(refL, plainL), Is.Not.EqualTo(-1), "the routes change the sound");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                var (l, r) = OfflineRenderer.RenderStereo(ModulatedSequence(), 5 * Sr, block);
                Assert.That(FirstBitDifference(refL, l), Is.EqualTo(-1), $"host block {block}: left");
                Assert.That(FirstBitDifference(refR, r), Is.EqualTo(-1), $"host block {block}: right");
            }
        }

        [Test]
        public void ASlotWithNoSourceOrNoDestinationChangesNothing()
        {
            var (refL, refR) = OfflineRenderer.RenderStereo(SubtractiveSynthTests.Sequence(), 3 * Sr);
            List<SynthEvent> e = SubtractiveSynthTests.Sequence();
            Slot(e, 0, ModSource.None, ModDestination.Pitch, 1f);
            Slot(e, 1, ModSource.Velocity, ModDestination.None, 1f);
            e.Add(Set(P.Macro2, 0.6f));
            e.Add(SynthEvent.Expression(2000, 1, NoteExpression.X, 0.5f));
            var (l, r) = OfflineRenderer.RenderStereo(e, 3 * Sr);
            Assert.That(FirstBitDifference(refL, l), Is.EqualTo(-1));
            Assert.That(FirstBitDifference(refR, r), Is.EqualTo(-1));
        }

        /// <summary>The render's time over the reference's: measured on the Mac at phase 7 M3, with half as much again.</summary>
        const double MaxSpeedRatio = 28;
        const int SpeedSeconds = 5;

        /// <summary>Eight ladder voices with every slot active and expressions.</summary>
        static List<SynthEvent> SpeedEvents()
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, 3f),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f),
            };
            Slot(events, 0, ModSource.NoteX, ModDestination.Pitch, 0.1f);
            Slot(events, 1, ModSource.NoteY, ModDestination.Cutoff, 0.3f);
            Slot(events, 2, ModSource.Lfo2, ModDestination.Pan, 0.8f);
            Slot(events, 3, ModSource.Lfo1, ModDestination.PulseWidth, 0.3f);
            Slot(events, 4, ModSource.Velocity, ModDestination.Level, -0.2f);
            Slot(events, 5, ModSource.FilterEnvelope, ModDestination.Resonance, 0.2f);
            Slot(events, 6, ModSource.Key, ModDestination.Osc2Pitch, 0.05f);
            Slot(events, 7, ModSource.Macro1, ModDestination.NoiseLevel, 0.1f);
            for (int k = 0; k < 8; k++)
            {
                events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
                events.Add(SynthEvent.Expression(Sr + k, k + 1, NoteExpression.X, 0.3f));
                events.Add(SynthEvent.Expression(Sr + k, k + 1, NoteExpression.Y, -0.4f));
            }
            return events;
        }

        /// <summary>The eight slots have not become slower, whatever the machine is doing (phase 7, M3).</summary>
        [Test]
        public void EightVoicesWithEightSlotsDoNotSlowDown()
        {
            List<SynthEvent> events = SpeedEvents();
            double ratio = TimeGuard.AgainstReference(() => OfflineRenderer.RenderStereo(events, SpeedSeconds * Sr), out double ms, out double reference);
            Debug.Log(SoundChecks.Inv($"P7 speed guard, eight slots: {ms:F1} ms against {reference:F2} ms, ratio {ratio:F2} (at most {MaxSpeedRatio})"));
            Assert.That(ratio, Is.LessThanOrEqualTo(MaxSpeedRatio));
        }

        /// <summary>The floor of phase 1, 20 times real time, for an idle machine (explicit since phase 7, M3).</summary>
        [Test, Explicit, Category("SoundPerformance")]
        public void EightVoicesWithEightSlotsRenderFasterThanRealTime()
        {
            List<SynthEvent> events = SpeedEvents();
            TimeGuard.AgainstReference(() => OfflineRenderer.RenderStereo(events, SpeedSeconds * Sr), out double ms, out _);
            double factor = SpeedSeconds * 1000 / ms;
            Debug.Log(SoundChecks.Inv($"M12 speed, 8 ladder voices, 8 active slots and expressions, effects off: {SpeedSeconds} s rendered in {ms:F1} ms, {factor:F1} x real time, {100 / factor:F2} % of one core"));
            Assert.That(factor, Is.GreaterThanOrEqualTo(20));
        }

        // ---------------------------------------------------------------- the slot parameters, one test each

        enum Aspect { Source, Destination, Amount }

        /// <summary>
        /// One slot's three parameters each change the route: the source (velocity against key),
        /// the destination (pitch against oscillator 2's pitch, which is silent here), the amount
        /// (1 against 2 semitones).
        /// </summary>
        static void AssertSlot(int slot, Aspect aspect)
        {
            double Shift(ModSource s, ModDestination d, float amount) =>
                Pitch(Slot(Plain(), slot, s, d, amount)) - 69;
            const float semitone = 1f / 24f;
            switch (aspect)
            {
                case Aspect.Source:
                    Assert.That(Shift(ModSource.Velocity, ModDestination.Pitch, semitone), Is.EqualTo(1).Within(0.01), "velocity 1");
                    Assert.That(Shift(ModSource.Key, ModDestination.Pitch, semitone), Is.EqualTo(0.15).Within(0.01), "key 69: 0.15");
                    break;
                case Aspect.Destination:
                    Assert.That(Shift(ModSource.Velocity, ModDestination.Pitch, semitone), Is.EqualTo(1).Within(0.01));
                    Assert.That(Shift(ModSource.Velocity, ModDestination.Osc2Pitch, semitone), Is.EqualTo(0).Within(0.01), "oscillator 2 is silent");
                    break;
                default:
                    Assert.That(Shift(ModSource.Velocity, ModDestination.Pitch, semitone), Is.EqualTo(1).Within(0.01));
                    Assert.That(Shift(ModSource.Velocity, ModDestination.Pitch, -2 * semitone), Is.EqualTo(-2).Within(0.01));
                    break;
            }
        }

        [Test] public void Mod1SourceSelectsTheSignal() => AssertSlot(0, Aspect.Source);
        [Test] public void Mod1DestinationSelectsTheTarget() => AssertSlot(0, Aspect.Destination);
        [Test] public void Mod1AmountScalesTheRoute() => AssertSlot(0, Aspect.Amount);
        [Test] public void Mod2SourceSelectsTheSignal() => AssertSlot(1, Aspect.Source);
        [Test] public void Mod2DestinationSelectsTheTarget() => AssertSlot(1, Aspect.Destination);
        [Test] public void Mod2AmountScalesTheRoute() => AssertSlot(1, Aspect.Amount);
        [Test] public void Mod3SourceSelectsTheSignal() => AssertSlot(2, Aspect.Source);
        [Test] public void Mod3DestinationSelectsTheTarget() => AssertSlot(2, Aspect.Destination);
        [Test] public void Mod3AmountScalesTheRoute() => AssertSlot(2, Aspect.Amount);
        [Test] public void Mod4SourceSelectsTheSignal() => AssertSlot(3, Aspect.Source);
        [Test] public void Mod4DestinationSelectsTheTarget() => AssertSlot(3, Aspect.Destination);
        [Test] public void Mod4AmountScalesTheRoute() => AssertSlot(3, Aspect.Amount);
        [Test] public void Mod5SourceSelectsTheSignal() => AssertSlot(4, Aspect.Source);
        [Test] public void Mod5DestinationSelectsTheTarget() => AssertSlot(4, Aspect.Destination);
        [Test] public void Mod5AmountScalesTheRoute() => AssertSlot(4, Aspect.Amount);
        [Test] public void Mod6SourceSelectsTheSignal() => AssertSlot(5, Aspect.Source);
        [Test] public void Mod6DestinationSelectsTheTarget() => AssertSlot(5, Aspect.Destination);
        [Test] public void Mod6AmountScalesTheRoute() => AssertSlot(5, Aspect.Amount);
        [Test] public void Mod7SourceSelectsTheSignal() => AssertSlot(6, Aspect.Source);
        [Test] public void Mod7DestinationSelectsTheTarget() => AssertSlot(6, Aspect.Destination);
        [Test] public void Mod7AmountScalesTheRoute() => AssertSlot(6, Aspect.Amount);
        [Test] public void Mod8SourceSelectsTheSignal() => AssertSlot(7, Aspect.Source);
        [Test] public void Mod8DestinationSelectsTheTarget() => AssertSlot(7, Aspect.Destination);
        [Test] public void Mod8AmountScalesTheRoute() => AssertSlot(7, Aspect.Amount);

        // ---------------------------------------------------------------- metadata

        [Test]
        public void SlotParametersAreLaidOutSourceDestinationAmount()
        {
            for (int k = 0; k < SubtractiveParameters.ModSlots; k++)
            {
                string n = (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.That(SubtractiveParameters.SlotSource(k).ToString(), Is.EqualTo("Mod" + n + "Source"));
                Assert.That(SubtractiveParameters.SlotDestination(k).ToString(), Is.EqualTo("Mod" + n + "Destination"));
                Assert.That(SubtractiveParameters.SlotAmount(k).ToString(), Is.EqualTo("Mod" + n + "Amount"));
                Assert.That(SubtractiveParameters.SlotOf(SubtractiveParameters.SlotAmount(k)), Is.EqualTo(k));
                Assert.That(SubtractiveParameters.Info(SubtractiveParameters.SlotSource(k)).choices, Has.Length.EqualTo(Enum.GetValues(typeof(ModSource)).Length));
                Assert.That(SubtractiveParameters.Info(SubtractiveParameters.SlotDestination(k)).choices, Has.Length.EqualTo(Enum.GetValues(typeof(ModDestination)).Length));
            }
            Assert.That(SubtractiveParameters.SlotOf(P.Lfo2RateHz), Is.EqualTo(-1));
            Assert.That(ModulationText.FormatAmount(ModDestination.Pitch, 0.5f), Is.EqualTo("+12.0 st"));
            Assert.That(ModulationText.FormatAmount(ModDestination.Cutoff, -0.25f), Is.EqualTo("-2.0 oct"));
            Assert.That(ModulationText.FormatAmount(ModDestination.Level, 0.5f), Is.EqualTo("+50 %"));
            Assert.That(ModulationText.FormatAmount(ModDestination.Pan, 0.5f), Is.EqualTo("+0.50"));
            Assert.That(ModulationText.FormatAmount(ModDestination.None, -0.5f), Is.EqualTo(ModulationText.NoDestination));
        }
    }
}
