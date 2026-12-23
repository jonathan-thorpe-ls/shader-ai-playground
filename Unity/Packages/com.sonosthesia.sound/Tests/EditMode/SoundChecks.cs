// SPDX-License-Identifier: MIT

using System;
using System.Linq;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The small helpers the sound tests share; use them with <c>using static</c>.</summary>
    public static class SoundChecks
    {
        /// <summary>Formats with the invariant culture.</summary>
        public static string Inv(FormattableString s) => FormattableString.Invariant(s);

        /// <summary>Several parts, one after the other.</summary>
        public static string Inv(params FormattableString[] parts) => string.Concat(parts.Select(FormattableString.Invariant));

        /// <summary>The first index where the values differ, or -1. Zero and minus zero are equal here.</summary>
        public static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return i;
            return -1;
        }

        /// <summary>The first index where the bits differ, or -1: stricter for zeros, and equal for the same NaN.</summary>
        public static int FirstBitDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (BitConverter.SingleToInt32Bits(a[i]) != BitConverter.SingleToInt32Bits(b[i])) return i;
            return -1;
        }

        /// <summary>The frequency of a note number, <paramref name="cents"/> above it.</summary>
        public static double Hz(double note, double cents = 0) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0 + cents / 1200.0);

        /// <summary>An amplitude in decibels, not below -180.</summary>
        public static double Db(double amplitude) => 20 * Math.Log10(Math.Max(amplitude, 1e-9));
    }
}
