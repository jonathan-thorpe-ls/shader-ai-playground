// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.1, M1). The decimation filter is a windowed
// sinc with a Kaiser window (J. F. Kaiser, "Nonrecursive digital filter design using the I0-sinh
// window function", 1974; the length and beta formulas as given in A. V. Oppenheim and R. W.
// Schafer, "Discrete-Time Signal Processing", 3rd ed., §7.6).

using System;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The aliasing measure by oversampled reference (phase 5 plan §5.1): the same events rendered
    /// at 48 kHz and at 192 kHz, the second brought down to 48 kHz through a steep low-pass; what
    /// the 48 kHz render holds and the reference does not is aliasing. Compared on magnitude spectra
    /// (65 536 points, Blackman-Harris), not waveforms, since the control blocks fall at different
    /// times at the two rates. Unlike phase 3's measure it does not assume a harmonic sound, so an
    /// inharmonic sound on purpose (phase or ring modulation, a comb) is measured as well.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class OversampledAliasing
    {
        public const int Factor = 4;
        public const int Taps = 511;
        public const double CutoffHz = 24000;
        public const double KaiserBeta = 14;
        /// <summary>A bin counts as absent from the reference when the reference, within this many bins either side, is this far below it.</summary>
        public const int GuardBins = Spectrum.AliasingGuardBins;
        public const double AbsentDb = 20;

        static double[] _taps;

        /// <summary>The decimation low-pass at 192 kHz: pass to 20 kHz, stop from 28 kHz (about -140 dB), unit gain at DC.</summary>
        public static double[] DecimationTaps()
        {
            if (_taps != null) return _taps;
            var h = new double[Taps];
            double fc = CutoffHz / (48000.0 * Factor);
            int m = Taps - 1;
            double sum = 0;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - m / 2.0;
                double sinc = x == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
                double r = 2.0 * i / m - 1.0;
                double w = BesselI0(KaiserBeta * Math.Sqrt(Math.Max(0, 1 - r * r))) / BesselI0(KaiserBeta);
                h[i] = sinc * w;
                sum += h[i];
            }
            for (int i = 0; i < Taps; i++) h[i] /= sum;
            return _taps = h;
        }

        static double BesselI0(double x)
        {
            double sum = 1, term = 1, q = x * x / 4;
            for (int k = 1; k < 200; k++)
            {
                term *= q / (k * k);
                sum += term;
                if (term < sum * 1e-17) break;
            }
            return sum;
        }

        /// <summary>
        /// Frames <paramref name="start"/> to start + <paramref name="count"/> of a 192 kHz signal
        /// brought to 48 kHz: output frame i is the filtered signal at 192 kHz frame 4 i, the filter's
        /// delay compensated. The signal needs 4 (start + count) + Taps / 2 frames.
        /// </summary>
        public static float[] Decimate(float[] x192, int start, int count)
        {
            double[] h = DecimationTaps();
            int half = Taps / 2;
            var y = new float[count];
            for (int i = 0; i < count; i++)
            {
                int centre = Factor * (start + i);
                double acc = 0;
                for (int k = 0; k < Taps; k++)
                {
                    int j = centre + half - k;
                    if (j >= 0 && j < x192.Length) acc += h[k] * x192[j];
                }
                y[i] = (float)acc;
            }
            return y;
        }

        /// <summary>Frames of the 192 kHz render needed to analyse 48 kHz frames up to <paramref name="end48"/>.</summary>
        public static int ReferenceFrames(int end48) => Factor * end48 + Taps;

        public struct Result
        {
            /// <summary>The strongest component absent from the reference, below 10 kHz, relative to the strongest component, dB.</summary>
            public double below10kDb;
            /// <summary>The same up to 20 kHz.</summary>
            public double upTo20kDb;
            /// <summary>Where the strongest one up to 20 kHz is.</summary>
            public double worstHz;

            public override string ToString() => FormattableString.Invariant($"below 10 kHz {below10kDb:F1} dB, up to 20 kHz {upTo20kDb:F1} dB at {worstHz:F0} Hz");
        }

        /// <summary>
        /// Compares <paramref name="render48"/> and <paramref name="render192"/> (both the mid signal of the
        /// same events) over <see cref="Spectrum.AliasingFftSize"/> frames of the 48 kHz render from <paramref name="start"/>.
        /// </summary>
        /// <param name="harmonicHz">
        /// For a periodic sound, its fundamental: bins within <see cref="GuardBins"/> + 1 of its multiples
        /// are left out. Aliases of a periodic sound never land on its harmonics (unless the rate is
        /// a multiple of the fundamental), so what differs there is timbre: a band-limited read
        /// through a phase warp drops harmonics of the table that would have cancelled others (M3).
        /// 0 (the default) leaves nothing out.
        /// </param>
        public static Result Measure(float[] render48, float[] render192, int start, double harmonicHz = 0)
        {
            const int n = Spectrum.AliasingFftSize;
            float[] reference = Decimate(render192, start, n);
            double[] x = Spectrum.Magnitudes(new ReadOnlySpan<float>(render48, start, n), n);
            double[] r = Spectrum.Magnitudes(reference, n);
            return Compare(x, r, 48000, harmonicHz);
        }

        /// <summary>The comparison of two magnitude spectra of the same length at <paramref name="sampleRate"/>.</summary>
        public static Result Compare(double[] x, double[] reference, double sampleRate, double harmonicHz = 0)
        {
            int bins = x.Length;
            double binHz = sampleRate / (2.0 * (bins - 1));
            double strongest = 0;
            for (int b = GuardBins + 1; b < bins; b++) strongest = Math.Max(strongest, x[b]);
            double absentRatio = Math.Pow(10, -AbsentDb / 20);
            double worstBelow = 0, worstUpTo = 0, worstHz = 0;
            for (int b = GuardBins + 1; b < bins; b++)
            {
                double hz = b * binHz;
                if (hz > 20000) break;
                if (harmonicHz > 0 && Math.Abs(hz - Math.Round(hz / harmonicHz) * harmonicHz) <= (GuardBins + 1) * binHz) continue;
                double near = 0;
                for (int k = Math.Max(0, b - GuardBins); k <= Math.Min(bins - 1, b + GuardBins); k++) near = Math.Max(near, reference[k]);
                if (near > x[b] * absentRatio) continue;
                if (x[b] > worstUpTo)
                {
                    worstUpTo = x[b];
                    worstHz = hz;
                }
                if (hz < 10000) worstBelow = Math.Max(worstBelow, x[b]);
            }
            double Db(double v) => 20 * Math.Log10(Math.Max(v, 1e-300) / Math.Max(strongest, 1e-300));
            return new Result { below10kDb = Math.Max(-300, Db(worstBelow)), upTo20kDb = Math.Max(-300, Db(worstUpTo)), worstHz = worstHz };
        }
    }
}
