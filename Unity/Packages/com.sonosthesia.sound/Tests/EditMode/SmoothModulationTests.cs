// SPDX-License-Identifier: MIT
// Origin: written for this project (Sound phase 3 plan §5.7, M16): the scale source of each
// modulation slot, and the destinations that ramp across the control block.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>A second source per slot, and smooth destinations (phase 3, M16). Offline, through the Burst-compiled renderer.</summary>
    // M16
    public unsafe class SmoothModulationTests
    {
        const int Sr = 48000;
        /// <summary>Notes start here, once parameters set at frame 0 have finished their glide from the defaults.</summary>
        const long Start = 4800;

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>A sine at full gain, open filter, instant attack and release, sustain 1; then the overrides (as <see cref="ModulationTests"/>).</summary>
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

        static List<SynthEvent> Slot(List<SynthEvent> events, int slot, ModSource source, ModDestination destination, float amount,
            ModSource scale = ModSource.None)
        {
            events.Add(Set(SubtractiveParameters.SlotSource(slot), (float)source));
            events.Add(Set(SubtractiveParameters.SlotDestination(slot), (float)destination));
            events.Add(Set(SubtractiveParameters.SlotAmount(slot), amount));
            if (scale != ModSource.None) events.Add(Set(SubtractiveParameters.SlotScale(slot), (float)scale));
            return events;
        }

        static float[] NoteLeft(List<SynthEvent> events, double seconds = 1.0)
        {
            events.Add(SynthEvent.NoteOn(Start, 1, 69f, 1f));
            return OfflineRenderer.RenderStereo(events, (int)(seconds * Sr)).left;
        }

        static double MeasuredPitch(float[] s) =>
            69.0 + 12.0 * Math.Log(SignalAnalysis.EstimateFrequency(new ReadOnlySpan<float>(s, (int)(0.3 * Sr), Sr / 2), Sr) / 440.0, 2.0);

        static (float[] l, float[] r) Render(List<SynthEvent> events, int frames, bool stepped, int hostBlock = 256)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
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

        // ---------------------------------------------------------------- the scale source

        /// <summary>
        /// Velocity to pitch, two semitones, scaled by Macro 2: by 1 with no scale source, by the
        /// macro's value with it (0.5 gives one semitone, 0 none).
        /// </summary>
        static void AssertScale(int slot)
        {
            double Shift(ModSource scale, float macro) =>
                MeasuredPitch(NoteLeft(Slot(Plain((P.Macro2, macro)), slot, ModSource.Velocity, ModDestination.Pitch, 2f / 24f, scale))) - 69;
            double none = Shift(ModSource.None, 0.5f), half = Shift(ModSource.Macro2, 0.5f), zero = Shift(ModSource.Macro2, 0f);
            Debug.Log($"M16 slot {slot + 1} scale: none {none:F3} st, Macro 2 at 0.5 {half:F3} st, at 0 {zero:F3} st");
            Assert.That(none, Is.EqualTo(2).Within(0.01), "None scales by 1");
            Assert.That(half, Is.EqualTo(1).Within(0.01), "scaled by 0.5");
            Assert.That(zero, Is.EqualTo(0).Within(0.01), "scaled by 0");
            Assert.That(SubtractiveParameters.SlotOf(SubtractiveParameters.SlotScale(slot)), Is.EqualTo(slot));
            Assert.That(SubtractiveParameters.Info(SubtractiveParameters.SlotScale(slot)).choices,
                Has.Length.EqualTo(Enum.GetValues(typeof(ModSource)).Length));
        }

        [Test] public void Mod1ScaleMultipliesTheRoute() => AssertScale(0);
        [Test] public void Mod2ScaleMultipliesTheRoute() => AssertScale(1);
        [Test] public void Mod3ScaleMultipliesTheRoute() => AssertScale(2);
        [Test] public void Mod4ScaleMultipliesTheRoute() => AssertScale(3);
        [Test] public void Mod5ScaleMultipliesTheRoute() => AssertScale(4);
        [Test] public void Mod6ScaleMultipliesTheRoute() => AssertScale(5);
        [Test] public void Mod7ScaleMultipliesTheRoute() => AssertScale(6);
        [Test] public void Mod8ScaleMultipliesTheRoute() => AssertScale(7);

        [Test]
        public void ScaleParametersAreAppendedAfterTheUnisonParameters()
        {
            for (int k = 0; k < SubtractiveParameters.ModSlots; k++)
            {
                string n = (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.That(SubtractiveParameters.SlotScale(k).ToString(), Is.EqualTo("Mod" + n + "Scale"));
                Assert.That((int)SubtractiveParameters.SlotScale(k), Is.EqualTo((int)P.UnisonSpread + 1 + k));
                Assert.That(SubtractiveParameters.Spec(SubtractiveParameters.SlotScale(k)).defaultValue, Is.EqualTo((float)ModSource.None));
            }
            Assert.That(SubtractiveParameters.Count, Is.EqualTo((int)P.Mod8Scale + 1));
        }

        [Test]
        public void ModWheelScalesVibrato([Values(0f, 0.5f, 1f)] float wheel)
        {
            // LFO 1 at 2 Hz on pitch, ±1 semitone at full wheel; the wheel scales it (phase 1's wheel vibrato).
            var events = Slot(Plain((P.LfoRateHz, 2f), (P.ModWheel, wheel)), 0, ModSource.Lfo1, ModDestination.Pitch, 1f / 24f, ModSource.ModWheel);
            var f = EffectTests.CycleFrequencies(NoteLeft(events, 2.2), 0.2, 2.2);
            double peakToPeak = 12 * Math.Log(f.Max(x => x.hz) / f.Min(x => x.hz), 2);
            Debug.Log($"M16 wheel vibrato at wheel {wheel:F1}: {peakToPeak:F3} semitones peak to peak (expected {2 * wheel:F1})");
            Assert.That(peakToPeak, Is.EqualTo(2.0 * wheel).Within(0.05));
        }

        // ---------------------------------------------------------------- smooth destinations

        /// <summary>
        /// LFO 2 at 50 Hz moves the pitch ±1 semitone: the largest change of oscillator 1's phase
        /// increment from one frame to the next, with the pitch stepped at each 32-frame block and
        /// with it ramped.
        /// </summary>
        [Test]
        public void FastLfoOnPitchHasNoStepAtTheControlBlocks([Values(1, 3)] int unison)
        {
            double LargestChange(bool stepped)
            {
                SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
                try
                {
                    synth->SetSteppedDestinations(stepped);
                    var events = Slot(Plain((P.Lfo2RateHz, 50f), (P.UnisonVoices, unison)), 0, ModSource.Lfo2, ModDestination.Pitch, 1f / 24f);
                    events.Add(SynthEvent.NoteOn(Start, 1, 69f, 1f));
                    var l = new float[Sr];
                    var r = new float[Sr];
                    var none = new List<SynthEvent>();
                    double largest = 0;
                    fixed (float* pl = l)
                    fixed (float* pr = r)
                    {
                        OfflineRenderer.RenderStereo(synth, events, pl, pr, (int)Start + 960, 256);
                        Assert.That(synth->Voice(0).Unison, Is.EqualTo(unison));
                        float previous = synth->Voice(0).Increment1(0);
                        for (int i = 0; i < 4800; i++)
                        {
                            OfflineRenderer.RenderStereo(synth, none, pl, pr, 1, 1);
                            float increment = synth->Voice(0).Increment1(0);
                            largest = Math.Max(largest, Math.Abs(increment - previous));
                            previous = increment;
                        }
                    }
                    return largest;
                }
                finally { SubtractiveSynth.Destroy(synth); }
            }
            double steppedChange = LargestChange(true), smoothChange = LargestChange(false);
            Debug.Log($"M16 LFO 2 at 50 Hz on pitch, unison {unison}: largest frame-to-frame change of the phase increment " +
                      $"stepped {steppedChange:E3}, ramped {smoothChange:E3} ({steppedChange / smoothChange:F1} x smaller)");
            Assert.That(steppedChange, Is.GreaterThan(0));
            Assert.That(smoothChange, Is.LessThan(steppedChange / 16), "no step: the change is spread over the block");
        }

        /// <summary>Only routes to pitch, oscillator 2's pitch, pulse width and cutoff ramp; any other route renders as before.</summary>
        [Test]
        public void RampsEngageOnlyOnTheirDestinations([Values] ModDestination destination)
        {
            if (destination == ModDestination.None) return;
            var events = Slot(Plain((P.Lfo2RateHz, 50f), (P.Osc1Shape, 1f), (P.Osc2Level, 0.3f), (P.CutoffHz, 2000f), (P.FilterType, 3f)),
                0, ModSource.Lfo2, destination, 0.2f);
            events.Add(SynthEvent.NoteOn(Start, 1, 57f, 1f));
            var (stepped, _) = Render(events, Sr / 2, true);
            var (smooth, _) = Render(events, Sr / 2, false);
            bool ramps = destination == ModDestination.Pitch || destination == ModDestination.Osc2Pitch ||
                         destination == ModDestination.PulseWidth || destination == ModDestination.Cutoff;
            int first = FirstBitDifference(stepped, smooth);
            Debug.Log($"M16 route to {destination}: first difference between stepped and ramped at frame {first}");
            if (ramps) Assert.That(first, Is.Not.EqualTo(-1), "the ramp changes the sound");
            else Assert.That(first, Is.EqualTo(-1), "no ramp: identical");
        }

        static List<SynthEvent> ScaledSequence(int unison)
        {
            List<SynthEvent> e = SubtractiveSynthTests.Sequence();
            e.Add(Set(P.UnisonVoices, unison));
            Slot(e, 0, ModSource.NoteX, ModDestination.Pitch, 0.1f, ModSource.ModWheel);
            Slot(e, 1, ModSource.Lfo2, ModDestination.Cutoff, 0.3f, ModSource.NoteY);
            Slot(e, 2, ModSource.Lfo1, ModDestination.PulseWidth, 0.4f, ModSource.Velocity);
            Slot(e, 3, ModSource.Lfo2, ModDestination.Osc2Pitch, 0.05f);
            e.Add(Set(P.ModWheel, 0.7f, 30011));
            e.Add(Set(P.Lfo2RateHz, 23.3f, 777));
            e.Add(Set(P.LfoRateHz, 9.1f, 999));
            for (int k = 0; k < 40; k++)
            {
                long t = 1000 + 5003L * k;
                for (int id = 1; id <= 12; id++)
                {
                    e.Add(SynthEvent.Expression(t + id, id, NoteExpression.X, (float)Math.Sin(0.3 * k + id)));
                    e.Add(SynthEvent.Expression(t + 2 * id, id, NoteExpression.Y, (float)Math.Cos(0.2 * k * id)));
                }
            }
            return e;
        }

        [Test]
        public void ScaledAndRampedRoutesDoNotDependOnHostBlockSize([Values(1, 3)] int unison)
        {
            var (refL, refR) = OfflineRenderer.RenderStereo(ScaledSequence(unison), 5 * Sr, 256);
            var (steppedL, _) = Render(ScaledSequence(unison), 5 * Sr, true);
            Assert.That(FirstBitDifference(refL, steppedL), Is.Not.EqualTo(-1), "the ramps change the sound");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                var (l, r) = OfflineRenderer.RenderStereo(ScaledSequence(unison), 5 * Sr, block);
                Assert.That(FirstBitDifference(refL, l), Is.EqualTo(-1), $"host block {block}: left");
                Assert.That(FirstBitDifference(refR, r), Is.EqualTo(-1), $"host block {block}: right");
            }
        }

        // ---------------------------------------------------------------- cost

        /// <summary>
        /// Eight ladder notes at unison 1 with one route on <paramref name="destination"/> from LFO 2,
        /// stepped against ramped, the best of interleaved rounds. The plan of phase 3 kept the cutoff
        /// ramp because it costs under 10 %: that is the explicit measurement, for an idle machine
        /// (phase 7, M3). A normal run only guards against a ramp that became much dearer.
        /// </summary>
        static double MeasureRampCost(ModDestination destination, int rounds)
        {
            const int seconds = 5;
            var events = new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.FilterType, 3f), Set(P.Resonance, 0.5f), Set(P.Lfo2RateHz, 7f),
            };
            Slot(events, 0, ModSource.Lfo2, destination, 0.1f);
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            double Time(bool stepped)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Render(events, seconds * Sr, stepped);
                return watch.Elapsed.TotalSeconds;
            }
            Time(true);
            Time(false);
            double steppedBest = double.MaxValue, smoothBest = double.MaxValue;
            for (int run = 0; run < rounds; run++)
            {
                steppedBest = Math.Min(steppedBest, Time(true));
                smoothBest = Math.Min(smoothBest, Time(false));
            }
            double cost = smoothBest / steppedBest - 1;
            Debug.Log(SoundChecks.Inv($"M16 ramp cost, 8 ladder notes at unison 1, LFO 2 on {destination}: stepped {seconds / steppedBest:F1} x real time, ") +
                      SoundChecks.Inv($"ramped {seconds / smoothBest:F1} x, cost {100 * cost:F1} %"));
            return cost;
        }

        [Test]
        public void ARampDoesNotBecomeMuchDearer([Values(ModDestination.Cutoff, ModDestination.Pitch)] ModDestination destination) =>
            Assert.That(MeasureRampCost(destination, 6), Is.LessThan(0.25));

        [Test, Explicit, Category("SoundPerformance")]
        public void RampCost([Values(ModDestination.Cutoff, ModDestination.Pitch)] ModDestination destination)
        {
            double cost = MeasureRampCost(destination, 12);
            if (destination == ModDestination.Cutoff) Assert.That(cost, Is.LessThan(0.10), "the plan's rule for keeping the cutoff ramp");
        }
    }
}
