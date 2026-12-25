// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.3, M3). A windowed-sinc interpolation kernel
// with a Kaiser window (J. F. Kaiser, "Nonrecursive digital filter design using the I0-sinh window
// function", 1974; the attenuation and beta formulas as in A. V. Oppenheim and R. W. Schafer,
// "Discrete-Time Signal Processing", 3rd ed., §7.6), tabulated at fractional positions and read
// with linear interpolation between them (J. O. Smith, "Digital Audio Resampling", the table
// with linear interpolation of the coefficients) [memory].

using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The read of a wavetable's low levels (phase 5 plan §5.3, M3): 12 taps, cutoff at half the
    /// table's rate, Kaiser beta 8.6, so that components up to a quarter of the table's rate pass and
    /// their images, from three quarters on, are about 87 dB down. Tabulated once at
    /// <see cref="Phases"/> + 1 fractional positions, each row of <see cref="Taps"/> coefficients
    /// summing to 1. Allocated once on first use, on the main thread, and never freed: an instance may
    /// still read it while the scripts are reloaded (phase 8, M8), and it is 12 KB. Its address is where
    /// compiled code can read it: a slot of the semi-modular instrument takes a module on the audio thread (M12).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static unsafe class WavetableKernel
    {
        public const int Taps = 12;
        /// <summary>The tap applied to the sample at the read position's integer part.</summary>
        public const int Centre = 5;
        public const int Phases = 256;
        public const double Beta = 8.6;

        struct Address { }

        static readonly SharedStatic<IntPtr> Shared = SharedStatic<IntPtr>.GetOrCreate<Address>();
        /// <summary>Whether this load of the scripts has built it: the address outlives a reload, and the numbers may be others.</summary>
        static bool _built;

        /// <summary>
        /// The table: row j (0 to <see cref="Phases"/>) holds the taps for a fraction j / Phases. Managed
        /// code builds it when first asked; compiled code reads what is there, so whoever makes an
        /// instrument asks for it first.
        /// </summary>
        public static float* Table
        {
            get
            {
                EnsureBuilt();
                return (float*)Shared.Data;
            }
        }

        [BurstDiscard]
        static void EnsureBuilt()
        {
            if (!_built) Build();
        }

        static double I0(double x)
        {
            double sum = 1, term = 1, q = x * x / 4;
            for (int k = 1; k < 50; k++)
            {
                term *= q / (k * (double)k);
                sum += term;
                if (term < 1e-17 * sum) break;
            }
            return sum;
        }

        /// <summary>The kernel at a distance t (in table samples) from the read position.</summary>
        public static double Value(double t)
        {
            double half = Taps / 2.0;
            double u = t / half;
            if (Math.Abs(u) >= 1) return 0;
            double sinc = t == 0 ? 1 : Math.Sin(Math.PI * t) / (Math.PI * t);
            return sinc * I0(Beta * Math.Sqrt(1 - u * u)) / I0(Beta);
        }

        static void Build()
        {
            long bytes = (long)(Phases + 1) * Taps * sizeof(float);
            var table = (float*)Marshal.AllocHGlobal((IntPtr)bytes);
            var row = new double[Taps];
            for (int j = 0; j <= Phases; j++)
            {
                double f = j / (double)Phases;
                double sum = 0;
                // Tap k multiplies sample i + k - Centre; the read position is i + f.
                for (int k = 0; k < Taps; k++)
                {
                    row[k] = Value(f - (k - Centre));
                    sum += row[k];
                }
                for (int k = 0; k < Taps; k++) table[j * Taps + k] = (float)(row[k] / sum);
            }
            Shared.Data = (IntPtr)table;
            _built = true;
        }
    }
}
