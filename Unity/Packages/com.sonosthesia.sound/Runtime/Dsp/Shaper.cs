// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5). First-order antiderivative
// anti-aliasing as in J. D. Parker, V. Zavalishin and E. Le Bivic, "Reducing the aliasing of
// nonlinear waveshaping using continuous-time convolution", DAFx 2016 [memory]: the output is the
// difference of the shaper's antiderivative between two inputs over their difference, and the
// shaper at their midpoint when they are too close. The antiderivatives (log cosh for tanh,
// -cos for the sine folder) are standard.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>The shaper's kinds (phase 5 plan §5.5). New ones are appended.</summary>
    public enum ShaperMode : byte
    {
        /// <summary>tanh of the driven input.</summary>
        Drive,
        /// <summary>sin(π/2 × the driven input): folds back as the drive rises.</summary>
        Fold,
        /// <summary>A sample hold and a bit depth: aliases on purpose, exempt from the aliasing targets.</summary>
        Crush,
    }

    /// <summary>
    /// A waveshaper with a drive (input gain) of 1 to <see cref="MaxDrive"/> (phase 5 plan §5.5).
    /// Drive and Fold use first-order antiderivative anti-aliasing (half a sample of delay);
    /// <see cref="plain"/> turns it off, for measuring what it gains. Crush holds each sample for
    /// a share of the sample rate and rounds it to a bit depth.
    /// </summary>
    public struct Shaper
    {
        public const float MaxDrive = 32f;
        /// <summary>Below this input difference the antiderivative form gives way to the shaper at the midpoint.</summary>
        public const float Epsilon = 1e-4f;

        public ShaperMode mode;
        /// <summary>No anti-aliasing (tests).</summary>
        public bool plain;
        float _previous;
        float _previousIntegral;
        // Crush: the held sample and the phase of the hold.
        float _held, _holdPhase;

        public void Reset()
        {
            _previous = 0f;
            _previousIntegral = Integral(0f, mode);
            _held = 0f;
            _holdPhase = 1f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Shape(float x, ShaperMode mode) =>
            mode == ShaperMode.Fold ? math.sin(0.5f * math.PI * x) : LadderFilter.Tanh(x);

        /// <summary>The antiderivative of <see cref="Shape"/>: log cosh x, or -(2/π) cos(π/2 x).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Integral(float x, ShaperMode mode)
        {
            if (mode == ShaperMode.Fold) return -(2f / math.PI) * math.cos(0.5f * math.PI * x);
            float a = math.abs(x);
            // log cosh x = |x| - log 2 + log(1 + e^(-2|x|)), which does not overflow.
            return a - 0.69314718f + math.log(1f + math.exp(-2f * a));
        }

        /// <summary>
        /// One sample. <paramref name="drive"/> is the input gain (Drive and Fold); for Crush,
        /// <paramref name="holdRatio"/> (0..1] is the share of samples kept (1 keeps every one) and
        /// <paramref name="bits"/> the depth (1 to 16).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float input, float drive, float holdRatio = 1f, float bits = 16f)
        {
            if (mode == ShaperMode.Crush)
            {
                _holdPhase += math.clamp(holdRatio, 1e-3f, 1f);
                if (_holdPhase >= 1f)
                {
                    _holdPhase -= 1f;
                    float steps = math.exp2(math.clamp(bits, 1f, 16f) - 1f);
                    _held = math.round(math.clamp(input, -1f, 1f) * steps) / steps;
                }
                return _held;
            }
            float x = input * math.clamp(drive, 1f, MaxDrive);
            if (plain) return Shape(x, mode);
            float integral = Integral(x, mode);
            float dx = x - _previous;
            float y = math.abs(dx) < Epsilon
                ? Shape(0.5f * (x + _previous), mode)
                : (integral - _previousIntegral) / dx;
            _previous = x;
            _previousIntegral = integral;
            return y;
        }
    }
}
