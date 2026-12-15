// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Unity.Profiling.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Probe.Tests
{
    /// <summary>Summary statistics and clock conversion for the M4 measurements.</summary>
    public static class Stats
    {
        public static double TicksToMicroseconds(long ticks)
        {
            var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return ticks * (double)ratio.Numerator / ratio.Denominator / 1000.0;
        }

        /// <summary>Nearest-rank percentile, p in [0, 100].</summary>
        public static double Percentile(double[] sorted, double p)
        {
            if (sorted.Length == 0) return double.NaN;
            int rank = (int)Math.Ceiling(p / 100.0 * sorted.Length);
            return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
        }

        /// <summary>"median / p95 / p99 / p99.9 / max" of the values.</summary>
        public static string Summary(double[] values, string format = "F1")
        {
            if (values.Length == 0) return "n=0";
            var sorted = values.OrderBy(v => v).ToArray();
            return $"n={sorted.Length} min={sorted[0].ToString(format)} median={Percentile(sorted, 50).ToString(format)} p95={Percentile(sorted, 95).ToString(format)} " +
                   $"p99={Percentile(sorted, 99).ToString(format)} p99.9={Percentile(sorted, 99.9).ToString(format)} max={sorted[^1].ToString(format)}";
        }
    }
}
