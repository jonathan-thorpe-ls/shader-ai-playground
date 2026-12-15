// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Phase accumulator. Phase is in cycles, kept in [0, 1).
    /// </summary>
    public struct Phasor
    {
        public float phase;
        public float increment;
        float _sampleRate;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
        }

        public void Reset(float startPhase = 0f)
        {
            phase = startPhase;
        }

        /// <summary>Frequency in hertz; negative values run the phase backwards.</summary>
        public void SetFrequency(float hz)
        {
            increment = hz / _sampleRate;
        }

        /// <summary>Returns the current phase, then advances by one sample.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next()
        {
            float p = phase;
            float n = p + increment;
            n -= (int)n;
            if (n < 0f) n += 1f;
            phase = n;
            return p;
        }
    }
}
