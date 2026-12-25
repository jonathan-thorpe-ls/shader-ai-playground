// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using UnityEngine;

namespace Sonosthesia.Sound.Tests
{
    public class PolyBlepOscillatorTests
    {
        const int SampleRate = 48000;

        public static unsafe float[] Render(OscillatorShape shape, float hz, int frames, float pulseWidth = 0.5f)
        {
            var osc = new PolyBlepOscillator();
            osc.Init(SampleRate);
            osc.shape = shape;
            osc.SetFrequency(hz);
            osc.SetPulseWidth(pulseWidth);
            var output = new float[frames];
            fixed (float* p = output) osc.Process(p, frames);
            return output;
        }

        public static float MidiToHz(float note) => 440f * Mathf.Pow(2f, (note - 69f) / 12f);

        [Test]
        public void Frequency([Values] OscillatorShape shape, [Values(55f, 440f, 7040f)] float hz)
        {
            double measured = SignalAnalysis.EstimateFrequency(Render(shape, hz, SampleRate), SampleRate);
            Assert.That(Math.Abs(measured - hz) / hz, Is.LessThan(0.0005), $"measured {measured:F4} Hz");
        }

        [Test]
        public void DcBelowLimit([Values] OscillatorShape shape, [Values(55f, 440f, 7040f)] float hz)
        {
            Assert.That(Math.Abs(SignalAnalysis.Mean(Render(shape, hz, SampleRate))), Is.LessThan(1e-3));
        }

        /// <summary>
        /// Peak of the triangle within 1 % of 1. Checked at 55 and 110 Hz: the PolyBLAMP correction
        /// lowers the sample at a corner by 8 dt / 6, which passes 1 % above about 360 Hz, and a
        /// band-limited triangle's peak itself falls as harmonics are cut (to about 0.72 at
        /// 7040 Hz). Higher frequencies are logged.
        /// </summary>
        [Test]
        public void TrianglePeakAmplitude()
        {
            foreach (float hz in new[] { 55f, 110f })
            {
                float peak = SignalAnalysis.Peak(Render(OscillatorShape.Triangle, hz, SampleRate));
                Assert.That(Math.Abs(peak - 1f), Is.LessThan(0.01), $"{hz} Hz peak {peak:F5}");
            }
            var lines = new System.Collections.Generic.List<string>();
            foreach (float hz in new[] { 55f, 110f, 440f, 1760f, 7040f })
                lines.Add($"{hz} Hz {SignalAnalysis.Peak(Render(OscillatorShape.Triangle, hz, SampleRate)):F4}");
            Debug.Log("M8 triangle peak: " + string.Join(", ", lines));
        }

        [Test]
        public void PulseWidthHonoured([Values(0.1f, 0.25f, 0.5f, 0.75f)] float width)
        {
            // The mean of a pulse that is +1 for a fraction w of the period and -1 otherwise is 2w - 1;
            // the PolyBLEP corrections of the rising and falling edges cancel over a period.
            double mean = SignalAnalysis.Mean(Render(OscillatorShape.Pulse, 440f, SampleRate, width));
            double measured = (mean + 1) / 2;
            Assert.That(Math.Abs(measured - width) / width, Is.LessThan(0.01), $"measured width {measured:F5}");
        }

        /// <summary>A saw corrected by one residual function: the two-sample or the four-sample PolyBLEP.</summary>
        static float[] RenderSaw(float hz, int frames, bool fourPoint)
        {
            var phasor = new Phasor();
            phasor.Init(SampleRate);
            phasor.SetFrequency(hz);
            var output = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                float dt = phasor.increment;
                float t = phasor.Next();
                output[i] = 2f * t - 1f - (fourPoint ? PolyBlepOscillator.PolyBlep4(t, dt) : PolyBlepOscillator.PolyBlep(t, dt));
            }
            return output;
        }

        /// <summary>Level of the harmonic nearest a frequency against the ideal saw's (1/n of the fundamental), in dB.</summary>
        static (int harmonic, double lossDb) HarmonicLoss(double[] magnitude, double fundamental, double nearHz)
        {
            double binHz = (double)SampleRate / Spectrum.AliasingFftSize;
            double Peak(double hz)
            {
                int c = (int)Math.Round(hz / binHz);
                double m = 0;
                for (int b = c - 4; b <= c + 4; b++) m = Math.Max(m, magnitude[b]);
                return m;
            }
            int n = (int)Math.Round(nearHz / fundamental);
            return (n, 20 * Math.Log10(Peak(n * fundamental) / Peak(fundamental) * n));
        }

        /// <summary>The triangle's aliasing (phase 7, M6): under -80 dB below 10 kHz up to note 108, where the two-sample correction reached -79.</summary>
        [Test]
        public void TheTriangleMeetsTheAliasingTarget()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (float note in new[] { 48f, 60f, 72f, 84f, 96f, 108f })
            {
                float hz = MidiToHz(note);
                var (anywhere, below, _) = Spectrum.Aliasing(Render(OscillatorShape.Triangle, hz, Spectrum.AliasingFftSize), hz, SampleRate);
                lines.Add(FormattableString.Invariant($"note {note}: {below:F1} dB below 10 kHz, {anywhere:F1} anywhere"));
                Assert.That(below, Is.LessThan(-80), "note " + note);
            }
            Debug.Log("P7M6 triangle: " + string.Join("; ", lines));
        }

        /// <summary>
        /// The four-sample PolyBLEP against the two-sample one (phase 3, M13): aliasing below
        /// 10 kHz under -60 dB up to note 84 (the phase 1 target), and the cost in the top
        /// octave: the level of the harmonics near 5, 10, 15 and 20 kHz of a 261.6 Hz saw against
        /// the ideal saw's.
        /// </summary>
        [Test] // M13
        public void FourPointBlepMeetsTheAliasingTarget()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (bool four in new[] { false, true })
            {
                foreach (int note in new[] { 60, 72, 84, 96 })
                {
                    float hz = MidiToHz(note);
                    var (anywhere, below, _) = Spectrum.Aliasing(RenderSaw(hz, Spectrum.AliasingFftSize, four), hz, SampleRate);
                    lines.Add(FormattableString.Invariant($"{(four ? "4-point" : "2-point")} saw {note}: anywhere {anywhere:F1} dB, below 10 kHz {below:F1} dB"));
                    if (four && note <= 84) Assert.That(below, Is.LessThan(-60.0), $"note {note}");
                }
                double f0 = MidiToHz(60);
                double[] magnitude = Spectrum.Magnitudes(RenderSaw((float)f0, Spectrum.AliasingFftSize, four), Spectrum.AliasingFftSize);
                foreach (double near in new[] { 5000.0, 10000.0, 15000.0, 20000.0 })
                {
                    var (h, loss) = HarmonicLoss(magnitude, f0, near);
                    lines.Add(FormattableString.Invariant($"{(four ? "4-point" : "2-point")} harmonic {h} ({h * f0:F0} Hz): {loss:F2} dB"));
                    if (four && near <= 10000.0) Assert.That(loss, Is.GreaterThan(-6.0), $"harmonic {h}");
                }
            }
            Debug.Log("M13 PolyBLEP, two-sample against four-sample: " + string.Join("; ", lines));
        }

        [Test]
        public void AliasingFigureRecorded()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (OscillatorShape shape in new[] { OscillatorShape.Saw, OscillatorShape.Pulse })
            {
                foreach (int note in new[] { 60, 84, 96 })
                {
                    float hz = MidiToHz(note);
                    float[] signal = Render(shape, hz, Spectrum.AliasingFftSize);
                    var (anywhere, below, worstHz) = Spectrum.Aliasing(signal, hz, SampleRate);
                    lines.Add($"{shape} note {note} ({hz:F1} Hz): anywhere {anywhere:F1} dB (at {worstHz:F0} Hz), below 10 kHz {below:F1} dB");
                    Assert.That(double.IsNaN(anywhere), Is.False);
                }
            }
            Debug.Log("M5 PolyBLEP aliasing (strongest non-harmonic component relative to the fundamental): " + string.Join("; ", lines));
        }
    }
}
