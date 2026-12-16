// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M5).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using D = Sonosthesia.Sound.Engine.ModDestination;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The published state of a slot (phase 4 plan §5.4, M5): each new field of
    /// <see cref="VoiceState"/> against a setting that fixes it, and the output peak against the
    /// slot's tap over the same frames.
    /// </summary>
    public unsafe class VoiceStateTests
    {
        const int Sr = 48000;

        static SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);

        static List<SynthEvent> Flat(params SynthEvent[] more)
        {
            var e = new List<SynthEvent>
            {
                Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f), Set(P.AmpDecay, 0f), Set(P.CutoffHz, 20000f),
                Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Sine),
            };
            e.AddRange(more);
            return e;
        }

        /// <summary>Renders <paramref name="frames"/> frames of <paramref name="events"/> and gives the synthesizer to <paramref name="read"/> before freeing it.</summary>
        static void WithRender(List<SynthEvent> events, int frames, Action<IntPtr> read, int hostBlock = 256)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var l = new float[frames];
                var r = new float[frames];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, frames, hostBlock);
                read((IntPtr)synth);
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        static VoiceState StateOf(IntPtr synth, int voiceId)
        {
            var s = (SubtractiveSynth*)synth;
            for (int v = 0; v < SubtractiveSynth.SlotCount; v++)
            {
                VoiceState state = s->VoiceStateAt(v);
                if (state.voiceId == voiceId) return state;
            }
            Assert.Fail($"no slot holds note {voiceId}");
            return default;
        }

        [Test, Category("P4M5")]
        public void SoundingPitchIncludesTheOffsetAndBasePitchDoesNot()
        {
            WithRender(Flat(SynthEvent.NoteOn(0, 1, 57f, 1f), SynthEvent.VoiceParameter(0, 1, D.Pitch, 7f, 0)), 9600, synth =>
            {
                VoiceState s = StateOf(synth, 1);
                Assert.That(s.soundingPitch, Is.EqualTo(64f).Within(1e-5f), "57 + 7");
                Assert.That(s.pitch, Is.EqualTo(57f), "the base pitch stays the note's");
            });
        }

        [Test, Category("P4M5")]
        public void SoundingPitchIncludesBend()
        {
            WithRender(Flat(Set(P.PitchBendSemitones, -2f), SynthEvent.NoteOn(0, 1, 60f, 1f)), 9600, synth =>
                Assert.That(StateOf(synth, 1).soundingPitch, Is.EqualTo(58f).Within(1e-4f)));
        }

        [Test, Category("P4M5")]
        public void CutoffWithTheFilterEnvelopeAtItsPeak()
        {
            // Sustain 1: the filter envelope stays at its peak; note 60 makes key tracking 0.
            var events = Flat(Set(P.CutoffHz, 1000f), Set(P.FilterEnvOctaves, 2f), Set(P.FilterAttack, 0f), Set(P.FilterSustain, 1f),
                SynthEvent.NoteOn(0, 1, 60f, 1f));
            WithRender(events, 24000, synth =>
                Assert.That(StateOf(synth, 1).cutoffHz, Is.EqualTo(4000f).Within(4000f * 1e-5f), "1000 Hz two octaves up"));
        }

        [Test, Category("P4M5")]
        public void CutoffIncludesAnOffset()
        {
            var events = Flat(Set(P.CutoffHz, 1000f), SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.VoiceParameter(0, 1, D.Cutoff, -1f, 0));
            WithRender(events, 24000, synth =>
                Assert.That(StateOf(synth, 1).cutoffHz, Is.EqualTo(500f).Within(500f * 1e-5f), "an octave down"));
        }

        [Test, Category("P4M5")]
        public void PanIsTheSlotPlusTheOffset()
        {
            // Velocity 1 times amount 0.3 on Pan, plus an offset of 0.2.
            var events = Flat(Set(P.Mod1Source, (float)ModSource.Velocity), Set(P.Mod1Destination, (float)D.Pan), Set(P.Mod1Amount, 0.3f),
                SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.VoiceParameter(0, 1, D.Pan, 0.2f, 0));
            WithRender(events, 24000, synth => Assert.That(StateOf(synth, 1).pan, Is.EqualTo(0.5f).Within(1e-5f)));
        }

        [Test, Category("P4M5")]
        public void PanIsClampedToOne()
        {
            var events = Flat(SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.VoiceParameter(0, 1, D.Pan, 1.5f, 0));
            WithRender(events, 9600, synth => Assert.That(StateOf(synth, 1).pan, Is.EqualTo(1f)));
        }

        [Test, Category("P4M5")]
        public void VelocityIsTheNotes()
        {
            WithRender(Flat(SynthEvent.NoteOn(0, 1, 60f, 0.6f)), 4800, synth => Assert.That(StateOf(synth, 1).velocity, Is.EqualTo(0.6f)));
        }

        [TestCase(256), TestCase(37), Category("P4M5")]
        public void StartFrameIsTheNoteOnsFrame(int hostBlock)
        {
            WithRender(Flat(SynthEvent.NoteOn(1234, 1, 60f, 1f), SynthEvent.NoteOn(2001, 2, 64f, 1f)), 4800, synth =>
            {
                Assert.That(StateOf(synth, 1).startFrame, Is.EqualTo(1234L));
                Assert.That(StateOf(synth, 2).startFrame, Is.EqualTo(2001L));
            }, hostBlock);
        }

        /// <summary>
        /// A note that waits for a steal's fade starts the sample after the fade ends: eight notes, a
        /// ninth that takes the spare slot (one fades), then a tenth at frame F, during that fade, that has to wait for a
        /// second fade, which starts at F and lasts <see cref="SubtractiveSynth.StealFadeSeconds"/>.
        /// </summary>
        [TestCase(256), TestCase(37), Category("P4M5")]
        public void AWaitingNoteStartsAfterTheFade(int hostBlock)
        {
            var events = Flat();
            for (int k = 0; k < SubtractiveSynth.MaxVoices; k++) events.Add(SynthEvent.NoteOn(10 * k + 1, k + 1, 48 + k, 1f));
            events.Add(SynthEvent.NoteOn(500, 100, 70f, 1f));
            // During the first fade (500 to 740), so no slot is free.
            const int F = 600;
            events.Add(SynthEvent.NoteOn(F, 101, 72f, 1f));
            int fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);
            WithRender(events, 4800, synth =>
            {
                Assert.That(StateOf(synth, 100).startFrame, Is.EqualTo(500L), "the ninth note had a free slot");
                Assert.That(StateOf(synth, 101).startFrame, Is.EqualTo((long)F + fade), "the tenth waited for the fade");
            }, hostBlock);
        }

        /// <summary>The peak taken after each host block equals the largest magnitude of the slot's tap over that block, exactly.</summary>
        [TestCase(1, false), TestCase(3, false), TestCase(3, true), Category("P4M5")]
        public void PeakEqualsTheTapsPeakOverEachBlock(int unison, bool scalarParts)
        {
            const int frames = 24000, block = 256;
            var events = new List<SynthEvent>
            {
                Set(P.UnisonVoices, unison), Set(P.AmpAttack, 0.05f), Set(P.AmpRelease, 0.05f), Set(P.CutoffHz, 2000f),
                SynthEvent.NoteOn(1000, 1, 57f, 0.8f), SynthEvent.NoteOff(9000, 1),
                SynthEvent.NoteOn(1500, 2, 64f, 0.5f),
            };
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                synth->SetScalarParts(scalarParts);
                var tap = new float[frames];
                var l = new float[frames];
                var r = new float[frames];
                int compared = 0, nonZero = 0;
                fixed (float* t = tap)
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    synth->tapSlot = 0;
                    synth->tap = t;
                    synth->tapLength = frames;
                    SynthEvent[] sorted = events.OrderBy(e => e.time).ToArray();
                    int next = 0;
                    for (int offset = 0; offset < frames; offset += block)
                    {
                        int n = Math.Min(block, frames - offset);
                        while (next < sorted.Length && sorted[next].time < offset + n) synth->Enqueue(sorted[next++]);
                        SubtractiveSynthBurst.RenderStereo(synth, pl + offset, pr + offset, n);
                        float expected = 0f;
                        for (int i = offset; i < offset + n; i++) expected = Math.Max(expected, Math.Abs(tap[i]));
                        VoiceState s = synth->TakeVoiceState(0);
                        Assert.That(s.outputPeak, Is.EqualTo(expected), $"block at {offset}");
                        Assert.That(synth->VoiceStateAt(0).outputPeak, Is.EqualTo(0f), "taking clears it");
                        compared++;
                        if (expected > 0f) nonZero++;
                    }
                    synth->tap = null;
                }
                Assert.That(nonZero, Is.GreaterThan(20), "the note sounded over many blocks");
                Assert.That(nonZero, Is.LessThan(compared), "and was silent after its release");
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test, Category("P4M5")]
        public void PeakIsZeroOnceTheNoteEnded()
        {
            var events = Flat(Set(P.AmpRelease, 0.01f), SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.NoteOff(4800, 1));
            WithRender(events, 9600, synth =>
            {
                var s = (SubtractiveSynth*)synth;
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++) s->TakeVoiceState(v);
                var l = new float[256];
                var r = new float[256];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    SubtractiveSynthBurst.RenderStereo(s, pl, pr, 256);
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++)
                    Assert.That(s->TakeVoiceState(v).outputPeak, Is.EqualTo(0f), $"slot {v}");
            });
        }
    }
}
