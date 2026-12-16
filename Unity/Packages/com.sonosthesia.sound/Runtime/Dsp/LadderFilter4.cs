// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.6, M14): LadderFilter over four lanes, the
// same arithmetic per lane, so each lane equals the scalar filter bit for bit.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Four <see cref="LadderFilter"/>s that share their coefficients (the unison parts of one
    /// note), one per <c>float4</c> lane. Each lane computes exactly what the scalar filter does.
    /// </summary>
    public struct LadderFilter4
    {
        float _sampleRate;
        float _g, _k, _beta, _denominator;
        float4 _s1, _s2, _s3, _s4;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCoefficients(1000f, 0f);
        }

        public void Reset()
        {
            _s1 = _s2 = _s3 = _s4 = float4.zero;
        }

        /// <summary>As <see cref="LadderFilter.SetCoefficients"/>, for every lane.</summary>
        public void SetCoefficients(float cutoffHz, float feedback)
        {
            float fc = math.clamp(cutoffHz, LadderFilter.MinCutoffHz, LadderFilter.MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _g = g / (1f + g);
            _beta = 1f - _g;
            _k = math.clamp(feedback, 0f, LadderFilter.MaxFeedback);
            float g2 = _g * _g;
            _denominator = 1f / (1f + _k * g2 * g2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 Stage(float4 x, ref float4 s, float g)
        {
            float4 v = (x - s) * g;
            float4 y = v + s;
            s = y + v;
            return y;
        }

        /// <summary><see cref="LadderFilter.Tanh"/> per lane: the rational branch, and the exponential one only when a lane needs it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 Tanh(float4 x)
        {
            float4 a = math.abs(x);
            float4 x2 = x * x;
            float4 small = x * (10395f + x2 * (1260f + 21f * x2)) / (10395f + x2 * (4725f + x2 * (210f + x2)));
            bool4 inside = a < 1f;
            if (math.all(inside)) return small;
            float4 e = math.exp(2f * math.min(a, 10f));
            float4 t = (e - 1f) / (e + 1f);
            float4 large = math.select(t, -t, x < 0f);
            return math.select(large, small, inside);
        }

        /// <summary>As <see cref="LadderFilter.Coefficients"/>: (g, beta, k, denominator), shared by the four lanes.</summary>
        public float4 Coefficients
        {
            get => new float4(_g, _beta, _k, _denominator);
            set { _g = value.x; _beta = value.y; _k = value.z; _denominator = value.w; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4 Next(float4 x)
        {
            float g = _g;
            float b = _beta;
            float4 S = b * (g * (g * (g * _s1 + _s2) + _s3) + _s4);
            float4 u = (x - _k * S) * _denominator;
            float4 y1 = Stage(Tanh(u), ref _s1, g);
            float4 y2 = Stage(Tanh(y1), ref _s2, g);
            float4 y3 = Stage(Tanh(y2), ref _s3, g);
            return Stage(Tanh(y3), ref _s4, g);
        }
    }
}
