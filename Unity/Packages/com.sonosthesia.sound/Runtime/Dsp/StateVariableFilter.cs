// SPDX-License-Identifier: MIT
//
// Linear trapezoidal (topology-preserving transform) state variable filter, written from
// A. Simper, "Linear Trapezoidal Integrated State Variable Filter With Low Noise Optimisation"
// (Cytomic, SvfLinearTrapOptimised2, 2013) and V. Zavalishin, "The Art of VA Filter Design",
// rev. 2.1.2, chapters 3 and 4. The analog prototype is H(s) = 1 / (s^2 + s/Q + 1) with the
// cutoff prewarped, so the discrete response equals the bilinear transform of the prototype.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum SvfMode : byte
    {
        LowPass,
        BandPass,
        HighPass,
    }

    public struct StateVariableFilter
    {
        /// <summary>Cutoff is clamped below this fraction of the sample rate.</summary>
        public const float MaxCutoffRatio = 0.49f;
        public const float MinCutoffHz = 1f;
        public const float MinQ = 0.025f;

        public SvfMode mode;
        float _sampleRate;
        float _k, _a1, _a2, _a3;
        float _ic1eq, _ic2eq;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCoefficients(1000f, 0.70710678f);
        }

        public void Reset()
        {
            _ic1eq = 0f;
            _ic2eq = 0f;
        }

        /// <summary>
        /// g = tan(pi fc / fs), k = 1 / Q. Cutoff clamped to [1 Hz, 0.49 fs], Q to at least 0.025.
        /// </summary>
        public void SetCoefficients(float cutoffHz, float q)
        {
            float fc = math.clamp(cutoffHz, MinCutoffHz, MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _k = 1f / math.max(q, MinQ);
            _a1 = 1f / (1f + g * (g + _k));
            _a2 = g * _a1;
            _a3 = g * _a2;
        }

        /// <summary>One sample, all three outputs.</summary>
        /// <summary>
        /// The coefficients (k, a1, a2, a3), for a caller that interpolates them between two
        /// settings sample by sample (phase 3, M16) instead of calling <see cref="SetCoefficients"/>.
        /// </summary>
        public float4 Coefficients
        {
            get => new float4(_k, _a1, _a2, _a3);
            set { _k = value.x; _a1 = value.y; _a2 = value.z; _a3 = value.w; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Next(float v0, out float low, out float band, out float high)
        {
            float v3 = v0 - _ic2eq;
            float v1 = _a1 * _ic1eq + _a2 * v3;
            float v2 = _ic2eq + _a2 * _ic1eq + _a3 * v3;
            _ic1eq = 2f * v1 - _ic1eq;
            _ic2eq = 2f * v2 - _ic2eq;
            low = v2;
            band = v1;
            high = v0 - _k * v1 - v2;
        }

        /// <summary>One sample of the output selected by <see cref="mode"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float v0)
        {
            Next(v0, out float low, out float band, out float high);
            return mode == SvfMode.LowPass ? low : mode == SvfMode.BandPass ? band : high;
        }

        /// <summary>Filters <paramref name="count"/> samples in place.</summary>
        public unsafe void Process(float* buffer, int count)
        {
            for (int i = 0; i < count; i++)
                buffer[i] = Next(buffer[i]);
        }
    }
}
