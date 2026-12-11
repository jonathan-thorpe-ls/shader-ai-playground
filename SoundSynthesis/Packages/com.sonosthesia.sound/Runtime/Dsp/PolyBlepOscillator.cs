// SPDX-License-Identifier: MIT
//
// Band-limited saw and pulse by the two-sample polynomial band-limited step (PolyBLEP), written
// from V. Välimäki and A. Huovilainen, "Antialiasing Oscillators in Subtractive Synthesis",
// IEEE Signal Processing Magazine 24(2), 2007. The naive waveform's discontinuities are
// corrected by a second-order polynomial residual over the sample before and the sample after
// each step.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum PolyBlepShape : byte
    {
        Saw,
        Pulse,
    }

    /// <summary>
    /// Saw and pulse oscillator, band-limited with PolyBLEP. Output in about [-1, 1]. Positive
    /// frequencies only.
    /// </summary>
    public struct PolyBlepOscillator
    {
        public const float MinPulseWidth = 0.01f;
        public const float MaxPulseWidth = 0.99f;

        public Phasor phasor;
        public PolyBlepShape shape;
        float _pulseWidth;

        public float PulseWidth => _pulseWidth;

        public void Init(float sampleRate)
        {
            phasor.Init(sampleRate);
            _pulseWidth = 0.5f;
            Reset();
        }

        public void Reset(float startPhase = 0f) => phasor.Reset(startPhase);

        public void SetFrequency(float hz) => phasor.SetFrequency(hz);

        /// <summary>Fraction of the period spent high, clamped to [0.01, 0.99].</summary>
        public void SetPulseWidth(float width) => _pulseWidth = math.clamp(width, MinPulseWidth, MaxPulseWidth);

        /// <summary>
        /// Residual of the band-limited unit step against the naive one, for a step at phase 0.
        /// <paramref name="t"/> is the phase in [0, 1), <paramref name="dt"/> the phase increment.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float PolyBlep(float t, float dt)
        {
            if (t < dt)
            {
                float x = t / dt;
                return x + x - x * x - 1f;
            }
            if (t > 1f - dt)
            {
                float x = (t - 1f) / dt;
                return x * x + x + x + 1f;
            }
            return 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next()
        {
            float dt = phasor.increment;
            float t = phasor.Next();
            if (shape == PolyBlepShape.Saw)
                return 2f * t - 1f - PolyBlep(t, dt);

            float w = _pulseWidth;
            float naive = t < w ? 1f : -1f;
            float fall = t - w;
            fall -= math.floor(fall);
            return naive + PolyBlep(t, dt) - PolyBlep(fall, dt);
        }

        public unsafe void Process(float* output, int count)
        {
            for (int i = 0; i < count; i++)
                output[i] = Next();
        }
    }
}
