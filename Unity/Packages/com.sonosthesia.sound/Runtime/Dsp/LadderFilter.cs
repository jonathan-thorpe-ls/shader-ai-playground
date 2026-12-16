// SPDX-License-Identifier: MIT
//
// Four-pole transistor ladder low-pass, written from V. Zavalishin, "The Art of VA Filter
// Design", rev. 2.1.2, chapter 5 (ladder filter, zero-delay feedback solution of the linear
// model) and the stage nonlinearity of A. Huovilainen, "Non-linear digital implementation of
// the Moog ladder filter", DAFx 2004 (tanh at each stage input). tanh is evaluated by
// <see cref="LadderFilter.Tanh"/> (J. H. Lambert's continued fraction, 1768, and the exponential
// form) rather than math.tanh, for speed.
//
// Each stage is a trapezoidal (TPT) one-pole, y = G x + (1 - G) s with G = g / (1 + g) and
// g = tan(pi fc / fs). The feedback equation u = x - k y4 is solved for the linear model,
// u = (x - k S) / (1 + k G^4) where S is the state contribution to y4, then u and every stage
// input pass through tanh. For small signals the filter is the bilinear transform of the
// analog ladder H(s) = 1 / ((1 + s)^4 + k): four poles at the cutoff, so the -3 dB point at
// k = 0 is at fc * sqrt(2^(1/4) - 1) (about 0.435 fc), and at k = 4 the loop gain reaches one
// at the cutoff, where the filter self-oscillates.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public struct LadderFilter
    {
        /// <summary>Feedback gain at which the linear model self-oscillates.</summary>
        public const float SelfOscillationFeedback = 4f;
        /// <summary>Largest feedback accepted; above the self-oscillation threshold so oscillation starts reliably.</summary>
        public const float MaxFeedback = 4.2f;
        public const float MaxCutoffRatio = 0.49f;
        public const float MinCutoffHz = 1f;

        float _sampleRate;
        float _g, _k, _beta, _denominator;
        float _s1, _s2, _s3, _s4;

        public void Init(float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset();
            SetCoefficients(1000f, 0f);
        }

        public void Reset()
        {
            _s1 = _s2 = _s3 = _s4 = 0f;
        }

        /// <summary>Cutoff in hertz (clamped to [1 Hz, 0.49 fs]); feedback k clamped to [0, 4.2].</summary>
        public void SetCoefficients(float cutoffHz, float feedback)
        {
            float fc = math.clamp(cutoffHz, MinCutoffHz, MaxCutoffRatio * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            _g = g / (1f + g);
            _beta = 1f - _g;
            _k = math.clamp(feedback, 0f, MaxFeedback);
            float g2 = _g * _g;
            _denominator = 1f / (1f + _k * g2 * g2);
        }

        /// <summary>
        /// The coefficients (g, beta, k, denominator), for a caller that interpolates them between
        /// two settings sample by sample (phase 3, M16) instead of calling <see cref="SetCoefficients"/>.
        /// </summary>
        public float4 Coefficients
        {
            get => new float4(_g, _beta, _k, _denominator);
            set { _g = value.x; _beta = value.y; _k = value.z; _denominator = value.w; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Stage(float x, ref float s, float g)
        {
            float v = (x - s) * g;
            float y = v + s;
            s = y + v;
            return y;
        }

        /// <summary>
        /// tanh, without the cost of <c>math.tanh</c> (about 25 ns per call under Burst, which made
        /// the ladder 9 times slower than the SVF in the engine). For |x| &lt; 1, the [5/6]
        /// convergent of Lambert's continued fraction for tanh (error below 1e-9 there); above,
        /// (e^2x - 1) / (e^2x + 1), which has no cancellation for |x| &gt;= 1.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Tanh(float x)
        {
            float a = math.abs(x);
            if (a < 1f)
            {
                float x2 = x * x;
                return x * (10395f + x2 * (1260f + 21f * x2)) / (10395f + x2 * (4725f + x2 * (210f + x2)));
            }
            float e = math.exp(2f * math.min(a, 10f));
            float t = (e - 1f) / (e + 1f);
            return x < 0f ? -t : t;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x)
        {
            float g = _g;
            float b = _beta;
            // State contribution to y4: y4 = G^4 u + S.
            float S = b * (g * (g * (g * _s1 + _s2) + _s3) + _s4);
            float u = (x - _k * S) * _denominator;
            float y1 = Stage(Tanh(u), ref _s1, g);
            float y2 = Stage(Tanh(y1), ref _s2, g);
            float y3 = Stage(Tanh(y2), ref _s3, g);
            return Stage(Tanh(y3), ref _s4, g);
        }

        /// <summary>Filters <paramref name="count"/> samples in place.</summary>
        public unsafe void Process(float* buffer, int count)
        {
            for (int i = 0; i < count; i++)
                buffer[i] = Next(buffer[i]);
        }
    }
}
