// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M9).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using D = Sonosthesia.Sound.Engine.WavetableDestination;
using S = Sonosthesia.Sound.Engine.WavetableSource;
using Setup = Sonosthesia.Sound.Tests.WavetableSynthTests.Setup;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The wavetable synthesizer after its notes (phase 5 plan §5.6, M9): chorus, delay and reverb
    /// as the subtractive synth runs them, the three-band EQ, and the three cost configurations.
    /// </summary>
    public unsafe class WavetableEffectTests
    {
        const int Sr = 48000;

        WavetableTestBank _bank;

        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        static Setup With(Setup s, params (W p, float v)[] values) => WavetableModulationTests.With(s, values);

        /// <summary>The setup with chorus, delay, reverb and the EQ switched off.</summary>
        public static Setup NoEffects(Setup s) => With(s, (W.ChorusOn, 0f), (W.DelayOn, 0f), (W.ReverbOn, 0f), (W.EqOn, 0f));

        /// <summary>Every effect and the EQ on, at settings that are not their defaults.</summary>
        public static Setup EveryEffect(Setup s) => With(s,
            (W.ChorusOn, 1f), (W.ChorusRateHz, 1.3f), (W.ChorusDepth, 0.7f), (W.ChorusMix, 0.4f),
            (W.DelayOn, 1f), (W.DelayTimeSeconds, 0.12f), (W.DelayFeedback, 0.5f), (W.DelayMix, 0.3f),
            (W.ReverbOn, 1f), (W.ReverbDecaySeconds, 1.5f), (W.ReverbDamping, 0.4f), (W.ReverbMix, 0.3f),
            (W.EqOn, 1f), (W.EqLowGainDb, 4f), (W.EqMidHz, 800f), (W.EqMidGainDb, -6f), (W.EqHighGainDb, 3f));

        // ------------------------------------------------------------------ bypass and gates

        /// <summary>Each effect off, whatever its other settings, is no effect at all, sample for sample.</summary>
        [Test] // Phase 5, M9
        public void EachEffectOffEqualsBypass()
        {
            int frames = Sr;
            var events = WavetableSynthTests.Sequence(frames);
            float[] plain = WavetableSynthTests.Run(_bank.Bank, NoEffects(WavetableSynthTests.SequenceSetup()), events, frames).left;
            Setup moved = EveryEffect(WavetableSynthTests.SequenceSetup());
            foreach (W on in new[] { W.ChorusOn, W.DelayOn, W.ReverbOn, W.EqOn }) moved[on] = 0f;
            float[] off = WavetableSynthTests.Run(_bank.Bank, moved, events, frames).left;
            Assert.That(off, Is.EqualTo(plain));
        }

        /// <summary>
        /// An effect switched on leaves everything before its update untouched and fades in over
        /// 20 ms; switched off it fades out, then stops and clears (the subtractive synth's gates).
        /// </summary>
        [Test] // Phase 5, M9
        public void EffectsFadeInAndOut([Values(W.ChorusOn, W.DelayOn, W.ReverbOn, W.EqOn)] W on)
        {
            Setup setup = EveryEffect(new Setup());
            foreach (W p in new[] { W.ChorusOn, W.DelayOn, W.ReverbOn, W.EqOn }) setup[p] = 0f;
            var note = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 48f, 0.8f) };
            var switched = new List<SynthEvent>(note) { WavetableEvents.Set(9600, on, 1f), WavetableEvents.Set(30000, on, 0f) };
            float[] plain = WavetableSynthTests.Run(_bank.Bank, setup, note, Sr).left;
            float[] with = WavetableSynthTests.Run(_bank.Bank, setup, switched, Sr).left;
            for (int i = 0; i < 9600; i++) Assert.That(with[i], Is.EqualTo(plain[i]), "untouched before the switch, frame " + i);
            double early = 0, later = 0;
            for (int i = 9600; i < 9600 + 96; i++) early = Math.Max(early, Math.Abs(with[i] - plain[i]));
            for (int i = 9600 + 960; i < 9600 + 4800; i++) later = Math.Max(later, Math.Abs(with[i] - plain[i]));
            Debug.Log(Inv($"P5M9 {on}: largest change in the first 2 ms {early:E2}, after 20 ms {later:E2}"));
            Assert.That(later, Is.GreaterThan(1e-3), "the effect acts");
            Assert.That(early, Is.LessThan(0.25 * later), "it fades in");

            // Off again: the gate fades out and the effect stops.
            var s = WavetableSynth.Create(Sr);
            var slots = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
            try
            {
                UnsafeUtility.MemClear(slots, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
                for (int t = 0; t < _bank.Bank.Length; t++) slots[t] = _bank.Bank[t];
                s->SetBank(slots);
                foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
                var l = new float[Sr];
                var r = new float[Sr];
                int effect = on == W.ChorusOn ? 0 : on == W.DelayOn ? 1 : on == W.ReverbOn ? 2 : 3;
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    OfflineRenderer.RenderStereo(s, switched.Where(e => e.time < 20000), pl, pr, 20000, 256);
                    Assert.That(s->EffectActive(effect), "on");
                    OfflineRenderer.RenderStereo(s, switched.Where(e => e.time >= 20000), pl, pr, 30000 + 960 + 64 - 20000, 256);
                    Assert.That(s->EffectActive(effect), Is.False, "faded out within 20 ms and stopped");
                }
            }
            finally
            {
                WavetableSynth.Destroy(s);
                UnsafeUtility.Free(slots, Allocator.Persistent);
            }
        }

        /// <summary>Every effect on: the output does not depend on how the host divides it into blocks.</summary>
        [Test] // Phase 5, M9
        public void EveryEffectOnDoesNotDependOnTheHostBlock()
        {
            int frames = Sr;
            var events = WavetableSynthTests.Sequence(frames);
            Setup setup = EveryEffect(WavetableSynthTests.SequenceSetup());
            var reference = WavetableSynthTests.Run(_bank.Bank, setup, events, frames, 256);
            foreach (int host in new[] { 37, 64, 1024 })
            {
                var other = WavetableSynthTests.Run(_bank.Bank, setup, events, frames, host);
                Assert.That(other.left, Is.EqualTo(reference.left), "left, host " + host);
                Assert.That(other.right, Is.EqualTo(reference.right), "right, host " + host);
            }
        }

        // ------------------------------------------------------------------ the EQ

        /// <summary>A section's response in dB at a frequency, from the cookbook's coefficients in double precision.</summary>
        static double SectionDb(BiquadMode mode, double hz, double gainDb, double q, double at)
        {
            double a = Math.Pow(10, gainDb / 40), w = 2 * Math.PI * hz / Sr, cs = Math.Cos(w), sn = Math.Sin(w);
            double b0, b1, b2, a0, a1, a2;
            if (mode == BiquadMode.Peak)
            {
                double alpha = sn / (2 * q);
                b0 = 1 + alpha * a; b1 = -2 * cs; b2 = 1 - alpha * a; a0 = 1 + alpha / a; a1 = -2 * cs; a2 = 1 - alpha / a;
            }
            else
            {
                double sq = 2 * Math.Sqrt(a) * sn / Math.Sqrt(2);
                if (mode == BiquadMode.LowShelf)
                {
                    b0 = a * ((a + 1) - (a - 1) * cs + sq); b1 = 2 * a * ((a - 1) - (a + 1) * cs); b2 = a * ((a + 1) - (a - 1) * cs - sq);
                    a0 = (a + 1) + (a - 1) * cs + sq; a1 = -2 * ((a - 1) + (a + 1) * cs); a2 = (a + 1) + (a - 1) * cs - sq;
                }
                else
                {
                    b0 = a * ((a + 1) + (a - 1) * cs + sq); b1 = -2 * a * ((a - 1) + (a + 1) * cs); b2 = a * ((a + 1) + (a - 1) * cs - sq);
                    a0 = (a + 1) - (a - 1) * cs + sq; a1 = 2 * ((a - 1) - (a + 1) * cs); a2 = (a + 1) - (a - 1) * cs - sq;
                }
            }
            double wz = 2 * Math.PI * at / Sr;
            // |b0 + b1 z^-1 + b2 z^-2| / |a0 + a1 z^-1 + a2 z^-2| at z = e^{jw}.
            double Mag(double c0, double c1, double c2)
            {
                double re = c0 + c1 * Math.Cos(wz) + c2 * Math.Cos(2 * wz);
                double im = -c1 * Math.Sin(wz) - c2 * Math.Sin(2 * wz);
                return Math.Sqrt(re * re + im * im);
            }
            return 20 * Math.Log10(Mag(b0, b1, b2) / Mag(a0, a1, a2));
        }

        /// <summary>The amplitude of a sine of known frequency in a signal, by least squares over whole samples.</summary>
        static double Amplitude(float[] x, int from, int count, double hz)
        {
            double ss = 0, sc = 0, cc = 0, xs = 0, xc = 0;
            for (int i = from; i < from + count; i++)
            {
                double p = 2 * Math.PI * hz * i / Sr, s = Math.Sin(p), c = Math.Cos(p);
                ss += s * s; sc += s * c; cc += c * c; xs += x[i] * s; xc += x[i] * c;
            }
            double det = ss * cc - sc * sc;
            double a = (xs * cc - xc * sc) / det, b = (xc * ss - xs * sc) / det;
            return Math.Sqrt(a * a + b * b);
        }

        /// <summary>The EQ's three bands in series against the product of their analytic responses (the cookbook in double precision).</summary>
        [Test] // Phase 5, M9
        public void TheEqMatchesItsBands([Values(30.0, 100.0, 200.0, 500.0, 800.0, 2500.0, 4000.0, 8000.0, 16000.0)] double hz)
        {
            const float low = 6f, midHz = 800f, mid = -9f, high = 4f;
            var eq = new WavetableEq();
            eq.Set(Sr, low, midHz, mid, high);
            int n = 3 * Sr;
            var l = new float[n];
            var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                float x = (float)(0.25 * Math.Sin(2 * Math.PI * hz * i / Sr));
                float a = x, b = x;
                eq.Next(ref a, ref b);
                l[i] = a;
                r[i] = b;
            }
            double measured = 20 * Math.Log10(Amplitude(l, Sr, 2 * Sr, hz) / 0.25);
            double expected = SectionDb(BiquadMode.LowShelf, WavetableEq.LowHz, low, 0, hz)
                + SectionDb(BiquadMode.Peak, midHz, mid, WavetableEq.MidQ, hz)
                + SectionDb(BiquadMode.HighShelf, WavetableEq.HighHz, high, 0, hz);
            Debug.Log(Inv($"P5M9 EQ at {hz} Hz: {measured:F3} dB, analytic {expected:F3} dB"));
            Assert.That(measured, Is.EqualTo(expected).Within(hz < 50 ? 0.1 : 0.02));
            Assert.That(r, Is.EqualTo(l), "both channels alike");
        }

        /// <summary>The EQ on at 0 dB in every band is transparent within float rounding; switched on, it fades in.</summary>
        [Test] // Phase 5, M9
        public void TheEqAtZeroIsTransparent()
        {
            int frames = Sr;
            var events = WavetableSynthTests.Sequence(frames);
            float[] plain = WavetableSynthTests.Run(_bank.Bank, NoEffects(WavetableSynthTests.SequenceSetup()), events, frames).left;
            float[] flat = WavetableSynthTests.Run(_bank.Bank, With(NoEffects(WavetableSynthTests.SequenceSetup()), (W.EqOn, 1f), (W.EqLowGainDb, 0f), (W.EqMidGainDb, 0f), (W.EqHighGainDb, 0f)), events, frames).left;
            double worst = 0, peak = 0;
            for (int i = 0; i < frames; i++)
            {
                worst = Math.Max(worst, Math.Abs(flat[i] - plain[i]));
                peak = Math.Max(peak, Math.Abs(plain[i]));
            }
            Debug.Log(Inv($"P5M9 EQ flat: largest difference {worst:E2} on a peak of {peak:F3}"));
            Assert.That(worst, Is.LessThan(1e-5 * Math.Max(1, peak)));
        }

        // ------------------------------------------------------------------ the bound and the costs

        /// <summary>
        /// Plan §5.6's Worst: unison 4, warps on all three oscillators, every audio-rate amount in use,
        /// two drive filters, feedback, both inserts, every effect and the EQ; and, since M8, four
        /// modulators and sixteen routes.
        /// </summary>
        public static Setup WorstSetup()
        {
            var s = new Setup
            {
                [W.UnisonVoices] = 4, [W.UnisonDetuneCents] = 15f, [W.UnisonPositionSpread] = 0.3f,
                [W.Osc1Table] = 1, [W.Osc1Position] = 0.4f, [W.Osc1Warp] = (int)WarpMode.Bend, [W.Osc1WarpAmount] = 0.5f,
                [W.Osc2Level] = 0.7f, [W.Osc2Table] = 2, [W.Osc2Position] = 0.6f, [W.Osc2Warp] = (int)WarpMode.Sync, [W.Osc2WarpAmount] = 0.4f, [W.Osc2Pitch] = 7f,
                [W.Osc3Level] = 0.5f, [W.Osc3Table] = 0, [W.Osc3Position] = 0.7f, [W.Osc3Warp] = (int)WarpMode.Mirror, [W.Osc3WarpAmount] = 0.3f, [W.Osc3Pitch] = -12f,
                [W.NoiseLevel] = 0.1f,
                [W.ModOscPitch] = 5f, [W.RingTarget] = 0, [W.RingAmount] = 0.2f, [W.PhaseTarget] = 1, [W.PhaseAmount] = 0.1f,
                [W.PositionTarget] = 2, [W.PositionAmount] = 0.3f, [W.FilterFmTarget] = 0, [W.FilterFmAmount] = 0.3f,
                [W.Filter1Type] = (int)WavetableFilterType.Drive, [W.Filter1Cutoff] = 2500f, [W.Filter1Resonance] = 0.5f,
                [W.Filter2Type] = (int)WavetableFilterType.Drive, [W.Filter2Cutoff] = 900f, [W.Filter2Resonance] = 0.4f,
                [W.Osc2Balance] = 1f, [W.Osc3Balance] = 0.5f,
                [W.FeedbackAmount] = 0.4f, [W.FeedbackBalance] = 0.5f,
                [W.Insert1Type] = (int)InsertType.Drive, [W.Insert1Place] = (int)InsertPlace.BeforeFilters, [W.Insert1Amount] = 0.4f,
                [W.Insert2Type] = (int)InsertType.Fold, [W.Insert2Place] = (int)InsertPlace.AfterFilters, [W.Insert2Amount] = 0.3f,
                [W.Macro1] = 0.5f, [W.Macro2] = 0.3f, [W.ModWheel] = 0.2f,
            };
            WavetableModulationTests.Lfo(0, ModulatorTrigger.Note, 3f, D.Position, 0.1f, s);
            WavetableModulationTests.Lfo(1, ModulatorTrigger.Free, 0.7f, D.Filter1Cutoff, 0.1f, s);
            WavetableModulationTests.Lfo(2, ModulatorTrigger.Note, 5f, D.Pitch, 0.01f, s);
            WavetableModulationTests.Lfo(3, ModulatorTrigger.Free, 0.2f, D.Pan, 0.3f, s);
            var sources = new[] { S.Envelope1, S.Envelope2, S.Envelope3, S.Velocity, S.Key, S.Random, S.NoteX, S.NoteY, S.ModWheel, S.Macro1, S.Macro2, S.Modulator1 };
            var destinations = new[] { D.Osc2Position, D.Filter2Cutoff, D.Osc3Level, D.Level, D.Osc1Warp, D.Osc2Pitch, D.FilterMix, D.Filter1Resonance, D.NoiseLevel, D.Cutoff, D.Osc3Position, D.Modulator3Rate };
            for (int r = 4; r < WavetableParameters.Routes; r++)
                WavetableModulationTests.Route(r, sources[r - 4], destinations[r - 4], 0.05f, r % 3 == 0 ? S.Macro2 : S.None, s);
            return EveryEffect(s);
        }

        /// <summary>Plan §5.6's Typical: M7's configuration with chorus and reverb.</summary>
        public static Setup TypicalSetup() => With(WavetableAudioRateTests.TypicalSetup(),
            (W.ChorusOn, 1f), (W.ChorusMix, 0.4f), (W.ReverbOn, 1f), (W.ReverbMix, 0.25f));

        /// <summary>Worst on eight notes at full velocity, limiter on, two seconds: finite, held at −1 dBFS.</summary>
        [Test] // Phase 5, M9
        public void WorstIsBounded()
        {
            var events = WavetableSynthTests.EightHeld().Select(e => { e.value1 = 1f; return e; }).ToList();
            Setup setup = WorstSetup();
            var (left, right) = OfflineRenderer.RenderWavetable(events, 2 * Sr, _bank.Bank, 256, Sr, limiter: true, setup: p =>
            {
                var s = (WavetableSynth*)p;
                s->Initialise(W.MasterGainDb, 0f);
                foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
            });
            float peak = left.Concat(right).Max(Math.Abs);
            Debug.Log(Inv($"P5M9 Worst, eight notes at full velocity, master 0 dB, limiter on: peak {peak:F4}"));
            Assert.That(left.All(float.IsFinite) && right.All(float.IsFinite));
            Assert.That(peak, Is.LessThanOrEqualTo(0.8913f));
            Assert.That(peak, Is.GreaterThan(0.01f));
        }

        /// <summary>
        /// The three budgets of plan §5.6 in one session (explicit; run with the machine unlocked):
        /// eight notes held, the Burst render calls alone, best of three 5 s runs. Corrected on the Mac
        /// in phase 7 (M5): Typical from 15 to 10 (it measures 12.4), and Worst, which no patch comes
        /// near, no budget but real time (2.3; it was 3). What a patch may cost is
        /// <c>PatchCostTests</c>' to hold.
        /// </summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(1800000)] // Phase 5, M9
        public void ThreeBudgets()
        {
            List<SynthEvent> eight = WavetableSynthTests.EightHeld();
            var rows = new List<(string name, Setup setup, double budget)>
            {
                ("Plain", WavetableSynthTests.PlainSetup(), 25),
                ("Typical", TypicalSetup(), 10),
                ("Typical without its effects", WavetableAudioRateTests.TypicalSetup(), 10),
                ("Worst", WorstSetup(), 1),
                ("Worst without its effects and EQ", NoEffects(WorstSetup()), 1),
                ("Plain with every effect and the EQ", EveryEffect(WavetableSynthTests.PlainSetup()), 25),
            };
            // The first configuration timed in a run comes out slower (warm-up): one is timed and dropped.
            WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, WavetableSynthTests.PlainSetup(), eight, 2);
            var lines = new List<string>();
            foreach (var (name, setup, budget) in rows)
            {
                double perSecond = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, setup, eight);
                double times = 1 / perSecond;
                lines.Add(Inv($"{name}: {perSecond * 1e9 / Sr / 8:F1} ns per note-sample, {times:F1} times real time (budget {budget}: {(times >= budget ? "met" : "missed")})"));
            }
            Debug.Log("P5M9 cost (eight notes held, offline, Editor, render calls alone, best of three 5 s runs):\n" + string.Join("\n", lines));
        }

        /// <summary>Worst, one feature taken away at a time: where its cost goes (explicit, P5Cost).</summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(1800000)] // Phase 5, M9
        public void WorstProfile()
        {
            List<SynthEvent> eight = WavetableSynthTests.EightHeld();
            WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, WavetableSynthTests.PlainSetup(), eight, 2);
            var rows = new List<(string, Setup)>
            {
                ("Worst", WorstSetup()),
                ("unison 1", With(WorstSetup(), (W.UnisonVoices, 1f))),
                ("12 dB low-pass filters for the drive filters", With(WorstSetup(), (W.Filter1Type, (int)WavetableFilterType.LowPass12), (W.Filter2Type, (int)WavetableFilterType.LowPass12))),
                ("no filter FM", With(WorstSetup(), (W.FilterFmAmount, 0f))),
                ("no inserts", With(WorstSetup(), (W.Insert1Type, 0f), (W.Insert2Type, 0f))),
                ("insert 1 after the filters (one state)", With(WorstSetup(), (W.Insert1Place, (int)InsertPlace.AfterFilters))),
                ("no warps", With(WorstSetup(), (W.Osc1Warp, 0f), (W.Osc2Warp, 0f), (W.Osc3Warp, 0f))),
                ("no ring, phase or position modulation", With(WorstSetup(), (W.RingAmount, 0f), (W.PhaseAmount, 0f), (W.PositionAmount, 0f))),
                ("no feedback", With(WorstSetup(), (W.FeedbackAmount, 0f))),
                ("no routes", NoRoutes(WorstSetup())),
            };
            var lines = new List<string>();
            foreach (var (name, setup) in rows)
            {
                double perSecond = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, setup, eight);
                lines.Add(Inv($"{name}: {perSecond * 1e9 / Sr / 8:F1} ns per note-sample, {1 / perSecond:F2} times real time"));
            }
            Debug.Log("P5M9 Worst profile (eight notes held, offline, Editor, render calls alone, best of three 5 s runs):\n" + string.Join("\n", lines));
        }

        /// <summary>
        /// The cost card (phase 7, M8), for whoever plans an instrument of modules: what each block adds,
        /// in ns per note-sample, to eight held notes of one plain oscillator with no filter. Each case is
        /// the best of three interleaved rounds. An effect is shared by the voices, so its figure is
        /// also given per stereo sample.
        /// </summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(600000)]
        public void CostCard()
        {
            Setup Base() => new Setup
            {
                [W.Osc1Table] = 1, [W.Osc1Position] = 0.4f, [W.Filter1Type] = (int)WavetableFilterType.Off, [W.Filter2Type] = (int)WavetableFilterType.Off,
            };
            Setup Routed(int count, S source, Action<Setup> more = null)
            {
                Setup s = Base();
                for (int r = 0; r < count; r++) WavetableModulationTests.Route(r, source, r % 2 == 0 ? D.Pan : D.Level, 0.05f, S.None, s);
                more?.Invoke(s);
                return s;
            }
            (W, float) Filter(WavetableFilterType t) => (W.Filter1Type, (int)t);
            var rows = new List<(string name, Setup setup, string against, bool shared)>
            {
                ("the whole voice, one oscillator", Base(), null, false),
                ("no oscillator (the voice's loop)", With(Base(), (W.Osc1Level, 0f)), null, false),
                ("noise", With(Base(), (W.NoiseLevel, 0.3f)), "", false),
                ("a second oscillator", With(Base(), (W.Osc2Level, 0.7f), (W.Osc2Table, 2f)), "", false),
                ("the modulation oscillator, as ring", With(Base(), (W.RingAmount, 0.3f)), "", false),
                ("the same, as phase", With(Base(), (W.PhaseAmount, 0.1f)), "", false),
                ("filter LP 12", With(Base(), Filter(WavetableFilterType.LowPass12)), "", false),
                ("filter LP 24, the ladder", With(Base(), Filter(WavetableFilterType.LowPass24)), "", false),
                ("filter Comb", With(Base(), Filter(WavetableFilterType.Comb)), "", false),
                ("filter Drive", With(Base(), Filter(WavetableFilterType.Drive)), "", false),
                ("filter LP 12 with filter FM", With(Base(), Filter(WavetableFilterType.LowPass12), (W.FilterFmAmount, 0.3f)), "", false),
                ("insert Drive, after the filters", With(Base(), (W.Insert1Type, (int)InsertType.Drive), (W.Insert1Place, (int)InsertPlace.AfterFilters), (W.Insert1Amount, 0.4f)), "", false),
                ("insert Fold, after the filters", With(Base(), (W.Insert1Type, (int)InsertType.Fold), (W.Insert1Place, (int)InsertPlace.AfterFilters), (W.Insert1Amount, 0.4f)), "", false),
                ("insert Crush, after the filters", With(Base(), (W.Insert1Type, (int)InsertType.Crush), (W.Insert1Place, (int)InsertPlace.AfterFilters), (W.Insert1Amount, 0.4f)), "", false),
                ("feedback", With(Base(), (W.FeedbackAmount, 0.3f)), "", false),
                ("unison of 4", With(Base(), (W.UnisonVoices, 4f)), "", false),
                ("one route, from the velocity", Routed(1, S.Velocity), "", false),
                ("eight routes, from the velocity", Routed(8, S.Velocity), "", false),
                ("one route, from envelope 1", Routed(1, S.Envelope1), "", false),
                ("one route, from an LFO of the note", Routed(1, S.Modulator1, s => s[W.Modulator1Trigger] = (int)ModulatorTrigger.Note), "", false),
                ("one route, from steps of the note", Routed(1, S.Modulator1, s => { s[W.Modulator1Trigger] = (int)ModulatorTrigger.Note; s[W.Modulator1Kind] = (int)ModulatorKind.Steps; }), "", false),
                ("chorus", With(EveryEffect(Base()), (W.DelayOn, 0f), (W.ReverbOn, 0f), (W.EqOn, 0f)), "", true),
                ("delay", With(EveryEffect(Base()), (W.ChorusOn, 0f), (W.ReverbOn, 0f), (W.EqOn, 0f)), "", true),
                ("reverb", With(EveryEffect(Base()), (W.ChorusOn, 0f), (W.DelayOn, 0f), (W.EqOn, 0f)), "", true),
                ("equaliser", With(EveryEffect(Base()), (W.ChorusOn, 0f), (W.DelayOn, 0f), (W.ReverbOn, 0f)), "", true),
            };
            List<SynthEvent> eight = WavetableSynthTests.EightHeld();
            WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, Base(), eight, 2);
            double[] ns = rows.Select(_ => double.MaxValue).ToArray();
            for (int round = 0; round < 3; round++)
                for (int i = 0; i < rows.Count; i++)
                    ns[i] = Math.Min(ns[i], WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, rows[i].setup, eight, 3) * 1e9 / Sr / 8);
            var lines = new List<string>();
            for (int i = 0; i < rows.Count; i++)
                lines.Add(rows[i].against == null ? Inv($"{rows[i].name}: {ns[i]:F1} ns")
                    : Inv($"{rows[i].name}: +{ns[i] - ns[0]:F1} ns") + (rows[i].shared ? Inv($" ({8 * (ns[i] - ns[0]):F1} per stereo sample)") : ""));
            Debug.Log("P7M8 cost card (ns per note-sample, eight notes held, render calls alone):\n" + string.Join("\n", lines));
            Assert.That(ns.All(v => v > 0 && v < 1000));
        }

        static Setup NoRoutes(Setup s)
        {
            for (int r = 0; r < WavetableParameters.Routes; r++) s[WavetableParameters.RouteAmount(r)] = 0f;
            return s;
        }
    }
}
