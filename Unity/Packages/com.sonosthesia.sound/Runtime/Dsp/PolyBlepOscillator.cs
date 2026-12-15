// SPDX-License-Identifier: MIT
//
// Band-limited saw and pulse by the two-sample polynomial band-limited step (PolyBLEP), written
// from V. Välimäki and A. Huovilainen, "Antialiasing Oscillators in Subtractive Synthesis",
// IEEE Signal Processing Magazine 24(2), 2007. The naive waveform's discontinuities are
// corrected by a second-order polynomial residual over the sample before and the sample after
// each step. The triangle's corners are corrected the same way with the integral of that
// residual (PolyBLAMP), scaled by the change of slope at the corner; see Välimäki and
// Huovilainen 2007 and E. Esqueda, V. Välimäki, S. Bilbao, "Rounding Corners with BLAMP",
// DAFx 2016.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum OscillatorShape : byte
    {
        Saw,
        Pulse,
        Triangle,
        Sine,
    }

    /// <summary>
    /// Saw, pulse, triangle and sine oscillator. Saw and pulse are band-limited with PolyBLEP,
    /// triangle with PolyBLAMP; sine needs no correction. Output in about [-1, 1]. Positive
    /// frequencies only.
    /// </summary>
    /// <remarks>
    /// Phase 0 is the start of the cycle: the saw is at -1 rising, the pulse goes high, the
    /// triangle is at -1 rising to +1 at phase 0.5, the sine is at 0 rising.
    /// </remarks>
    public struct PolyBlepOscillator
    {
        public const float MinPulseWidth = 0.01f;
        public const float MaxPulseWidth = 0.99f;

        public Phasor phasor;
        public OscillatorShape shape;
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

        /// <summary>
        /// Residual of the band-limited unit ramp against the naive one, for a slope change of one
        /// per sample at phase 0: the integral, over samples, of half of <see cref="PolyBlep"/>
        /// (the unit step's residual). (u + 1)^3 / 6 for the sample before the corner and
        /// -(u - 1)^3 / 6 for the sample after, u being the time from the corner in samples.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float PolyBlamp(float t, float dt)
        {
            if (t < dt)
            {
                float u = t / dt - 1f;
                return -u * u * u * (1f / 6f);
            }
            if (t > 1f - dt)
            {
                float u = (t - 1f) / dt + 1f;
                return u * u * u * (1f / 6f);
            }
            return 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next()
        {
            float dt = phasor.increment;
            float t = phasor.Next();
            switch (shape)
            {
                case OscillatorShape.Saw:
                    return 2f * t - 1f - PolyBlep(t, dt);
                case OscillatorShape.Pulse:
                {
                    float w = _pulseWidth;
                    float naive = t < w ? 1f : -1f;
                    float fall = t - w;
                    fall -= math.floor(fall);
                    return naive + PolyBlep(t, dt) - PolyBlep(fall, dt);
                }
                case OscillatorShape.Triangle:
                {
                    // Slope +4 per cycle on [0, 0.5), -4 on [0.5, 1): the slope per sample changes
                    // by +8 dt at phase 0 and by -8 dt at phase 0.5.
                    float naive = 1f - 4f * math.abs(t - 0.5f);
                    float peak = t - 0.5f;
                    peak -= math.floor(peak);
                    return naive + 8f * dt * (PolyBlamp(t, dt) - PolyBlamp(peak, dt));
                }
                default:
                    return math.sin(2f * math.PI * t);
            }
        }

        public unsafe void Process(float* output, int count)
        {
            for (int i = 0; i < count; i++)
                output[i] = Next();
        }
    }
}
