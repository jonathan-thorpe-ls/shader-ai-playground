// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Unison: up to four voices per note, detuned and spread (phase 2 plan §7.9, M14). Offline.</summary>
    public unsafe class UnisonTests
    {
        const int Sr = 48000;
        /// <summary>Notes start here, once parameters set at frame 0 have finished their glide from the defaults.</summary>
        const long Start = 4800;

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>A sine at level 0.5, open filter, instant attack and release, sustain 1; then the overrides.</summary>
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

        static (float[] l, float[] r) Note(List<SynthEvent> events, float pitch = 69f, double seconds = 2.5, int hostBlock = 256)
        {
            events.Add(SynthEvent.NoteOn(Start, 1, pitch, 1f));
            return OfflineRenderer.RenderStereo(events, (int)(seconds * Sr), hostBlock);
        }

        static ReadOnlySpan<float> Window(float[] s, double from, double to) =>
            new ReadOnlySpan<float>(s, (int)(from * Sr), (int)((to - from) * Sr));

        /// <summary>Amplitude of the component at <paramref name="hz"/>, by a Hann-windowed Goertzel over the span.</summary>
        static double Amplitude(ReadOnlySpan<float> s, double hz)
        {
            int n = s.Length;
            double w = 2.0 * Math.PI * hz / Sr, coeff = 2.0 * Math.Cos(w);
            double s1 = 0, s2 = 0;
            for (int i = 0; i < n; i++)
            {
                double hann = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (n - 1));
                double s0 = s[i] * hann + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            double power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
            return 4.0 * Math.Sqrt(Math.Max(0, power)) / n; // the Hann window's coherent gain is 0.5
        }

        static double Hz(double pitch, double cents) => 440.0 * Math.Pow(2.0, (pitch - 69.0) / 12.0 + cents / 1200.0);

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (BitConverter.SingleToInt32Bits(a[i]) != BitConverter.SingleToInt32Bits(b[i])) return i;
            return -1;
        }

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

        [Test]
        public void UnisonFactorsSpreadEvenlyFromMinusOneToOne()
        {
            Assert.That(SubtractiveVoice.UnisonFactor(0, 1), Is.EqualTo(0f));
            Assert.That(Enumerable.Range(0, 2).Select(k => SubtractiveVoice.UnisonFactor(k, 2)), Is.EqualTo(new[] { -1f, 1f }));
            Assert.That(Enumerable.Range(0, 3).Select(k => SubtractiveVoice.UnisonFactor(k, 3)), Is.EqualTo(new[] { -1f, 0f, 1f }));
            float[] four = Enumerable.Range(0, 4).Select(k => SubtractiveVoice.UnisonFactor(k, 4)).ToArray();
            Assert.That(four, Is.EqualTo(new[] { -1f, -1f / 3f, 1f / 3f, 1f }).Within(1e-6f));
        }

        [Test]
        public void UnisonVoicesOneIgnoresDetuneAndSpread()
        {
            // At one voice the detune and spread factors are 0: the render is the one with default settings, bit for bit.
            var (refL, refR) = OfflineRenderer.RenderStereo(SubtractiveSynthTests.Sequence(), 3 * Sr);
            List<SynthEvent> e = SubtractiveSynthTests.Sequence();
            e.Insert(0, Set(P.UnisonDetuneCents, 50f));
            e.Insert(0, Set(P.UnisonSpread, 1f));
            var (l, r) = OfflineRenderer.RenderStereo(e, 3 * Sr);
            Assert.That(FirstDifference(refL, l), Is.EqualTo(-1));
            Assert.That(FirstDifference(refR, r), Is.EqualTo(-1));
            Assert.That(FirstDifference(l, r), Is.EqualTo(-1), "a centred voice: both channels equal");
        }

        [Test]
        public void UnisonVoicesGiveThatManyComponentsAtTheStatedDetunings([Values(2, 3, 4)] int n)
        {
            const float detune = 40f;
            var (l, _) = Note(Plain((P.UnisonVoices, n), (P.UnisonDetuneCents, detune), (P.UnisonSpread, 0f)));
            ReadOnlySpan<float> w = Window(l, 0.4, 2.4);
            double expected = 0.5 / Math.Sqrt(n);
            var found = new List<string>();
            for (int k = 0; k < n; k++)
            {
                double cents = detune * SubtractiveVoice.UnisonFactor(k, n);
                double a = Amplitude(w, Hz(69, cents));
                found.Add($"{cents:+0.0;-0.0} ct: {a:F4}");
                Assert.That(a, Is.EqualTo(expected).Within(0.05 * expected), $"component {k} at {cents} cents");
                if (k > 0)
                {
                    // Halfway to the previous component, nothing.
                    double between = detune * (SubtractiveVoice.UnisonFactor(k, n) + SubtractiveVoice.UnisonFactor(k - 1, n)) / 2;
                    Assert.That(Amplitude(w, Hz(69, between)), Is.LessThan(0.05 * expected), $"between components {k - 1} and {k}");
                }
            }
            double outside = Amplitude(w, Hz(69, detune * 1.5));
            Assert.That(outside, Is.LessThan(0.05 * expected), "nothing beyond the outermost voice");
            Debug.Log($"M14 unison {n}, detune {detune} ct: components {string.Join(", ", found)} (expected {expected:F4} each)");
        }

        [Test]
        public void UnisonDetuneCentsSetsTheOuterVoicesDetune([Values(10f, 50f)] float detune)
        {
            // Two voices spread hard left and right: each channel holds one voice.
            var (l, r) = Note(Plain((P.UnisonVoices, 2f), (P.UnisonDetuneCents, detune), (P.UnisonSpread, 1f)));
            double left = SignalAnalysis.EstimateFrequency(Window(l, 0.4, 2.4), Sr);
            double right = SignalAnalysis.EstimateFrequency(Window(r, 0.4, 2.4), Sr);
            Debug.Log($"M14 detune {detune} ct, two voices: left {left:F3} Hz, right {right:F3} Hz");
            Assert.That(left, Is.EqualTo(Hz(69, -detune)).Within(0.02));
            Assert.That(right, Is.EqualTo(Hz(69, detune)).Within(0.02));
        }

        [Test]
        public void UnisonSpreadOnePutsTheOuterVoicesHardLeftAndRight([Values(2, 4)] int n)
        {
            const float detune = 40f;
            var (l, r) = Note(Plain((P.UnisonVoices, n), (P.UnisonDetuneCents, detune), (P.UnisonSpread, 1f)));
            ReadOnlySpan<float> wl = Window(l, 0.4, 2.4), wr = Window(r, 0.4, 2.4);
            double each = 0.5 / Math.Sqrt(n);
            // Balance law: at pan -1 the right gain is 0; the leftmost voice is only on the left, the rightmost only on the right.
            Assert.That(Amplitude(wl, Hz(69, -detune)), Is.EqualTo(each).Within(0.05 * each));
            Assert.That(Amplitude(wr, Hz(69, -detune)), Is.LessThan(0.02 * each));
            Assert.That(Amplitude(wr, Hz(69, detune)), Is.EqualTo(each).Within(0.05 * each));
            Assert.That(Amplitude(wl, Hz(69, detune)), Is.LessThan(0.02 * each));
            if (n == 4)
            {
                // The inner voices sit at ±1/3: full on their own side, 2/3 on the other.
                double inner = detune / 3.0;
                Assert.That(Amplitude(wl, Hz(69, -inner)), Is.EqualTo(each).Within(0.05 * each));
                Assert.That(Amplitude(wr, Hz(69, -inner)), Is.EqualTo(each * 2 / 3).Within(0.05 * each));
            }
        }

        [Test]
        public void UnisonSpreadZeroLeavesBothChannelsEqual()
        {
            var (l, r) = Note(Plain((P.UnisonVoices, 4f), (P.UnisonDetuneCents, 30f), (P.UnisonSpread, 0f)), seconds: 1.0);
            Assert.That(SignalAnalysis.Rms(Window(l, 0.2, 0.9)), Is.GreaterThan(0.1));
            Assert.That(FirstDifference(l, r), Is.EqualTo(-1));
        }

        [Test]
        public void TotalLevelFollowsTheSquareRootRule([Values(2, 3, 4)] int n)
        {
            // Detuned sines are uncorrelated over a window of many beats: the power adds, and dividing each by sqrt(n) keeps it.
            double Level(int voices)
            {
                var (l, _) = Note(Plain((P.UnisonVoices, voices), (P.UnisonDetuneCents, 50f), (P.UnisonSpread, 0f)), seconds: 4.4);
                return SignalAnalysis.Rms(Window(l, 0.4, 4.4));
            }
            double one = Level(1), many = Level(n);
            double db = 20 * Math.Log10(many / one);
            Debug.Log($"M14 level of unison {n} against one voice: {db:+0.00;-0.00} dB");
            Assert.That(Math.Abs(db), Is.LessThan(0.5));
        }

        [Test]
        public void StealingANoteSilencesAllItsUnisonVoicesWithinTheFade()
        {
            // Eight notes at unison 4, then unison 1 and a ninth note: note 1 fades out of slot 0 and the ninth starts at
            // once in the spare slot (phase 3, M11). After the 5 ms fade slot 0 is silent, all four voices of the old note
            // gone, and the new note sounds sample for sample as it would alone.
            const long steal = Start + 9600;
            int fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);
            var events = Plain((P.Osc1Shape, 0f), (P.UnisonVoices, 4f), (P.UnisonDetuneCents, 25f), (P.UnisonSpread, 0.8f));
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(Start, k + 1, 48 + 3 * k, 1f));
            events.Add(Set(P.UnisonVoices, 1f, steal - 32));
            events.Add(SynthEvent.NoteOn(steal, 9, 72, 1f));
            float[] stolen = Tap(events, (int)steal + Sr / 2, 0);
            float[] spare = Tap(events, (int)steal + Sr / 2, SubtractiveSynth.MaxVoices);

            var alone = Plain((P.Osc1Shape, 0f), (P.UnisonDetuneCents, 25f), (P.UnisonSpread, 0.8f));
            alone.Add(SynthEvent.NoteOn(steal, 9, 72, 1f));
            float[] reference = Tap(alone, (int)steal + Sr / 2, 0);

            Assert.That(SignalAnalysis.Rms(new ReadOnlySpan<float>(stolen, (int)steal - 4800, 4800)), Is.GreaterThan(0.05), "the old note sounded");
            for (int i = (int)steal + fade; i < stolen.Length; i++)
                Assert.That(stolen[i], Is.EqualTo(0f), $"frame {i}: the stolen slot still carries the old note");
            for (int i = (int)steal; i < spare.Length; i++)
                Assert.That(spare[i], Is.EqualTo(reference[i]), $"frame {i}: the new note differs from the same note alone");
        }

        [Test]
        public void UnisonIsBlockSizeInvariant()
        {
            List<SynthEvent> Events()
            {
                var e = SubtractiveSynthTests.Sequence();
                e.Insert(0, Set(P.UnisonVoices, 3f));
                e.Add(Set(P.UnisonDetuneCents, 35f, 20011));
                e.Add(Set(P.UnisonSpread, 1f, 40033));
                e.Add(Set(P.UnisonVoices, 4f, 50000));
                e.Add(Set(P.UnisonVoices, 2f, 70001));
                return e;
            }
            var (refL, refR) = OfflineRenderer.RenderStereo(Events(), 3 * Sr, 256);
            Assert.That(FirstDifference(refL, refR), Is.Not.EqualTo(-1), "spread makes the channels differ");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                var (l, r) = OfflineRenderer.RenderStereo(Events(), 3 * Sr, block);
                Assert.That(FirstDifference(refL, l), Is.EqualTo(-1), $"left, host block {block}");
                Assert.That(FirstDifference(refR, r), Is.EqualTo(-1), $"right, host block {block}");
            }
        }

        [Test]
        public void UnisonVoicesIsReadWhenANoteStarts()
        {
            // A change applies to the next notes; a held note keeps its count.
            var events = Plain();
            events.Add(Set(P.UnisonVoices, 3f));
            events.Add(SynthEvent.NoteOn(Start, 1, 60, 1f));
            events.Add(Set(P.UnisonVoices, 2f, Start + 4800));
            events.Add(SynthEvent.NoteOn(Start + 9600, 2, 64, 1f));
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var l = new float[Sr / 2];
                var r = new float[Sr / 2];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, l.Length, 256);
                Assert.That(synth->Voice(0).Unison, Is.EqualTo(3));
                Assert.That(synth->Voice(1).Unison, Is.EqualTo(2));
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test]
        public void EightNotesAtUnisonFourSpeed()
        {
            // The speed figure at unison 4 (32 oscillator pairs and filters), recorded, not judged.
            const int seconds = 10;
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, 3f),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f),
                Set(P.UnisonVoices, 4f), Set(P.UnisonDetuneCents, 20f), Set(P.UnisonSpread, 0.7f),
            };
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            OfflineRenderer.RenderStereo(events, Sr);
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                OfflineRenderer.RenderStereo(events, seconds * Sr);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            double factor = seconds / best;
            Debug.Log($"M14 speed, 8 ladder notes at unison 4, effects off: {seconds} s rendered in {best * 1000:F1} ms, {factor:F1} x real time, {100 / factor:F2} % of one core");
            Assert.That(factor, Is.GreaterThan(1), "slower than real time");
        }
    }
}
