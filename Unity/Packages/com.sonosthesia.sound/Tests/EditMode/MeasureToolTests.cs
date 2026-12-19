// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.1, M1).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The measuring tools of phase 5 (plan §5.1, M1), checked before anything depends on them: the
    /// descriptors on signals whose values are known by hand, and the aliasing measure by
    /// oversampled reference against phase 3's measure on the subtractive saw.
    /// </summary>
    public class MeasureToolTests
    {
        const int Sr = 48000;

        static float[] Make(int frames, Func<int, double> f)
        {
            var x = new float[frames];
            for (int i = 0; i < frames; i++) x[i] = (float)f(i);
            return x;
        }

        static SoundDescription Mono(float[] x, long start = 0, long end = -1) =>
            SoundDescriptors.Describe(x, x, new[] { new PhraseNote(1, start, end < 0 ? x.Length : end, 60, 1) }, Sr);

        static double Sine(double hz, int i) => Math.Sin(2 * Math.PI * hz * i / Sr);

        [Test, Category("P5M1")]
        public void SineHasItsLevelCentroidAndNothingElse()
        {
            float[] x = Make(2 * Sr, i => 0.5 * Sine(440, i));
            SoundDescription d = Mono(x);
            Debug.Log("P5M1 descriptors, sine 440 Hz at 0.5: " + d);
            Assert.That(d.peakDb, Is.EqualTo(20 * Math.Log10(0.5)).Within(0.01));
            Assert.That(d.rmsDb, Is.EqualTo(20 * Math.Log10(0.5 / Math.Sqrt(2))).Within(0.02));
            Assert.That(d.centroidHz, Is.EqualTo(440).Within(440 * 0.02));
            Assert.That(d.motion, Is.LessThan(0.002));
            Assert.That(d.roughness, Is.LessThan(0.001));
            Assert.That(d.width, Is.EqualTo(-120));
            Assert.That(d.lowShare, Is.LessThan(0.01));
            Assert.That(Math.Abs(d.dc), Is.LessThan(1e-4));
            Assert.That(d.nonFinite, Is.EqualTo(0));
        }

        [Test, Category("P5M1")]
        public void LowToneIsAllLow()
        {
            SoundDescription d = Mono(Make(2 * Sr, i => 0.5 * Sine(100, i)));
            Assert.That(d.lowShare, Is.GreaterThan(0.99));
            Assert.That(d.centroidHz, Is.EqualTo(100).Within(100 * 0.05));
        }

        [Test, Category("P5M1")]
        public void DecayingSineHasItsAttackAndRelease()
        {
            // Silent 0.1 s, a linear rise to full over 200 ms, held to 1.0 s, then down 40 dB in 300 ms (exponentially).
            int start = Sr / 10, end = Sr;
            float[] x = Make(2 * Sr, i =>
            {
                if (i < start) return 0;
                double t = (i - start) / (double)Sr;
                double a = Math.Min(1, t / 0.2);
                if (i >= end) a = Math.Pow(10, -2.0 * ((i - end) / (double)Sr) / 0.3);
                return 0.5 * a * Sine(440, i);
            });
            SoundDescription d = Mono(x, start, end);
            Debug.Log("P5M1 descriptors, decaying sine: " + d);
            // Half the peak at 100 ms; the 10 ms window that reaches it ends 5 ms later at most.
            Assert.That(d.attackMs, Is.EqualTo(105).Within(8));
            Assert.That(d.releaseMs, Is.EqualTo(300).Within(15));
        }

        [Test, Category("P5M1")]
        public void AbruptStartHasAnAttackOfAFewMilliseconds()
        {
            int start = Sr / 10;
            float[] x = Make(Sr, i => i < start ? 0 : 0.5 * Sine(440, i));
            SoundDescription d = Mono(x, start);
            Assert.That(d.attackMs, Is.InRange(0, 6));
        }

        [Test, Category("P5M1")]
        public void WhiteNoiseIsCentredAndIndependentChannelsAreWide()
        {
            var a = new Random(1);
            var b = new Random(2);
            float[] l = Make(2 * Sr, i => 0.3 * (2 * a.NextDouble() - 1));
            float[] r = Make(2 * Sr, i => 0.3 * (2 * b.NextDouble() - 1));
            SoundDescription d = SoundDescriptors.Describe(l, r, new[] { new PhraseNote(1, 0, l.Length, 60, 1) }, Sr);
            Debug.Log("P5M1 descriptors, independent white noise: " + d);
            // A flat magnitude from 20 Hz to 20 kHz has its mean at 10 010 Hz.
            Assert.That(d.centroidHz, Is.EqualTo(10010).Within(10010 * 0.05));
            Assert.That(d.motion, Is.LessThan(0.05));
            Assert.That(d.width, Is.EqualTo(0).Within(0.3));
            Assert.That(d.roughness, Is.LessThan(0.005));
        }

        [Test, Category("P5M1")]
        public void SlowTremoloIsNotRoughAndFastModulationIs()
        {
            SoundDescription tremolo = Mono(Make(2 * Sr, i => 0.4 * (1 + 0.5 * Sine(4, i)) * Sine(440, i)));
            SoundDescription rough = Mono(Make(2 * Sr, i => 0.4 * (1 + 0.8 * Sine(60, i)) * Sine(1000, i)));
            Debug.Log("P5M1 descriptors, 4 Hz tremolo: " + tremolo + "; 60 Hz modulation: " + rough);
            Assert.That(tremolo.roughness, Is.LessThan(0.005));
            Assert.That(rough.roughness, Is.GreaterThan(0.05));
            Assert.That(tremolo.motion, Is.LessThan(0.01));
        }

        [Test, Category("P5M1")]
        public void HardPannedToneIsAsWideAsItIsCentred()
        {
            float[] l = Make(Sr, i => 0.5 * Sine(440, i));
            var r = new float[l.Length];
            SoundDescription d = SoundDescriptors.Describe(l, r, new[] { new PhraseNote(1, 0, l.Length, 60, 1) }, Sr);
            Assert.That(d.width, Is.EqualTo(0).Within(0.01));
        }

        [Test, Category("P5M1")]
        public void HealthCountsDcAndNonFiniteSamples()
        {
            float[] x = Make(Sr, i => 0.1 + 0.2 * Sine(440, i));
            x[100] = float.NaN;
            SoundDescription d = Mono(x);
            Assert.That(d.nonFinite, Is.EqualTo(1));
            Assert.That(d.dc, Is.EqualTo(0.1).Within(1e-3));
        }

        [Test, Category("P5M1")]
        public void StandardPhrasesHaveTheirNotes()
        {
            Assert.That(StandardPhrases.P1().notes.Count, Is.EqualTo(1));
            Assert.That(StandardPhrases.P2().notes.Count, Is.EqualTo(4));
            Phrase p3 = StandardPhrases.P3();
            Assert.That(p3.notes.Count, Is.EqualTo(8));
            Assert.That(p3.notes[7].pitch - p3.notes[0].pitch, Is.EqualTo(24));
            Assert.That(p3.notes[1].start - p3.notes[0].start, Is.EqualTo(Sr / 2), "one note a beat at 120 beats a minute");
            Assert.That(StandardPhrases.P4().notes[0].pitch, Is.EqualTo(24));
            List<SynthEvent> p5 = StandardPhrases.P5(2).Events(7);
            Assert.That(p5.Exists(e => e.kind == SynthEventKind.RampParameter && e.parameter == 7 && e.value0 == 1f && e.value1 == 4 * Sr));
        }

        // ------------------------------------------------------------------ the aliasing measure

        static List<SynthEvent> SawEvents(int note) => new List<SynthEvent>
        {
            SynthEvent.SetParameter(0, P.Osc1Shape, 0f), SynthEvent.SetParameter(0, P.MasterGainDb, 0f),
            SynthEvent.SetParameter(0, P.AmpAttack, 0f), SynthEvent.SetParameter(0, P.AmpSustain, 1f),
            SynthEvent.SetParameter(0, P.CutoffHz, 20000f), SynthEvent.SetParameter(0, P.FilterSustain, 0f),
            SynthEvent.NoteOn(0, 1, note, 1f),
        };

        /// <summary>The 48 kHz and 192 kHz renders of a subtractive note, mid signals, long enough to analyse from 0.1 s.</summary>
        public static (float[] r48, float[] r192) SubtractiveRenders(List<SynthEvent> events)
        {
            const int start = 4800;
            float[] r48 = OfflineRenderer.Render(events, start + Spectrum.AliasingFftSize);
            var scaled = new List<SynthEvent>();
            foreach (SynthEvent e in events)
            {
                SynthEvent s = e;
                s.time *= OversampledAliasing.Factor;
                scaled.Add(s);
            }
            float[] r192 = OfflineRenderer.Render(scaled, OversampledAliasing.ReferenceFrames(start + Spectrum.AliasingFftSize),
                256, 48000f * OversampledAliasing.Factor);
            return (r48, r192);
        }

        [Test, Category("P5M1")]
        public void TheDecimatorPassesTheBandAndStopsAbove()
        {
            // Each tone alone, measured as an RMS in time: an FFT's window sidelobes (about -92 dB for
            // the Blackman-Harris of Spectrum) would hide a stop band below them.
            static double Rms(float[] y)
            {
                double s = 0;
                foreach (float v in y) s += (double)v * v;
                return Math.Sqrt(s / y.Length);
            }
            double Through(double hz) => Rms(OversampledAliasing.Decimate(Make(4 * Sr, i => Math.Sin(2 * Math.PI * hz * i / (4.0 * Sr))), 1000, Sr / 2));
            double pass = 20 * Math.Log10(Through(15000) * Math.Sqrt(2));
            double stop = 20 * Math.Log10(Through(60000) * Math.Sqrt(2));
            double edge = 20 * Math.Log10(Through(20000) * Math.Sqrt(2));
            Debug.Log(FormattableString.Invariant($"P5M1 decimator: gain at 15 kHz {pass:F4} dB, at 20 kHz {edge:F2} dB, 60 kHz (folds to 12 kHz) {stop:F1} dB"));
            Assert.That(pass, Is.EqualTo(0).Within(0.01));
            Assert.That(stop, Is.LessThan(-120));
        }

        /// <summary>
        /// The new measure against phase 3's (plan M1: within 3 dB below 10 kHz on the subtractive
        /// saw at notes 60, 84 and 96).
        /// </summary>
        [Test, Category("P5M1")]
        public void OversampledMeasureAgreesWithTheHarmonicMeasureOnTheSaw([Values(60, 84, 96)] int note)
        {
            var (r48, r192) = SubtractiveRenders(SawEvents(note));
            OversampledAliasing.Result result = OversampledAliasing.Measure(r48, r192, 4800);
            float hz = SubtractiveSynthTests.MidiToHz(note);
            var (anywhere, below, worstHz) = Spectrum.Aliasing(new ReadOnlySpan<float>(r48, 4800, Spectrum.AliasingFftSize), hz, Sr);
            Debug.Log(FormattableString.Invariant($"P5M1 aliasing, saw {note}: oversampled {result}; harmonic measure below 10 kHz {below:F1} dB, anywhere {anywhere:F1} dB at {worstHz:F0} Hz"));
            Assert.That(result.below10kDb, Is.EqualTo(below).Within(3), "below 10 kHz, the two measures");
        }
    }
}
