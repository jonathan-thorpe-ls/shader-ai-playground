// SPDX-License-Identifier: MIT
//
// Trapezoidal (topology-preserving transform) one-pole low-pass, written from V. Zavalishin,
// "The Art of VA Filter Design", rev. 2.1.2, chapter 3: y = G x + (1 - G) s with
// G = g / (1 + g), g = tan(pi fc / fs). Its response is the bilinear transform of 1 / (1 + s)
// with the cutoff prewarped, so the -3 dB point is at the cutoff.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public struct OnePoleLowPass
    {
        public const float MaxCutoffRatio = 0.49f;
        public const float MinCutoffHz = 0.01f;

        float _sampleRate;
        float _g;
        float _s;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCutoff(1000f);
        }

        public void Reset(float value = 0f) => _s = value;

        /// <summary>The share of a sample that reaches the output at once, 0..1. It is also the power of the impulse response.</summary>
        public float Direct => _g;

        /// <summary>Cutoff in hertz, clamped to [0.01 Hz, 0.49 fs].</summary>
        public void SetCutoff(float cutoffHz)
        {
            float fc = math.clamp(cutoffHz, MinCutoffHz, MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _g = g / (1f + g);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x)
        {
            float v = (x - _s) * _g;
            float y = v + _s;
            _s = y + v;
            return y;
        }

        /// <summary>Filters <paramref name="count"/> samples in place.</summary>
        public unsafe void Process(float* buffer, int count)
        {
            for (int i = 0; i < count; i++)
                buffer[i] = Next(buffer[i]);
        }
    }
}
