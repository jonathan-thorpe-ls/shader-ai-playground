// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M7). The Bessel values J_n(1) are standard
// (Abramowitz and Stegun, table 9.1).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Setup = Sonosthesia.Sound.Tests.WavetableSynthTests.Setup;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The wavetable voice's audio-rate modulation, feedback and inserts, and the bound (phase 5 plan §5.6, M7).</summary>
    [NoAutoStaticsCleanup]
    public unsafe class WavetableAudioRateTests
    {
        const int Sr = 48000;

        WavetableTestBank _bank;

        /// <summary>Bank slots: 0 Basics, 1 Vowels, 2 Harmonic Sweep.</summary>
        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        static (float[] left, float[] right) Render(WavetableDescriptor[] bank, Setup setup, IEnumerable<SynthEvent> events, int frames,
            float sampleRate = Sr, bool limiter = false, float masterDb = 0f)
        {
            return OfflineRenderer.RenderWavetable(events, frames, bank, 256, sampleRate, limiter: limiter, setup: p =>
            {
                var s = (WavetableSynth*)p;
                s->Initialise(W.MasterGainDb, masterDb);
                foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
            });
        }

        float[] Left(Setup setup, IEnumerable<SynthEvent> events, int frames) => Render(_bank.Bank, setup, events, frames).left;

        static Setup With(Setup setup, params (W p, float v)[] values)
        {
            var s = new Setup();
            foreach (var kv in setup) s[kv.Key] = kv.Value;
            foreach (var (p, v) in values) s[p] = v;
            return s;
        }

        static List<SynthEvent> Held(float pitch, int frames) => new List<SynthEvent>
        {
            SynthEvent.NoteOn(0, 1, pitch, 1f),
            SynthEvent.NoteOff(frames - 4800, 1),
        };

        /// <summary>The amplitude of the component at <paramref name="hz"/> over <paramref name="n"/> frames from <paramref name="start"/>, through a Hann window (an exact bin, so no leakage beyond the next bins).</summary>
        static double Amplitude(float[] x, int start, int n, double hz)
        {
            double re = 0, im = 0;
            for (int i = 0; i < n; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
                double a = 2 * Math.PI * hz * (start + i) / Sr;
                re += x[start + i] * w * Math.Cos(a);
                im -= x[start + i] * w * Math.Sin(a);
            }
            return 2 * Math.Sqrt(re * re + im * im) / (0.5 * n);
        }

        /// <summary>A sine (Basics at position 0) at 440 Hz, filters off, velocity not counted: sustained at 0.8 from 0.2 s.</summary>
        static Setup SineSetup() => new Setup
        {
            [W.Filter1Type] = (int)WavetableFilterType.Off, [W.VelocitySensitivity] = 0f,
            [W.ModOscFixed] = 1f, [W.ModOscFixedHz] = 100f,
        };

        // ------------------------------------------------------------------ the modulations

        /// <summary>
        /// Ring modulation of a sine by a sine at amount a: (1 - a + a sin ωm t) sin ωc t holds the
        /// carrier at 1 - a and the two sidebands at a / 2 of it (the hand value).
        /// </summary>
        [Test] // Phase 5, M7
        public void RingModulationGivesTheTwoSidebandsAtTheHandValue([Values(1f, 0.5f)] float amount)
        {
            int frames = Sr * 3 / 2, start = Sr / 2, n = Sr / 2;
            Setup plain = With(SineSetup(), (W.ModOscFixedHz, 300f));
            Setup ring = With(plain, (W.RingTarget, 0f), (W.RingAmount, amount));
            float[] reference = Left(plain, Held(69f, frames), frames);
            float[] modulated = Left(ring, Held(69f, frames), frames);
            double carrier = Amplitude(reference, start, n, 440);
            double c = Amplitude(modulated, start, n, 440) / carrier;
            double lower = Amplitude(modulated, start, n, 140) / carrier;
            double upper = Amplitude(modulated, start, n, 740) / carrier;
            Debug.Log(Inv($"P5M7 ring at {amount}: carrier {c:F5} (hand {1 - amount:F5}), sidebands {lower:F5} and {upper:F5} (hand {amount / 2:F5}) of the plain carrier {carrier:F4}"));
            Assert.That(carrier, Is.EqualTo(0.8).Within(0.01));
            Assert.That(lower, Is.EqualTo(amount / 2).Within(1e-3));
            Assert.That(upper, Is.EqualTo(amount / 2).Within(1e-3));
            Assert.That(c, Is.EqualTo(1 - amount).Within(1e-3));
        }

        /// <summary>Phase modulation at index 1 (amount 1 / 2π: one radian): the sidebands at f ± n f_m are |J_n(1)| of the carrier.</summary>
        [Test] // Phase 5, M7
        public void PhaseModulationSidebandsAreTheBesselValues()
        {
            double[] bessel = { 0.7651976866, 0.4400505857, 0.1149034849, 0.0195633540, 0.0024766390 };
            int frames = Sr * 3 / 2, start = Sr / 2, n = Sr / 2;
            Setup plain = SineSetup();
            Setup pm = With(plain, (W.PhaseTarget, 0f), (W.PhaseAmount, 1f / (2f * math.PI)));
            float[] reference = Left(plain, Held(69f, frames), frames);
            float[] modulated = Left(pm, Held(69f, frames), frames);
            double carrier = Amplitude(reference, start, n, 440);
            var lines = new List<string>();
            double worst = 0;
            for (int k = -4; k <= 4; k++)
            {
                double measured = Amplitude(modulated, start, n, 440 + 100 * k) / carrier;
                double expected = bessel[Math.Abs(k)];
                worst = Math.Max(worst, Math.Abs(measured - expected));
                lines.Add(Inv($"{440 + 100 * k} Hz {measured:F5} (J{Math.Abs(k)}(1) {expected:F5})"));
            }
            Debug.Log("P5M7 phase modulation at index 1: " + string.Join(", ", lines) + Inv($"; largest difference {worst:E2}"));
            Assert.That(worst, Is.LessThan(1e-3));
        }

        /// <summary>A setup that uses both filters, two oscillators and unison, for the checks of amounts at 0.</summary>
        static Setup Rich() => new Setup
        {
            [W.Osc1Table] = 1, [W.Osc1Position] = 0.3f, [W.Osc2Level] = 0.6f, [W.Osc2Table] = 2, [W.Osc2Balance] = 0.5f, [W.Osc2Pitch] = 7f,
            [W.Filter1Type] = (int)WavetableFilterType.LowPass24, [W.Filter1Cutoff] = 2000f, [W.Filter1Resonance] = 0.5f,
            [W.Filter2Type] = (int)WavetableFilterType.BandPass, [W.Filter2Cutoff] = 900f, [W.Filter2Resonance] = 0.4f, [W.FilterSerial] = 0.3f,
            [W.UnisonVoices] = 2, [W.ModOscPitch] = 7f, [W.NoiseLevel] = 0.05f,
        };

        static List<SynthEvent> TwoNotes() => new List<SynthEvent>
        {
            SynthEvent.NoteOn(0, 1, 48f, 0.9f), SynthEvent.NoteOn(5000, 2, 55f, 0.7f),
            SynthEvent.NoteOff(15000, 1), SynthEvent.NoteOff(18000, 2),
        };

        /// <summary>
        /// Each modulation at amount 0, with its target set and another modulation running (so the
        /// modulation oscillator runs), equals the voice without it, sample for sample; at 0.5 it differs.
        /// </summary>
        [Test] // Phase 5, M7
        public void ModulationAtZeroEqualsNone([Values(W.RingAmount, W.PhaseAmount, W.PositionAmount, W.FilterFmAmount)] W amount)
        {
            int frames = Sr / 2;
            W other = amount == W.RingAmount ? W.PhaseAmount : W.RingAmount;
            W target = amount == W.RingAmount ? W.RingTarget : amount == W.PhaseAmount ? W.PhaseTarget : amount == W.PositionAmount ? W.PositionTarget : W.FilterFmTarget;
            Setup none = With(Rich(), (other, 0.3f), (other == W.PhaseAmount ? W.PhaseTarget : W.RingTarget, 1f));
            Setup zero = With(none, (target, 0f), (amount, 0f));
            Setup half = With(none, (target, 0f), (amount, 0.5f));
            float[] a = Left(none, TwoNotes(), frames);
            Assert.That(Left(zero, TwoNotes(), frames), Is.EqualTo(a), amount + " at 0");
            float[] h = Left(half, TwoNotes(), frames);
            Assert.That(h, Is.Not.EqualTo(a), amount + " at 0.5");
            Assert.That(h.All(float.IsFinite));
        }

        [Test] // Phase 5, M7
        public void FeedbackAtZeroEqualsNone()
        {
            int frames = Sr / 2;
            float[] none = Left(Rich(), TwoNotes(), frames);
            Assert.That(Left(With(Rich(), (W.FeedbackBalance, 0.6f), (W.FeedbackAmount, 0f)), TwoNotes(), frames), Is.EqualTo(none));
            float[] some = Left(With(Rich(), (W.FeedbackBalance, 0.6f), (W.FeedbackAmount, 0.5f)), TwoNotes(), frames);
            Assert.That(some, Is.Not.EqualTo(none));
            Assert.That(some.All(float.IsFinite));
        }

        /// <summary>Each insert, of each type, at each place, at amount 0 equals no insert (with feedback on, so the feedback place is heard); at 0.5 it differs.</summary>
        [Test] // Phase 5, M7
        public void InsertAtZeroEqualsNone([Values(0, 1)] int insert, [Values] InsertPlace place, [Values(InsertType.Drive, InsertType.Fold, InsertType.Crush)] InsertType type)
        {
            int frames = Sr / 4;
            Setup none = With(Rich(), (W.FeedbackAmount, 0.3f), (W.FeedbackBalance, 0.5f));
            W first = WavetableParameters.Insert(insert, W.Insert1Type);
            Setup zero = With(none, (first, (int)type), (first + 1, (int)place), (first + 2, 0f), (first + 3, 1f));
            Setup half = With(zero, (first + 2, 0.5f));
            float[] a = Left(none, TwoNotes(), frames);
            Assert.That(Left(zero, TwoNotes(), frames), Is.EqualTo(a));
            float[] h = Left(half, TwoNotes(), frames);
            Assert.That(h, Is.Not.EqualTo(a));
            Assert.That(h.All(float.IsFinite));
        }

        // ------------------------------------------------------------------ filter FM

        [Test] // Phase 5, M7
        public void TheCheapTangentIsCloseToTheTangent()
        {
            double worst131 = 0, worst143 = 0;
            for (int i = 1; i <= 1430; i++)
            {
                float x = i * 0.001f;
                double e = Math.Abs(FilterState.Tan(x) / Math.Tan(x) - 1);
                if (x <= 1.31f) worst131 = Math.Max(worst131, e);
                worst143 = Math.Max(worst143, e);
            }
            Debug.Log(Inv($"P5M7 Padé tangent: largest relative error {worst131:E2} up to 1.31 (20 kHz at 48 kHz), {worst143:E2} up to 1.43 (20 kHz at 44.1 kHz)"));
            Assert.That(worst131, Is.LessThan(2e-4));
            Assert.That(worst143, Is.LessThan(1e-3));
        }

        /// <summary>
        /// The modulated filter at a scale s is the filter set to the cutoff times s, within the
        /// cheap tangent's error: per type, on white noise, against the primitive's own coefficients.
        /// </summary>
        [Test] // Phase 5, M7
        public void ModulatedFilterIsTheFilterAtTheScaledCutoff([Values(WavetableFilterType.LowPass12, WavetableFilterType.LowPass24, WavetableFilterType.BandPass,
            WavetableFilterType.HighPass, WavetableFilterType.Notch, WavetableFilterType.Drive)] WavetableFilterType type, [Values(2.5f, 25f)] float scale)
        {
            const float cutoff = 700f, q = 4f, feedback = 2f, drive = 3f;
            using var combMemory = new NativeFloats(CombFilter.BufferLength);
            var state = new FilterState();
            state.Init(Sr, combMemory.Pointer);
            var control = new FilterControl { type = type, cutoffHz = cutoff, cutoffFrom = cutoff, driveFrom = drive, driveTo = drive };
            float k = 1f / q;
            control.from = control.to = type == WavetableFilterType.LowPass24 ? new float4(0f, 0f, feedback, 0f) : new float4(k, 0f, 0f, 0f);
            var svf = new StateVariableFilter();
            var ladder = new LadderFilter();
            var driven = new DriveFilter();
            svf.Init(Sr);
            ladder.Init(Sr);
            driven.Init(Sr);
            driven.mode = SvfMode.LowPass;
            svf.SetCoefficients(cutoff * scale, q);
            ladder.SetCoefficients(cutoff * scale, feedback);
            driven.SetCoefficients(cutoff * scale, q);
            driven.SetDrive(drive);
            state.drive.SetDrive(drive);
            var noise = new WhiteNoise();
            noise.Init(7);
            double worst = 0, peak = 0;
            for (int i = 0; i < Sr / 10; i++)
            {
                float x = noise.Next() * 0.5f;
                float y = state.NextModulated(ref control, x, 1f, scale, math.PI / Sr);
                float e;
                switch (type)
                {
                    case WavetableFilterType.LowPass24: e = ladder.Next(x + 1e-18f); break;
                    case WavetableFilterType.Drive: e = driven.Next(x); break;
                    default:
                        svf.Next(x + 1e-18f, out float low, out float band, out float high);
                        e = type == WavetableFilterType.LowPass12 ? low : type == WavetableFilterType.BandPass ? band : type == WavetableFilterType.HighPass ? high : low + high;
                        break;
                }
                worst = Math.Max(worst, Math.Abs(y - e));
                peak = Math.Max(peak, Math.Abs(e));
            }
            Debug.Log(Inv($"P5M7 modulated {type} at {cutoff * scale:F0} Hz against the primitive: largest difference {worst:E2}, peak {peak:F3}"));
            Assert.That(worst, Is.LessThan(2e-3 * peak));
        }

        // ------------------------------------------------------------------ the bound

        static readonly WavetableFilterType[] Types =
        {
            WavetableFilterType.LowPass12, WavetableFilterType.LowPass24, WavetableFilterType.BandPass, WavetableFilterType.HighPass,
            WavetableFilterType.Notch, WavetableFilterType.Comb, WavetableFilterType.Drive, WavetableFilterType.Off,
        };

        /// <summary>
        /// Plan §5.6's bound: unison 4, both filters of one type at full resonance, feedback 1, both
        /// inserts at full drive (a drive and a fold, at places that turn with <paramref name="variant"/>),
        /// every modulation amount at 1, three warps at 1, the noise, tables <paramref name="table"/> and two others.
        /// </summary>
        static Setup BoundSetup(int table, int tableCount, WavetableFilterType type, int variant) => new Setup
        {
            [W.Osc1Table] = table, [W.Osc2Table] = (table + 5) % tableCount, [W.Osc3Table] = (table + 11) % tableCount,
            [W.Osc2Level] = 1f, [W.Osc3Level] = 1f, [W.Osc1Position] = 0.5f, [W.Osc2Position] = 1f,
            [W.Osc1Warp] = (int)WarpMode.Bend, [W.Osc1WarpAmount] = 1f, [W.Osc2Warp] = (int)WarpMode.Sync, [W.Osc2WarpAmount] = 1f,
            [W.Osc3Warp] = (int)WarpMode.Squeeze, [W.Osc3WarpAmount] = 1f, [W.Osc2Balance] = 1f, [W.Osc3Balance] = 0.5f,
            [W.NoiseLevel] = 1f, [W.NoiseBalance] = 0.5f,
            [W.ModOscPitch] = variant % 2 == 0 ? 0f : 19f, [W.ModOscFixed] = variant % 3 == 2 ? 1f : 0f, [W.ModOscFixedHz] = 8000f,
            [W.RingTarget] = variant % 3, [W.PhaseTarget] = (variant + 1) % 3, [W.PositionTarget] = (variant + 2) % 3, [W.FilterFmTarget] = variant % 2,
            [W.RingAmount] = 1f, [W.PhaseAmount] = 1f, [W.PositionAmount] = 1f, [W.FilterFmAmount] = 1f,
            [W.Filter1Type] = (int)type, [W.Filter2Type] = (int)type, [W.Filter1Resonance] = 1f, [W.Filter2Resonance] = 1f,
            [W.Filter1Cutoff] = 400f, [W.Filter2Cutoff] = 3000f, [W.Filter1KeyTrack] = 1f, [W.FilterSerial] = variant % 2,
            [W.FeedbackAmount] = 1f, [W.FeedbackBalance] = 0.5f,
            [W.Insert1Type] = (int)InsertType.Drive, [W.Insert1Place] = variant % 4, [W.Insert1Amount] = 1f,
            [W.Insert2Type] = (int)InsertType.Fold, [W.Insert2Place] = (variant + 2) % 4, [W.Insert2Amount] = 1f,
            [W.UnisonVoices] = 4, [W.UnisonDetuneCents] = 50f, [W.UnisonPositionSpread] = 1f,
        };

        static List<SynthEvent> EightAtFullVelocity()
        {
            var e = new List<SynthEvent>();
            int[] pitches = { 24, 36, 43, 48, 60, 72, 84, 96 };
            for (int n = 0; n < 8; n++) e.Add(SynthEvent.NoteOn(n * 7, n + 1, pitches[n], 1f));
            return e;
        }

        struct Bound
        {
            public string name;
            public bool finite;
            public float peak;
        }

        static Bound RunBound(WavetableDescriptor[] bank, int table, WavetableFilterType type, int variant, int seconds, bool limiter)
        {
            var (left, right) = Render(bank, BoundSetup(table, bank.Length, type, variant), EightAtFullVelocity(), seconds * Sr, limiter: limiter);
            bool finite = true;
            float peak = 0f;
            for (int i = 0; i < left.Length; i++)
            {
                if (!float.IsFinite(left[i]) || !float.IsFinite(right[i])) finite = false;
                else peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
            }
            return new Bound { name = Inv($"{type}, table {table}, variant {variant}"), finite = finite, peak = peak };
        }

        static void CheckBounds(List<Bound> withLimiter, List<Bound> without, string what)
        {
            float ceiling = math.pow(10f, PeakLimiter.DefaultCeilingDb / 20f);
            Bound loudest = withLimiter.OrderByDescending(b => b.peak).First();
            Bound open = without.OrderByDescending(b => b.peak).First();
            Debug.Log(Inv($"P5M7 bound ({what}): {withLimiter.Count} runs with the limiter, largest peak {loudest.peak:F4} ({20 * Math.Log10(loudest.peak):F2} dBFS, {loudest.name}); ") +
                      Inv($"{without.Count} without, largest peak {open.peak:F2} ({20 * Math.Log10(open.peak):F1} dBFS, {open.name}); every sample finite: {withLimiter.Concat(without).All(b => b.finite)}"));
            foreach (Bound b in withLimiter.Concat(without)) Assert.That(b.finite, b.name + " is finite");
            foreach (Bound b in withLimiter) Assert.That(b.peak, Is.LessThanOrEqualTo(ceiling * 1.0001f), b.name + " under -1 dBFS");
        }

        /// <summary>The bound, short: each filter type once, one second, with and without the limiter.</summary>
        [Test] // Phase 5, M7
        public void TheBoundHoldsForOneSecondInEveryFilterType()
        {
            var withLimiter = new List<Bound>();
            var without = new List<Bound>();
            for (int t = 0; t < Types.Length; t++)
            {
                withLimiter.Add(RunBound(_bank.Bank, t % 3, Types[t], t, 1, true));
                without.Add(RunBound(_bank.Bank, t % 3, Types[t], t, 1, false));
            }
            CheckBounds(withLimiter, without, "one second, three tables");
        }

        /// <summary>
        /// Plan §5.6's bound in full: each of the sixteen factory tables in each filter type, ten
        /// seconds, with the limiter; without it, each type on one table (the peak is reported).
        /// About 140 renders, run on several threads.
        /// </summary>
        [Test, Explicit, Category("SoundLong"), Timeout(3600000)]
        public void TheBoundHoldsForTenSecondsOnEveryTableInEveryFilterType()
        {
            string[] names = WavetableBuilderTests.FactoryRecipes().Select(r => r.recipe.name).ToArray();
            using (var all = new WavetableTestBank(names))
            {
                var jobs = new List<(int table, int type, bool limiter)>();
                for (int type = 0; type < Types.Length; type++)
                {
                    for (int table = 0; table < names.Length; table++) jobs.Add((table, type, true));
                    jobs.Add((type * 2, type, false));
                }
                var results = new Bound[jobs.Count];
                Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
                    j => results[j] = RunBound(all.Bank, jobs[j].table, Types[jobs[j].type], jobs[j].table + jobs[j].type, 10, jobs[j].limiter));
                var withLimiter = new List<Bound>();
                var without = new List<Bound>();
                for (int j = 0; j < jobs.Count; j++) (jobs[j].limiter ? withLimiter : without).Add(results[j]);
                CheckBounds(withLimiter, without, "ten seconds, sixteen tables");
            }
        }

        // ------------------------------------------------------------------ Typical: aliasing and cost

        /// <summary>
        /// Plan §5.6's Typical configuration, without its effects (M9): a warp on two oscillators,
        /// phase modulation of the third, the ladder and a band-pass in series, one insert.
        /// </summary>
        public static Setup TypicalSetup() => new Setup
        {
            [W.Osc1Table] = 1, [W.Osc1Position] = 0.4f, [W.Osc1Warp] = (int)WarpMode.Bend, [W.Osc1WarpAmount] = 0.5f,
            [W.Osc2Level] = 0.7f, [W.Osc2Table] = 2, [W.Osc2Position] = 0.6f, [W.Osc2Warp] = (int)WarpMode.Mirror, [W.Osc2WarpAmount] = 0.4f, [W.Osc2Pitch] = 12f,
            [W.Osc3Level] = 0.5f, [W.Osc3Table] = 0, [W.Osc3Position] = 0.7f, [W.Osc3Pitch] = -12f,
            [W.PhaseTarget] = 2, [W.PhaseAmount] = 0.15f, [W.ModOscPitch] = 0f,
            [W.Filter1Type] = (int)WavetableFilterType.LowPass24, [W.Filter1Cutoff] = 3000f, [W.Filter1Resonance] = 0.4f,
            [W.Filter2Type] = (int)WavetableFilterType.BandPass, [W.Filter2Cutoff] = 1500f, [W.Filter2Resonance] = 0.3f, [W.FilterSerial] = 1f,
            [W.Insert1Type] = (int)InsertType.Drive, [W.Insert1Place] = (int)InsertPlace.AfterFilters, [W.Insert1Amount] = 0.3f,
        };

        /// <summary>The oversampled aliasing measure (§5.1) of Typical, one note held, at notes 48, 72 and 84; reported.</summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(1800000)] // Phase 5, M7
        public void TypicalAliasing()
        {
            const int start = 9600;
            int end = start + Spectrum.AliasingFftSize;
            var lines = new List<string>();
            Setup open = With(TypicalSetup(), (W.Filter1Type, 0f), (W.Filter2Type, 0f));
            foreach (int note in new[] { 48, 72, 84 })
            {
                foreach ((string name, Setup setup) in new[]
                {
                    ("Typical", TypicalSetup()), ("filters open", open),
                    ("filters open, no insert", With(open, (W.Insert1Amount, 0f))),
                    ("filters open, no insert, no phase modulation", With(open, (W.Insert1Amount, 0f), (W.PhaseAmount, 0f))),
                    ("filters open, no insert, no phase modulation, no warp", With(open, (W.Insert1Amount, 0f), (W.PhaseAmount, 0f), (W.Osc1WarpAmount, 0f), (W.Osc2WarpAmount, 0f))),
                    ("filters open, phase modulation alone (oscillator 3)", With(open, (W.Insert1Amount, 0f), (W.Osc1Level, 0f), (W.Osc2Level, 0f))),
                    ("filters open, the insert alone on oscillator 3", With(open, (W.PhaseAmount, 0f), (W.Osc1Level, 0f), (W.Osc2Level, 0f))),
                })
                {
                    var e48 = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, note, 0.8f) };
                    var e192 = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, note, 0.8f) };
                    var (l48, r48) = Render(_bank.Bank, setup, e48, end);
                    var (l192, r192) = Render(_bank.Bank, setup, e192, OversampledAliasing.ReferenceFrames(end), 4 * Sr);
                    float[] mid48 = l48.Zip(r48, (a, b) => 0.5f * (a + b)).ToArray();
                    float[] mid192 = l192.Zip(r192, (a, b) => 0.5f * (a + b)).ToArray();
                    OversampledAliasing.Result result = OversampledAliasing.Measure(mid48, mid192, start);
                    lines.Add(Inv($"{name}, note {note}: {result}"));
                }
            }
            Debug.Log("P5M7 aliasing (oversampled reference, offline, 48 kHz):\n" + string.Join("\n", lines));
        }

        /// <summary>Typical's cost (without effects) and the cost of filter FM, eight notes held, the render calls alone; reported.</summary>
        [Test, Explicit, Category("SoundPerformance"), Timeout(1800000)]
        public void TypicalAndFilterFmCost()
        {
            List<SynthEvent> eight = WavetableSynthTests.EightHeld();
            Setup plain = WavetableSynthTests.PlainSetup();
            var rows = new List<(string, Setup)>
            {
                ("Plain", plain),
                ("Plain, modulation oscillator running (ring at 0.01)", With(plain, (W.RingAmount, 0.01f))),
                ("Plain, filter FM on filter 1", With(plain, (W.FilterFmAmount, 0.5f), (W.FilterFmTarget, 0f))),
                ("Plain, filter FM on filter 1, ladder", With(plain, (W.FilterFmAmount, 0.5f), (W.Filter1Type, (int)WavetableFilterType.LowPass24))),
                ("Plain, feedback 0.5", With(plain, (W.FeedbackAmount, 0.5f))),
                ("Plain, a drive insert after the filters", With(plain, (W.Insert1Type, (int)InsertType.Drive), (W.Insert1Place, (int)InsertPlace.AfterFilters), (W.Insert1Amount, 0.5f))),
                ("Plain, a drive insert before the filters", With(plain, (W.Insert1Type, (int)InsertType.Drive), (W.Insert1Place, (int)InsertPlace.BeforeFilters), (W.Insert1Amount, 0.5f))),
                ("Typical (no effects)", TypicalSetup()),
            };
            var lines = new List<string>();
            foreach (var (name, setup) in rows)
            {
                double perSecond = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, setup, eight);
                lines.Add(Inv($"{name}: {perSecond * 1e9 / Sr / 8:F1} ns per note-sample, {1 / perSecond:F1} times real time"));
            }
            Debug.Log("P5M7 cost (eight notes held, offline, Editor, render calls alone, best of three 5 s runs):\n" + string.Join("\n", lines));
        }
    }
}
