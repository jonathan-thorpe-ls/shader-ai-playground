// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M12: the scraped resonator). The free bar's
// ratios checked here (1, 2.7565, 5.4039, 8.9330, 13.3443) are the textbook values of the
// Euler-Bernoulli free-free beam, (β_k / β_1)², written out independently of the engine's table.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Debug = UnityEngine.Debug;
using R = Sonosthesia.Sound.Engine.ResonatorParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// <see cref="ScrapedResonator"/> (phase 4 plan §5.6, M12), offline through its Burst entry
    /// point: one test per parameter, the bodies' spectra, contacts, strikes, streams (Z5, Z6),
    /// the bound of rule 8, the state, block-size invariance, allocation and cost.
    /// </summary>
    public unsafe class ScrapedResonatorTests
    {
        const int Sr = 48000;
        const int Block = ScrapedResonator.ControlBlockFrames;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static double MidiHz(double note) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0);

        /// <summary>Settings applied with <see cref="ScrapedResonator.Initialise"/> before rendering; reverb off unless given.</summary>
        sealed class Setup : Dictionary<R, float>
        {
            public Setup() => this[R.ReverbMix] = 0f;
        }

        sealed class Render
        {
            public float[] left, right;
            public List<VoiceEvent> voiceEvents = new List<VoiceEvent>();
            public float[] Mid()
            {
                var m = new float[left.Length];
                for (int i = 0; i < m.Length; i++) m[i] = 0.5f * (left[i] + right[i]);
                return m;
            }
        }

        /// <summary>Renders the events as a host would, in host blocks; <paramref name="perBlock"/> is called after each host block.</summary>
        static Render Run(Setup setup, IEnumerable<SynthEvent> events, int frames, int hostBlock = 256, bool limiter = false,
            Action<IntPtr> configure = null, Action<IntPtr, long> perBlock = null)
        {
            ScrapedResonator* s = ScrapedResonator.Create(Sr);
            try
            {
                s->limiterOn = limiter;
                if (setup != null)
                    foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
                configure?.Invoke((IntPtr)s);
                var result = new Render { left = new float[frames], right = new float[frames] };
                SynthEvent[] sorted = events.OrderBy(e => e.time).ToArray();
                int next = 0;
                fixed (float* l = result.left)
                fixed (float* r = result.right)
                {
                    for (int offset = 0; offset < frames; offset += hostBlock)
                    {
                        int n = Math.Min(hostBlock, frames - offset);
                        long end = s->Frame + n;
                        while (next < sorted.Length && sorted[next].time < end) s->Enqueue(sorted[next++]);
                        ScrapedResonatorBurst.RenderStereo(s, l + offset, r + offset, n);
                        int ready = s->SortReadyVoiceEvents();
                        for (int i = 0; i < ready; i++) result.voiceEvents.Add(s->ReadyVoiceEvent(i));
                        s->ConsumeVoiceEvents(ready);
                        perBlock?.Invoke((IntPtr)s, s->Frame);
                    }
                }
                return result;
            }
            finally { ScrapedResonator.Destroy(s); }
        }

        /// <summary>The frequency and magnitude of the strongest bin within ±<paramref name="tolerance"/> of <paramref name="hz"/>, interpolated (parabola on the log magnitudes).</summary>
        static (double hz, double magnitude) PeakNear(double[] magnitudes, int n, double hz, double tolerance = 0.03)
        {
            double binHz = (double)Sr / n;
            int lo = Math.Max(1, (int)Math.Floor(hz * (1 - tolerance) / binHz));
            int hi = Math.Min(magnitudes.Length - 2, (int)Math.Ceiling(hz * (1 + tolerance) / binHz));
            int best = lo;
            for (int i = lo; i <= hi; i++) if (magnitudes[i] > magnitudes[best]) best = i;
            double a = Math.Log(magnitudes[best - 1] + 1e-300), b = Math.Log(magnitudes[best] + 1e-300), c = Math.Log(magnitudes[best + 1] + 1e-300);
            double denominator = a - 2 * b + c;
            double p = denominator == 0 ? 0 : 0.5 * (a - c) / denominator;
            return ((best + p) * binHz, Math.Exp(b - 0.25 * (a - c) * p));
        }

        static double[] SpectrumOf(float[] x, int start, int n) => Spectrum.Magnitudes(new ReadOnlySpan<float>(x, start, n), n);

        static double Db(double ratio) => 20 * Math.Log10(Math.Max(ratio, 1e-300));

        static SynthEvent Strike(long t, float position = 0.13f, float strength = 1f) => ResonatorEvents.Strike(t, position, strength);

        /// <summary>A mode's decay time from its magnitude in two windows <paramref name="gapSeconds"/> apart (the window cancels).</summary>
        static double MeasuredT60(float[] x, double hz, double fromSeconds, double gapSeconds, int n = 8192)
        {
            var (_, m1) = PeakNear(SpectrumOf(x, (int)(fromSeconds * Sr), n), n, hz);
            var (_, m2) = PeakNear(SpectrumOf(x, (int)((fromSeconds + gapSeconds) * Sr), n), n, hz);
            double dbPerSecond = (Db(m1) - Db(m2)) / gapSeconds;
            return 60.0 / dbPerSecond;
        }

        // One test per parameter.

        [Test, Category("P4M12")]
        public void Tune()
        {
            foreach (float tune in new[] { 45f, 57f, 33.5f })
            {
                var setup = new Setup { [R.Tune] = tune, [R.Modes] = 4 };
                float[] x = Run(setup, new[] { Strike(0) }, 1 << 16).Mid();
                const int n = 1 << 16;
                double expected = MidiHz(tune);
                var (hz, _) = PeakNear(SpectrumOf(x, 0, n), n, expected);
                Debug.Log(Inv($"P4M12 Tune {tune}: lowest peak {hz:F3} Hz, expected {expected:F3} Hz"));
                Assert.That(hz / expected, Is.EqualTo(1.0).Within(0.002));
            }
        }

        [Test, Category("P4M12")]
        public void Shape()
        {
            // Shape 0: whole multiples; 1: the free bar; 2: the plate, sides 1 and 1.3, computed here.
            var plate = new List<double>();
            for (int m = 1; m <= 8; m++)
                for (int k = 1; k <= 8; k++)
                    plate.Add(m * m + k * k / (1.3 * 1.3));
            plate.Sort();
            var expectedRatios = new Dictionary<int, double[]>
            {
                [0] = new double[] { 1, 2, 3, 4, 5, 6, 7, 8 },
                [1] = new[] { 1, 2.7565, 5.4039, 8.9330, 13.3443 },
                [2] = plate.Take(8).Select(v => v / plate[0]).ToArray(),
            };
            const int n = 1 << 17;
            double f0 = MidiHz(45);
            foreach (var kv in expectedRatios)
            {
                var setup = new Setup { [R.Tune] = 45, [R.Shape] = kv.Key, [R.Modes] = 8, [R.Damping] = 0, [R.DecaySeconds] = 3 };
                float[] x = Run(setup, new[] { Strike(0, 0.13f) }, n).Mid();
                double[] spectrum = SpectrumOf(x, 0, n);
                double worst = 0;
                for (int k = 0; k < kv.Value.Length; k++)
                {
                    double expected = f0 * kv.Value[k];
                    var (hz, _) = PeakNear(spectrum, n, expected, 0.004);
                    worst = Math.Max(worst, Math.Abs(hz / expected - 1));
                }
                Debug.Log(Inv($"P4M12 Shape {kv.Key}: {kv.Value.Length} peaks, worst deviation from the expected ratios {100 * worst:F4} %"));
                Assert.That(worst, Is.LessThan(0.002), "shape " + kv.Key);
            }
        }

        [Test, Category("P4M12")]
        public void Modes()
        {
            const int n = 1 << 15;
            double f0 = MidiHz(45);
            double Level(int modes, double hz)
            {
                var setup = new Setup { [R.Tune] = 45, [R.Modes] = modes };
                double[] spectrum = SpectrumOf(Run(setup, new[] { Strike(0, 0.13f) }, n).Mid(), 0, n);
                return Db(PeakNear(spectrum, n, hz, 0.01).magnitude / PeakNear(spectrum, n, f0, 0.01).magnitude);
            }
            double fifthWith4 = Level(4, 5 * f0), fifthWith8 = Level(8, 5 * f0);
            Debug.Log(Inv($"P4M12 Modes: the fifth mode against the first, 4 modes {fifthWith4:F1} dB, 8 modes {fifthWith8:F1} dB"));
            Assert.That(fifthWith8, Is.GreaterThan(-20));
            Assert.That(fifthWith4, Is.LessThan(-80));
        }

        [Test, Category("P4M12")]
        public void DecaySeconds()
        {
            foreach (float decay in new[] { 1f, 4f })
            {
                var setup = new Setup { [R.Tune] = 45, [R.Modes] = 4, [R.Damping] = 0, [R.DecaySeconds] = decay };
                float[] x = Run(setup, new[] { Strike(0) }, 2 * Sr).Mid();
                double t60 = MeasuredT60(x, MidiHz(45), 0.1, decay < 2 ? 0.3 : 0.8);
                Debug.Log(Inv($"P4M12 DecaySeconds {decay}: the lowest mode's T60 {t60:F4} s"));
                Assert.That(t60 / decay, Is.EqualTo(1.0).Within(0.02));
            }
        }

        [Test, Category("P4M12")]
        public void Damping()
        {
            var setup = new Setup { [R.Tune] = 45, [R.Modes] = 4, [R.Damping] = 0.5f, [R.DecaySeconds] = 3 };
            float[] x = Run(setup, new[] { Strike(0) }, 2 * Sr).Mid();
            for (int k = 1; k <= 4; k++)
            {
                double expected = 3.0 * Math.Pow(k, -2 * 0.5);
                double t60 = MeasuredT60(x, k * MidiHz(45), 0.1, 0.3);
                Debug.Log(Inv($"P4M12 Damping 0.5: mode {k} T60 {t60:F4} s, expected {expected:F4} s"));
                Assert.That(t60 / expected, Is.EqualTo(1.0).Within(0.02), "mode " + k);
            }
        }

        [Test, Category("P4M12")]
        public void Brightness()
        {
            const int n = 1 << 15;
            double f0 = MidiHz(45);
            double SecondOverFirst(float brightness)
            {
                var setup = new Setup { [R.Tune] = 45, [R.Modes] = 8, [R.Brightness] = brightness };
                double[] s = SpectrumOf(Run(setup, new[] { Strike(0) }, n).Mid(), 0, n);
                return Db(PeakNear(s, n, 2 * f0, 0.01).magnitude / PeakNear(s, n, f0, 0.01).magnitude);
            }
            double minus = SecondOverFirst(-1), flat = SecondOverFirst(0), plus = SecondOverFirst(1);
            Debug.Log(Inv($"P4M12 Brightness: the second mode against the first, -1: {minus - flat:F3} dB, +1: {plus - flat:F3} dB (relative to 0)"));
            Assert.That(plus - flat, Is.EqualTo(6.02).Within(0.2));
            Assert.That(minus - flat, Is.EqualTo(-6.02).Within(0.2));
        }

        static List<SynthEvent> Scrape(int id, float position, float speed, float pressure = 1f, long t = 0) => new List<SynthEvent>
        {
            ResonatorEvents.ContactOn(t, id, position, pressure),
            ResonatorEvents.Contact(t, id, ContactParam.Speed, speed, 0),
        };

        [Test, Category("P4M12")]
        public void Roughness()
        {
            // Speed 0.25: noise held at 240 Hz. Coarse (1) takes the excitation of the sixth mode (660 Hz) down against the first's.
            double f0 = MidiHz(45);
            double SixthOverFirst(float roughness)
            {
                var setup = new Setup { [R.Tune] = 45, [R.Modes] = 8, [R.Roughness] = roughness, [R.Damping] = 0 };
                float[] x = Run(setup, Scrape(1, 0.13f, 0.25f), 4 * Sr).Mid();
                double[] power = SignalAnalysis.PowerSpectrum(new ReadOnlySpan<float>(x, Sr / 2, x.Length - Sr / 2), 8192);
                double Band(double hz)
                {
                    int centre = (int)Math.Round(hz * 8192 / Sr);
                    double sum = 0;
                    for (int i = centre - 3; i <= centre + 3; i++) sum += power[i];
                    return sum;
                }
                return 10 * Math.Log10(Band(6 * f0) / Band(f0));
            }
            double smooth = SixthOverFirst(0), coarse = SixthOverFirst(1);
            Debug.Log(Inv($"P4M12 Roughness: the sixth mode's power against the first, smooth {smooth:F1} dB, coarse {coarse:F1} dB"));
            Assert.That(coarse, Is.LessThan(smooth - 6));
        }

        [Test, Category("P4M12")]
        public void Hardness()
        {
            const int n = 1 << 15;
            double f0 = MidiHz(45);
            double EighthOverFirst(float hardness)
            {
                var setup = new Setup { [R.Tune] = 45, [R.Modes] = 8, [R.Hardness] = hardness };
                double[] s = SpectrumOf(Run(setup, new[] { Strike(0, 0.07f) }, n).Mid(), 0, n);
                return Db(PeakNear(s, n, 8 * f0, 0.01).magnitude / PeakNear(s, n, f0, 0.01).magnitude);
            }
            double soft = EighthOverFirst(0), hard = EighthOverFirst(1);
            Debug.Log(Inv($"P4M12 Hardness: the eighth mode against the first, soft (5 ms) {soft:F1} dB, hard (0.2 ms) {hard:F1} dB"));
            Assert.That(hard - soft, Is.GreaterThan(20));
        }

        [Test, Category("P4M12")]
        public void Width()
        {
            const int n = 1 << 15;
            Render narrow = Run(new Setup { [R.Width] = 0 }, new[] { Strike(0) }, n);
            Assert.That(narrow.left, Is.EqualTo(narrow.right), "width 0: both channels the same");
            Render wide = Run(new Setup { [R.Width] = 1, [R.Tune] = 45 }, new[] { Strike(0) }, n);
            double f0 = MidiHz(45);
            double[] l = SpectrumOf(wide.left, 0, n), r = SpectrumOf(wide.right, 0, n);
            double firstRight = Db(PeakNear(r, n, f0, 0.01).magnitude / PeakNear(l, n, f0, 0.01).magnitude);
            double secondLeft = Db(PeakNear(l, n, 2 * f0, 0.01).magnitude / PeakNear(r, n, 2 * f0, 0.01).magnitude);
            Debug.Log(Inv($"P4M12 Width 1: the first mode right against left {firstRight:F1} dB, the second left against right {secondLeft:F1} dB"));
            Assert.That(firstRight, Is.LessThan(-60));
            Assert.That(secondLeft, Is.LessThan(-60));
        }

        static double Rms(float[] x, double fromSeconds, double toSeconds) =>
            SignalAnalysis.Rms(new ReadOnlySpan<float>(x, (int)(fromSeconds * Sr), (int)((toSeconds - fromSeconds) * Sr)));

        [Test, Category("P4M12")]
        public void ReverbMix()
        {
            Render dry = Run(new Setup { [R.DecaySeconds] = 0.1f, [R.ReverbMix] = 0f }, new[] { Strike(0) }, 2 * Sr);
            Render wet = Run(new Setup { [R.DecaySeconds] = 0.1f, [R.ReverbMix] = 0.5f }, new[] { Strike(0) }, 2 * Sr);
            double dryTail = Rms(dry.Mid(), 1.0, 1.5), wetTail = Rms(wet.Mid(), 1.0, 1.5);
            Debug.Log(Inv($"P4M12 ReverbMix: RMS from 1 s to 1.5 s after a strike on a 0.1 s body, mix 0 {dryTail:E2}, mix 0.5 {wetTail:E2}"));
            Assert.That(dryTail, Is.EqualTo(0.0), "mix 0: no reverb, the body long silent");
            Assert.That(wetTail, Is.GreaterThan(1e-6));
        }

        [Test, Category("P4M12")]
        public void ReverbDecaySeconds()
        {
            double Tail(float seconds) => Rms(Run(new Setup { [R.DecaySeconds] = 0.1f, [R.ReverbMix] = 0.5f, [R.ReverbDecaySeconds] = seconds },
                new[] { Strike(0) }, 3 * Sr).Mid(), 1.5, 2.0);
            double shortTail = Tail(0.5f), longTail = Tail(5f);
            Debug.Log(Inv($"P4M12 ReverbDecaySeconds: RMS from 1.5 s to 2 s, 0.5 s {shortTail:E2}, 5 s {longTail:E2} ({Db(longTail / shortTail):F1} dB)"));
            Assert.That(Db(longTail / shortTail), Is.GreaterThan(20));
        }

        [Test, Category("P4M12")]
        public void MasterGainDb()
        {
            var events = new List<SynthEvent>(Scrape(1, 0.3f, 0.6f)) { Strike(1000) };
            Render loud = Run(new Setup { [R.MasterGainDb] = -12 }, events, Sr / 2);
            Render soft = Run(new Setup { [R.MasterGainDb] = -24 }, events, Sr / 2);
            double ratio = Math.Pow(10, -12 / 20.0), worst = 0, peak = 0;
            for (int i = 0; i < loud.left.Length; i++)
            {
                worst = Math.Max(worst, Math.Abs(soft.left[i] - loud.left[i] * ratio));
                peak = Math.Max(peak, Math.Abs(loud.left[i]));
            }
            Debug.Log(Inv($"P4M12 MasterGainDb: -24 against -12 dB, largest difference from 10^(-12/20) {worst:E2} (peak {peak:F4})"));
            Assert.That(peak, Is.GreaterThan(1e-3));
            Assert.That(worst, Is.LessThan(1e-6 * Math.Max(1.0, peak) + 1e-7));
        }

        // Contacts and strikes.

        [Test, Category("P4M12")]
        public void ContactAtTheMiddleOfTheStringLeavesTheEvenModesSilent()
        {
            var setup = new Setup { [R.Tune] = 45, [R.Modes] = 8 };
            var peaks = new float[8];
            Run(setup, Scrape(1, 0.5f, 0.5f), Sr, perBlock: (p, frame) =>
            {
                var s = (ScrapedResonator*)p;
                if (frame <= Sr / 2) { s->TakeModePeaks(); return; }
                for (int k = 0; k < 8; k++) peaks[k] = Math.Max(peaks[k], s->ModePeak(k));
            });
            float oddLowest = float.MaxValue, evenHighest = 0;
            for (int k = 0; k < 8; k++)
            {
                if ((k & 1) == 0) oddLowest = Math.Min(oddLowest, peaks[k]); // modes 1, 3, 5, 7
                else evenHighest = Math.Max(evenHighest, peaks[k]);
            }
            Debug.Log(Inv($"P4M12 contact at 0.5: odd modes' lowest peak {oddLowest:E2}, even modes' highest {evenHighest:E2} ({Db(evenHighest / oddLowest):F1} dB)"));
            Assert.That(oddLowest, Is.GreaterThan(0f));
            Assert.That(Db(evenHighest / oddLowest), Is.LessThan(-30));
        }

        [Test, Category("P4M12")]
        public void StrikeStartsOnItsExactFrame([Values(37, 256)] int hostBlock)
        {
            foreach (long frame in new long[] { 1000, 1037, 4099 })
            {
                Render r = Run(new Setup(), new[] { Strike(frame) }, 8192, hostBlock);
                int first = Array.FindIndex(r.left, v => v != 0f);
                VoiceEvent struck = r.voiceEvents.Single(e => e.kind == VoiceEventKind.Struck);
                Assert.That(first, Is.EqualTo(frame), "first sound");
                Assert.That(struck.frame, Is.EqualTo(frame), "Struck event");
                Assert.That(struck.slot, Is.EqualTo(ScrapedResonator.ContactSlots));
                Assert.That(struck.value0, Is.EqualTo(0.13f));
            }
        }

        [Test, Category("P4M12")]
        public void FourContactsAreIndependent()
        {
            float[] positions = { 0.2f, 0.4f, 0.65f, 0.85f };
            float[] speeds = { 0.3f, 0.6f, 0.8f, 1f };
            // Each contact moves by its own stream. Alone, the others are present at speed 0 (silent), so slots and seeds match.
            List<SynthEvent> Events(int only)
            {
                var e = new List<SynthEvent>();
                for (int c = 0; c < 4; c++) e.Add(ResonatorEvents.ContactOn(0, c + 1, positions[c], 0.8f));
                for (int c = 0; c < 4; c++)
                {
                    if (only >= 0 && c != only) continue;
                    for (long t = 0; t < Sr; t += 800)
                    {
                        float u = (float)t / Sr;
                        e.Add(ResonatorEvents.Contact(t, c + 1, ContactParam.Speed, speeds[c] * (0.5f + 0.5f * (float)Math.Sin(2 * Math.PI * (c + 1) * u)), 800));
                        e.Add(ResonatorEvents.Contact(t, c + 1, ContactParam.Position, positions[c] + 0.1f * (float)Math.Sin(2 * Math.PI * u), 800));
                    }
                }
                return e;
            }
            Render all = Run(new Setup(), Events(-1), Sr);
            var sum = new double[Sr];
            for (int c = 0; c < 4; c++)
            {
                Render one = Run(new Setup(), Events(c), Sr);
                for (int i = 0; i < Sr; i++) sum[i] += one.left[i];
            }
            double worst = 0, peak = 0;
            for (int i = 0; i < Sr; i++)
            {
                worst = Math.Max(worst, Math.Abs(sum[i] - all.left[i]));
                peak = Math.Max(peak, Math.Abs(all.left[i]));
            }
            Debug.Log(Inv($"P4M12 four contacts: the sum of each alone against all four, largest difference {worst:E2} (peak {peak:F4})"));
            Assert.That(peak, Is.GreaterThan(1e-3));
            Assert.That(worst, Is.LessThan(1e-5 * peak));
        }

        [Test, Category("P4M12")]
        public void FifthContactTakesTheOldest()
        {
            var events = new List<SynthEvent>();
            for (int c = 0; c < 4; c++) events.AddRange(Scrape(c + 1, 0.2f * (c + 1), 0.5f, 1f, 100 * c));
            events.AddRange(Scrape(5, 0.5f, 0.5f, 1f, 1000));
            events.AddRange(Scrape(6, 0.5f, 0.5f, 1f, 3000));
            events.Add(ResonatorEvents.ContactOff(4000, 1)); // already taken: unmatched
            int activeAfterSteal = -1, activeAfterFade = -1;
            long unmatched = 0, steals = 0;
            Render r = Run(new Setup(), events, 8192, 32, perBlock: (p, frame) =>
            {
                var s = (ScrapedResonator*)p;
                if (frame == 1024) activeAfterSteal = s->ActiveContacts;
                if (frame == 2048) activeAfterFade = s->ActiveContacts;
                unmatched = s->VoiceEventsUnmatched;
                steals = s->Steals;
            });
            var stolen = r.voiceEvents.Where(e => e.kind == VoiceEventKind.Stolen).ToList();
            Assert.That(stolen.Select(e => e.voiceId), Is.EqualTo(new[] { 1, 2 }), "the oldest each time");
            Assert.That(stolen.Select(e => e.otherVoiceId), Is.EqualTo(new[] { 5, 6 }));
            Assert.That(stolen[0].frame, Is.EqualTo(1000));
            Assert.That(r.voiceEvents.Where(e => e.kind == VoiceEventKind.Ended).Select(e => e.voiceId), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(activeAfterSteal, Is.EqualTo(5), "the taken contact fades in its own slot");
            Assert.That(activeAfterFade, Is.EqualTo(4));
            Assert.That(steals, Is.EqualTo(2));
            Assert.That(unmatched, Is.EqualTo(1));
            long ended = r.voiceEvents.First(e => e.kind == VoiceEventKind.Ended).frame;
            Debug.Log(Inv($"P4M12 fifth contact: contact 1 taken at 1000, ended at {ended} (fade {ScrapedResonator.FadeSeconds * 1000:F0} ms)"));
            Assert.That(ended - 1000, Is.InRange(ScrapedResonator.FadeSeconds * Sr, ScrapedResonator.FadeSeconds * Sr + 2 * Block));
        }

        // Rule 8: bounded before any live run.

        static List<SynthEvent> Hammering(int frames)
        {
            var e = new List<SynthEvent>();
            float[] positions = { 0.13f, 0.37f, 0.61f, 0.89f };
            for (int c = 0; c < 4; c++) e.AddRange(Scrape(c + 1, positions[c], 1f, 1f));
            var rng = new System.Random(7);
            for (long t = 0; t < frames; t += Sr / 100) e.Add(Strike(t, (float)rng.NextDouble(), 1f));
            return e;
        }

        [Test, Category("P4M12")]
        public void OutputIsBoundedAtEveryExtreme()
        {
            int frames = 8 * Sr;
            List<SynthEvent> events = Hammering(frames);
            float worstWithout = 0, worstWith = 0;
            string worstCase = "";
            foreach (float shape in new[] { 0f, 1f, 2f })
            foreach (float decay in new[] { 0.1f, 20f })
            foreach (float brightness in new[] { -1f, 1f })
            {
                var setup = new Setup { [R.Shape] = shape, [R.DecaySeconds] = decay, [R.Brightness] = brightness, [R.ReverbMix] = 0.2f };
                Render without = Run(setup, events, frames);
                Render with = Run(setup, events, frames, limiter: true);
                float peakWithout = Math.Max(SignalAnalysis.Peak(without.left), SignalAnalysis.Peak(without.right));
                float peakWith = Math.Max(SignalAnalysis.Peak(with.left), SignalAnalysis.Peak(with.right));
                Debug.Log(Inv($"P4M12 bound: shape {shape}, decay {decay} s, brightness {brightness}: peak {peakWithout:F4} without the limiter, {peakWith:F4} with"));
                if (peakWithout > worstWithout) { worstWithout = peakWithout; worstCase = Inv($"shape {shape}, decay {decay}, brightness {brightness}"); }
                worstWith = Math.Max(worstWith, peakWith);
                Assert.That(float.IsNaN(peakWithout), Is.False);
            }
            Debug.Log(Inv($"P4M12 bound: worst peak {worstWithout:F4} ({Db(worstWithout):F1} dBFS) without the limiter ({worstCase}), {worstWith:F4} with, at the default -12 dB master"));
            Assert.That(worstWithout, Is.LessThan(1f), "four contacts at full speed and pressure and strikes every 10 ms stay under full scale");
            Assert.That(worstWith, Is.LessThan(1f));
        }

        // State.

        [Test, Category("P4M12")]
        public void StateFollowsTheSettings()
        {
            foreach (float shape in new[] { 0f, 0.5f, 1f, 1.5f, 2f })
            {
                ScrapedResonator* s = ScrapedResonator.Create(Sr);
                try
                {
                    s->Initialise(R.Tune, 50f);
                    s->Initialise(R.Shape, shape);
                    s->Initialise(R.Modes, 12f);
                    Assert.That(s->ModeCount, Is.EqualTo(12));
                    double f0 = MidiHz(50);
                    int lower = Math.Min(1, (int)Math.Floor(shape));
                    double t = shape - lower;
                    for (int k = 0; k < 32; k++)
                    {
                        if (k >= 12) { Assert.That(s->ModeFrequency(k), Is.EqualTo(0f)); continue; }
                        double ratio = Math.Pow(2, Math.Log(ScrapedResonator.ModeRatio(lower, k), 2) * (1 - t) + Math.Log(ScrapedResonator.ModeRatio(lower + 1, k), 2) * t);
                        Assert.That(s->ModeFrequency(k) / (f0 * ratio), Is.EqualTo(1.0).Within(1e-4), Inv($"shape {shape}, mode {k}"));
                    }
                }
                finally { ScrapedResonator.Destroy(s); }
            }

            var events = new List<SynthEvent>
            {
                ResonatorEvents.ContactOn(100, 7, 0.3f, 0.7f),
                ResonatorEvents.Contact(100, 7, ContactParam.Speed, 0.5f, 0),
                ResonatorEvents.Contact(2000, 7, ContactParam.Position, 0.6f, 320),
                ResonatorEvents.ContactOff(6000, 7),
            };
            var states = new Dictionary<long, ContactState>();
            Run(new Setup(), events, 8192, 32, perBlock: (p, frame) =>
            {
                var s = (ScrapedResonator*)p;
                if (frame == 1024 || frame == 4096 || frame == 6016 || frame == 7168) states[frame] = s->TakeContactState(0);
            });
            ContactState a = states[1024], b = states[4096], c = states[6016], d = states[7168];
            Assert.That(a.contactId, Is.EqualTo(7));
            Assert.That(a.touching, Is.True);
            Assert.That(a.speed, Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(a.pressure, Is.EqualTo(0.7f).Within(1e-6));
            Assert.That(a.position, Is.EqualTo(0.3f).Within(1e-6));
            Assert.That(a.excitationPeak, Is.GreaterThan(0f));
            Assert.That(b.position, Is.EqualTo(0.6f).Within(1e-6));
            Assert.That(c.contactId, Is.EqualTo(7));
            Assert.That(c.touching, Is.False, "released, fading");
            Assert.That(d.contactId, Is.EqualTo(-1), "ended after the fade");
        }

        // Streams: Z5 and Z6 (plan §5.1).

        [Test, Category("P4M12")]
        public void ContactStreams([Values(ZipperSignal.Z5Speed, ZipperSignal.Z6Position)] ZipperSignal signal)
        {
            foreach (var (name, sends) in ZipperTests.Schedules())
            {
                ZipperResult r = ZipperMeasure.Measure(signal, ZipperMeasure.ContactRoute(signal), sends, name, withFloor: true);
                Debug.Log("P4 zipper: " + r);
                ZipperTargets.Check(r, name != "every 800 frames", global: false);
            }
        }

        /// <summary>
        /// Z6 with the weights stepped at each control block, against the same with the weights
        /// interpolated per sample (the default): what the interpolation removes.
        /// </summary>
        [Test, Category("P4M12")]
        public void PositionStepsAgainstInterpolatedWeights()
        {
            const ZipperSignal signal = ZipperSignal.Z6Position;
            ZipperRoute route = ZipperMeasure.ContactRoute(signal);
            long[] sends = ZipperMeasure.Uniform(800);
            var interpolated = ZipperMeasure.Render(signal, route, ZipperMeasure.ReferenceEvents(signal, route, sends));
            var stepped = ZipperMeasure.Render(signal, route, ZipperMeasure.ReferenceEvents(signal, route, sends),
                p => ((ScrapedResonator*)p)->interpolateWeights = false);
            var (db, lag) = ZipperMeasure.Residual(stepped, interpolated, 0);
            ZipperResult stream = ZipperMeasure.Measure(signal, route, sends, "every 800 frames", withFloor: true);
            Debug.Log(Inv($"P4 zipper: Z6 reference with stepped weights against interpolated: {db:F1} dB (lag {lag}); the stream with interpolated weights: {stream}"));
            Assert.That(db, Is.LessThan(-20), "the steps are small either way");
        }

        // Invariance, allocation, cost.

        /// <summary>Four contacts streaming, strikes and a tune ramp; also the resonator's golden render (phase 5, M0).</summary>
        public static List<SynthEvent> Performance(int frames)
        {
            var e = new List<SynthEvent>();
            var rng = new System.Random(3);
            for (int c = 0; c < 4; c++) e.Add(ResonatorEvents.ContactOn(17 * c + 5, c + 1, 0.2f * (c + 1), 0.6f));
            long t = 0;
            while (t < frames)
            {
                t += 600 + rng.Next(500);
                int c = rng.Next(4);
                e.Add(ResonatorEvents.Contact(t, c + 1, ContactParam.Speed, (float)rng.NextDouble(), 800));
                e.Add(ResonatorEvents.Contact(t, c + 1, ContactParam.Position, (float)rng.NextDouble(), 800));
                e.Add(ResonatorEvents.Contact(t, c + 1, ContactParam.Pressure, 0.3f + 0.7f * (float)rng.NextDouble(), 800));
                if (rng.Next(4) == 0) e.Add(Strike(t + rng.Next(31), (float)rng.NextDouble(), (float)rng.NextDouble()));
            }
            e.Add(ResonatorEvents.Ramp(frames / 2 + 3, R.Tune, 52f, 4800));
            e.Add(ResonatorEvents.ContactOff(frames - 9000, 2));
            return e;
        }

        [Test, Category("P4M12")]
        public void OutputDoesNotDependOnTheHostBlock()
        {
            int frames = Sr;
            List<SynthEvent> events = Performance(frames);
            Render reference = Run(new Setup { [R.ReverbMix] = 0.2f }, events, frames, 256);
            foreach (int host in new[] { 1, 37 })
            {
                Render other = Run(new Setup { [R.ReverbMix] = 0.2f }, events, frames, host);
                Assert.That(other.left, Is.EqualTo(reference.left), "left, host " + host);
                Assert.That(other.right, Is.EqualTo(reference.right), "right, host " + host);
                Assert.That(other.voiceEvents.Select(v => v.ToString()), Is.EqualTo(reference.voiceEvents.Select(v => v.ToString())), "events, host " + host);
            }
            Assert.That(reference.voiceEvents.Count(v => v.kind == VoiceEventKind.Struck), Is.GreaterThan(5));
        }

        [Test, Category("P4M12")]
        public void RenderDoesNotAllocate()
        {
            ScrapedResonator* s = ScrapedResonator.Create(Sr);
            var buffers = new NativeFloats(512);
            try
            {
                List<SynthEvent> events = Performance(Sr);
                events.Sort((a, b) => a.time.CompareTo(b.time));
                IntPtr resonator = (IntPtr)s, memory = (IntPtr)buffers.Pointer;
                int next = 0;
                void Blocks()
                {
                    var rs = (ScrapedResonator*)resonator;
                    var left = (float*)memory;
                    for (int b = 0; b < 100; b++)
                    {
                        long end = rs->Frame + 256;
                        while (next < events.Count && events[next].time < end) rs->Enqueue(events[next++]);
                        ScrapedResonatorBurst.RenderStereo(rs, left, left + 256, 256);
                        int ready = rs->SortReadyVoiceEvents();
                        rs->ConsumeVoiceEvents(ready);
                    }
                }
                Blocks(); // compiled and warmed before measuring
                Assert.That(() => Blocks(), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
            }
            finally
            {
                ScrapedResonator.Destroy(s);
                buffers.Dispose();
            }
        }

        [Test, Category("P4M12"), Category("P4Cost")]
        public void CostAgainstRealTime()
        {
            int frames = 10 * Sr;
            List<SynthEvent> events = Performance(frames);
            for (int c = 0; c < 4; c++) events.Add(ResonatorEvents.Contact(60, c + 1, ContactParam.Speed, 0.7f, 0));
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                Run(new Setup { [R.ReverbMix] = 0.2f, [R.Modes] = 32 }, events, frames);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            double realTime = frames / (double)Sr / best;
            double blockUs = best * 1e6 / (frames / 256.0);
            Debug.Log(Inv($"P4 cost: resonator, 32 modes, 4 contacts streaming, strikes, reverb 0.2: {blockUs:F1} us per 256-frame block, {realTime:F0} times real time"));
            Assert.That(realTime, Is.GreaterThan(10));
        }
    }
}
