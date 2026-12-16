// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.2, M3).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using D = Sonosthesia.Sound.Engine.ModDestination;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// Per-voice offsets (phase 4 plan §5.2, M3): one test per destination showing its unit, then
    /// the rules: independence, timing, the life of an offset, slots and clamps, block size.
    /// </summary>
    public unsafe class VoiceParameterTests
    {
        const int Sr = 48000;
        const int B = SubtractiveSynth.ControlBlockFrames;
        const int Frames = 24000;

        static SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);
        static SynthEvent Offset(long t, int id, D d, float v, int ramp = 0) => SynthEvent.VoiceParameter(t, id, d, v, ramp);

        /// <summary>A flat voice: attack 0, sustain 1, the filter open, a sine on oscillator 1.</summary>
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

        static (float[] l, float[] r) Render(List<SynthEvent> events, int frames = Frames, int hostBlock = 256) =>
            OfflineRenderer.RenderStereo(events, frames, hostBlock);

        static float[] Mid(List<SynthEvent> events, int frames = Frames) => OfflineRenderer.Render(events, frames);

        static double Rms(float[] s, int from = 4800) => SignalAnalysis.Rms(new ReadOnlySpan<float>(s, from, s.Length - from));

        /// <summary>
        /// The largest difference from <paramref name="from"/> on. A render that sets a parameter with
        /// <c>SetParameter</c> glides to it from the default over the parameter's smoothing time, so the
        /// comparisons with an offset start after 100 ms, when the glide and the filters' memory of it are gone.
        /// </summary>
        static double LargestDifference(float[] a, float[] b, int from = 4800)
        {
            double m = 0;
            for (int i = from; i < a.Length; i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
            return m;
        }

        /// <summary>Float rounding of the sums (0.8 − 0.5 against 0.3), far below what a wrong unit would give (tenths).</summary>
        const double Rounding = 1e-4;

        // One test per destination, each showing its unit.

        [Test, Category("P4M3")]
        public void PitchIsInSemitones()
        {
            float[] s = Mid(Flat(SynthEvent.NoteOn(0, 1, 57f, 1f), Offset(0, 1, D.Pitch, 12f)));
            double hz = SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(s, 4800, Frames - 4800), Sr);
            Assert.That(hz, Is.EqualTo(440.0).Within(440.0 * 0.001), "+12 doubles 220 Hz");
        }

        [Test, Category("P4M3")]
        public void Osc2PitchIsInSemitonesAndTheResultIsClamped()
        {
            List<SynthEvent> Osc2(float offset) => Flat(Set(P.Osc1Level, 0f), Set(P.Osc2Level, 1f), Set(P.Osc2Shape, (float)Dsp.OscillatorShape.Sine),
                SynthEvent.NoteOn(0, 1, 45f, 1f), Offset(0, 1, D.Osc2Pitch, offset));
            double Hz(float offset)
            {
                float[] s = Mid(Osc2(offset));
                return SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(s, 4800, Frames - 4800), Sr);
            }
            Assert.That(Hz(12f), Is.EqualTo(220.0).Within(0.22), "+12 doubles 110 Hz");
            Assert.That(Hz(30f), Is.EqualTo(440.0).Within(0.44), "the result is clamped to the parameter's +24");
        }

        [Test, Category("P4M3")]
        public void PulseWidthIsAFractionOfThePeriod()
        {
            float[] withOffset = Mid(Flat(Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Pulse), SynthEvent.NoteOn(0, 1, 48f, 1f), Offset(0, 1, D.PulseWidth, -0.25f)));
            float[] withParameter = Mid(Flat(Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Pulse), Set(P.PulseWidth, 0.25f), SynthEvent.NoteOn(0, 1, 48f, 1f)));
            Assert.That(LargestDifference(withOffset, withParameter), Is.LessThan(Rounding), "-0.25 on 0.5 is the width 0.25");
        }

        [Test, Category("P4M3")]
        public void OscillatorAndNoiseLevelsAreInTheirOwnUnits([Values(D.Osc1Level, D.Osc2Level, D.NoiseLevel)] D destination)
        {
            P parameter = destination == D.Osc1Level ? P.Osc1Level : destination == D.Osc2Level ? P.Osc2Level : P.NoiseLevel;
            var common = new[] { Set(P.Osc1Level, 0.8f), Set(P.Osc2Level, 0.8f), Set(P.NoiseLevel, 0.8f), Set(P.Osc2Shape, (float)Dsp.OscillatorShape.Triangle) };
            float[] withOffset = Mid(Flat(Append(common, SynthEvent.NoteOn(0, 1, 50f, 1f), Offset(0, 1, destination, -0.5f))));
            float[] withParameter = Mid(Flat(Append(common, Set(parameter, 0.3f), SynthEvent.NoteOn(0, 1, 50f, 1f))));
            Assert.That(LargestDifference(withOffset, withParameter), Is.LessThan(Rounding), "-0.5 on 0.8 is the level 0.3");
        }

        static SynthEvent[] Append(SynthEvent[] a, params SynthEvent[] b)
        {
            var list = new List<SynthEvent>(a);
            list.AddRange(b);
            return list.ToArray();
        }

        [Test, Category("P4M3")]
        public void CutoffIsInOctaves()
        {
            var saw = new[] { Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Saw), Set(P.Resonance, 0.3f) };
            float[] withOffset = Mid(Flat(Append(saw, Set(P.CutoffHz, 700f), SynthEvent.NoteOn(0, 1, 40f, 1f), Offset(0, 1, D.Cutoff, 1f))));
            float[] doubled = Mid(Flat(Append(saw, Set(P.CutoffHz, 1400f), SynthEvent.NoteOn(0, 1, 40f, 1f))));
            Assert.That(LargestDifference(withOffset, doubled), Is.LessThan(Rounding), "+1 equals the base cutoff doubled");
        }

        [Test, Category("P4M3")]
        public void ResonanceIsInItsOwnUnit()
        {
            var saw = new[] { Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Saw), Set(P.CutoffHz, 900f) };
            float[] withOffset = Mid(Flat(Append(saw, SynthEvent.NoteOn(0, 1, 40f, 1f), Offset(0, 1, D.Resonance, 0.6f))));
            float[] withParameter = Mid(Flat(Append(saw, Set(P.Resonance, 0.6f), SynthEvent.NoteOn(0, 1, 40f, 1f))));
            Assert.That(LargestDifference(withOffset, withParameter), Is.LessThan(Rounding));
        }

        [Test, Category("P4M3")]
        public void LevelIsAGainOffset()
        {
            double plain = Rms(Mid(Flat(SynthEvent.NoteOn(0, 1, 60f, 0.5f))));
            double silent = Rms(Mid(Flat(SynthEvent.NoteOn(0, 1, 60f, 0.5f), Offset(0, 1, D.Level, -1f))));
            double louder = Rms(Mid(Flat(SynthEvent.NoteOn(0, 1, 60f, 0.5f), Offset(0, 1, D.Level, 1f))));
            Assert.That(silent, Is.EqualTo(0.0), "-1 is silence");
            Assert.That(20 * Math.Log10(louder / plain), Is.EqualTo(6.0206).Within(0.01), "+1 is twice the gain");
        }

        [Test, Category("P4M3")]
        public void PanPlusOneLeavesTheLeftChannelSilent()
        {
            var (l, r) = Render(Flat(SynthEvent.NoteOn(0, 1, 60f, 1f), Offset(0, 1, D.Pan, 1f)));
            Assert.That(SignalAnalysis.Peak(l), Is.EqualTo(0f));
            Assert.That(SignalAnalysis.Peak(r), Is.GreaterThan(0.1f));
        }

        // The rules.

        /// <summary>Two notes of one pitch with different offsets: each slot's own output equals that note rendered alone.</summary>
        [Test, Category("P4M3")]
        public void TwoNotesOfOnePitchAreIndependent()
        {
            var pair = Flat(Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Saw), Set(P.CutoffHz, 2000f),
                SynthEvent.NoteOn(0, 1, 52f, 0.9f), SynthEvent.NoteOn(0, 2, 52f, 0.9f),
                Offset(0, 1, D.Cutoff, -2f), Offset(0, 2, D.Pitch, 7f), Offset(0, 2, D.Pan, -0.5f));
            for (int k = 0; k < 20; k++)
            {
                pair.Add(Offset(500 + 777 * k, 1, D.Level, -0.03f * k, 777));
                pair.Add(Offset(600 + 777 * k, 2, D.Cutoff, 0.1f * k, 777));
            }
            var alone1 = pair.FindAll(e => e.kind != SynthEventKind.NoteOn && e.kind != SynthEventKind.VoiceParameter || e.voiceId == 1);
            var alone2 = pair.FindAll(e => e.kind != SynthEventKind.NoteOn && e.kind != SynthEventKind.VoiceParameter || e.voiceId == 2);
            Assert.That(Tap(pair, 0), Is.EqualTo(Tap(alone1, 0)), "note 1");
            Assert.That(Tap(pair, 1), Is.EqualTo(Tap(alone2, 0)), "note 2");
        }

        /// <summary>One slot's own output (before pan) over <see cref="Frames"/>.</summary>
        static float[] Tap(List<SynthEvent> events, int slot)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var tap = new float[Frames];
                var l = new float[Frames];
                var r = new float[Frames];
                fixed (float* t = tap)
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    synth->tapSlot = slot;
                    synth->tap = t;
                    synth->tapLength = Frames;
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, Frames, 256);
                    synth->tap = null;
                }
                return tap;
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        static void RenderTo(SubtractiveSynth* s, long frame)
        {
            float* l = stackalloc float[B];
            float* r = stackalloc float[B];
            while (s->Frame < frame) SubtractiveSynthBurst.RenderStereo(s, l, r, (int)Math.Min(B, frame - s->Frame));
        }

        static int SlotOf(SubtractiveSynth* s, int id)
        {
            for (int v = 0; v < SubtractiveSynth.SlotCount; v++) if (s->Voice(v).Id == id) return v;
            return -1;
        }

        /// <summary>
        /// A ramp begins at the note's first control update at or after its frame and is linear at
        /// the control rate (D3). The note starts at frame 5, so its updates fall on 5 + 32 k; an
        /// offset sent at frame 100 over 4 blocks moves at 101, 133, 165 and 197.
        /// </summary>
        [Test, Category("P4M3")]
        public void ARampBeginsAtTheNotesFirstUpdateAtOrAfterItsFrame()
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            try
            {
                s->Enqueue(SynthEvent.NoteOn(5, 1, 60f, 1f));
                s->Enqueue(Offset(100, 1, D.Cutoff, 2f, 4 * B));
                RenderTo(s, 101);
                int slot = SlotOf(s, 1);
                Assert.That(s->Voice(slot).Offset(D.Cutoff), Is.EqualTo(0f));
                for (int k = 0; k < 4; k++)
                {
                    RenderTo(s, 101 + k * B + 1);
                    Assert.That(s->Voice(slot).Offset(D.Cutoff), Is.EqualTo(0.5f * (k + 1)).Within(1e-6f), $"update {k}");
                }
                RenderTo(s, 400);
                Assert.That(s->Voice(slot).Offset(D.Cutoff), Is.EqualTo(2f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>An offset sent with the note-on, ramp 0, is in force from the note's first sample.</summary>
        [Test, Category("P4M3")]
        public void AnOffsetWithTheNoteOnIsInForceFromTheFirstSample()
        {
            float[] quiet = Mid(Flat(SynthEvent.NoteOn(0, 1, 60f, 1f), Offset(0, 1, D.Level, -1f)));
            Assert.That(SignalAnalysis.Peak(quiet), Is.EqualTo(0f), "silent from the first sample");
            var (l, _) = Render(Flat(SynthEvent.NoteOn(0, 1, 60f, 1f), Offset(0, 1, D.Pan, 1f)), 64);
            Assert.That(SignalAnalysis.Peak(l), Is.EqualTo(0f), "to the right from the first sample");
        }

        /// <summary>Offsets apply during the release: a level of -1 sent before the note-off keeps the release silent.</summary>
        [Test, Category("P4M3")]
        public void OffsetsApplyDuringTheRelease()
        {
            var events = Flat(Set(P.AmpRelease, 0.3f), SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.NoteOff(4800, 1), Offset(4800, 1, D.Level, -1f, 0));
            float[] s = Mid(events);
            Assert.That(SignalAnalysis.Peak(new ReadOnlySpan<float>(s, 4800 + B + 1, 5000)), Is.EqualTo(0f));
            float[] plain = Mid(Flat(Set(P.AmpRelease, 0.3f), SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.NoteOff(4800, 1)));
            Assert.That(SignalAnalysis.Peak(new ReadOnlySpan<float>(plain, 4800 + B + 1, 5000)), Is.GreaterThan(0.1f), "the release sounds without it");
        }

        /// <summary>The next note in the slot starts with every offset at 0.</summary>
        [Test, Category("P4M3")]
        public void TheNextNoteInTheSlotStartsAtZero()
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            try
            {
                s->Enqueue(SynthEvent.SetParameter(0, P.AmpRelease, 0f));
                s->Enqueue(SynthEvent.NoteOn(0, 1, 60f, 1f));
                s->Enqueue(Offset(0, 1, D.Pitch, 5f));
                s->Enqueue(SynthEvent.NoteOff(1000, 1));
                s->Enqueue(SynthEvent.NoteOn(3000, 2, 60f, 1f));
                RenderTo(s, 500);
                Assert.That(s->Voice(0).Offset(D.Pitch), Is.EqualTo(5f));
                RenderTo(s, 3001);
                Assert.That(s->Voice(0).Id, Is.EqualTo(2), "the second note took the first slot");
                Assert.That(s->Voice(0).Offset(D.Pitch), Is.EqualTo(0f));
                Assert.That(s->Voice(0).HasOffsets, Is.False);
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>
        /// A note waiting for a slot keeps the offsets sent to it and starts with them in force. Eight
        /// notes sound; two more start at once: the first takes the spare slot, the second waits for a
        /// steal fade.
        /// </summary>
        [Test, Category("P4M3")]
        public void AWaitingNoteKeepsItsOffsets()
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            try
            {
                for (int k = 0; k < 8; k++) s->Enqueue(SynthEvent.NoteOn(k, k + 1, 48 + k, 1f));
                s->Enqueue(SynthEvent.NoteOn(100, 9, 60f, 1f));
                s->Enqueue(SynthEvent.NoteOn(100, 10, 62f, 1f));
                s->Enqueue(Offset(100, 10, D.Cutoff, -3f));
                RenderTo(s, 101);
                int waiting = -1;
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++) if (s->Voice(v).PendingId == 10) waiting = v;
                Assert.That(waiting, Is.GreaterThanOrEqualTo(0), "note 10 waits");
                Assert.That(s->VoiceEventsUnmatched, Is.EqualTo(0));
                RenderTo(s, 100 + 240 + 2);
                Assert.That(s->Voice(waiting).Id, Is.EqualTo(10), "note 10 started after the 5 ms fade");
                Assert.That(s->Voice(waiting).Offset(D.Cutoff), Is.EqualTo(-3f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        [Test, Category("P4M3")]
        public void AnUnknownIdentifierIsIgnoredAndCounted()
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            try
            {
                s->Enqueue(SynthEvent.NoteOn(0, 1, 60f, 1f));
                s->Enqueue(Offset(10, 99, D.Pitch, 5f));
                s->Enqueue(Offset(10, 1, D.None, 5f));
                RenderTo(s, 200);
                Assert.That(s->VoiceEventsUnmatched, Is.EqualTo(2));
                Assert.That(s->Voice(0).HasOffsets, Is.False);
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>An offset and a slot on the same destination add: a slot's +6 semitones and an offset's +6 double the frequency.</summary>
        [Test, Category("P4M3")]
        public void AnOffsetAndASlotAdd()
        {
            float[] s = Mid(Flat(Set(P.Mod1Source, (float)ModSource.Macro1), Set(P.Mod1Destination, (float)D.Pitch), Set(P.Mod1Amount, 0.25f),
                Set(P.Macro1, 1f), SynthEvent.NoteOn(0, 1, 57f, 1f), Offset(0, 1, D.Pitch, 6f)));
            double hz = SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(s, 4800, Frames - 4800), Sr);
            Assert.That(hz, Is.EqualTo(440.0).Within(0.44));
        }

        /// <summary>Every offset is clamped at the event to its range, at both ends.</summary>
        [Test, Category("P4M3")]
        public void OffsetsAreClampedAtBothEnds()
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            try
            {
                s->Enqueue(SynthEvent.NoteOn(0, 1, 60f, 1f));
                s->Enqueue(SynthEvent.NoteOn(0, 2, 60f, 1f));
                for (D d = D.Pitch; d <= D.Pan; d++)
                {
                    s->Enqueue(Offset(0, 1, d, 1000f));
                    s->Enqueue(Offset(0, 2, d, -1000f));
                }
                RenderTo(s, 2);
                for (D d = D.Pitch; d <= D.Pan; d++)
                {
                    SubtractiveVoice.OffsetLimits(d, out float min, out float max);
                    Assert.That(s->Voice(SlotOf(s, 1)).Offset(d), Is.EqualTo(max), d.ToString());
                    Assert.That(s->Voice(SlotOf(s, 2)).Offset(d), Is.EqualTo(min), d.ToString());
                }
                SubtractiveVoice.OffsetLimits(D.Pitch, out float pMin, out float pMax);
                Assert.That((pMin, pMax), Is.EqualTo((-96f, 96f)));
                SubtractiveVoice.OffsetLimits(D.Level, out float lMin, out float lMax);
                Assert.That((lMin, lMax), Is.EqualTo((-1f, 1f)));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>A note's offsets streamed on every destination, with slots, render the same whatever the host block.</summary>
        [Test, Category("P4M3")]
        public void StreamedOffsetsAreBlockSizeInvariant([Values(37, 64, 1024)] int hostBlock)
        {
            List<SynthEvent> events = Streamed(3);
            var (a, ar) = Render(events, 60000, 256);
            var (b, br) = Render(events, 60000, hostBlock);
            Assert.That(b, Is.EqualTo(a));
            Assert.That(br, Is.EqualTo(ar));
        }

        /// <summary>
        /// Eight notes, each with all ten offsets moving every 800 frames, a slot on the cutoff, unison
        /// <paramref name="unison"/>, a ladder filter: the busy case of rule 3's cost.
        /// </summary>
        public static List<SynthEvent> Streamed(int unison, int notes = 8, int frames = 60000, bool offsets = true)
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.6f), Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Pulse), Set(P.NoiseLevel, 0.05f),
                Set(P.FilterType, (float)SynthFilterType.LadderLowPass), Set(P.Resonance, 0.4f), Set(P.UnisonVoices, unison),
                Set(P.Mod1Source, (float)ModSource.Lfo2), Set(P.Mod1Destination, (float)D.Cutoff), Set(P.Mod1Amount, 0.2f),
            };
            for (int n = 0; n < notes; n++) events.Add(SynthEvent.NoteOn(3 * n, n + 1, 45 + 3 * n, 0.7f));
            for (long t = 11; offsets && t < frames; t += 800)
            {
                for (int n = 0; n < notes; n++)
                {
                    double x = (t + 1000 * n) / (double)Sr;
                    for (D d = D.Pitch; d <= D.Pan; d++)
                    {
                        float v = (float)Math.Sin(2 * Math.PI * (0.7 + 0.13 * (int)d) * x);
                        float scale = d == D.Pitch ? 3f : d == D.Osc2Pitch ? 5f : d == D.PulseWidth ? 0.3f : d == D.Cutoff ? 1.5f : d == D.Level ? 0.4f : 0.6f;
                        events.Add(Offset(t, n + 1, d, v * scale, 800));
                    }
                }
            }
            return events;
        }
    }
}
