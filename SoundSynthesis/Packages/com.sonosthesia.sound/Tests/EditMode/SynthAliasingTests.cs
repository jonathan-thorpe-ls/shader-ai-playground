// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>POC 1 offline measurements (plan M12).</summary>
    public class SynthAliasingTests
    {
        const int Sr = 48000;

        /// <summary>
        /// One voice, filter fully open (SVF low-pass at 20 kHz, Q 0.707), saw then pulse, at MIDI
        /// notes 36 to 108. Strongest component not within the guard of a harmonic, relative to the
        /// fundamental, anywhere and below 10 kHz (Spectrum.Aliasing, 65 536-point Blackman-Harris).
        /// </summary>
        [Test]
        public void AliasingOfTheSynthesizerVoice()
        {
            var lines = new List<string>();
            foreach (float shape in new[] { 0f, 1f })
            {
                foreach (int note in new[] { 36, 48, 60, 72, 84, 96, 108 })
                {
                    var events = new List<SynthEvent>
                    {
                        SynthEvent.SetParameter(0, P.Osc1Shape, shape), SynthEvent.SetParameter(0, P.MasterGainDb, 0f),
                        SynthEvent.SetParameter(0, P.AmpAttack, 0f), SynthEvent.SetParameter(0, P.AmpSustain, 1f),
                        SynthEvent.SetParameter(0, P.CutoffHz, 20000f), SynthEvent.SetParameter(0, P.FilterSustain, 0f),
                        SynthEvent.NoteOn(0, 1, note, 1f),
                    };
                    float[] s = OfflineRenderer.Render(events, 4800 + Spectrum.AliasingFftSize);
                    float hz = SubtractiveSynthTests.MidiToHz(note);
                    var (anywhere, below, worstHz) = Spectrum.Aliasing(new System.ReadOnlySpan<float>(s, 4800, Spectrum.AliasingFftSize), hz, Sr);
                    string belowText = hz * 2 >= 10000 ? "n/a (no partial below 10 kHz but the fundamental)" : $"{below:F1} dB";
                    lines.Add($"{(shape == 0f ? "saw" : "pulse")} {note} ({hz:F1} Hz): anywhere {anywhere:F1} dB at {worstHz:F0} Hz, below 10 kHz {belowText}");
                    Assert.That(double.IsNaN(anywhere), Is.False);
                }
            }
            Debug.Log("M12 aliasing: " + string.Join("; ", lines));
        }
    }
}
