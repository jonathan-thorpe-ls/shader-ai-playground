// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Engine tests (plan M9). All offline, through the Burst-compiled renderer.</summary>
    public unsafe class SubtractiveSynthTests
    {
        const int Sr = 48000;

        public static float MidiToHz(float note) => 440f * (float)Math.Pow(2, (note - 69) / 12.0);

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>Parameters that make one voice's output easy to measure: full gain, open filter, instant attack, sustain 1.</summary>
        static List<SynthEvent> Plain(params (P p, float v)[] overrides)
        {
            var events = new List<SynthEvent>
            {
                Set(P.MasterGainDb, 0f), Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f),
                Set(P.CutoffHz, 20000f), Set(P.FilterSustain, 0f), Set(P.Osc1Shape, 3f),
            };
            foreach (var (p, v) in overrides) events.Add(Set(p, v));
            return events;
        }

        static float[] PlayNote(List<SynthEvent> events, float pitch, int frames = Sr, long noteOffAt = -1)
        {
            events.Add(SynthEvent.NoteOn(0, 1, pitch, 1f));
            if (noteOffAt >= 0) events.Add(SynthEvent.NoteOff(noteOffAt, 1));
            return OfflineRenderer.Render(events, frames);
        }

        static ReadOnlySpan<float> Window(float[] s, double fromSeconds, double toSeconds) =>
            new ReadOnlySpan<float>(s, (int)(fromSeconds * Sr), (int)((toSeconds - fromSeconds) * Sr));

        static double Rms(float[] s, double from = 0.2, double to = 0.9) => SignalAnalysis.Rms(Window(s, from, to));

        static double Frequency(float[] s, double from = 0.2, double to = 0.9) => SignalAnalysis.EstimateFrequency(Window(s, from, to), Sr);

        /// <summary>Magnitude at one frequency of the Hann-windowed segment.</summary>
        static double MagnitudeAt(ReadOnlySpan<float> s, double hz)
        {
            double w = 2 * Math.PI * hz / Sr, re = 0, im = 0;
            for (int n = 0; n < s.Length; n++)
            {
                double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * n / (s.Length - 1));
                re += s[n] * hann * Math.Cos(w * n);
                im -= s[n] * hann * Math.Sin(w * n);
            }
            return Math.Sqrt(re * re + im * im);
        }

        /// <summary>Peak absolute value in each window of <paramref name="size"/> frames.</summary>
        static double[] Envelope(float[] s, int size)
        {
            var e = new double[s.Length / size];
            for (int w = 0; w < e.Length; w++)
            {
                double peak = 0;
                for (int i = 0; i < size; i++) peak = Math.Max(peak, Math.Abs(s[w * size + i]));
                e[w] = peak;
            }
            return e;
        }

        /// <summary>Seconds at which the envelope (windows of 128 frames) first reaches <paramref name="level"/>, from <paramref name="after"/>.</summary>
        static double FirstReach(float[] s, double level, bool rising, double after = 0)
        {
            double[] e = Envelope(s, 128);
            for (int w = (int)(after * Sr / 128); w < e.Length; w++)
                if (rising ? e[w] >= level : e[w] <= level) return w * 128.0 / Sr;
            return double.NaN;
        }

        // ---------------------------------------------------------------- block size, timing, voices

        /// <summary>Five seconds with chords, parameter changes, a filter type change, LFO and voice stealing.</summary>
        public static List<SynthEvent> Sequence()
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.6f), Set(P.Osc2Shape, 1f), Set(P.Osc2DetuneCents, 9f), Set(P.NoiseLevel, 0.05f),
                Set(P.FilterEnvOctaves, 3f), Set(P.FilterSustain, 0.3f), Set(P.Resonance, 0.4f),
                Set(P.LfoToPitchSemitones, 0.2f), Set(P.LfoToCutoffOctaves, 0.5f), Set(P.AmpRelease, 0.6f),
            };
            int id = 1;
            int[][] chords = { new[] { 48, 52, 55 }, new[] { 50, 53, 57 }, new[] { 47, 50, 55, 59 }, new[] { 48, 52, 55, 60 } };
            for (int bar = 0; bar < 8; bar++)
            {
                long start = 7 + bar * 28411L;
                foreach (int note in chords[bar % chords.Length])
                {
                    int voice = id++;
                    events.Add(SynthEvent.NoteOn(start + note, voice, note + 0.1f * (bar % 3), 0.5f + 0.05f * bar));
                    if (bar != 5) events.Add(SynthEvent.NoteOff(start + 19001 + 3 * note, voice));
                }
            }
            // A burst of ten notes forces stealing; some ids are released while their fade runs.
            for (int k = 0; k < 10; k++) events.Add(SynthEvent.NoteOn(150001 + 97 * k, id + k, 64 + k, 0.7f));
            events.Add(SynthEvent.NoteOff(150300, id + 9));
            events.Add(SynthEvent.NoteOff(150250, id + 2));
            events.Add(SynthEvent.AllNotesOff(190003));
            events.Add(Set(P.CutoffHz, 900f, 30017));
            events.Add(Set(P.FilterType, 3f, 61111));
            events.Add(Set(P.Resonance, 0.9f, 70001));
            events.Add(Set(P.FilterType, 2f, 120013));
            events.Add(Set(P.FilterType, 0f, 140021));
            events.Add(Set(P.PulseWidth, 0.2f, 99999));
            events.Add(Set(P.PitchBendSemitones, -2f, 101010));
            events.Add(Set(P.GlideSeconds, 0.05f, 110000));
            events.Add(Set(P.MasterGainDb, -6f, 200000));
            return events;
        }

        [Test]
        public void RenderingDoesNotDependOnHostBlockSize()
        {
            const int frames = 5 * Sr;
            float[] reference = OfflineRenderer.Render(Sequence(), frames, 256);
            Assert.That(SignalAnalysis.Rms(reference), Is.GreaterThan(0.01), "the sequence is silent");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                float[] other = OfflineRenderer.Render(Sequence(), frames, block);
                int first = -1;
                for (int i = 0; i < frames && first < 0; i++) if (BitConverter.SingleToInt32Bits(other[i]) != BitConverter.SingleToInt32Bits(reference[i])) first = i;
                Assert.That(first, Is.EqualTo(-1), $"host block {block} differs from 256 first at frame {first}");
            }
        }

        [Test]
        public void SameEventsGiveSameSamples()
        {
            float[] a = OfflineRenderer.Render(Sequence(), 2 * Sr, 256);
            float[] b = OfflineRenderer.Render(Sequence(), 2 * Sr, 256);
            Assert.That(a, Is.EqualTo(b));
        }

        [Test]
        public void NoteOnAppliesAtItsFrame([Values(1000, 1024, 4321)] int n)
        {
            var events = Plain((P.Osc1Shape, 2f));
            events.Add(SynthEvent.NoteOn(n, 1, 60, 1f));
            float[] s = OfflineRenderer.Render(events, n + 2048, 256);
            for (int i = 0; i < n; i++) Assert.That(s[i], Is.EqualTo(0f), $"signal before the note at frame {i}");
            Assert.That(s[n], Is.Not.EqualTo(0f), "no signal at the note's frame");
            Assert.That(SignalAnalysis.Peak(new ReadOnlySpan<float>(s, n, 2048)), Is.GreaterThan(0.5f));
        }

        [Test]
        public void SetParameterStartsAtItsFrame([Values(10000, 10016, 10031)] int n)
        {
            var baseline = Plain();
            float[] a = PlayNote(baseline, 60, 20000);
            var changed = Plain();
            changed.Add(Set(P.Osc1Level, 0.2f, n));
            float[] b = PlayNote(changed, 60, 20000);
            int first = -1;
            for (int i = 0; i < b.Length && first < 0; i++) if (a[i] != b[i]) first = i;
            Debug.Log($"M9 SetParameter at frame {n}: first changed sample {first} ({first - n} frames later)");
            Assert.That(first, Is.GreaterThanOrEqualTo(n), "changed before its frame");
            // The ramp starts at the next control boundary (within 32 frames); the voice reads it at its next update (within 32 more).
            Assert.That(first, Is.LessThan(n + 2 * SubtractiveSynth.ControlBlockFrames));
        }

        [Test]
        public void NoteOffReleasesOnlyItsOwnVoice()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var events = Plain((P.AmpRelease, 1f));
                events.Add(SynthEvent.NoteOn(100, 7, 60, 1f));
                events.Add(SynthEvent.NoteOn(200, 8, 60, 1f));
                events.Add(SynthEvent.NoteOff(5000, 7));
                var output = new float[10000];
                fixed (float* p = output) OfflineRenderer.Render(synth, events, p, output.Length, 256);
                int released = 0, held = 0;
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++)
                {
                    SubtractiveVoice voice = synth->Voice(v);
                    if (voice.Id == 7) { Assert.That(voice.AmpStage, Is.EqualTo(Dsp.EnvelopeStage.Release)); released++; }
                    if (voice.Id == 8) { Assert.That(voice.AmpStage, Is.EqualTo(Dsp.EnvelopeStage.Sustain)); held++; }
                }
                Assert.That((released, held), Is.EqualTo((1, 1)));
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>
        /// Eight held notes, then a ninth. Returns the stolen slot's own output (or, with
        /// <paramref name="tapNewNote"/>, the output of the slot the new note takes), the stolen slot,
        /// its voice afterwards, and the new note's slot. With <paramref name="releaseIds"/>, those
        /// notes are released first.
        /// </summary>
        static (float[] tap, int slot, int newId, SubtractiveVoice after, int newSlot) Steal(int stealAt, params int[] releaseIds) =>
            Steal(stealAt, false, releaseIds);

        static (float[] tap, int slot, int newId, SubtractiveVoice after, int newSlot) Steal(int stealAt, bool tapNewNote, params int[] releaseIds)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var events = Plain((P.Osc1Shape, 0f), (P.CutoffHz, 3000f), (P.AmpRelease, 3f));
                for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(100 * k + 1, k + 1, 48 + 3 * k, 1f));
                foreach (int id in releaseIds) events.Add(SynthEvent.NoteOff(stealAt - 4000 - 10 * id, id));
                events.Add(SynthEvent.NoteOn(stealAt, 99, 84, 1f));

                // Find the slot holding the note expected to be stolen after rendering up to the steal.
                int frames = stealAt + 4800;
                var output = new float[frames];
                fixed (float* p = output) OfflineRenderer.Render(synth, events.GetRange(0, events.Count - 1), p, stealAt, 256);
                int expected = releaseIds.Length > 0 ? Math.Min(releaseIds[0], releaseIds[releaseIds.Length - 1]) : 1;
                int slot = -1;
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++) if (synth->Voice(v).Id == expected) slot = v;
                Assert.That(slot, Is.GreaterThanOrEqualTo(0), $"note {expected} not found");
                int spare = -1;
                for (int v = 0; v < SubtractiveSynth.SlotCount && spare < 0; v++) if (!synth->Voice(v).IsActive) spare = v;

                var tap = new float[frames];
                fixed (float* t = tap)
                fixed (float* p = output)
                {
                    synth->tapSlot = tapNewNote ? spare : slot;
                    synth->tap = t;
                    synth->tapLength = frames;
                    var rest = new List<SynthEvent> { events[events.Count - 1] };
                    OfflineRenderer.Render(synth, rest, p + stealAt, frames - stealAt, 256);
                    synth->tap = null;
                }
                int newSlot = -1;
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++) if (synth->Voice(v).Id == 99) newSlot = v;
                return (tap, slot, 99, synth->Voice(slot), newSlot);
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>
        /// At full polyphony the oldest note fades out over 5 ms in its slot while the new note starts
        /// on its own frame in the spare slot (phase 3, M11; before, it waited for the fade).
        /// </summary>
        [Test, Category("M11")]
        public void NinthNoteStartsAtOnceInTheSpareSlotWhileTheOldestFades()
        {
            const int stealAt = 24011;
            var (tap, slot, newId, after, newSlot) = Steal(stealAt);
            int fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);
            Assert.That(after.IsActive, Is.False, "the stolen slot is free once its fade ends");
            Assert.That(newSlot, Is.Not.EqualTo(slot), "the new note took the stolen slot");
            Assert.That(newSlot, Is.GreaterThanOrEqualTo(0), "the new note is not sounding");

            double fadeStep = 0;
            for (int i = stealAt + 1; i < stealAt + fade; i++) fadeStep = Math.Max(fadeStep, Math.Abs(tap[i] - tap[i - 1]));
            Assert.That(tap[stealAt + fade - 1], Is.EqualTo(0f), "contribution not zero at the end of the fade");
            Assert.That(tap[stealAt + fade], Is.EqualTo(0f), "the stolen slot sounds after its fade");

            var (newTap, _, _, _, _) = Steal(stealAt, true);
            int firstSound = -1;
            for (int i = stealAt; i < newTap.Length && firstSound < 0; i++) if (newTap[i] != 0f) firstSound = i;
            Debug.Log($"M11 steal: stolen slot {slot}, new note in slot {newSlot}, fade {fade} frames, largest step in the fade {fadeStep:E3}; the new note sounds from frame {firstSound} (asked for {stealAt})");
            Assert.That(firstSound, Is.EqualTo(stealAt), "the new note did not start on its own frame");
        }

        [Test]
        public void StolenVoiceFadesWithoutAStep()
        {
            const int stealAt = 24011;
            int fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);
            // Same notes without the ninth: the stolen voice's own output just before the steal, as reference.
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            float[] before;
            try
            {
                var events = Plain((P.Osc1Shape, 0f), (P.CutoffHz, 3000f), (P.AmpRelease, 3f));
                for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(100 * k + 1, k + 1, 48 + 3 * k, 1f));
                before = new float[stealAt];
                var output = new float[stealAt];
                fixed (float* t = before)
                fixed (float* p = output)
                {
                    synth->tapSlot = 0;
                    synth->tap = t;
                    synth->tapLength = stealAt;
                    OfflineRenderer.Render(synth, events, p, stealAt, 256);
                    synth->tap = null;
                }
                Assert.That(synth->Voice(0).Id, Is.EqualTo(1), "slot 0 should hold the oldest note");
            }
            finally { SubtractiveSynth.Destroy(synth); }

            var (tap, slot, _, _, _) = Steal(stealAt);
            Assert.That(slot, Is.EqualTo(0));
            double previous = 0;
            for (int i = stealAt - 960; i < stealAt; i++) previous = Math.Max(previous, Math.Abs(before[i] - before[i - 1]));
            double largest = Math.Abs(tap[stealAt] - before[stealAt - 1]);
            for (int i = stealAt + 1; i < stealAt + fade; i++) largest = Math.Max(largest, Math.Abs(tap[i] - tap[i - 1]));
            Debug.Log($"M9 steal fade: largest step {largest:E3} against {previous:E3} before the steal");
            Assert.That(largest, Is.LessThanOrEqualTo(previous));
        }

        [Test]
        public void StealingPrefersTheOldestReleasedVoice()
        {
            var (_, slot, _, after, newSlot) = Steal(24011, 5, 3);
            // The helper finds the slot of the oldest released note (3); it is the one that faded.
            Assert.That(after.IsActive, Is.False, "the oldest released note was not the one stolen");
            Assert.That(newSlot, Is.Not.EqualTo(slot));
            Assert.That(newSlot, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void AllNotesOffLeavesExactSilence()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                const float release = 0.5f;
                var events = Plain((P.AmpRelease, release), (P.FilterRelease, 2f), (P.NoiseLevel, 0.3f), (P.Resonance, 0.95f));
                for (int k = 0; k < 11; k++) events.Add(SynthEvent.NoteOn(1000 + 333 * k, k + 1, 40 + 5 * k, 1f));
                const int off = 20000;
                events.Add(SynthEvent.AllNotesOff(off));
                int frames = off + (int)(release * Sr) + 4 * SubtractiveSynth.ControlBlockFrames + 4800;
                var output = new float[frames];
                fixed (float* p = output) OfflineRenderer.Render(synth, events, p, frames, 256);
                int silentFrom = off + (int)(release * Sr) + 3 * SubtractiveSynth.ControlBlockFrames;
                int lastNonZero = -1;
                for (int i = 0; i < frames; i++) if (output[i] != 0f) lastNonZero = i;
                Debug.Log($"M9 all notes off at {off}: last non-zero sample {lastNonZero} ({(lastNonZero - off) / (double)Sr * 1000:F2} ms later; release {release * 1000} ms)");
                Assert.That(lastNonZero, Is.LessThan(silentFrom));
                Assert.That(synth->ActiveVoices, Is.EqualTo(0));
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        // ---------------------------------------------------------------- one assertion per parameter

        static double SecondHarmonicRatio(float[] s, float hz) =>
            MagnitudeAt(Window(s, 0.2, 0.7), 2 * hz) / MagnitudeAt(Window(s, 0.2, 0.7), hz);

        [Test]
        public void Osc1ShapeChangesTheSpectrum()
        {
            float hz = MidiToHz(45);
            double saw = SecondHarmonicRatio(PlayNote(Plain((P.Osc1Shape, 0f)), 45), hz);
            double square = SecondHarmonicRatio(PlayNote(Plain((P.Osc1Shape, 1f)), 45), hz);
            Assert.That(square, Is.LessThan(0.1 * saw), $"second harmonic: saw {saw:F4}, square {square:F4}");
        }

        [Test]
        public void Osc1LevelScales()
        {
            double ratio = Rms(PlayNote(Plain((P.Osc1Level, 0.5f)), 60)) / Rms(PlayNote(Plain(), 60));
            Assert.That(ratio, Is.EqualTo(0.5).Within(0.005));
        }

        [Test]
        public void Osc2ShapeChangesTheSpectrum()
        {
            float hz = MidiToHz(45);
            double saw = SecondHarmonicRatio(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 1f), (P.Osc2Shape, 0f)), 45), hz);
            double square = SecondHarmonicRatio(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 1f), (P.Osc2Shape, 1f)), 45), hz);
            Assert.That(square, Is.LessThan(0.1 * saw), $"second harmonic: saw {saw:F4}, square {square:F4}");
        }

        [Test]
        public void Osc2LevelScales()
        {
            double half = Rms(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 0.5f), (P.Osc2Shape, 3f)), 60));
            double full = Rms(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 1f), (P.Osc2Shape, 3f)), 60));
            Assert.That(half / full, Is.EqualTo(0.5).Within(0.005));
        }

        [Test]
        public void Osc2SemitonesShiftsItsFrequency()
        {
            double f = Frequency(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 1f), (P.Osc2Shape, 3f), (P.Osc2Semitones, 7f)), 60));
            double expected = MidiToHz(67);
            Assert.That(Math.Abs(f - expected) / expected, Is.LessThan(0.001), $"{f:F3} Hz");
        }

        [Test]
        public void Osc2DetuneCentsShiftsItsFrequency()
        {
            double f = Frequency(PlayNote(Plain((P.Osc1Level, 0f), (P.Osc2Level, 1f), (P.Osc2Shape, 3f), (P.Osc2DetuneCents, 50f)), 60));
            double expected = MidiToHz(60.5f);
            Assert.That(Math.Abs(f - expected) / expected, Is.LessThan(0.0005), $"{f:F3} Hz");
        }

        [Test]
        public void PulseWidthSetsTheDutyCycle()
        {
            double mean = SignalAnalysis.Mean(Window(PlayNote(Plain((P.Osc1Shape, 1f), (P.PulseWidth, 0.25f)), 60), 0.2, 0.9));
            Assert.That(mean, Is.EqualTo(2 * 0.25 - 1).Within(0.01), "mean of a pulse is 2w - 1");
        }

        [Test]
        public void NoiseLevelAddsNoise()
        {
            double noise = Rms(PlayNote(Plain((P.Osc1Level, 0f), (P.NoiseLevel, 1f)), 60));
            double none = Rms(PlayNote(Plain((P.Osc1Level, 0f)), 60));
            Assert.That(noise, Is.GreaterThan(0.3).And.GreaterThan(1e6 * none), $"noise {noise:E3}, none {none:E3}");
        }

        [Test]
        public void FilterTypeSelectsTheResponse()
        {
            // A sine a decade below the cutoff: passed by the low-passes, cut by the high-pass.
            double low = Rms(PlayNote(Plain((P.CutoffHz, 2000f), (P.FilterType, 0f)), 55));
            double high = Rms(PlayNote(Plain((P.CutoffHz, 2000f), (P.FilterType, 2f)), 55));
            Assert.That(high, Is.LessThan(0.05 * low), $"low-pass {low:F4}, high-pass {high:F4}");
        }

        static double GainAt(float pitch, params (P, float)[] overrides)
        {
            double open = Rms(PlayNote(Plain(), pitch));
            return Rms(PlayNote(Plain(overrides), pitch)) / open;
        }

        const double MinusThreeDb = 0.70710678;

        [Test]
        public void CutoffHzSetsTheMinusThreeDecibelPoint()
        {
            double gain = GainAt(83, (P.CutoffHz, MidiToHz(83)));
            Assert.That(20 * Math.Log10(gain / MinusThreeDb), Is.EqualTo(0).Within(0.1), $"gain {gain:F4} at the cutoff");
        }

        [Test]
        public void ResonanceRaisesTheGainAtCutoff()
        {
            float hz = MidiToHz(83);
            double q = 0.70710678 * Math.Pow(2, 0.5 * 5.1438562);
            double gain = GainAt(83, (P.CutoffHz, hz), (P.Resonance, 0.5f));
            Assert.That(gain / q, Is.EqualTo(1).Within(0.02), $"gain {gain:F3} against Q {q:F3}");
        }

        [Test]
        public void FilterEnvOctavesMovesTheCutoff()
        {
            double gain = GainAt(83, (P.CutoffHz, MidiToHz(83) / 4f), (P.FilterEnvOctaves, 2f), (P.FilterSustain, 1f), (P.FilterAttack, 0f));
            Assert.That(20 * Math.Log10(gain / MinusThreeDb), Is.EqualTo(0).Within(0.1), $"gain {gain:F4}");
        }

        [Test]
        public void FilterKeyTrackFollowsTheNote()
        {
            double gain = GainAt(72, (P.CutoffHz, MidiToHz(60)), (P.FilterKeyTrack, 1f));
            Assert.That(20 * Math.Log10(gain / MinusThreeDb), Is.EqualTo(0).Within(0.1), $"gain {gain:F4}");
        }

        [Test]
        public void AmpAttackSetsTheRiseTime()
        {
            double t = FirstReach(PlayNote(Plain((P.AmpAttack, 0.2f)), 69), 0.99, true);
            Assert.That(t, Is.EqualTo(0.2).Within(0.02), $"reached 99 % at {t:F4} s");
        }

        [Test]
        public void AmpDecaySetsTheFallTime()
        {
            double t = FirstReach(PlayNote(Plain((P.AmpDecay, 0.3f), (P.AmpSustain, 0.25f)), 69), 0.25 + 0.01 * 0.75, false);
            Assert.That(t, Is.InRange(0.15, 0.31), $"within 1 % of sustain at {t:F4} s");
        }

        [Test]
        public void AmpSustainSetsTheHeldLevel()
        {
            double ratio = Rms(PlayNote(Plain((P.AmpSustain, 0.5f), (P.AmpDecay, 0.05f)), 60)) / Rms(PlayNote(Plain(), 60));
            Assert.That(ratio, Is.EqualTo(0.5).Within(0.005));
        }

        [Test]
        public void AmpReleaseSetsTheTail()
        {
            const int off = 24000;
            float[] s = PlayNote(Plain((P.AmpRelease, 0.4f)), 60, 2 * Sr, off);
            int last = -1;
            for (int i = 0; i < s.Length; i++) if (s[i] != 0f) last = i;
            double tail = (last - off) / (double)Sr;
            Assert.That(tail, Is.InRange(0.4 - 32.0 / Sr, 0.4 + 96.0 / Sr), $"last sound {tail:F4} s after the note off");
        }

        // A sine three octaves above the base cutoff: its level follows the filter envelope.
        static (P, float)[] FilterProbe(params (P, float)[] more)
        {
            var list = new List<(P, float)> { (P.CutoffHz, MidiToHz(83) / 8f), (P.FilterEnvOctaves, 3f) };
            list.AddRange(more);
            return list.ToArray();
        }

        [Test]
        public void FilterAttackSetsTheOpeningTime()
        {
            float[] s = PlayNote(Plain(FilterProbe((P.FilterAttack, 0.3f), (P.FilterSustain, 1f))), 83);
            double final = SignalAnalysis.Peak(Window(s, 0.6, 0.9));
            double t = FirstReach(s, 0.95 * final, true);
            Assert.That(t, Is.InRange(0.2, 0.31), $"95 % of the open level at {t:F4} s");
        }

        [Test]
        public void FilterDecaySetsTheClosingTime()
        {
            double fast = Rms(PlayNote(Plain(FilterProbe((P.FilterAttack, 0f), (P.FilterDecay, 0.2f))), 83), 0.3, 0.4);
            double slow = Rms(PlayNote(Plain(FilterProbe((P.FilterAttack, 0f), (P.FilterDecay, 5f))), 83), 0.3, 0.4);
            Assert.That(fast, Is.LessThan(0.2 * slow), $"level at 0.3 s: decay 0.2 s {fast:F4}, decay 5 s {slow:F4}");
        }

        [Test]
        public void FilterSustainSetsTheHeldCutoff()
        {
            double sustained = GainAt(83, FilterProbe((P.FilterAttack, 0f), (P.FilterDecay, 0.01f), (P.FilterSustain, 1f / 3f)));
            // One third of three octaves above an eighth of the note: a quarter of the note.
            double direct = GainAt(83, (P.CutoffHz, MidiToHz(83) / 4f));
            Assert.That(sustained / direct, Is.EqualTo(1).Within(0.02), $"{sustained:F5} against {direct:F5}");
        }

        [Test]
        public void FilterReleaseSetsTheClosingTimeAfterNoteOff()
        {
            const int off = 12000;
            double fast = Rms(PlayNote(Plain(FilterProbe((P.FilterSustain, 1f), (P.FilterRelease, 0.05f), (P.AmpRelease, 3f))), 83, Sr, off), 0.4, 0.5);
            double slow = Rms(PlayNote(Plain(FilterProbe((P.FilterSustain, 1f), (P.FilterRelease, 2f), (P.AmpRelease, 3f))), 83, Sr, off), 0.4, 0.5);
            Assert.That(fast, Is.LessThan(0.3 * slow), $"level 0.15 s after note off: release 0.05 s {fast:F4}, 2 s {slow:F4}");
        }

        [Test]
        public void LfoRateHzSetsTheModulationRate()
        {
            float[] s = PlayNote(Plain((P.CutoffHz, MidiToHz(83)), (P.LfoToCutoffOctaves, 1f), (P.LfoRateHz, 4f)), 83, 4 * Sr);
            // Level per 480-frame window; rising crossings of its mean, with hysteresis against window noise.
            const int size = 480;
            double[] e = Envelope(s, size);
            int skip = 20;
            double mean = 0, lo = double.MaxValue, hi = 0;
            for (int i = skip; i < e.Length; i++) { mean += e[i]; lo = Math.Min(lo, e[i]); hi = Math.Max(hi, e[i]); }
            mean /= e.Length - skip;
            double h = 0.25 * (hi - lo);
            bool armed = false;
            int count = 0, first = -1, last = -1;
            for (int i = skip; i < e.Length; i++)
            {
                if (e[i] < mean - h) armed = true;
                else if (armed && e[i] > mean + h) { armed = false; if (first < 0) first = i; last = i; count++; }
            }
            double rate = (count - 1) * Sr / (double)size / (last - first);
            Assert.That(rate, Is.EqualTo(4).Within(0.04), $"level modulated at {rate:F4} Hz ({count} cycles)");
        }

        [Test]
        public void LfoToPitchSemitonesSetsTheVibratoDepth()
        {
            float[] s = PlayNote(Plain((P.LfoToPitchSemitones, 1f), (P.LfoRateHz, 2f)), 69, 2 * Sr);
            double lowest = double.MaxValue, highest = 0, previous = -1;
            for (int i = Sr / 10; i < s.Length; i++)
            {
                if (s[i - 1] < 0f && s[i] >= 0f)
                {
                    double t = i - 1 + s[i - 1] / (double)(s[i - 1] - s[i]);
                    if (previous >= 0) { double f = Sr / (t - previous); lowest = Math.Min(lowest, f); highest = Math.Max(highest, f); }
                    previous = t;
                }
            }
            double semitones = 12 * Math.Log(highest / lowest, 2);
            Assert.That(semitones, Is.EqualTo(2).Within(0.05), $"pitch swing {semitones:F3} semitones");
        }

        [Test]
        public void LfoToCutoffOctavesModulatesTheLevel()
        {
            float[] s = PlayNote(Plain((P.CutoffHz, MidiToHz(83)), (P.LfoToCutoffOctaves, 1f), (P.LfoRateHz, 4f)), 83, 2 * Sr);
            double[] e = Envelope(s, 96);
            double lo = double.MaxValue, hi = 0;
            for (int i = 200; i < e.Length; i++) { lo = Math.Min(lo, e[i]); hi = Math.Max(hi, e[i]); }
            Assert.That(hi / lo, Is.GreaterThan(1.5), $"level swing {hi / lo:F3}");
        }

        [Test]
        public void GlideSecondsSlidesFromThePreviousNote()
        {
            var events = Plain((P.GlideSeconds, 0.2f), (P.AmpRelease, 0f));
            events.Add(SynthEvent.NoteOn(0, 1, 57, 1f));
            events.Add(SynthEvent.NoteOff(23000, 1));
            events.Add(SynthEvent.NoteOn(24000, 2, 69, 1f));
            float[] s = OfflineRenderer.Render(events, Sr);
            double early = Frequency(s, 0.51, 0.54);
            double late = Frequency(s, 0.8, 0.99);
            Assert.That(early, Is.LessThan(0.9 * 440).And.GreaterThan(220), $"{early:F2} Hz just after the second note, {late:F2} Hz later");
        }

        [Test]
        public void PitchBendSemitonesShiftsThePitch()
        {
            double f = Frequency(PlayNote(Plain((P.PitchBendSemitones, 2f)), 69));
            Assert.That(Math.Abs(f - MidiToHz(71)) / MidiToHz(71), Is.LessThan(0.0005), $"{f:F3} Hz");
        }

        [Test]
        public void MasterGainDbScalesTheOutput()
        {
            double ratio = Rms(PlayNote(Plain((P.MasterGainDb, -6f)), 60)) / Rms(PlayNote(Plain(), 60));
            Assert.That(20 * Math.Log10(ratio), Is.EqualTo(-6).Within(0.01));
        }

        [Test]
        public void EveryParameterHasATest()
        {
            // Engine tests of later stages live in classes of their own in this assembly.
            var names = new HashSet<string>();
            foreach (Type type in typeof(SubtractiveSynthTests).Assembly.GetTypes())
                foreach (var m in type.GetMethods()) names.Add(m.Name);
            foreach (P p in Enum.GetValues(typeof(P)))
                Assert.That(System.Linq.Enumerable.Any(names, n => n.StartsWith(p.ToString(), StringComparison.Ordinal)), Is.True, $"no test for {p}");
        }

        // ---------------------------------------------------------------- speed

        [Test]
        public void EightVoicesRenderFasterThanRealTime([Values(0f, 3f)] float filterType)
        {
            const int seconds = 10;
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, filterType),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f), Set(P.LfoToPitchSemitones, 0.1f),
            };
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));

            OfflineRenderer.Render(events, Sr); // warm-up and Burst compilation
            var best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                OfflineRenderer.Render(events, seconds * Sr);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            double factor = seconds / best;
            Debug.Log($"M9 speed, 8 voices, filter type {filterType}: {seconds} s rendered in {best * 1000:F1} ms, {factor:F1} x real time, {100 / factor:F2} % of one core");
            Assert.That(factor, Is.GreaterThanOrEqualTo(20));
        }

        // ---------------------------------------------------------------- the spare slot (phase 3, M11)

        /// <summary>Counts, after each 32-frame block, the notes sounding and the slots fading.</summary>
        static (int mostNotes, int mostFading, int mostActive, long steals) Occupancy(List<SynthEvent> events, int frames)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                int mostNotes = 0, mostFading = 0, mostActive = 0;
                var sorted = events.OrderBy(e => e.time).ToList();
                var output = new float[32];
                int next = 0;
                fixed (float* p = output)
                {
                    for (int done = 0; done < frames; done += 32)
                    {
                        var block = new List<SynthEvent>();
                        while (next < sorted.Count && sorted[next].time < done + 32) block.Add(sorted[next++]);
                        OfflineRenderer.Render(synth, block, p, 32, 32);
                        int notes = 0, fading = 0, active = 0;
                        for (int v = 0; v < SubtractiveSynth.SlotCount; v++)
                        {
                            SubtractiveVoice voice = synth->Voice(v);
                            if (!voice.IsActive) continue;
                            active++;
                            if (voice.IsFading) fading++;
                            else notes++;
                            if (voice.HasPending) notes++;
                        }
                        mostNotes = Math.Max(mostNotes, notes);
                        mostFading = Math.Max(mostFading, fading);
                        mostActive = Math.Max(mostActive, active);
                    }
                }
                return (mostNotes, mostFading, mostActive, synth->Steals);
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>Nine slots never hold more than eight notes; notes 10 ms apart never fade more than one at a time.</summary>
        [Test, Category("M11")]
        public void NineSlotsHoldAtMostEightNotes()
        {
            var events = Plain((P.Osc1Shape, 0f), (P.AmpRelease, 2f));
            for (int k = 0; k < 40; k++)
            {
                events.Add(SynthEvent.NoteOn(1000 + 480 * k, k + 1, 40 + k % 30, 0.8f));
                if (k % 3 == 0) events.Add(SynthEvent.NoteOff(1000 + 480 * k + 2000, k + 1));
            }
            var spaced = Occupancy(events, Sr);
            var burst = Plain((P.Osc1Shape, 0f), (P.AmpRelease, 2f));
            for (int k = 0; k < 20; k++) burst.Add(SynthEvent.NoteOn(1000 + 7 * k, k + 1, 40 + k, 0.8f));
            var dense = Occupancy(burst, Sr / 4);
            Debug.Log($"M11 occupancy: notes 10 ms apart: at most {spaced.mostNotes} notes, {spaced.mostFading} fading, {spaced.mostActive} slots active, {spaced.steals} steals; " +
                      $"twenty notes 7 frames apart: at most {dense.mostNotes} notes, {dense.mostFading} fading, {dense.mostActive} slots active, {dense.steals} steals");
            Assert.That(spaced.steals, Is.GreaterThan(10));
            Assert.That(spaced.mostNotes, Is.EqualTo(SubtractiveSynth.MaxVoices));
            Assert.That(spaced.mostFading, Is.EqualTo(1));
            Assert.That(dense.mostNotes, Is.LessThanOrEqualTo(SubtractiveSynth.MaxVoices));
            Assert.That(dense.mostActive, Is.LessThanOrEqualTo(SubtractiveSynth.SlotCount));
        }

        /// <summary>The worst case for cost: eight ladder notes and a steal every 5 ms, so nine slots render.</summary>
        [Test, Category("M11")]
        public void NineSlotsDuringStealsRenderFasterThanRealTime()
        {
            const int seconds = 10;
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, 3f),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f), Set(P.LfoToPitchSemitones, 0.1f),
            };
            int fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);
            int id = 1;
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, id++, 48 + 4 * k, 0.8f));
            for (long t = Sr / 10; t < seconds * Sr; t += fade) events.Add(SynthEvent.NoteOn(t, id++, 48 + id % 32, 0.8f));
            OfflineRenderer.Render(events, Sr);
            var best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                OfflineRenderer.Render(events, seconds * Sr);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            double factor = seconds / best;
            Debug.Log($"M11 speed, 8 ladder notes and a steal every {fade} frames (nine slots): {seconds} s rendered in {best * 1000:F1} ms, {factor:F1} x real time, {100 / factor:F2} % of one core");
            Assert.That(factor, Is.GreaterThanOrEqualTo(20));
        }
    }
}
