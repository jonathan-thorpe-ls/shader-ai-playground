// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.6, M14): StateVariableFilter over four
// lanes, the same arithmetic per lane, so each lane equals the scalar filter bit for bit.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Four <see cref="StateVariableFilter"/>s that share their coefficients and mode (the unison
    /// parts of one note), one per <c>float4</c> lane.
    /// </summary>
    public struct StateVariableFilter4
    {
        public SvfMode mode;
        float _sampleRate;
        float _k, _a1, _a2, _a3;
        float4 _ic1eq, _ic2eq;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCoefficients(1000f, 0.70710678f);
        }

        public void Reset()
        {
            _ic1eq = float4.zero;
            _ic2eq = float4.zero;
        }

        /// <summary>As <see cref="StateVariableFilter.SetCoefficients"/>, for every lane.</summary>
        public void SetCoefficients(float cutoffHz, float q)
        {
            float fc = math.clamp(cutoffHz, StateVariableFilter.MinCutoffHz, StateVariableFilter.MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _k = 1f / math.max(q, StateVariableFilter.MinQ);
            _a1 = 1f / (1f + g * (g + _k));
            _a2 = g * _a1;
            _a3 = g * _a2;
        }

        /// <summary>As <see cref="StateVariableFilter.Coefficients"/>: (k, a1, a2, a3), shared by the four lanes.</summary>
        public float4 Coefficients
        {
            get => new float4(_k, _a1, _a2, _a3);
            set { _k = value.x; _a1 = value.y; _a2 = value.z; _a3 = value.w; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4 Next(float4 v0)
        {
            float4 v3 = v0 - _ic2eq;
            float4 v1 = _a1 * _ic1eq + _a2 * v3;
            float4 v2 = _ic2eq + _a2 * _ic1eq + _a3 * v3;
            _ic1eq = 2f * v1 - _ic1eq;
            _ic2eq = 2f * v2 - _ic2eq;
            if (mode == SvfMode.LowPass) return v2;
            if (mode == SvfMode.BandPass) return v1;
            return v0 - _k * v1 - v2;
        }
    }
}
