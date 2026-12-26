// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.10, M3 and M4).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using D = Sonosthesia.Sound.Engine.ModDestination;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using S = Sonosthesia.Sound.Engine.SemiModularParameters;
using SD = Sonosthesia.Sound.Engine.SemiModularDestination;
using SS = Sonosthesia.Sound.Engine.SemiModularSource;
using W = Sonosthesia.Sound.Engine.WavetableParam;
using WD = Sonosthesia.Sound.Engine.WavetableDestination;
using WS = Sonosthesia.Sound.Engine.WavetableSource;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// Signed macros and a note's own amount of a macro, on the three note instruments (Virtual
    /// Instrument phase 4 plan §5.2): macro 1 is the source of a route to the pitch and of one to a
    /// stage factor, macro 2 the scale of a route from the velocity to the pitch.
    /// </summary>
    public sealed unsafe class VoiceMacroTests
    {
        const int Sr = 48000, Frames = 9600;

        public enum Instrument { Subtractive, Wavetable, SemiModular }

        WavetableTestBank _tables;
        SemiModularRig.Sounds _sounds;

        [OneTimeSetUp]
        public void Build()
        {
            _tables = new WavetableTestBank("Basics");
            _sounds = new SemiModularRig.Sounds();
        }

        [OneTimeTearDown]
        public void Free()
        {
            _tables?.Dispose();
            _sounds?.Dispose();
        }

        /// <summary>A render and the voices at its end.</summary>
        sealed class Take
        {
            public float[] left = new float[Frames], right = new float[Frames];
            public readonly List<VoiceState> voices = new List<VoiceState>();
            public bool anyMacrosOn;
            public VoiceState Of(int id) => voices.Single(v => v.voiceId == id);
        }

        Take Play(Instrument instrument, float macro1, float macro2, IEnumerable<SynthEvent> events, float velocityRoute = 0f, bool mono = false)
        {
            var take = new Take();
            fixed (float* l = take.left, r = take.right)
                switch (instrument)
                {
                    case Instrument.Subtractive:
                    {
                        SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
                        void Route(int k, ModSource from, D to, float amount, ModSource scale)
                        {
                            s->Initialise(SubtractiveParameters.SlotSource(k), (float)from);
                            s->Initialise(SubtractiveParameters.SlotDestination(k), (float)to);
                            s->Initialise(SubtractiveParameters.SlotAmount(k), amount);
                            s->Initialise(P.Mod1Scale + k, (float)scale);
                        }
                        Route(0, ModSource.Macro1, D.Pitch, 0.25f, ModSource.None);
                        Route(1, ModSource.Macro1, D.AmpAttack, 0.5f, ModSource.None);
                        Route(2, ModSource.Velocity, D.Pitch, velocityRoute, ModSource.Macro2);
                        s->Initialise(P.AmpAttack, 0.05f);
                        s->Initialise(P.Macro1, macro1);
                        s->Initialise(P.Macro2, macro2);
                        OfflineRenderer.RenderStereo(s, events, l, r, Frames, 256);
                        for (int v = 0; v < SubtractiveSynth.SlotCount; v++) take.voices.Add(s->VoiceStateAt(v));
                        SubtractiveSynth.Destroy(s);
                        break;
                    }
                    case Instrument.Wavetable:
                    {
                        var bank = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
                        UnsafeUtility.MemClear(bank, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
                        for (int t = 0; t < _tables.Bank.Length; t++) bank[t] = _tables.Bank[t];
                        WavetableSynth* s = WavetableSynth.Create(Sr);
                        s->SetBank(bank);
                        void Route(int k, WS from, WD to, float amount, WS scale)
                        {
                            s->Initialise(WavetableParameters.RouteSource(k), (float)from);
                            s->Initialise(WavetableParameters.RouteDestination(k), (float)to);
                            s->Initialise(WavetableParameters.RouteAmount(k), amount);
                            s->Initialise(WavetableParameters.RouteScale(k), (float)scale);
                        }
                        Route(0, WS.Macro1, WD.Pitch, 0.25f, WS.None);
                        Route(1, WS.Macro1, WD.Env4Attack, 0.5f, WS.None);
                        Route(2, WS.Velocity, WD.Pitch, velocityRoute, WS.Macro2);
                        s->Initialise(W.VoiceMode, mono ? (float)WavetableVoiceMode.Mono : 0f);
                        s->Initialise(W.Macro1, macro1);
                        s->Initialise(W.Macro2, macro2);
                        OfflineRenderer.RenderStereo(s, events, l, r, Frames, 256);
                        for (int v = 0; v < WavetableSynth.SlotCount; v++) take.voices.Add(s->VoiceStateAt(v));
                        WavetableSynth.Destroy(s);
                        UnsafeUtility.Free(bank, Allocator.Persistent);
                        break;
                    }
                    default:
                    {
                        using var rig = new SemiModularRig(_sounds);
                        rig.Put("A", ModuleType.Wave).Shape(0, SemiModularRig.Points(1, (0f, 0f), (0.05f, 1f), (0.05f, 0f)))
                            .Route(SS.Macro1, SD.Pitch, 0.25f).Route(SS.Macro1, SD.Attack, 0.5f).Route(SS.Velocity, SD.Pitch, velocityRoute, SS.Macro2);
                        rig.Set(S.Macro1, macro1).Set(S.Macro1 + 1, macro2);
                        rig.Set(S.VoiceMode, mono ? (float)WavetableVoiceMode.Mono : 0f);
                        OfflineRenderer.RenderStereo(rig.synth, events, l, r, Frames, 256);
                        for (int v = 0; v < EngineLimits.SlotCount; v++) take.voices.Add(rig.synth->VoiceStateAt(v));
                        break;
                    }
                }
            return take;
        }

        static SynthEvent On(long time, int id, float pitch) => SynthEvent.NoteOn(time, id, pitch, 0.8f);
        static SynthEvent Own(long time, int id, int macro, float amount, int ramp = 0) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = id, parameter = VoiceMacros.FirstDestination + macro, value0 = amount, value1 = ramp };

        static void Same(Take a, Take b, string what)
        {
            Assert.That(a.left.Max(Math.Abs), Is.GreaterThan(0.001f), what + ": it sounds");
            Assert.That(SoundChecks.FirstDifference(a.left, b.left), Is.EqualTo(-1), what + ", left");
            Assert.That(SoundChecks.FirstDifference(a.right, b.right), Is.EqualTo(-1), what + ", right");
        }

        [Test] // Virtual Instrument phase 4, M3
        public void AMacroBelowZeroMirrorsItsSource([Values] Instrument i)
        {
            float rest = Play(i, 0f, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch;
            float up = Play(i, 1f, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch, down = Play(i, -1f, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch;
            Assert.That(up - rest, Is.GreaterThan(1f));
            Assert.That(rest - down, Is.EqualTo(up - rest).Within(1e-3f));
        }

        [Test] // Virtual Instrument phase 4, M3, D7
        public void AMacroBelowZeroClosesTheRouteItScales([Values] Instrument i)
        {
            var note = new[] { On(0, 1, 60f) };
            Take closed = Play(i, 0f, 0f, note, 0.25f);
            Same(Play(i, 0f, -1f, note, 0.25f), closed, "below 0 as at 0");
            Assert.That(Play(i, 0f, 1f, note, 0.25f).Of(1).soundingPitch, Is.GreaterThan(closed.Of(1).soundingPitch + 1f));
        }

        [Test] // Virtual Instrument phase 4, M4
        public void ANotesOwnAmountIsTheSharedMacroForItAlone([Values] Instrument i, [Values(-0.75f, 0.5f)] float amount)
        {
            Same(Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(0, 1, 0, amount) }), Play(i, amount, 0f, new[] { On(0, 1, 60f) }), "from its first sample");
            Same(Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(0, 1, 1, 0.5f) }, 0.25f), Play(i, 0f, 0.5f, new[] { On(0, 1, 60f) }, 0.25f), "as a scale");
            // Opposite amounts on two notes: each is where the shared macro would have put it.
            Take two = Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(0, 1, 0, amount), On(0, 2, 67f), Own(0, 2, 0, -amount) });
            Assert.That(two.Of(1).soundingPitch, Is.EqualTo(Play(i, amount, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch));
            Assert.That(two.Of(2).soundingPitch, Is.EqualTo(Play(i, -amount, 0f, new[] { On(0, 2, 67f) }).Of(2).soundingPitch));
        }

        [Test] // Virtual Instrument phase 4, M4
        public void TheSumIsHeldWithinTheMacrosRange([Values] Instrument i)
        {
            Same(Play(i, 0.75f, 0f, new[] { On(0, 1, 60f), Own(0, 1, 0, 1f) }), Play(i, 1f, 0f, new[] { On(0, 1, 60f) }), "at most 1");
            Same(Play(i, 1f, 0f, new[] { On(0, 1, 60f), Own(0, 1, 0, -9f) }), Play(i, -1f, 0f, new[] { On(0, 1, 60f) }), "an amount goes from one end to the other, and no further");
        }

        [Test] // Virtual Instrument phase 4, M4, rule 5
        public void ANoteWithNoAmountRendersAsBefore([Values] Instrument i)
        {
            Take plain = Play(i, 0.3f, 0.2f, new[] { On(0, 1, 60f) }, 0.25f);
            Same(Play(i, 0.3f, 0.2f, new[] { On(0, 1, 60f), Own(0, 1, 0, 0f), Own(0, 1, 5, 0f) }, 0.25f), plain, "an amount of 0");
            Same(Play(i, 0.3f, 0.2f, new[] { On(0, 1, 60f), Own(0, 7, 0, 1f), Own(0, 1, 0, float.NaN) }, 0.25f), plain, "for a note that is not there, or no number");
        }

        [Test] // Virtual Instrument phase 4, M4
        public void AStreamRampsAndLastsThroughTheRelease([Values] Instrument i)
        {
            float rest = Play(i, 0f, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch, full = Play(i, 1f, 0f, new[] { On(0, 1, 60f) }).Of(1).soundingPitch;
            float half = Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(Frames - 960, 1, 0, 1f, 1920) }).Of(1).soundingPitch;
            Assert.That((half - rest) / (full - rest), Is.EqualTo(0.5f).Within(0.05f), "half of the way after half of the ramp");
            Assert.That(Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(4800, 1, 0, 1f), SynthEvent.NoteOff(Frames - 320, 1) }).Of(1).soundingPitch, Is.EqualTo(full).Within(1e-4f), "in its release");
            Assert.That(Play(i, 0f, 0f, new[] { On(0, 1, 60f), Own(4800, 1, 0, 1f), Own(6000, 1, 0, 0f, 480) }).Of(1).soundingPitch, Is.EqualTo(rest), "and back");
        }

        [Test] // Virtual Instrument phase 4, M4
        public void ANoteThatWaitsForItsSlotKeepsItsAmountAndTheNextStartsWithNone([Values] Instrument i)
        {
            var events = new List<SynthEvent>();
            for (int k = 0; k < EngineLimits.SlotCount; k++)
            {
                events.Add(On(0, k + 1, 40f + k));
                events.Add(Own(0, k + 1, 0, -1f));
            }
            float rest = Play(i, 0f, 0f, new[] { On(0, 1, 90f) }).Of(1).soundingPitch, full = Play(i, 1f, 0f, new[] { On(0, 1, 90f) }).Of(1).soundingPitch;
            var with = new List<SynthEvent>(events) { On(4800, 100, 90f), Own(4800, 100, 0, 1f) };
            Assert.That(Play(i, 0f, 0f, with).Of(100).soundingPitch, Is.EqualTo(full).Within(1e-4f), "in the slot of another");
            events.Add(On(4800, 100, 90f));
            Assert.That(Play(i, 0f, 0f, events).Of(100).soundingPitch, Is.EqualTo(rest).Within(1e-4f), "nothing left of the other's");
        }

        [Test] // Virtual Instrument phase 4, M4
        public void AnotherNoteInAMonoVoiceStartsWithNone([Values(Instrument.Wavetable, Instrument.SemiModular)] Instrument i)
        {
            float rest = Play(i, 0f, 0f, new[] { On(0, 1, 60f) }, mono: true).Of(1).soundingPitch;
            Assert.That(Play(i, 0f, 0f, new[] { On(0, 2, 72f), Own(0, 2, 0, 1f), On(2400, 1, 60f) }, mono: true).Of(1).soundingPitch, Is.EqualTo(rest).Within(1e-3f));
        }

        [Test] // Virtual Instrument phase 4, M4
        public void MacroNumbersArePastEveryDestination()
        {
            Assert.That(VoiceMacros.FirstDestination, Is.GreaterThan(Math.Max(Math.Max(SubtractiveVoice.OffsetCount, WavetableParameters.DestinationCount), Math.Max(S.DestinationCount, AbsoluteValues.Capacity))));
            Assert.That(VoiceMacros.Capacity, Is.GreaterThanOrEqualTo(Math.Max(Math.Max(SubtractiveParameters.Macros, WavetableParameters.Macros), S.Macros)));
        }
    }
}
