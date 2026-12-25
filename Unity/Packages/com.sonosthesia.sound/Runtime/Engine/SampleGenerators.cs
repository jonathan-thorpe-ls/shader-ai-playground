// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.7 and D8, M15). Every factory sample is made
// here from a few numbers: nothing is recorded, copied or measured from a product. The bell's
// partials are those of a church bell as textbooks give them, the bar's and the glass's those of a
// free bar and of a wine glass's rim [memory]; the wire is the plucked string of K. Karplus and A.
// Strong, "Digital Synthesis of Plucked-String and Drum Timbres" (1983); the vowels use formants in
// the range of G. Peterson and H. Barney (1952) [memory].

using System;
using Unity.Scripting.LifecycleManagement;
using Random = Unity.Mathematics.Random;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The factory samples (phase 8, M15): sounds of a few seconds that change on their way, so that
    /// <see cref="ModuleType.Grains"/> finds another sound at each place. Main thread, or an importer.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SampleGenerators
    {
        public const int SampleRate = 48000;
        public const float MaxSeconds = 10f;
        /// <summary>The peak every sample is brought to.</summary>
        const double Peak = 0.8;
        /// <summary>Frames between two values of what moves slowly.</summary>
        const int Step = 32;

        public static readonly string[] Names = { "BowedGlass", "StruckBell", "PluckedWire", "SungVowels", "Breath", "Gravel", "FallingWood", "DeepMetal" };

        /// <summary>A generator's sound. The same numbers give the same sound.</summary>
        /// <param name="hz">The pitch it is tuned to.</param>
        public static float[] Render(string generator, uint seed, float seconds, double hz)
        {
            if (!(seconds > 0.1f) || seconds > MaxSeconds) throw new ArgumentException($"a sample lasts 0.1 to {MaxSeconds} s, not {seconds}.");
            var x = new double[(int)(seconds * SampleRate)];
            var random = new Random(Math.Max(1u, seed));
            switch (generator)
            {
                case "BowedGlass": BowedGlass(x, hz, ref random); break;
                case "StruckBell": StruckBell(x, hz, ref random); break;
                case "PluckedWire": PluckedWire(x, hz, ref random); break;
                case "SungVowels": SungVowels(x, hz, ref random); break;
                case "Breath": Breath(x, hz, ref random); break;
                case "Gravel": Gravel(x, ref random); break;
                case "FallingWood": FallingWood(x, hz, ref random); break;
                case "DeepMetal": DeepMetal(x, hz, ref random); break;
                default: throw new ArgumentException($"unknown sample generator {generator}.");
            }
            return Finish(x);
        }

        // ------------------------------------------------------------------ parts

        static float[] Finish(double[] x)
        {
            double mean = 0, peak = 1e-9;
            foreach (double v in x) mean += v / x.Length;
            foreach (double v in x) peak = Math.Max(peak, Math.Abs(v - mean));
            var y = new float[x.Length];
            for (int i = 0; i < y.Length; i++) y[i] = (float)((x[i] - mean) * Peak / peak);
            return y;
        }

        static double Noise(ref Random random) => 2 * random.NextDouble() - 1;

        /// <summary>A value that wanders in -1 to 1 and never repeats soon: three slow sines.</summary>
        readonly struct Wander
        {
            readonly double _a, _b, _c, _rate;

            public Wander(ref Random random, double rate)
            {
                _rate = 2 * Math.PI * rate;
                _a = 2 * Math.PI * random.NextDouble();
                _b = 2 * Math.PI * random.NextDouble();
                _c = 2 * Math.PI * random.NextDouble();
            }

            public double At(double t) => (Math.Sin(_rate * t + _a) + 0.7 * Math.Sin(1.618 * _rate * t + _b) + 0.5 * Math.Sin(2.414 * _rate * t + _c)) / 2.2;
        }

        /// <summary>Adds a sine whose frequency and level are asked for every <see cref="Step"/> frames.</summary>
        static void Partial(double[] x, double phase, Func<double, double> hz, Func<double, double> level)
        {
            double from = level(0);
            for (int i = 0; i < x.Length; i += Step)
            {
                double t = i / (double)SampleRate, f = hz(t);
                double to = level(t + Step / (double)SampleRate), turn = 2 * Math.PI * f / SampleRate;
                if (f > 0.45 * SampleRate) return;
                int n = Math.Min(Step, x.Length - i);
                for (int k = 0; k < n; k++)
                {
                    x[i + k] += (from + (to - from) * k / Step) * Math.Sin(phase);
                    phase += turn;
                }
                phase %= 2 * Math.PI;
                from = to;
            }
        }

        /// <summary>Two poles at a frequency, with a gain near 1 there.</summary>
        struct Resonator
        {
            double _a, _b, _g, _y1, _y2;

            public void Tune(double hz, double bandwidth)
            {
                double r = Math.Exp(-Math.PI * bandwidth / SampleRate);
                _a = 2 * r * Math.Cos(2 * Math.PI * hz / SampleRate);
                _b = -r * r;
                _g = (1 - r) * Math.Sqrt(1 + r * r - 2 * r * Math.Cos(4 * Math.PI * hz / SampleRate));
            }

            public double Next(double x)
            {
                double y = _g * x + _a * _y1 + _b * _y2;
                _y2 = _y1;
                return _y1 = y;
            }
        }

        static double Cents(double cents) => Math.Pow(2, cents / 1200);

        // ------------------------------------------------------------------ the sounds

        /// <summary>A glass rubbed on its rim: few partials far apart, the high ones coming in later, and the finger's rustle.</summary>
        static void BowedGlass(double[] x, double hz, ref Random random)
        {
            double[] ratios = { 1, 2.32, 4.25, 6.63, 9.38, 12.22 };
            double seconds = x.Length / (double)SampleRate;
            for (int p = 0; p < ratios.Length; p++)
            {
                var pitch = new Wander(ref random, 0.6);
                var level = new Wander(ref random, 0.45 + 0.1 * p);
                double ratio = ratios[p], loud = 1 / (1 + 1.1 * p), entry = p * seconds / 9;
                Partial(x, 2 * Math.PI * random.NextDouble(), t => hz * ratio * Cents(4 * pitch.At(t)),
                    t => loud * (0.65 + 0.35 * level.At(t)) * Math.Min(1, 0.15 + Math.Max(0, t - entry) / 1.2));
            }
            var low = new Resonator();
            var high = new Resonator();
            low.Tune(hz * 2.32, 90);
            high.Tune(hz * 4.25, 260);
            var rub = new Wander(ref random, 1.7);
            for (int i = 0; i < x.Length; i++)
            {
                double n = Noise(ref random) * (0.6 + 0.4 * rub.At(i / (double)SampleRate));
                x[i] += 1.6 * low.Next(n) + 1.1 * high.Next(n);
            }
        }

        /// <summary>A bell struck once: each partial a pair that beats, the high ones gone first.</summary>
        static void StruckBell(double[] x, double hz, ref Random random)
        {
            (double ratio, double level)[] partials =
            {
                (0.5, 0.5), (1, 0.8), (1.183, 0.7), (1.506, 0.35), (2, 1), (2.514, 0.35), (2.662, 0.3), (3.011, 0.45), (4.166, 0.35), (5.433, 0.28), (6.796, 0.22), (8.215, 0.16), (9.7, 0.12),
            };
            double seconds = x.Length / (double)SampleRate;
            foreach (var (ratio, level) in partials)
            {
                // Down 60 dB by the end for the hum note, sooner higher up.
                double rate = 6.9 / (seconds * Math.Pow(ratio / 0.5, -0.75));
                for (int side = 0; side < 2; side++)
                {
                    double f = hz * ratio * (1 + (side == 0 ? -1 : 1) * (0.0004 + 0.0008 * random.NextDouble()));
                    Partial(x, 2 * Math.PI * random.NextDouble(), _ => f, t => 0.5 * level * Math.Exp(-rate * t) * Math.Min(1, t / 0.0015));
                }
            }
        }

        /// <summary>A string plucked near its end, dark at its close.</summary>
        static void PluckedWire(double[] x, double hz, ref Random random)
        {
            double length = SampleRate / hz - 0.5;
            int n = (int)length;
            double part = length - n;
            var line = new double[n + 2];
            for (int i = 0; i < line.Length; i++) line[i] = Noise(ref random);
            // A pluck at a seventh of the length takes every seventh partial away.
            int at = Math.Max(1, line.Length / 7);
            var plucked = new double[line.Length];
            for (int i = 0; i < line.Length; i++) plucked[i] = line[i] - line[(i + at) % line.Length];
            double loss = Math.Pow(10, -3 / (hz * x.Length / SampleRate * 0.8)), last = 0;
            for (int i = 0, w = 0; i < x.Length; i++)
            {
                double a = plucked[(w + 1) % line.Length], b = plucked[(w + 2) % line.Length], read = part * a + (1 - part) * b;
                x[i] = read;
                plucked[w] = loss * 0.5 * (read + last);
                last = read;
                w = (w + 1) % line.Length;
            }
        }

        /// <summary>Five voices on one note, from an open vowel through a closed one and back.</summary>
        static void SungVowels(double[] x, double hz, ref Random random)
        {
            // a, o, u, e, i and a again: the formants in Hz.
            double[,] formants = { { 730, 1090, 2440 }, { 570, 840, 2410 }, { 300, 870, 2240 }, { 530, 1840, 2480 }, { 270, 2290, 3010 }, { 730, 1090, 2440 } };
            double[] widths = { 90, 110, 170 }, loud = { 1, 0.5, 0.25 };
            double seconds = x.Length / (double)SampleRate;
            double Throat(double f, double t)
            {
                double place = Math.Min(4.999, 5 * t / seconds), sum = 0.004;
                int k = (int)place;
                double u = place - k;
                u = u * u * (3 - 2 * u);
                for (int j = 0; j < 3; j++)
                {
                    double centre = formants[k, j] + (formants[k + 1, j] - formants[k, j]) * u, d = (f - centre) / widths[j];
                    sum += loud[j] / (1 + d * d);
                }
                return sum;
            }
            for (int voice = 0; voice < 5; voice++)
            {
                var pitch = new Wander(ref random, 0.9);
                var shake = new Wander(ref random, 5.1);
                var breath = new Wander(ref random, 0.5);
                double apart = (voice - 2) * 5;
                double Hz(double t) => hz * Cents(apart + 6 * pitch.At(t) + 9 * shake.At(t));
                double start = random.NextDouble();
                for (int h = 1; h * hz < 7000; h++)
                {
                    int harmonic = h;
                    Partial(x, 2 * Math.PI * start * h, t => harmonic * Hz(t), t => (0.75 + 0.25 * breath.At(t)) * Throat(harmonic * hz, t) / Math.Pow(harmonic, 0.6));
                }
            }
        }

        /// <summary>Air through a pipe: noise that a few resonances give a pitch, coming and going.</summary>
        static void Breath(double[] x, double hz, ref Random random)
        {
            var pipes = new Resonator[5];
            var levels = new Wander[5];
            for (int p = 0; p < pipes.Length; p++)
            {
                pipes[p].Tune(hz * (p + 1), 5 + 7 * p);
                levels[p] = new Wander(ref random, 0.35 + 0.13 * p);
            }
            var air = new Resonator();
            air.Tune(2600, 2400);
            var gust = new Wander(ref random, 0.4);
            var now = new double[5];
            double blow = 0;
            for (int i = 0; i < x.Length; i++)
            {
                if (i % Step == 0)
                {
                    double t = i / (double)SampleRate;
                    for (int p = 0; p < now.Length; p++) now[p] = (0.55 + 0.45 * levels[p].At(t)) * 6 / (1 + 0.6 * p);
                    blow = 0.5 + 0.35 * gust.At(t);
                }
                double n = Noise(ref random);
                for (int p = 0; p < pipes.Length; p++) x[i] += now[p] * pipes[p].Next(n);
                x[i] += 0.5 * blow * air.Next(n);
            }
        }

        /// <summary>Small stones, each a click with a tone of its own; what rings past the end goes on at the start, so that it repeats without a seam.</summary>
        static void Gravel(double[] x, ref Random random)
        {
            int count = (int)(x.Length / (double)SampleRate * 55);
            for (int s = 0; s < count; s++)
            {
                int at = random.NextInt(x.Length);
                double hz = 700 * Math.Pow(9, random.NextDouble()), size = random.NextDouble(), ring = 0.0015 + 0.012 * random.NextDouble();
                double level = 0.12 + size * size * size, turn = 2 * Math.PI * hz / SampleRate, scrape = random.NextDouble();
                int frames = (int)(7 * ring * SampleRate);
                for (int i = 0; i < frames; i++)
                {
                    double e = Math.Exp(-i / (ring * SampleRate)) * Math.Min(1, i / 12.0);
                    x[(at + i) % x.Length] += level * e * (Math.Sin(turn * i) + 0.7 * scrape * Noise(ref random));
                }
            }
        }

        /// <summary>Three sticks dropped one after the other, each bouncing faster and faster until it lies still.</summary>
        static void FallingWood(double[] x, double hz, ref Random random)
        {
            double[] ratios = { 1, 2.756, 5.404, 8.933 };
            double seconds = x.Length / (double)SampleRate;
            for (int stick = 0; stick < 3; stick++)
            {
                double tune = hz * (stick == 0 ? 1 : stick == 1 ? 1.335 : 1.782), t = stick * 0.27 * seconds, gap = 0.17 * seconds * (0.9 + 0.2 * random.NextDouble()), level = 1;
                while (gap > 0.012 && t < seconds)
                {
                    int at = (int)(t * SampleRate);
                    for (int p = 0; p < ratios.Length; p++)
                    {
                        double f = tune * ratios[p] * (1 + 0.012 * Noise(ref random)), decay = 0.085 / Math.Pow(ratios[p], 0.55), loud = level * (0.4 + 0.6 * random.NextDouble()) / (1 + 0.8 * p);
                        int frames = Math.Min((int)(7 * decay * SampleRate), x.Length - at);
                        for (int i = 0; i < frames; i++) x[at + i] += loud * Math.Exp(-i / (decay * SampleRate)) * Math.Min(1, i / 20.0) * Math.Sin(2 * Math.PI * f * i / SampleRate);
                    }
                    t += gap;
                    gap *= 0.74;
                    level *= 0.8;
                }
            }
        }

        /// <summary>A sheet of metal that is drawn across, low: forty partials that swell and fade apart.</summary>
        static void DeepMetal(double[] x, double hz, ref Random random)
        {
            for (int p = 0; p < 40; p++)
            {
                double ratio = p == 0 ? 1 : p == 1 ? 1.51 : 1.6 + 0.62 * p + 0.5 * random.NextDouble();
                double loud = 1 / Math.Pow(1 + 0.55 * p, 0.9);
                var level = new Wander(ref random, 0.18 + 0.02 * p);
                double wide = p < 2 ? 0.3 : 0.9;
                Partial(x, 2 * Math.PI * random.NextDouble(), _ => hz * ratio, t =>
                {
                    double swell = 0.5 + 0.5 * level.At(t);
                    return loud * (1 - wide + wide * swell * swell * 1.6);
                });
            }
        }
    }
}
