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
