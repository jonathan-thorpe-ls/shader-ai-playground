// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16: the resonator's periodic bound).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Debug = UnityEngine.Debug;
using R = Sonosthesia.Sound.Engine.ResonatorParam;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// The resonator under strikes repeated at its modes' periods (phase 5 plan §5.13), offline,
    /// without the limiter: before an environment strikes a resonator, the worst peak is measured
    /// and <see cref="ResonatorStrikeBound"/> keeps the scenes' strikes under full scale.
    /// </summary>
    public unsafe class ResonatorPeriodicBoundTests
    {
        const int Sr = 48000;
        const int Seconds = 10;
        /// <summary>The fastest a body strikes in the environments: once a physics step (the default 20 ms).</summary>
        const double StepSeconds = 0.02;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        public static readonly float[] Shapes = { 0f, 1f, 2f };
        public static readonly float[] Brightnesses = { -1f, 1f };
        /// <summary>Decays from phase 4's extremes (0.1 and 20 s) and between them.</summary>
        public static readonly float[] Decays = { 0.1f, 0.3f, 0.5f, 1f, 1.2f, 1.5f, 2f, 3f, 5f, 10f, 14f, 20f };

        public struct Case
        {
            public float shape, decay, brightness;
            public int mode;
            /// <summary>False: strikes every period of the mode; true: every smallest multiple of it of at least one physics step.</summary>
            public bool stepped;
            public double frequency, periodFrames;
            public float peak;
            public int strikes;
        }

        /// <summary>
        /// Full-strength strikes at the antinode of mode <c>mode</c> (x = 1 / (2 (k + 1))) every
        /// period of that mode (or its smallest multiple of at least a physics step), for ten
        /// seconds, at the default master gain (-12 dB) and phase 4's reverb mix of rule 8 (0.2),
        /// without the limiter; the peak of both channels.
        /// </summary>
        public static Case Measure(float shape, float decay, float brightness, int mode, bool stepped)
        {
            var c = new Case { shape = shape, decay = decay, brightness = brightness, mode = mode, stepped = stepped };
            ScrapedResonator* s = ScrapedResonator.Create(Sr);
            int frames = Seconds * Sr;
            var left = new float[frames];
            var right = new float[frames];
            try
            {
                s->limiterOn = false;
                s->Initialise(R.Shape, shape);
                s->Initialise(R.DecaySeconds, decay);
                s->Initialise(R.Brightness, brightness);
                s->Initialise(R.ReverbMix, 0.2f);
                // One block first, so the modes are tuned before their frequencies are read.
                var warm = new float[256];
                fixed (float* w = warm) ScrapedResonatorBurst.RenderStereo(s, w, w, 256);
                c.frequency = s->ModeFrequency(mode);
                if (c.frequency <= 0) return c;
                double period = Sr / c.frequency;
                if (stepped) period *= Math.Ceiling(StepSeconds * Sr / period);
                c.periodFrames = period;
                long start = s->Frame;
                float x = 0.5f / (mode + 1);
                var events = new List<SynthEvent>();
                for (double t = 0; t < frames; t += period) events.Add(ResonatorEvents.Strike(start + (long)Math.Round(t), x, 1f));
                c.strikes = events.Count;
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(s, events, l, r, frames, 256);
            }
            finally { ScrapedResonator.Destroy(s); }
            float peak = 0f;
            for (int i = 0; i < frames; i++)
            {
                float a = Math.Abs(left[i]), b = Math.Abs(right[i]);
                if (float.IsNaN(a) || float.IsNaN(b)) { peak = float.NaN; break; }
                peak = Math.Max(peak, Math.Max(a, b));
            }
            c.peak = peak;
            return c;
        }

        public static List<Case> MeasureAll(bool stepped)
        {
            var cases = new List<(float, float, float, int)>();
            foreach (float shape in Shapes)
            foreach (float decay in Decays)
            foreach (float brightness in Brightnesses)
            for (int k = 0; k < 8; k++)
                cases.Add((shape, decay, brightness, k));
            var results = new Case[cases.Count];
            Parallel.For(0, cases.Count, i =>
            {
                var (shape, decay, brightness, k) = cases[i];
                results[i] = Measure(shape, decay, brightness, k, stepped);
            });
            return results.ToList();
        }

        static double Db(double x) => 20 * Math.Log10(Math.Max(x, 1e-12));

        static string Table(List<Case> cases, string title)
        {
            var b = new StringBuilder(title);
            foreach (float decay in Decays)
            {
                Case worst = cases.Where(c => c.decay == decay).OrderByDescending(c => c.peak).First();
                b.Append(Inv($"; decay {decay} s: worst {worst.peak:F3} ({Db(worst.peak):F1} dBFS) at shape {worst.shape}, brightness {worst.brightness}, mode {worst.mode + 1} ({worst.frequency:F0} Hz, every {worst.periodFrames:F1} frames, {worst.strikes} strikes)"));
            }
            return b.ToString();
        }

        /// <summary>
        /// The bound (plan §5.13): measured at every mode's period and at the fastest a physics step
        /// repeats it; the strength scale needed per decay is logged; with
        /// <see cref="ResonatorStrikeBound.Scale"/> every case stays at 0.9 or under. Takes about half a
        /// minute: 1152 ten-second renders on every core.
        /// </summary>
        [Test, Category("P5M16"), Timeout(600000)]
        public void PeriodicStrikesStayUnderFullScaleWithTheScale()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<Case> exact = MeasureAll(stepped: false);
            List<Case> stepped = MeasureAll(stepped: true);
            Debug.Log(Table(exact, "P5M16 periodic bound, every mode period") + Inv($" ({watch.Elapsed.TotalSeconds:F0} s so far)"));
            Debug.Log(Table(stepped, "P5M16 periodic bound, every multiple of the period of at least 20 ms"));
            var needed = new StringBuilder("P5M16 periodic bound, strength scale needed for 0.9 (both kinds), and ResonatorStrikeBound.Scale:");
            foreach (float decay in Decays)
            {
                float worst = exact.Concat(stepped).Where(c => c.decay == decay).Max(c => c.peak);
                needed.Append(Inv($" {decay} s {Math.Min(1f, ResonatorStrikeBound.TargetPeak / worst):F3} (scale {ResonatorStrikeBound.Scale(decay):F3});"));
            }
            Debug.Log(needed.ToString());
            var over = new List<string>();
            foreach (Case c in exact.Concat(stepped))
            {
                Assert.That(float.IsNaN(c.peak), Is.False, "a NaN");
                float scaled = c.peak * ResonatorStrikeBound.Scale(c.decay);
                if (scaled > ResonatorStrikeBound.TargetPeak + 1e-4f)
                    over.Add(Inv($"shape {c.shape}, decay {c.decay}, brightness {c.brightness}, mode {c.mode + 1}{(c.stepped ? " stepped" : "")}: {c.peak:F3} x {ResonatorStrikeBound.Scale(c.decay):F3} = {scaled:F3}"));
            }
            Assert.That(over, Is.Empty, "over 0.9 with the scale:\n" + string.Join("\n", over));
        }
    }
}
