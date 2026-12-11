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

        public static unsafe float[] Render(PolyBlepShape shape, float hz, int frames, float pulseWidth = 0.5f)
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
        public void Frequency([Values(PolyBlepShape.Saw, PolyBlepShape.Pulse)] PolyBlepShape shape,
            [Values(55f, 440f, 7040f)] float hz)
        {
            double measured = SignalAnalysis.EstimateFrequency(Render(shape, hz, SampleRate), SampleRate);
            Assert.That(Math.Abs(measured - hz) / hz, Is.LessThan(0.0005), $"measured {measured:F4} Hz");
        }

        [Test]
        public void DcBelowLimit([Values(PolyBlepShape.Saw, PolyBlepShape.Pulse)] PolyBlepShape shape,
            [Values(55f, 440f, 7040f)] float hz)
        {
            Assert.That(Math.Abs(SignalAnalysis.Mean(Render(shape, hz, SampleRate))), Is.LessThan(1e-3));
        }

        [Test]
        public void PulseWidthHonoured([Values(0.1f, 0.25f, 0.5f, 0.75f)] float width)
        {
            // The mean of a pulse that is +1 for a fraction w of the period and -1 otherwise is 2w - 1;
            // the PolyBLEP corrections of the rising and falling edges cancel over a period.
            double mean = SignalAnalysis.Mean(Render(PolyBlepShape.Pulse, 440f, SampleRate, width));
            double measured = (mean + 1) / 2;
            Assert.That(Math.Abs(measured - width) / width, Is.LessThan(0.01), $"measured width {measured:F5}");
        }

        [Test]
        public void AliasingFigureRecorded()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (PolyBlepShape shape in new[] { PolyBlepShape.Saw, PolyBlepShape.Pulse })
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
