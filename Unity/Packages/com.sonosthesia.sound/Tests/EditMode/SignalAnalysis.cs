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
    }
}
