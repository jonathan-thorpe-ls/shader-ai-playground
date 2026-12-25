// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.6, M14): PolyBlepOscillator over four lanes,
// the same arithmetic per lane, with the corrections' branches replaced by selects.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Four <see cref="PolyBlepOscillator"/>s that share their shape and pulse width (the unison
    /// parts of one note) but not their frequency or phase, one per <c>float4</c> lane.
    /// </summary>
    public struct PolyBlepOscillator4
    {
        public float4 phase;
        public float4 increment;
        public OscillatorShape shape;
        float _pulseWidth;
        float _sampleRate;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            _pulseWidth = 0.5f;
            phase = increment = float4.zero;
        }

        public void Reset(float4 startPhase) => phase = startPhase;

        /// <summary>As <see cref="Phasor.SetFrequency"/>, for one lane.</summary>
        public void SetFrequency(int lane, float hz) => increment[lane] = hz / _sampleRate;

        /// <summary>As <see cref="PolyBlepOscillator.SetPulseWidth"/>.</summary>
        public void SetPulseWidth(float width) =>
            _pulseWidth = math.clamp(width, PolyBlepOscillator.MinPulseWidth, PolyBlepOscillator.MaxPulseWidth);

        /// <summary><see cref="PolyBlepOscillator.PolyBlep"/> per lane.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 PolyBlep2(float4 t, float4 dt)
        {
            float4 xa = t / dt;
            float4 after = xa + xa - xa * xa - 1f;
            float4 xb = (t - 1f) / dt;
            float4 before = xb * xb + xb + xb + 1f;
            return math.select(math.select(float4.zero, before, t > 1f - dt), after, t < dt);
        }

        /// <summary><see cref="PolyBlepOscillator.PolyBlep4"/> per lane; zero at once when no lane is within two samples of a step.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 PolyBlep4(float4 t, float4 dt)
        {
            float4 span = dt + dt;
            bool4 near = t < span | t > 1f - span;
            bool4 fallback = dt >= 0.25f;
            if (!math.any(near | fallback)) return float4.zero;

            float4 x = t / dt;
            float4 x2 = x * x;
            float4 inner = -1f + x * (4f / 3f) - x2 * x * (2f / 3f) + x2 * x2 * 0.25f;
            float4 u = 2f - x;
            float4 u2 = u * u;
            float4 after = math.select(-u2 * u2 * (1f / 12f), inner, x < 1f);

            float4 xb = (t - 1f) / dt;
            float4 xb2 = xb * xb;
            float4 innerB = 1f + xb * (4f / 3f) - xb2 * xb * (2f / 3f) - xb2 * xb2 * 0.25f;
            float4 ub = xb + 2f;
            float4 ub2 = ub * ub;
            float4 before = math.select(ub2 * ub2 * (1f / 12f), innerB, xb >= -1f);

            float4 r = math.select(math.select(float4.zero, before, t > 1f - span), after, t < span);
            return math.any(fallback) ? math.select(r, PolyBlep2(t, dt), fallback) : r;
        }

        /// <summary><see cref="PolyBlepOscillator.PolyBlamp"/> per lane.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 PolyBlamp(float4 t, float4 dt)
        {
            float4 ua = t / dt - 1f;
            float4 after = -ua * ua * ua * (1f / 6f);
            float4 ub = (t - 1f) / dt + 1f;
            float4 before = ub * ub * ub * (1f / 6f);
            return math.select(math.select(float4.zero, before, t > 1f - dt), after, t < dt);
        }

        /// <summary><see cref="PolyBlepOscillator.PolyBlamp4"/> per lane; zero at once when no lane is within two samples of a corner.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 PolyBlamp4(float4 t, float4 dt)
        {
            float4 x = math.min(t, 1f - t) / dt;
            bool4 fallback = dt >= 0.25f;
            if (!math.any(x < 2f | fallback)) return float4.zero;
            float4 u = 2f - x, u2 = u * u;
            float4 v = 1f - x, v2 = v * v;
            float4 r = u2 * u2 * u;
            r = math.select(r, r - 4f * v2 * v2 * v, x < 1f) * (1f / 120f);
            r = math.select(r, float4.zero, x >= 2f);
            return math.any(fallback) ? math.select(r, PolyBlamp(t, dt), fallback) : r;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4 Next()
        {
            float4 dt = increment;
            float4 t = phase;
            float4 n = t + dt;
            n -= (float4)(int4)n;
            phase = math.select(n, n + 1f, n < 0f);
            switch (shape)
            {
                case OscillatorShape.Saw:
                    return 2f * t - 1f - PolyBlep4(t, dt);
                case OscillatorShape.Pulse:
                {
                    float w = _pulseWidth;
                    float4 naive = math.select(new float4(-1f), new float4(1f), t < w);
                    float4 fall = t - w;
                    fall -= math.floor(fall);
                    return naive + PolyBlep4(t, dt) - PolyBlep4(fall, dt);
                }
                case OscillatorShape.Triangle:
                {
                    float4 naive = 1f - 4f * math.abs(t - 0.5f);
                    float4 peak = t - 0.5f;
                    peak -= math.floor(peak);
                    return naive + 8f * dt * (PolyBlamp4(t, dt) - PolyBlamp4(peak, dt));
                }
                default:
                    // Burst's vector sine differs from its scalar one by up to 7.2e-7 in the voice's
                    // output (M14); calling the scalar sine per lane gave the same difference.
                    return math.sin(2f * math.PI * t);
            }
        }
    }
}
