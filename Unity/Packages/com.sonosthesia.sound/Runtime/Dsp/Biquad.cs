// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5) from R. Bristow-Johnson, "Cookbook
// formulae for audio EQ biquad filter coefficients" (the low shelf, peaking EQ and high shelf,
// with the shelves' slope S = 1) [memory], in transposed direct form II.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum BiquadMode : byte
    {
        LowShelf,
        Peak,
        HighShelf,
    }

    /// <summary>A second-order section for the EQ (phase 5 plan §5.5): low shelf, peak, high shelf.</summary>
    public struct Biquad
    {
        /// <summary>Added to the input, so a decaying state never reaches denormal range (as `StereoDelay` does).</summary>
        const float AntiDenormal = 1e-18f;

        float _b0, _b1, _b2, _a1, _a2;
        float _z1, _z2;

        public void Reset()
        {
            _z1 = 0f;
            _z2 = 0f;
        }

        /// <summary>
        /// The coefficients for a mode at a frequency, a gain in dB and, for the peak, a Q (the
        /// shelves use slope 1). Computed in double precision, as a low shelf at 30 Hz needs.
        /// </summary>
        public void Set(BiquadMode mode, float sampleRate, float hz, float gainDb, float q = 0.70710678f)
        {
            double f = math.clamp(hz, 10.0, 0.49 * sampleRate);
            double a = math.pow(10.0, gainDb / 40.0);
            double w = 2.0 * math.PI_DBL * f / sampleRate;
            double cs = math.cos(w), sn = math.sin(w);
            double b0, b1, b2, a0, a1, a2;
            if (mode == BiquadMode.Peak)
            {
                double alpha = sn / (2.0 * math.max(q, 0.05));
                b0 = 1 + alpha * a; b1 = -2 * cs; b2 = 1 - alpha * a;
                a0 = 1 + alpha / a; a1 = -2 * cs; a2 = 1 - alpha / a;
            }
            else
            {
                // Slope S = 1: alpha = sin w / 2 · sqrt((A + 1/A)(1/S - 1) + 2) = sin w / √2.
                double alpha = sn / math.SQRT2_DBL;
                double sq = 2 * math.sqrt(a) * alpha;
                if (mode == BiquadMode.LowShelf)
                {
                    b0 = a * ((a + 1) - (a - 1) * cs + sq);
                    b1 = 2 * a * ((a - 1) - (a + 1) * cs);
                    b2 = a * ((a + 1) - (a - 1) * cs - sq);
                    a0 = (a + 1) + (a - 1) * cs + sq;
                    a1 = -2 * ((a - 1) + (a + 1) * cs);
                    a2 = (a + 1) + (a - 1) * cs - sq;
                }
                else
                {
                    b0 = a * ((a + 1) + (a - 1) * cs + sq);
                    b1 = -2 * a * ((a - 1) + (a + 1) * cs);
                    b2 = a * ((a + 1) + (a - 1) * cs - sq);
                    a0 = (a + 1) - (a - 1) * cs + sq;
                    a1 = 2 * ((a - 1) - (a + 1) * cs);
                    a2 = (a + 1) - (a - 1) * cs - sq;
                }
            }
            _b0 = (float)(b0 / a0);
            _b1 = (float)(b1 / a0);
            _b2 = (float)(b2 / a0);
            _a1 = (float)(a1 / a0);
            _a2 = (float)(a2 / a0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x)
        {
            x += AntiDenormal;
            float y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return y;
        }
    }
}
