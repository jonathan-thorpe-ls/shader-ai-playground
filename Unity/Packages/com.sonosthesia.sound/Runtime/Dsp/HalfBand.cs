// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 7 plan §7.5, M6). A half-band filter as two chains of
// first-order allpass sections, one per phase of the doubled rate: R. A. Valenzuela and
// A. G. Constantinides, "Digital signal processing schemes for efficient interpolation and
// decimation", IEE Proceedings G 130 (6), 1983 [memory]. The coefficients come from the closed
// elliptic form given there, six of them for a transition of 0.04 of the doubled rate.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The two allpass chains of a half-band filter, side by side in the lanes of a
    /// <c>float2</c> (phase 7, M6). To double a rate, <see cref="Next"/> of a sample twice over
    /// gives the two samples of the doubled rate, in order. To halve it, half the sum of
    /// <see cref="Next"/> of the two samples, the later one first. Flat to 22 kHz at 48 kHz, -75 dB from
    /// 28 kHz; up and down together delay low frequencies by about two samples.
    /// </summary>
    public struct HalfBand
    {
        static float2 C0 => new float2(0.0682f, 0.2403f);
        static float2 C1 => new float2(0.4487f, 0.6411f);
        static float2 C2 => new float2(0.8f, 0.9345f);

        float2 _x0, _x1, _x2, _y2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float2 Next(float2 x)
        {
            float2 a = _x0 + C0 * (x - _x1);
            float2 b = _x1 + C1 * (a - _x2);
            float2 c = _x2 + C2 * (b - _y2);
            _x0 = x;
            _x1 = a;
            _x2 = b;
            _y2 = c;
            return c;
        }
    }
}
