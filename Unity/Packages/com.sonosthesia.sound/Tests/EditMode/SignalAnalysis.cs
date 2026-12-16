// SPDX-License-Identifier: MIT

using System;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Test-only signal measurements.</summary>
    public static class SignalAnalysis
    {
        /// <summary>
        /// Frequency from the first and last upward zero crossings, each located by linear
        /// interpolation between the samples either side of it.
        /// </summary>
        public static double EstimateFrequency(ReadOnlySpan<float> signal, double sampleRate)
        {
            double first = -1, last = -1;
            int crossings = 0;
            for (int i = 1; i < signal.Length; i++)
            {
                float a = signal[i - 1], b = signal[i];
                if (a < 0f && b >= 0f)
                {
                    double t = (i - 1) + a / (double)(a - b);
                    if (crossings == 0) first = t;
                    last = t;
                    crossings++;
                }
            }
            if (crossings < 2) return 0;
            return (crossings - 1) * sampleRate / (last - first);
        }

        public static double Mean(ReadOnlySpan<float> signal)
        {
            double sum = 0;
            foreach (float s in signal) sum += s;
            return sum / signal.Length;
        }

        public static double Rms(ReadOnlySpan<float> signal)
        {
            double sum = 0;
            foreach (float s in signal) sum += (double)s * s;
            return Math.Sqrt(sum / signal.Length);
        }

        public static float Peak(ReadOnlySpan<float> signal)
        {
            float peak = 0;
            foreach (float s in signal) peak = Math.Max(peak, Math.Abs(s));
            return peak;
        }

        /// <summary>
        /// Power in bins 0 to n/2 of Hann-windowed frames of <paramref name="n"/> samples (a power of
        /// two), averaged over the whole frames that fit, hopping by half a frame.
        /// </summary>
        public static double[] PowerSpectrum(ReadOnlySpan<float> signal, int n)
        {
            var power = new double[n / 2 + 1];
            var re = new double[n];
            var im = new double[n];
            int frames = 0;
            for (int start = 0; start + n <= signal.Length; start += n / 2)
            {
                for (int i = 0; i < n; i++)
                {
                    re[i] = signal[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
                    im[i] = 0;
                }
                Spectrum.Fft(re, im);
                for (int k = 0; k <= n / 2; k++) power[k] += re[k] * re[k] + im[k] * im[k];
                frames++;
            }
            if (frames > 0)
                for (int k = 0; k <= n / 2; k++) power[k] /= frames;
            return power;
        }

        /// <summary>The power-weighted mean frequency of <see cref="PowerSpectrum"/>, in hertz.</summary>
        public static double SpectralCentroid(ReadOnlySpan<float> signal, double sampleRate, int n = 4096)
        {
            double[] power = PowerSpectrum(signal, n);
            double sum = 0, weighted = 0;
            for (int k = 0; k < power.Length; k++)
            {
                sum += power[k];
                weighted += power[k] * k * sampleRate / n;
            }
            return sum > 0 ? weighted / sum : 0;
        }
    }
}
