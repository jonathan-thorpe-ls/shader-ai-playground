// SPDX-License-Identifier: MIT

using System;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Test-only spectral measurements.</summary>
    public static class Spectrum
    {
        /// <summary>In-place iterative radix-2 FFT. Length must be a power of two.</summary>
        public static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    (re[i], re[j]) = (re[j], re[i]);
                    (im[i], im[j]) = (im[j], im[i]);
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                double wr = Math.Cos(angle), wi = Math.Sin(angle);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2;
                        double tr = re[b] * cr - im[b] * ci;
                        double ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double nr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = nr;
                    }
                }
            }
        }

        /// <summary>4-term Blackman-Harris window (sidelobes about -92 dB, main lobe half-width 4 bins).</summary>
        public static double BlackmanHarris(int i, int n)
        {
            double x = 2 * Math.PI * i / (n - 1);
            return 0.35875 - 0.48829 * Math.Cos(x) + 0.14128 * Math.Cos(2 * x) - 0.01168 * Math.Cos(3 * x);
        }

        /// <summary>Magnitudes of the Blackman-Harris windowed FFT of the first <paramref name="n"/> samples, bins 0 to n/2.</summary>
        public static double[] Magnitudes(ReadOnlySpan<float> signal, int n)
        {
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++) re[i] = signal[i] * BlackmanHarris(i, n);
            Fft(re, im);
            var magnitude = new double[n / 2 + 1];
            for (int i = 0; i <= n / 2; i++) magnitude[i] = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
            return magnitude;
        }

        /// <summary>Complex response at one frequency, as the discrete-time Fourier transform of an impulse response.</summary>
        public static (double re, double im) ResponseAt(ReadOnlySpan<float> impulseResponse, double frequency, double sampleRate)
        {
            double w = 2 * Math.PI * frequency / sampleRate;
            double re = 0, im = 0;
            for (int n = 0; n < impulseResponse.Length; n++)
            {
                re += impulseResponse[n] * Math.Cos(w * n);
                im -= impulseResponse[n] * Math.Sin(w * n);
            }
            return (re, im);
        }

        public static double MagnitudeDb(ReadOnlySpan<float> impulseResponse, double frequency, double sampleRate)
        {
            var (re, im) = ResponseAt(impulseResponse, frequency, sampleRate);
            return 10 * Math.Log10(re * re + im * im);
        }

        public const int AliasingFftSize = 65536;
        /// <summary>
        /// Bins excluded either side of each harmonic and of DC. The plan asks for 3; the
        /// Blackman-Harris main lobe spans 4 bins either side, so 3 would count the harmonic's own
        /// main lobe as aliasing. 6 bins is the main lobe plus two.
        /// </summary>
        public const int AliasingGuardBins = 6;

        /// <summary>
        /// Strongest spectral component that is not within the guard of a harmonic below Nyquist
        /// (nor of DC), in dB relative to the fundamental: over the whole band, and below
        /// <paramref name="limitHz"/>. The signal needs at least <see cref="AliasingFftSize"/> samples.
        /// </summary>
        public static (double anywhereDb, double belowLimitDb, double worstHz) Aliasing(ReadOnlySpan<float> signal,
            double fundamental, double sampleRate, double limitHz = 10000)
        {
            const int n = AliasingFftSize;
            double[] magnitude = Magnitudes(signal, n);
            double binHz = sampleRate / n;
            int f0Bin = (int)Math.Round(fundamental / binHz);
            double reference = 0;
            for (int b = Math.Max(0, f0Bin - 4); b <= Math.Min(n / 2, f0Bin + 4); b++) reference = Math.Max(reference, magnitude[b]);

            var excluded = new bool[n / 2 + 1];
            for (int b = 0; b <= AliasingGuardBins; b++) excluded[b] = true;
            for (double h = fundamental; h < sampleRate / 2; h += fundamental)
            {
                int centre = (int)Math.Round(h / binHz);
                for (int b = centre - AliasingGuardBins; b <= centre + AliasingGuardBins; b++)
                    if (b >= 0 && b <= n / 2) excluded[b] = true;
            }

            double worst = 0, worstBelow = 0, worstHz = 0;
            for (int b = 0; b <= n / 2; b++)
            {
                if (excluded[b]) continue;
                if (magnitude[b] > worst) { worst = magnitude[b]; worstHz = b * binHz; }
                if (b * binHz < limitHz && magnitude[b] > worstBelow) worstBelow = magnitude[b];
            }
            return (20 * Math.Log10(worst / reference), 20 * Math.Log10(worstBelow / reference), worstHz);
        }
    }
}
