// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2). Every factory table is generated here
// from a few numbers: no table is copied, measured or resynthesised from a product (rule 2). The
// shapes are textbook ones (Fourier series of the classic waveforms, two-operator phase
// modulation after J. Chowning, "The Synthesis of Complex Audio Spectra by Means of Frequency
// Modulation", 1973, Chebyshev polynomials as in M. Le Brun, "Digital Waveshaping Synthesis",
// 1979) and formant values in the range of published vowel measurements (G. Peterson and H.
// Barney, 1952) [memory], chosen by hand.

using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A wavetable recipe (phase 5 plan §5.2): a named generator with its values, a frame count and
    /// a seed; or the frames of a WAV file beside it. The text of a <c>.wavetable</c> file (JSON,
    /// read by <c>UnityEngine.JsonUtility</c> in the importer).
    /// </summary>
    [Serializable]
    public sealed class WavetableRecipe
    {
        [Serializable]
        public struct Value
        {
            public string name;
            public float value;
        }

        /// <summary>The name patches use for the table.</summary>
        public string name;
        /// <summary>One of <see cref="WavetableGenerators.Names"/>; empty when <see cref="wav"/> is set.</summary>
        public string generator;
        public int frames = 32;
        public int seed = 1;
        public Value[] values = Array.Empty<Value>();
        /// <summary>A WAV file beside the recipe whose samples are cut into frames of <see cref="frameLength"/>.</summary>
        public string wav;
        /// <summary>Samples per frame in the WAV file (a power of two); 2048 by default.</summary>
        public int frameLength = 2048;

        public float Get(string key, float fallback)
        {
            if (values == null) return fallback;
            foreach (Value v in values)
                if (v.name == key) return v.value;
            return fallback;
        }
    }

    /// <summary>The generators of the factory tables (phase 5 plan §5.2): each gives one cycle per frame, as harmonics or as an oversampled time-domain cycle.</summary>
    [NoAutoStaticsCleanup]
    public static class WavetableGenerators
    {
        /// <summary>Length of the time-domain cycles the generators draw: four times the frame, so a shaped cycle loses only what lies above harmonic 1024.</summary>
        public const int Oversampled = 4 * WavetableBuilder.FrameSize;
        const int H = WavetableBuilder.MaxHarmonic;

        public static readonly string[] Names =
        {
            "Basics", "HarmonicSweep", "PulseWidth", "Vowels", "SyncSweep", "Bell", "Fold", "OddEven",
            "SpectralNoise", "Drawbars", "Glass", "Growl", "BitSteps", "CombSpectrum", "Polynomials", "Hollow",
        };

        /// <summary>The frames of a recipe's generator. Throws on an unknown generator.</summary>
        public static float[][] Generate(WavetableRecipe recipe)
        {
            int count = Math.Max(WavetableBuilder.MinFrames, Math.Min(WavetableBuilder.MaxFrames, recipe.frames));
            var frames = new float[count][];
            var rng = new Random(recipe.seed);
            for (int f = 0; f < count; f++)
            {
                double t = count == 1 ? 0 : f / (double)(count - 1);
                frames[f] = Frame(recipe, t, rng);
            }
            return frames;
        }

        public static WavetableData Build(WavetableRecipe recipe) => WavetableBuilder.Build(Generate(recipe));

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        static float[] Frame(WavetableRecipe r, double t, Random rng)
        {
            switch (r.generator)
            {
                case "Basics": return Basics(t);
                case "HarmonicSweep": return HarmonicSweep(t, r.Get("partials", 32));
                case "PulseWidth": return PulseWidth(Lerp(r.Get("from", 0.5f), r.Get("to", 0.05f), t));
                case "Vowels": return Vowels(t);
                case "SyncSweep": return SyncSweep(Lerp(1, r.Get("ratio", 8), t));
                case "Bell": return Bell(r.Get("ratio", 3), Lerp(0, r.Get("index", 8), t));
                case "Fold": return Fold(Lerp(1, r.Get("gain", 8), t));
                case "OddEven": return OddEven(t);
                case "SpectralNoise": return SpectralNoise(t, r.seed);
                case "Drawbars": return Drawbars(t);
                case "Glass": return Glass(t);
                case "Growl": return Growl(t);
                case "BitSteps": return BitSteps(Lerp(r.Get("from", 8), r.Get("to", 1), t));
                case "CombSpectrum": return CombSpectrum(t, r.Get("period", 6));
                case "Polynomials": return Polynomials(Lerp(1, r.Get("order", 16), t));
                case "Hollow": return Hollow(t);
                default: throw new ArgumentException($"Unknown wavetable generator \"{r.generator}\".");
            }
        }

        static double[] Amplitudes() => new double[H + 1];

        /// <summary>A cycle from amplitudes in sine phase, normalised to a peak of 1.</summary>
        static float[] Additive(double[] a, double[] phase = null) => Normalise(WavetableBuilder.FromHarmonics(a, phase, WavetableBuilder.FrameSize));

        static float[] Normalise(float[] x)
        {
            double mean = 0;
            foreach (float v in x) mean += v;
            mean /= x.Length;
            double peak = 0;
            foreach (float v in x) peak = Math.Max(peak, Math.Abs(v - mean));
            if (peak <= 0) return x;
            for (int i = 0; i < x.Length; i++) x[i] = (float)((x[i] - mean) / peak);
            return x;
        }

        static float[] TimeDomain(Func<double, double> f)
        {
            var x = new float[Oversampled];
            for (int i = 0; i < Oversampled; i++) x[i] = (float)f(i / (double)Oversampled);
            return Normalise(x);
        }

        // ------------------------------------------------------------------ the sixteen

        /// <summary>Sine, triangle, saw, square, at frames 0, 1/3, 2/3, 1; crossfaded in amplitude between.</summary>
        static float[] Basics(double t)
        {
            var shapes = new double[4][];
            for (int s = 0; s < 4; s++) shapes[s] = Amplitudes();
            shapes[0][1] = 1;
            for (int h = 1; h <= H; h++)
            {
                if ((h & 1) == 1) shapes[1][h] = 8 / (Math.PI * Math.PI * h * h) * (((h - 1) / 2 % 2 == 0) ? 1 : -1);
                shapes[2][h] = 2 / (Math.PI * h);
                if ((h & 1) == 1) shapes[3][h] = 4 / (Math.PI * h);
            }
            double position = t * 3;
            int i = Math.Min(2, (int)position);
            double w = position - i;
            var a = Amplitudes();
            for (int h = 1; h <= H; h++) a[h] = Lerp(shapes[i][h], shapes[i + 1][h], w);
            return Additive(a);
        }

        /// <summary>Partials 1 to n at 1 / h, n rising with the frame; the newest enters smoothly.</summary>
        static float[] HarmonicSweep(double t, double partials)
        {
            double n = 1 + t * (partials - 1);
            var a = Amplitudes();
            for (int h = 1; h <= Math.Min(H, (int)Math.Ceiling(n)); h++)
                a[h] = Math.Min(1, n - h + 1) / h;
            return Additive(a);
        }

        /// <summary>A pulse of duty <paramref name="d"/>: a_h = 2 sin(pi h d) / (pi h), cosine phase.</summary>
        static float[] PulseWidth(double d)
        {
            var a = Amplitudes();
            var p = new double[H + 1];
            for (int h = 1; h <= H; h++)
            {
                a[h] = 2 * Math.Sin(Math.PI * h * d) / (Math.PI * h);
                p[h] = Math.PI / 2 - Math.PI * h * d;
            }
            return Additive(a, p);
        }

        // Formants (Hz) of five vowels over a 110 Hz fundamental: F1, F2, F3.
        static readonly double[,] VowelFormants = { { 730, 1090, 2440 }, { 530, 1840, 2480 }, { 270, 2290, 3010 }, { 570, 840, 2410 }, { 300, 870, 2240 } };

        /// <summary>A harmonic series (1 / h) shaped by three formant peaks that move through a, e, i, o, u.</summary>
        static float[] Vowels(double t)
        {
            double position = t * 4;
            int v = Math.Min(3, (int)position);
            double w = position - v;
            const double f0 = 110;
            var a = Amplitudes();
            for (int h = 1; h <= H; h++)
            {
                double hz = h * f0, gain = 0;
                for (int k = 0; k < 3; k++)
                {
                    double centre = Lerp(VowelFormants[v, k], VowelFormants[v + 1, k], w);
                    double width = 80 + 40 * k;
                    gain += (k == 0 ? 1 : k == 1 ? 0.6 : 0.3) / (1 + Math.Pow((hz - centre) / width, 2));
                }
                a[h] = gain / Math.Sqrt(h);
            }
            return Additive(a);
        }

        /// <summary>A sine at <paramref name="ratio"/> times the cycle, under a window that closes at the reset.</summary>
        static float[] SyncSweep(double ratio) =>
            TimeDomain(p => Math.Sin(2 * Math.PI * ratio * p) * (0.5 + 0.5 * Math.Cos(Math.PI * p)));

        /// <summary>Two-operator phase modulation at a whole ratio, the index rising.</summary>
        static float[] Bell(double ratio, double index) =>
            TimeDomain(p => Math.Sin(2 * Math.PI * p + index * Math.Sin(2 * Math.PI * Math.Round(ratio) * p)));

        /// <summary>A sine through a triangle folder of rising gain.</summary>
        static float[] Fold(double gain) => TimeDomain(p =>
        {
            double x = gain * Math.Sin(2 * Math.PI * p);
            // Triangle fold into [-1, 1].
            double y = (x + 1) / 4;
            y -= Math.Floor(y);
            return 1 - 4 * Math.Abs(y - 0.5);
        });

        /// <summary>From odd partials (1 / h) to even ones over a weak fundamental.</summary>
        static float[] OddEven(double t)
        {
            var a = Amplitudes();
            for (int h = 1; h <= H; h++)
                a[h] = h == 1 ? 1 - 0.7 * t : ((h & 1) == 1 ? 1 - t : t) / h;
            return Additive(a);
        }

        /// <summary>Seeded random partials under a band whose centre climbs from harmonic 2 to 300.</summary>
        static float[] SpectralNoise(double t, int seed)
        {
            var rng = new Random(seed);
            var a = Amplitudes();
            var p = new double[H + 1];
            double centre = 2 * Math.Pow(150, t);
            for (int h = 1; h <= H; h++)
            {
                double r = rng.NextDouble();
                p[h] = 2 * Math.PI * rng.NextDouble();
                double octaves = Math.Log(h / centre, 2);
                a[h] = r * Math.Exp(-octaves * octaves / (2 * 0.6 * 0.6));
            }
            return Additive(a, p);
        }

        // Nine partials of the table's fundamental, as an organ's footages over a 16' fundamental: 1, 3, 2, 4, 6, 8, 10, 12, 16.
        static readonly int[] DrawbarHarmonics = { 1, 3, 2, 4, 6, 8, 10, 12, 16 };
        static readonly int[,] Registrations =
        {
            { 8, 8, 8, 0, 0, 0, 0, 0, 0 }, { 8, 6, 8, 8, 0, 0, 0, 0, 0 }, { 6, 8, 8, 6, 4, 0, 0, 0, 0 },
            { 8, 8, 8, 8, 8, 8, 8, 8, 8 }, { 0, 0, 8, 8, 0, 0, 0, 0, 8 }, { 8, 0, 0, 0, 0, 0, 8, 8, 8 },
        };

        /// <summary>Registrations of nine partials (each 0 to 8), moving from one to the next.</summary>
        static float[] Drawbars(double t)
        {
            int last = Registrations.GetLength(0) - 1;
            double position = t * last;
            int i = Math.Min(last - 1, (int)position);
            double w = position - i;
            var a = Amplitudes();
            for (int k = 0; k < 9; k++)
                a[DrawbarHarmonics[k]] += Lerp(Registrations[i, k], Registrations[i + 1, k], w) / 8.0;
            return Additive(a);
        }

        /// <summary>Sparse high partials (5, 9, 13, ... in steps that widen) over a weak fundamental; brighter along the frames.</summary>
        static float[] Glass(double t)
        {
            var a = Amplitudes();
            a[1] = 0.25;
            double tilt = Lerp(-1.2, -0.4, t);
            for (int k = 0, h = 5; h <= H && k < 24; k++, h += 4 + k)
                a[h] = Math.Pow(h / 5.0, tilt) * (1 + 0.3 * Math.Sin(k * 1.7 + 6 * t));
            return Additive(a);
        }

        /// <summary>A sub-octave (the table's fundamental) under a formant near harmonic 4 to 24, phase distorted.</summary>
        static float[] Growl(double t)
        {
            double formant = Lerp(4, 24, t);
            double bend = Lerp(0.2, 2.5, t);
            return TimeDomain(p =>
            {
                double warped = Math.Pow(p, 1 + bend);
                double env = Math.Sin(Math.PI * p);
                return 0.7 * Math.Sin(2 * Math.PI * p) + 0.8 * env * Math.Sin(2 * Math.PI * formant * warped);
            });
        }

        /// <summary>A sine quantised to 2^(bits - 1) levels each side; bits fractional between whole values.</summary>
        static float[] BitSteps(double bits)
        {
            double lo = Math.Floor(bits), w = bits - lo;
            double Quantise(double x, double b)
            {
                if (b < 1.5) return x >= 0 ? 1 : -1;
                double levels = Math.Pow(2, b - 1);
                return Math.Round(x * levels) / levels;
            }
            return TimeDomain(p =>
            {
                double x = Math.Sin(2 * Math.PI * p);
                return Lerp(Quantise(x, lo), Quantise(x, lo + 1), w);
            });
        }

        /// <summary>A saw (1 / h) under a raised-cosine comb of the given period in harmonics, its offset moving along the frames.</summary>
        static float[] CombSpectrum(double t, double period)
        {
            var a = Amplitudes();
            for (int h = 1; h <= H; h++)
                a[h] = (0.5 + 0.5 * Math.Cos(2 * Math.PI * (h / period + t))) / h;
            return Additive(a);
        }

        /// <summary>The Chebyshev polynomial of a fractional order (between the two whole ones) of a sine at 0.95.</summary>
        static float[] Polynomials(double order)
        {
            int lo = (int)Math.Floor(order);
            double w = order - lo;
            return TimeDomain(p =>
            {
                double x = 0.95 * Math.Sin(2 * Math.PI * p);
                double theta = Math.Acos(Math.Max(-1, Math.Min(1, x)));
                return Lerp(Math.Cos(lo * theta), Math.Cos((lo + 1) * theta), w);
            });
        }

        /// <summary>A saw with a notch that moves from harmonic 2 to 60.</summary>
        static float[] Hollow(double t)
        {
            double centre = 2 * Math.Pow(30, t);
            var a = Amplitudes();
            for (int h = 1; h <= H; h++)
            {
                double octaves = Math.Log(h / centre, 2);
                a[h] = (1 - 0.97 * Math.Exp(-octaves * octaves / (2 * 0.25 * 0.25))) / h;
            }
            return Additive(a);
        }

        /// <summary>The recipe text of a factory table (what the files in <c>Packages/com.sonosthesia.sound/Factory/Wavetables</c> hold).</summary>
        public static string RecipeJson(string name, string generator, int frames = 32, int seed = 1, params (string key, float value)[] values)
        {
            var parts = new List<string>();
            foreach (var (key, value) in values)
                parts.Add($"{{\"name\":\"{key}\",\"value\":{value.ToString("R", CultureInfo.InvariantCulture)}}}");
            return $"{{\n  \"name\": \"{name}\",\n  \"generator\": \"{generator}\",\n  \"frames\": {frames},\n  \"seed\": {seed},\n  \"values\": [{string.Join(", ", parts)}]\n}}\n";
        }
    }
}
