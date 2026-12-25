// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9). The half-band filter of HalfBand (two
// chains of allpass sections: R. A. Valenzuela and A. G. Constantinides, IEE Proceedings G 130 (6),
// 1983) turned by a quarter of the sample rate, which makes a pair of chains a quarter of a cycle
// apart: R. Ansari, "IIR discrete-time Hilbert transformers", IEEE Trans. ASSP 35 (8), 1987. The
// coefficients come from the same closed form, twelve of them for 20 Hz to 23,980 Hz at 48 kHz.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// A signal as two of equal level, a quarter of a cycle apart at every frequency from 20 Hz: with
    /// them a sound can be shifted in frequency. What is left of the other side is 67 dB down. Both
    /// have the phase of the filter, so a dry part to mix with them is <c>cosine</c>, not the input.
    /// </summary>
    public unsafe struct HilbertPair
    {
        const int Sections = 6;

        // The signal before the first section and after each, one and two samples ago; the two chains side by side.
        fixed float _one[2 * (Sections + 1)], _two[2 * (Sections + 1)];
        float _late;

        static float2 Coefficient(int section)
        {
            switch (section)
            {
                case 0: return new float2(0.0813038f, 0.2781483f);
                case 1: return new float2(0.4988893f, 0.6810520f);
                case 2: return new float2(0.8080015f, 0.8882776f);
                case 3: return new float2(0.9363043f, 0.9641790f);
                case 4: return new float2(0.9801411f, 0.9893170f);
                default: return new float2(0.9947893f, 0.9984435f);
            }
        }

        public void Reset() => this = default;

        /// <param name="cosine">The signal, its phase moved.</param>
        /// <param name="sine">The same, a quarter of a cycle later.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Next(float x, out float cosine, out float sine)
        {
            fixed (float* ones = _one)
            fixed (float* twos = _two)
            {
                float2* one = (float2*)ones, two = (float2*)twos;
                float2 y = x + 1e-18f;
                for (int k = 0; k < Sections; k++)
                {
                    // y[n] = c (x[n] + y[n - 2]) - x[n - 2]
                    float2 next = Coefficient(k) * (y + two[k + 1]) - two[k];
                    two[k] = one[k];
                    one[k] = y;
                    y = next;
                }
                two[Sections] = one[Sections];
                one[Sections] = y;
                cosine = y.x;
                sine = _late;
                _late = y.y;
            }
        }
    }

    /// <summary>
    /// A sine and a cosine that turn by the same angle each sample of a control block: no function in
    /// the loop, whose last bits would change with the host's block. The angle is right at each
    /// block's start, so nothing drifts.
    /// </summary>
    public struct Rotor
    {
        double _phase;
        /// <summary>Cosine and sine now, and of a sample's turn.</summary>
        float2 _now, _turn;

        public void Reset() => _phase = 0;

        public void Begin(float hz, float sampleRate, int frames)
        {
            double turn = hz / (double)sampleRate;
            math.sincos(2.0 * math.PI_DBL * _phase, out double s, out double c);
            _now = new float2((float)c, (float)s);
            math.sincos(2.0 * math.PI_DBL * turn, out s, out c);
            _turn = new float2((float)c, (float)s);
            _phase += turn * frames;
            _phase -= math.floor(_phase);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float2 Next()
        {
            float2 y = _now;
            _now = new float2(y.x * _turn.x - y.y * _turn.y, y.x * _turn.y + y.y * _turn.x);
            return y;
        }
    }
}
