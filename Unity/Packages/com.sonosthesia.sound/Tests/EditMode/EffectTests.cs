// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Effects in the synth (phase 2 plan M10, M11). Offline, through the Burst-compiled renderer.</summary>
    [NoAutoStaticsCleanup]
    public unsafe class EffectTests
    {
        const int Sr = 48000;

        static SynthEvent Set(P p, float v, long time = 0) => SynthEvent.SetParameter(time, p, v);

        /// <summary>A sine at full gain, open filter, instant attack and release, sustain 1.</summary>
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

        static (float[] l, float[] r) Note(List<SynthEvent> events, float pitch, double seconds, double offAt = -1, int hostBlock = 256)
        {
            events.Add(SynthEvent.NoteOn(0, 1, pitch, 1f));
            if (offAt >= 0) events.Add(SynthEvent.NoteOff((long)(offAt * Sr), 1));
            return OfflineRenderer.RenderStereo(events, (int)(seconds * Sr), hostBlock);
        }

        static ReadOnlySpan<float> Window(float[] s, double from, double to) =>
            new ReadOnlySpan<float>(s, (int)(from * Sr), (int)((to - from) * Sr));

        static double Rms(float[] s, double from, double to) => SignalAnalysis.Rms(Window(s, from, to));

        static double DiffRms(float[] a, float[] b, double from, double to)
        {
            double sum = 0;
            int i0 = (int)(from * Sr), i1 = (int)(to * Sr);
            for (int i = i0; i < i1; i++) sum += (a[i] - b[i]) * (double)(a[i] - b[i]);
            return Math.Sqrt(sum / (i1 - i0));
        }

        /// <summary>Frequency of each cycle (between rising zero crossings) and its time, in a window.</summary>
        internal static List<(double t, double hz)> CycleFrequencies(float[] s, double from, double to)
        {
            var result = new List<(double, double)>();
            double previous = -1;
            for (int i = (int)(from * Sr) + 1; i < (int)(to * Sr); i++)
            {
                if (s[i - 1] < 0f && s[i] >= 0f)
                {
                    double t = i - 1 + s[i - 1] / (double)(s[i - 1] - s[i]);
                    if (previous >= 0) result.Add((t / Sr, Sr / (t - previous)));
                    previous = t;
                }
            }
            return result;
        }

        /// <summary>Half the swing of the per-cycle frequency, relative to its mean.</summary>
        internal static double FrequencySwing(List<(double t, double hz)> f)
        {
            double lo = f.Min(x => x.hz), hi = f.Max(x => x.hz), mean = f.Average(x => x.hz);
            return (hi - lo) / 2 / mean;
        }

        /// <summary>Rate of the frequency's modulation: rising crossings of its mean, first to last.</summary>
        internal static double ModulationRate(List<(double t, double hz)> f)
        {
            double mean = f.Average(x => x.hz);
            var crossings = new List<double>();
            for (int k = 1; k < f.Count; k++)
                if (f[k - 1].hz < mean && f[k].hz >= mean) crossings.Add(f[k].t);
            return crossings.Count < 2 ? double.NaN : (crossings.Count - 1) / (crossings[crossings.Count - 1] - crossings[0]);
        }

        static double MaxStep(float[] s, double from, double to)
        {
            double m = 0;
            for (int i = (int)(from * Sr) + 1; i < (int)(to * Sr); i++) m = Math.Max(m, Math.Abs(s[i] - s[i - 1]));
            return m;
        }

        static (P on, P mix)[] Effects =
        {
            (P.ChorusOn, P.ChorusMix), (P.DelayOn, P.DelayMix), (P.ReverbOn, P.ReverbMix),
        };

        static List<SynthEvent> AllOn(List<SynthEvent> events)
        {
            events.AddRange(new[]
            {
                Set(P.ChorusOn, 1f), Set(P.ChorusDepth, 0.7f), Set(P.ChorusRateHz, 1.3f), Set(P.ChorusMix, 0.4f),
                Set(P.DelayOn, 1f), Set(P.DelayTimeSeconds, 0.173f), Set(P.DelayFeedback, 0.5f), Set(P.DelayMix, 0.3f),
                Set(P.ReverbOn, 1f), Set(P.ReverbDecaySeconds, 1.7f), Set(P.ReverbDamping, 0.4f), Set(P.ReverbMix, 0.3f),
            });
            return events;
        }

        // ---------------------------------------------------------------- neutral settings, timing

        [Test]
        public void EachEffectAtMixZeroLeavesTheSignalBitIdentical()
        {
            var (refL, refR) = OfflineRenderer.RenderStereo(SubtractiveSynthTests.Sequence(), 3 * Sr);
            foreach (var (on, mix) in Effects)
            {
                // The mix is set at frame 0 and glides from its default to 0 in 10 ms; the effect
                // is switched on after that, while the sequence plays.
                List<SynthEvent> events = SubtractiveSynthTests.Sequence();
                events.Add(Set(mix, 0f));
                events.Add(Set(on, 1f, Sr / 10));
                var (l, r) = OfflineRenderer.RenderStereo(events, 3 * Sr);
                Assert.That(FirstBitDifference(refL, l), Is.EqualTo(-1), $"{on} at mix 0: left differs");
                Assert.That(FirstBitDifference(refR, r), Is.EqualTo(-1), $"{on} at mix 0: right differs");
            }
        }

        [Test]
        public void RenderingWithEffectsOnDoesNotDependOnHostBlockSize()
        {
            List<SynthEvent> Events()
            {
                List<SynthEvent> e = AllOn(SubtractiveSynthTests.Sequence());
                e.Add(Set(P.ChorusOn, 0f, 60001));     // switched off and on again while notes sound
                e.Add(Set(P.ChorusOn, 1f, 91234));
                e.Add(Set(P.DelayTimeSeconds, 0.31f, 70000));
                e.Add(Set(P.ReverbOn, 0f, 150123));
                return e;
            }
            var (refL, refR) = OfflineRenderer.RenderStereo(Events(), 5 * Sr, 256);
            Assert.That(SignalAnalysis.Rms(refL), Is.GreaterThan(0.01));
            Assert.That(FirstBitDifference(refL, refR), Is.Not.EqualTo(-1), "the effects give two different channels");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                var (l, r) = OfflineRenderer.RenderStereo(Events(), 5 * Sr, block);
                Assert.That(FirstBitDifference(refL, l), Is.EqualTo(-1), $"host block {block}: left");
                Assert.That(FirstBitDifference(refR, r), Is.EqualTo(-1), $"host block {block}: right");
            }
        }

        [Test]
        public void SwitchingAnEffectOffWhileSoundingGivesNoStep()
        {
            foreach (var (on, mix) in Effects)
            {
                const double offAt = 1.0;
                List<SynthEvent> events = Plain((on, 1f), (mix, 0.5f), (P.DelayFeedback, 0.5f), (P.DelayTimeSeconds, 0.123f));
                events.Add(Set(on, 0f, (long)(offAt * Sr)));
                var (l, r) = Note(events, 69, 1.5);
                foreach (var (name, s) in new[] { ("left", l), ("right", r) })
                {
                    double before = MaxStep(s, offAt - 0.3, offAt);
                    double during = MaxStep(s, offAt, offAt + 0.03);
                    double after = MaxStep(s, offAt + 0.03, offAt + 0.3);
                    Debug.Log($"M11 {on} off at 1 s, {name}: largest step before {before:F5}, during the fade {during:F5}, after {after:F5}");
                    Assert.That(during, Is.LessThanOrEqualTo(1.05 * Math.Max(before, after)), $"{on}, {name}");
                }
            }
        }

        [Test]
        public void AnEffectSwitchedOffIsSkippedAfterItsFade()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var left = new float[Sr];
                var right = new float[Sr];
                var events = Plain((P.ReverbOn, 1f), (P.ChorusOn, 1f), (P.DelayOn, 1f));
                events.Add(SynthEvent.NoteOn(0, 1, 60, 1f));
                fixed (float* l = left)
                fixed (float* r = right)
                {
                    OfflineRenderer.RenderStereo(synth, events, l, r, Sr / 4, 256);
                    Assert.That(synth->EffectActive(0) && synth->EffectActive(1) && synth->EffectActive(2), Is.True);
                    long t = synth->Frame;
                    var off = new List<SynthEvent> { Set(P.ReverbOn, 0f, t), Set(P.ChorusOn, 0f, t), Set(P.DelayOn, 0f, t) };
                    OfflineRenderer.RenderStereo(synth, off, l, r, (int)(0.019 * Sr), 256);
                    Assert.That(synth->EffectActive(2), Is.True, "still fading 19 ms after the switch");
                    OfflineRenderer.RenderStereo(synth, new List<SynthEvent>(), l, r, (int)(0.003 * Sr) + SubtractiveSynth.ControlBlockFrames, 256);
                    Assert.That(synth->EffectActive(0) || synth->EffectActive(1) || synth->EffectActive(2), Is.False, "skipped after the fade");
                }
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        // ---------------------------------------------------------------- each parameter moves its measurable

        static List<(double t, double hz)> ChorusCycles(float depth, float rate)
        {
            var (l, _) = Note(Plain((P.ChorusOn, 1f), (P.ChorusMix, 1f), (P.ChorusDepth, depth), (P.ChorusRateHz, rate)), 81, 4.2);
            return CycleFrequencies(l, 0.2, 4.2);
        }

        [Test]
        public void ChorusOnSweepsThePitchOfTheSignal()
        {
            var (off, _) = Note(Plain(), 81, 2);
            double swingOff = FrequencySwing(CycleFrequencies(off, 0.2, 2));
            double swingOn = FrequencySwing(ChorusCycles(1f, 2f));
            // Delay swept by ±5 ms at 2 Hz: frequency swing 2 pi 2 0.005 = 6.3 %.
            Assert.That(swingOff, Is.LessThan(0.001));
            Assert.That(swingOn, Is.EqualTo(2 * Math.PI * 2 * 0.005).Within(0.006), $"swing {swingOn:P2}");
        }

        [Test]
        public void ChorusRateHzSetsTheSweepRate([Values(1f, 3f)] float rate)
        {
            double measured = ModulationRate(ChorusCycles(1f, rate));
            Assert.That(measured, Is.EqualTo(rate).Within(0.03 * rate), $"{measured:F3} Hz");
        }

        [Test]
        public void ChorusDepthSetsTheSweepDepth()
        {
            double ratio = FrequencySwing(ChorusCycles(1f, 2f)) / FrequencySwing(ChorusCycles(0.25f, 2f));
            Assert.That(ratio, Is.EqualTo(4).Within(0.3), $"ratio {ratio:F3}");
        }

        static void AssertMixIsLinear(P on, P mix, params (P, float)[] more)
        {
            var (dry, _) = Note(Plain(more), 69, 1.5, 0.8);
            double Distance(float m)
            {
                var all = new List<(P, float)>(more) { (on, 1f), (mix, m) };
                var (wet, _) = Note(Plain(all.ToArray()), 69, 1.5, 0.8);
                return DiffRms(wet, dry, 0.3, 1.5);
            }
            double quarter = Distance(0.25f), half = Distance(0.5f);
            Assert.That(quarter, Is.GreaterThan(1e-3), "the wet part differs from the dry signal");
            Assert.That(half / quarter, Is.EqualTo(2).Within(0.01), $"{mix}: distance from dry at 0.5 over 0.25");
        }

        [Test]
        public void ChorusMixScalesTheWetPart() => AssertMixIsLinear(P.ChorusOn, P.ChorusMix);

        [Test]
        public void DelayMixScalesTheWetPart() => AssertMixIsLinear(P.DelayOn, P.DelayMix, (P.DelayTimeSeconds, 0.2f));

        [Test]
        public void ReverbMixScalesTheWetPart() => AssertMixIsLinear(P.ReverbOn, P.ReverbMix);

        [Test]
        public void DelayOnAddsAnEcho()
        {
            var (off, _) = Note(Plain(), 69, 0.6, 0.1);
            var (on, _) = Note(Plain((P.DelayOn, 1f), (P.DelayMix, 0.5f), (P.DelayFeedback, 0f), (P.DelayTimeSeconds, 0.3f)), 69, 0.6, 0.1);
            Assert.That(Rms(off, 0.32, 0.38), Is.LessThan(1e-6));
            Assert.That(Rms(on, 0.32, 0.38), Is.GreaterThan(0.1));
        }

        [Test]
        public void DelayTimeSecondsSetsTheEchoTime([Values(0.25f, 0.8f)] float time)
        {
            // The note starts at 0.1 s, once the mix has moved from its default to 1 (parameters
            // set at frame 0 glide from their defaults over their smoothing time).
            const double start = 0.1;
            List<SynthEvent> events = Plain((P.DelayOn, 1f), (P.DelayMix, 1f), (P.DelayFeedback, 0f), (P.DelayTimeSeconds, time), (P.Osc1Shape, 0f));
            events.Add(SynthEvent.NoteOn((long)(start * Sr), 1, 69, 1f));
            events.Add(SynthEvent.NoteOff((long)((start + 0.05) * Sr), 1));
            var (s, _) = OfflineRenderer.RenderStereo(events, (int)((start + time + 0.1) * Sr));
            int onset = -1;
            for (int i = 0; i < s.Length && onset < 0; i++) if (Math.Abs(s[i]) > 1e-3) onset = i;
            Assert.That(onset / (double)Sr - start, Is.EqualTo(time).Within(0.001), "echo onset after the note");
        }

        [Test]
        public void DelayFeedbackSetsTheRepeatLevel([Values(0.3f, 0.6f)] float feedback)
        {
            var (s, _) = Note(Plain((P.DelayOn, 1f), (P.DelayMix, 1f), (P.DelayFeedback, feedback), (P.DelayTimeSeconds, 0.2f)), 69, 0.7, 0.1);
            double ratio = Rms(s, 0.42, 0.48) / Rms(s, 0.22, 0.28);
            Assert.That(ratio, Is.EqualTo(feedback).Within(0.02 * feedback), $"ratio {ratio:F4}");
        }

        [Test]
        public void ReverbOnAddsATail()
        {
            var (off, _) = Note(Plain(), 69, 1, 0.2);
            var (on, _) = Note(Plain((P.ReverbOn, 1f), (P.ReverbMix, 0.5f)), 69, 1, 0.2);
            Assert.That(Rms(off, 0.4, 0.8), Is.LessThan(1e-6));
            Assert.That(Rms(on, 0.4, 0.8), Is.GreaterThan(1e-3));
        }

        [Test]
        public void ReverbDecaySecondsSetsTheTailLength([Values(1f, 2.5f)] float decay)
        {
            var (s, _) = Note(Plain((P.ReverbOn, 1f), (P.ReverbMix, 1f), (P.ReverbDamping, 0f), (P.ReverbDecaySeconds, decay)), 69, 0.15 + 1.6 * decay, 0.15);
            float[] tail = s.Skip((int)(0.16 * Sr)).ToArray();
            double t60 = EffectPrimitiveTests.DecayTime(tail, Sr);
            Debug.Log($"M11 reverb decay {decay} s through the synth: T60 {t60:F3} s");
            Assert.That(t60, Is.EqualTo(decay).Within(0.15 * decay));
        }

        [Test]
        public void ReverbDampingDarkensTheTail()
        {
            double Brightness(float damping)
            {
                var (s, _) = Note(Plain((P.ReverbOn, 1f), (P.ReverbMix, 1f), (P.ReverbDamping, damping), (P.Osc1Shape, 0f), (P.NoiseLevel, 1f)), 60, 1.2, 0.2);
                double energy = 0, change = 0;
                for (int i = (int)(0.4 * Sr); i < s.Length; i++)
                {
                    energy += s[i] * (double)s[i];
                    change += (s[i] - s[i - 1]) * (double)(s[i] - s[i - 1]);
                }
                return change / energy;
            }
            double open = Brightness(0f), damped = Brightness(0.8f);
            Assert.That(damped, Is.LessThan(0.5 * open), $"high-frequency share {open:F4} undamped, {damped:F4} damped");
        }

        // ---------------------------------------------------------------- speed

        /// <summary>The render's time over the reference's: measured on the Mac at phase 7 M3, with half as much again.</summary>
        const double MaxSpeedRatio = 28;
        const int SpeedSeconds = 5;

        static List<SynthEvent> SpeedEvents()
        {
            var events = AllOn(new List<SynthEvent>
            {
                Set(P.Osc2Level, 0.7f), Set(P.Osc2Shape, 1f), Set(P.NoiseLevel, 0.1f), Set(P.FilterType, 3f),
                Set(P.Resonance, 0.5f), Set(P.FilterEnvOctaves, 2f), Set(P.LfoToCutoffOctaves, 0.5f), Set(P.LfoToPitchSemitones, 0.1f),
            });
            for (int k = 0; k < 8; k++) events.Add(SynthEvent.NoteOn(k + 1, k + 1, 48 + 4 * k, 0.8f));
            return events;
        }

        /// <summary>Eight ladder voices with the three effects have not become slower, whatever the machine is doing (phase 7, M3).</summary>
        [Test]
        public void EightVoicesWithEffectsDoNotSlowDown()
        {
            List<SynthEvent> events = SpeedEvents();
            double ratio = TimeGuard.AgainstReference(() => OfflineRenderer.RenderStereo(events, SpeedSeconds * Sr), out double ms, out double reference);
            Debug.Log(SoundChecks.Inv($"P7 speed guard, effects: {ms:F1} ms against {reference:F2} ms, ratio {ratio:F2} (at most {MaxSpeedRatio})"));
            Assert.That(ratio, Is.LessThanOrEqualTo(MaxSpeedRatio));
        }

        /// <summary>The budget of phase 1, 20 times real time, for an idle machine (explicit since phase 7, M3).</summary>
        [Test, Explicit, Category("SoundPerformance")]
        public void EightVoicesWithEffectsRenderFasterThanRealTime()
        {
            List<SynthEvent> events = SpeedEvents();
            TimeGuard.AgainstReference(() => OfflineRenderer.RenderStereo(events, SpeedSeconds * Sr), out double ms, out _);
            double factor = SpeedSeconds * 1000 / ms;
            Debug.Log(SoundChecks.Inv($"M11 speed, 8 ladder voices, chorus, delay and reverb on: {SpeedSeconds} s rendered in {ms:F1} ms, {factor:F1} x real time, {100 / factor:F2} % of one core"));
            Assert.That(factor, Is.GreaterThanOrEqualTo(20));
        }
    }
}
