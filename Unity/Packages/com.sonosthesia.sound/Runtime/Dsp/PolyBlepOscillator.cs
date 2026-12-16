// SPDX-License-Identifier: MIT
//
// Band-limited saw and pulse by the polynomial band-limited step (PolyBLEP), written from
// V. Välimäki and A. Huovilainen, "Antialiasing Oscillators in Subtractive Synthesis", IEEE
// Signal Processing Magazine 24(2), 2007 (the two-sample, second-order residual), and, since
// phase 3 (M13), from V. Välimäki, J. Pekonen, J. Nam, "Perceptually informed synthesis of
// bandlimited classical waveforms using integrated polynomial interpolation", JASA 131(1),
// 2012 (the four-sample residual of the integrated cubic B-spline, used for saw and pulse).
// The naive waveform's discontinuities are corrected by the residual over the samples around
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
    /// Saw, pulse, triangle and sine oscillator. Saw and pulse are band-limited with the
    /// four-sample PolyBLEP (<see cref="PolyBlep4"/>), triangle with the two-sample PolyBLAMP; sine needs no correction. Output in about [-1, 1]. Positive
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
        /// Twice the residual of a unit step band-limited by the integrated third-order B-spline,
        /// over the two samples before and the two after a step at phase 0 (phase 3, M13). Same
        /// convention as <see cref="PolyBlep"/>, which is the first-order (linear) case. Written
        /// from V. Välimäki, J. Pekonen, J. Nam, "Perceptually informed synthesis of bandlimited
        /// classical waveforms using integrated polynomial interpolation", JASA 131(1), 2012: the
        /// step's correction is the integral of the cubic B-spline kernel, minus the unit step.
        /// For x the time from the step in samples: (x + 2)^4 / 12 on [-2, -1),
        /// 1 + 4x/3 - 2x^3/3 - x^4/4 on [-1, 0), -1 + 4x/3 - 2x^3/3 + x^4/4 on [0, 1),
        /// -(2 - x)^4 / 12 on [1, 2). Needs <paramref name="dt"/> under 0.25 (12 kHz at 48 kHz).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float PolyBlep4(float t, float dt)
        {
            // Above 12 kHz the two sides would overlap: the two-sample correction instead.
            if (dt >= 0.25f) return PolyBlep(t, dt);
            float span = dt + dt;
            if (t < span)
            {
                float x = t / dt;
                if (x < 1f)
                {
                    float x2 = x * x;
                    return -1f + x * (4f / 3f) - x2 * x * (2f / 3f) + x2 * x2 * 0.25f;
                }
                float u = 2f - x;
                float u2 = u * u;
                return -u2 * u2 * (1f / 12f);
            }
            if (t > 1f - span)
            {
                float x = (t - 1f) / dt;
                if (x >= -1f)
                {
                    float x2 = x * x;
                    return 1f + x * (4f / 3f) - x2 * x * (2f / 3f) - x2 * x2 * 0.25f;
                }
                float u = x + 2f;
                float u2 = u * u;
                return u2 * u2 * (1f / 12f);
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
                    return 2f * t - 1f - PolyBlep4(t, dt);
                case OscillatorShape.Pulse:
                {
                    float w = _pulseWidth;
                    float naive = t < w ? 1f : -1f;
                    float fall = t - w;
                    fall -= math.floor(fall);
                    return naive + PolyBlep4(t, dt) - PolyBlep4(fall, dt);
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
