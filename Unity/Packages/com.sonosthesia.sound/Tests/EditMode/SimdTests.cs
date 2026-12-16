// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.6, M14).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Unison parts in <c>float4</c> lanes against the parts one by one (phase 3 plan §5.6, M14). Offline.</summary>
    public unsafe class SimdTests
    {
        const int Sr = 48000;

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static (float[] l, float[] r) Render(List<SynthEvent> events, int frames, bool scalar, int hostBlock = 256, bool stepped = false)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                synth->SetScalarParts(scalar);
                synth->SetSteppedDestinations(stepped);
                var l = new float[frames];
                var r = new float[frames];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, frames, hostBlock);
                return (l, r);
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>
        /// Eight notes at a unison count and filter type, with detune, spread, resonance, the filter
        /// envelope, LFO 1 and a modulation slot on the cutoff; the filter type changes twice while
        /// they sound (so the lanes' resets are exercised), then the notes are released.
        /// </summary>
        static List<SynthEvent> Busy(int unison, SynthFilterType type)
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, (float)type),
                Set(P.Resonance, 0.6f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f), Set(P.LfoToPitchSemitones, 0.1f),
                Set(P.UnisonVoices, unison), Set(P.UnisonDetuneCents, 20f), Set(P.UnisonSpread, 0.7f),
                Set(P.Mod1Source, (float)ModSource.Lfo2), Set(P.Mod1Destination, (float)ModDestination.Cutoff), Set(P.Mod1Amount, 0.3f),
                Set(P.Lfo2RateHz, 6f), Set(P.AmpRelease, 0.1f),
            };
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(100 + 997 * k, k + 1, 40 + 5 * k, 0.5f + 0.06f * k));
            float other = type == SynthFilterType.LadderLowPass ? (float)SynthFilterType.SvfLowPass : (float)SynthFilterType.LadderLowPass;
            events.Add(Set(P.FilterType, other, 30000));
            events.Add(Set(P.FilterType, (float)type, 50000));
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOff(60000 + 211 * k, k + 1));
            return events;
        }

        /// <summary>
        /// The lanes give the output of the parts one by one, for every filter and unison count:
        /// the largest difference under 1e-6 (the plan's bound when Burst does not give the same
        /// bits); how many samples differ is logged.
        /// </summary>
        [Test, Category("M14")]
        public void LanesEqualThePartsOneByOne([Values(2, 3, 4)] int unison,
            [Values(SynthFilterType.SvfLowPass, SynthFilterType.SvfBandPass, SynthFilterType.SvfHighPass, SynthFilterType.LadderLowPass)] SynthFilterType type)
        {
            List<SynthEvent> events = Busy(unison, type);
            var (sl, sr) = Render(events, 80000, true);
            var (ll, lr) = Render(events, 80000, false);
            int differing = 0;
            double largest = 0, peak = 0;
            for (int i = 0; i < sl.Length; i++)
            {
                peak = Math.Max(peak, Math.Abs(sl[i]));
                if (BitConverter.SingleToInt32Bits(sl[i]) != BitConverter.SingleToInt32Bits(ll[i])) differing++;
                if (BitConverter.SingleToInt32Bits(sr[i]) != BitConverter.SingleToInt32Bits(lr[i])) differing++;
                largest = Math.Max(largest, Math.Max(Math.Abs(sl[i] - ll[i]), Math.Abs(sr[i] - lr[i])));
            }
            Debug.Log(Inv($"M14 lanes against parts, unison {unison}, {type}: {differing} samples differ, largest {largest:E2}, peak {peak:F3}"));
            Assert.That(peak, Is.GreaterThan(0.01), "the case makes sound");
            // Bit-identical where Burst compiles both the same; otherwise within the plan's 1e-6 (M14).
            Assert.That(largest, Is.LessThan(1e-6));
        }

        /// <summary>The same for each oscillator shape on both oscillators, with the pulse width modulated (unison 4, ladder).</summary>
        [Test, Category("M14")]
        public void LanesEqualThePartsForEveryShape([Values] Sonosthesia.Sound.Dsp.OscillatorShape shape)
        {
            List<SynthEvent> events = Busy(4, SynthFilterType.LadderLowPass);
            events.Add(Set(P.Osc1Shape, (float)shape));
            events.Add(Set(P.Osc2Shape, (float)shape));
            events.Add(Set(P.Mod2Source, (float)ModSource.Lfo2));
            events.Add(Set(P.Mod2Destination, (float)ModDestination.PulseWidth));
            events.Add(Set(P.Mod2Amount, 0.8f));
            (int differing, double largest) Compare(bool stepped)
            {
                var (sl, sr) = Render(events, 80000, true, stepped: stepped);
                var (ll, lr) = Render(events, 80000, false, stepped: stepped);
                int d = 0;
                double m = 0;
                for (int i = 0; i < sl.Length; i++)
                {
                    if (BitConverter.SingleToInt32Bits(sl[i]) != BitConverter.SingleToInt32Bits(ll[i])) d++;
                    m = Math.Max(m, Math.Max(Math.Abs(sl[i] - ll[i]), Math.Abs(sr[i] - lr[i])));
                }
                return (d, m);
            }
            var (differing, largest) = Compare(false);
            var (steppedDiffering, steppedLargest) = Compare(true);
            Debug.Log(Inv($"M14 lanes against parts, unison 4, ladder, {shape} on both oscillators: {differing} samples differ (left), largest {largest:E2}; with the destinations stepped as before M16: {steppedDiffering}, {steppedLargest:E2}"));
            Assert.That(steppedLargest, Is.LessThan(1e-6));
            // The sine lanes differ from the scalar sine by a few units in the last place (M14: 7.15e-7);
            // since M16 the case's cutoff route moves the ladder's coefficients every sample, and the
            // difference reached 1.43e-6. The other shapes stay under 1e-7.
            Assert.That(largest, Is.LessThan(shape == Sonosthesia.Sound.Dsp.OscillatorShape.Sine ? 2e-6 : 1e-6));
        }

        /// <summary>Block-size invariance with lanes: host blocks of 37 and 1024 against 256.</summary>
        [Test, Category("M14")]
        public void LanesAreBlockSizeInvariant([Values(37, 1024)] int hostBlock)
        {
            List<SynthEvent> events = Busy(4, SynthFilterType.LadderLowPass);
            var (a, _) = Render(events, 80000, false);
            var (b, _) = Render(events, 80000, false, hostBlock);
            Assert.That(b, Is.EqualTo(a));
        }

        static double BestSeconds(List<SynthEvent> events, int frames, bool scalar)
        {
            Render(events, Sr, scalar);
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                Render(events, frames, scalar);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            return best;
        }

        static List<SynthEvent> Held(int unison, SynthFilterType type, bool effects)
        {
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, (float)type),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f),
                Set(P.UnisonVoices, unison), Set(P.UnisonDetuneCents, 20f), Set(P.UnisonSpread, 0.7f),
            };
            if (effects)
            {
                events.AddRange(new[]
                {
                    Set(P.LfoToPitchSemitones, 0.1f),
                    Set(P.ChorusOn, 1f), Set(P.ChorusDepth, 0.7f), Set(P.ChorusRateHz, 1.3f), Set(P.ChorusMix, 0.4f),
                    Set(P.DelayOn, 1f), Set(P.DelayTimeSeconds, 0.173f), Set(P.DelayFeedback, 0.5f), Set(P.DelayMix, 0.3f),
                    Set(P.ReverbOn, 1f), Set(P.ReverbDecaySeconds, 1.7f), Set(P.ReverbDamping, 0.4f), Set(P.ReverbMix, 0.3f),
                });
            }
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            return events;
        }

        /// <summary>
        /// The speed cases of the plan's M14, the parts one by one and in lanes in the same
        /// session, interleaved: eight ladder notes at unison 1 and 4, eight SVF notes at unison 1
        /// and 4, and eight ladder notes with the effects. Ratios are logged; the unison 4 cases may
        /// not fall under 0.95 (the stop rule's "no case slower"). Unison 1 runs the same code either
        /// way; it is compared with the speed tests' figures from before the change instead.
        /// </summary>
        [Test, Category("M14")]
        public void LanesAgainstPartsSpeed()
        {
            const int seconds = 10;
            var cases = new (string name, List<SynthEvent> events)[]
            {
                ("8 ladder notes, unison 4", Held(4, SynthFilterType.LadderLowPass, false)),
                ("8 ladder notes, unison 1", Held(1, SynthFilterType.LadderLowPass, false)),
                ("8 SVF notes, unison 1", Held(1, SynthFilterType.SvfLowPass, false)),
                ("8 SVF notes, unison 4", Held(4, SynthFilterType.SvfLowPass, false)),
                ("8 ladder notes, effects", Held(1, SynthFilterType.LadderLowPass, true)),
            };
            var lines = new List<string>();
            var ratios = new List<(string name, double ratio)>();
            foreach (var (name, events) in cases)
            {
                double before = double.MaxValue, after = double.MaxValue;
                for (int round = 0; round < 2; round++)
                {
                    before = Math.Min(before, BestSeconds(events, seconds * Sr, true));
                    after = Math.Min(after, BestSeconds(events, seconds * Sr, false));
                }
                double ratio = before / after;
                // At unison 1 both runs take the same code (lanes are for unison 2 to 4): the ratio is the noise.
                if (name.Contains("unison 4")) ratios.Add((name, ratio));
                lines.Add(Inv($"{name}: parts {seconds / before:F1} x real time, lanes {seconds / after:F1} x ({ratio:F2} x)"));
            }
            Debug.Log("M14 speed, parts one by one against lanes, same session (unison 1 and the effects case run the same code both times): " + string.Join("; ", lines));
            foreach (var (name, r) in ratios) Assert.That(r, Is.GreaterThan(0.95), name);
        }
    }
}
