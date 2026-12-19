// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5). The linear trapezoidal state
// variable filter of StateVariableFilter (A. Simper, 2013; V. Zavalishin, "The Art of VA Filter
// Design", rev. 2.1.2, chapters 3 and 4) with a saturator on its input and on its band-pass state,
// in the spirit of Zavalishin's nonlinear SVF (chapter 6): the saturator sits in the resonance
// loop, so the resonance compresses instead of ringing clean [memory]. Solving the loop with the
// saturator inside (Newton iterations) was not done: the state is saturated after the linear step.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The state variable filter with drive (phase 5 plan §5.5): the input passes through tanh at
    /// a drive of 1 to <see cref="MaxDrive"/> (scaled back by the drive's square root, so a louder
    /// drive is denser rather than only louder), and the band-pass state through tanh after each
    /// step, which bounds the filter at any resonance: it rings no higher than the saturator's
    /// ceiling and stays finite at every corner of cutoff, resonance and drive. Coefficients as
    /// <see cref="StateVariableFilter"/>, and they can be ramped the same way.
    /// </summary>
    public struct DriveFilter
    {
        public const float MaxDrive = 16f;
        /// <summary>Added to the input, so a decaying state never reaches denormal range (as `StereoDelay` does).</summary>
        const float AntiDenormal = 1e-18f;

        public SvfMode mode;
        float _sampleRate;
        float _k, _a1, _a2, _a3;
        float _ic1eq, _ic2eq;
        float _drive, _makeUp;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCoefficients(1000f, 0.70710678f);
            SetDrive(1f);
        }

        public void Reset()
        {
            _ic1eq = 0f;
            _ic2eq = 0f;
        }

        public void SetCoefficients(float cutoffHz, float q)
        {
            float fc = math.clamp(cutoffHz, StateVariableFilter.MinCutoffHz, StateVariableFilter.MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _k = 1f / math.max(q, StateVariableFilter.MinQ);
            _a1 = 1f / (1f + g * (g + _k));
            _a2 = g * _a1;
            _a3 = g * _a2;
        }

        public float4 Coefficients
        {
            get => new float4(_k, _a1, _a2, _a3);
            set { _k = value.x; _a1 = value.y; _a2 = value.z; _a3 = value.w; }
        }

        /// <summary>The input drive, 1 to <see cref="MaxDrive"/>.</summary>
        public void SetDrive(float drive)
        {
            _drive = math.clamp(drive, 1f, MaxDrive);
            _makeUp = 1f / math.sqrt(_drive);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Next(float x, out float low, out float band, out float high)
        {
            float v0 = LadderFilter.Tanh(_drive * x + AntiDenormal) * _makeUp;
            float v3 = v0 - _ic2eq;
            float v1 = _a1 * _ic1eq + _a2 * v3;
            float v2 = _ic2eq + _a2 * _ic1eq + _a3 * v3;
            // The band-pass state passes the saturator: the resonance loop compresses.
            _ic1eq = LadderFilter.Tanh(2f * v1 - _ic1eq);
            _ic2eq = 2f * v2 - _ic2eq;
            low = v2;
            band = v1;
            high = v0 - _k * v1 - v2;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x)
        {
            Next(x, out float low, out float band, out float high);
            return mode == SvfMode.LowPass ? low : mode == SvfMode.BandPass ? band : high;
        }
    }
}
