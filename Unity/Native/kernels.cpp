// SPDX-License-Identifier: MIT
//
// POC 0 C++ comparison kernels (Docs/Sound/Done/Phase1-PipelineProbeAndSubtractiveSynth.md, M6).
// Each kernel repeats, expression for expression, the C# code it is compared with:
//   K1  PolyBlepOscillator (saw) into StateVariableFilter (low-pass), Sonosthesia.Sound.Dsp
//       (Valimaki and Huovilainen 2007; Simper, SvfLinearTrapOptimised2). The scalar form uses
//       the four-sample PolyBLEP of PolyBlepOscillator since Sound phase 3 (M13).
//   K2  LadderFilter, Sonosthesia.Sound.Dsp (Zavalishin, The Art of VA Filter Design, ch. 5;
//       Huovilainen, DAFx 2004), fed by a naive saw.
//   K3  Eight-line feedback delay network with an unnormalised Hadamard feedback matrix
//       (J.-M. Jot and A. Chaigne, "Digital delay networks for designing artificial
//       reverberators", AES 1991; G. Smith, "Let's Write A Reverb", Signalsmith Audio, 2021).
// Output is overwritten. "sse" forms run four voices per __m128.

#include "kernels.h"
#include <math.h>
#include <immintrin.h>
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#endif

#ifndef SPN_FLAVOR
#define SPN_FLAVOR "unknown"
#endif

// ---------------------------------------------------------------------------------------------
// Shared scalar pieces, identical in order of operations to the C# primitives.

static inline float phasor_next(float* phase, float increment)
{
    float p = *phase;
    float n = p + increment;
    n -= (float)(int)n;
    if (n < 0.0f) n += 1.0f;
    *phase = n;
    return p;
}

static inline float poly_blep(float t, float dt)
{
    if (t < dt)
    {
        float x = t / dt;
        return x + x - x * x - 1.0f;
    }
    if (t > 1.0f - dt)
    {
        float x = (t - 1.0f) / dt;
        return x * x + x + x + 1.0f;
    }
    return 0.0f;
}

// PolyBlepOscillator.PolyBlep4 (Sound phase 3, M13): the four-sample PolyBLEP the C# saw uses
// since then, so K1's scalar kernel stays like for like. The SSE kernel keeps the two-sample
// form, as its C# counterpart (KernelCode.K1Vector) does.
static inline float poly_blep4(float t, float dt)
{
    if (dt >= 0.25f) return poly_blep(t, dt);
    float span = dt + dt;
    if (t < span)
    {
        float x = t / dt;
        if (x < 1.0f)
        {
            float x2 = x * x;
            return -1.0f + x * (4.0f / 3.0f) - x2 * x * (2.0f / 3.0f) + x2 * x2 * 0.25f;
        }
        float u = 2.0f - x;
        float u2 = u * u;
        return -u2 * u2 * (1.0f / 12.0f);
    }
    if (t > 1.0f - span)
    {
        float x = (t - 1.0f) / dt;
        if (x >= -1.0f)
        {
            float x2 = x * x;
            return 1.0f + x * (4.0f / 3.0f) - x2 * x * (2.0f / 3.0f) - x2 * x2 * 0.25f;
        }
        float u = x + 2.0f;
        float u2 = u * u;
        return u2 * u2 * (1.0f / 12.0f);
    }
    return 0.0f;
}

static inline float ladder_stage(float x, float* s, float g)
{
    float v = (x - *s) * g;
    float y = v + *s;
    *s = y + v;
    return y;
}

// SSE helpers.

static inline __m128 sse_phasor_next(__m128* phase, __m128 increment)
{
    __m128 p = *phase;
    __m128 n = _mm_add_ps(p, increment);
    n = _mm_sub_ps(n, _mm_cvtepi32_ps(_mm_cvttps_epi32(n)));
    n = _mm_add_ps(n, _mm_and_ps(_mm_cmplt_ps(n, _mm_setzero_ps()), _mm_set1_ps(1.0f)));
    *phase = n;
    return p;
}

static inline __m128 sse_select(__m128 mask, __m128 a, __m128 b)
{
    return _mm_or_ps(_mm_and_ps(mask, a), _mm_andnot_ps(mask, b));
}

static inline __m128 sse_poly_blep(__m128 t, __m128 dt)
{
    const __m128 one = _mm_set1_ps(1.0f);
    __m128 x1 = _mm_div_ps(t, dt);
    __m128 r1 = _mm_sub_ps(_mm_sub_ps(_mm_add_ps(x1, x1), _mm_mul_ps(x1, x1)), one);
    __m128 x2 = _mm_div_ps(_mm_sub_ps(t, one), dt);
    __m128 r2 = _mm_add_ps(_mm_add_ps(_mm_add_ps(_mm_mul_ps(x2, x2), x2), x2), one);
    __m128 m1 = _mm_cmplt_ps(t, dt);
    __m128 m2 = _mm_cmpgt_ps(t, _mm_sub_ps(one, dt));
    return sse_select(m1, r1, sse_select(m2, r2, _mm_setzero_ps()));
}

// (l0 + l2) + (l1 + l3), the order the C# float4 kernels use.
static inline float sse_hsum(__m128 v)
{
    __m128 t = _mm_add_ps(v, _mm_movehl_ps(v, v));
    t = _mm_add_ss(t, _mm_shuffle_ps(t, t, _MM_SHUFFLE(1, 1, 1, 1)));
    return _mm_cvtss_f32(t);
}

static inline __m128 sse_tanh(__m128 x)
{
#if defined(_MSC_VER) && !defined(__clang__)
    return _mm_tanh_ps(x); // SVML, shipped with MSVC
#else
    alignas(16) float v[4];
    _mm_store_ps(v, x);
    for (int i = 0; i < 4; i++) v[i] = tanhf(v[i]);
    return _mm_load_ps(v);
#endif
}

// ---------------------------------------------------------------------------------------------

SPN_EXPORT void spn_k0(void* state, const float* input, float* output, int32_t frames)
{
    (void)state; (void)input; (void)output; (void)frames;
}

SPN_EXPORT void spn_k1_scalar(SpnK1State* s, const float* input, float* output, int32_t frames)
{
    (void)input;
    for (int i = 0; i < frames; i++) output[i] = 0.0f;
    for (int v = 0; v < SPN_K1_VOICES; v++)
    {
        float phase = s->phase[v], dt = s->increment[v];
        float a1 = s->a1[v], a2 = s->a2[v], a3 = s->a3[v];
        float ic1 = s->ic1[v], ic2 = s->ic2[v];
        float gain = s->gain;
        for (int i = 0; i < frames; i++)
        {
            float t = phasor_next(&phase, dt);
            float v0 = 2.0f * t - 1.0f - poly_blep4(t, dt);
            float v3 = v0 - ic2;
            float v1 = a1 * ic1 + a2 * v3;
            float v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2.0f * v1 - ic1;
            ic2 = 2.0f * v2 - ic2;
            output[i] += v2 * gain;
        }
        s->phase[v] = phase;
        s->ic1[v] = ic1;
        s->ic2[v] = ic2;
    }
}

SPN_EXPORT void spn_k1_sse(SpnK1State* s, const float* input, float* output, int32_t frames)
{
    (void)input;
    const __m128 two = _mm_set1_ps(2.0f), one = _mm_set1_ps(1.0f);
    const __m128 gain = _mm_set1_ps(s->gain);
    for (int i = 0; i < frames; i++) output[i] = 0.0f;
    for (int v = 0; v < SPN_K1_VOICES; v += 4)
    {
        __m128 phase = _mm_loadu_ps(s->phase + v), dt = _mm_loadu_ps(s->increment + v);
        __m128 a1 = _mm_loadu_ps(s->a1 + v), a2 = _mm_loadu_ps(s->a2 + v), a3 = _mm_loadu_ps(s->a3 + v);
        __m128 ic1 = _mm_loadu_ps(s->ic1 + v), ic2 = _mm_loadu_ps(s->ic2 + v);
        for (int i = 0; i < frames; i++)
        {
            __m128 t = sse_phasor_next(&phase, dt);
            __m128 v0 = _mm_sub_ps(_mm_sub_ps(_mm_mul_ps(two, t), one), sse_poly_blep(t, dt));
            __m128 v3 = _mm_sub_ps(v0, ic2);
            __m128 v1 = _mm_add_ps(_mm_mul_ps(a1, ic1), _mm_mul_ps(a2, v3));
            __m128 v2 = _mm_add_ps(_mm_add_ps(ic2, _mm_mul_ps(a2, ic1)), _mm_mul_ps(a3, v3));
            ic1 = _mm_sub_ps(_mm_mul_ps(two, v1), ic1);
            ic2 = _mm_sub_ps(_mm_mul_ps(two, v2), ic2);
            output[i] += sse_hsum(_mm_mul_ps(v2, gain));
        }
        _mm_storeu_ps(s->phase + v, phase);
        _mm_storeu_ps(s->ic1 + v, ic1);
        _mm_storeu_ps(s->ic2 + v, ic2);
    }
}

SPN_EXPORT void spn_k2_scalar(SpnK2State* s, const float* input, float* output, int32_t frames)
{
    (void)input;
    for (int i = 0; i < frames; i++) output[i] = 0.0f;
    for (int v = 0; v < SPN_K2_VOICES; v++)
    {
        float phase = s->phase[v], dt = s->increment[v];
        float g = s->g[v], b = s->beta[v], k = s->k[v], den = s->denominator[v];
        float s1 = s->s1[v], s2 = s->s2[v], s3 = s->s3[v], s4 = s->s4[v];
        float gain = s->gain;
        for (int i = 0; i < frames; i++)
        {
            float x = 2.0f * phasor_next(&phase, dt) - 1.0f;
            float S = b * (g * (g * (g * s1 + s2) + s3) + s4);
            float u = (x - k * S) * den;
            float y1 = ladder_stage(tanhf(u), &s1, g);
            float y2 = ladder_stage(tanhf(y1), &s2, g);
            float y3 = ladder_stage(tanhf(y2), &s3, g);
            float y4 = ladder_stage(tanhf(y3), &s4, g);
            output[i] += y4 * gain;
        }
        s->phase[v] = phase;
        s->s1[v] = s1; s->s2[v] = s2; s->s3[v] = s3; s->s4[v] = s4;
    }
}

static inline __m128 sse_ladder_stage(__m128 x, __m128* s, __m128 g)
{
    __m128 v = _mm_mul_ps(_mm_sub_ps(x, *s), g);
    __m128 y = _mm_add_ps(v, *s);
    *s = _mm_add_ps(y, v);
    return y;
}

SPN_EXPORT void spn_k2_sse(SpnK2State* s, const float* input, float* output, int32_t frames)
{
    (void)input;
    const __m128 two = _mm_set1_ps(2.0f), one = _mm_set1_ps(1.0f);
    const __m128 gain = _mm_set1_ps(s->gain);
    for (int i = 0; i < frames; i++) output[i] = 0.0f;
    for (int v = 0; v < SPN_K2_VOICES; v += 4)
    {
        __m128 phase = _mm_loadu_ps(s->phase + v), dt = _mm_loadu_ps(s->increment + v);
        __m128 g = _mm_loadu_ps(s->g + v), b = _mm_loadu_ps(s->beta + v);
        __m128 k = _mm_loadu_ps(s->k + v), den = _mm_loadu_ps(s->denominator + v);
        __m128 s1 = _mm_loadu_ps(s->s1 + v), s2 = _mm_loadu_ps(s->s2 + v);
        __m128 s3 = _mm_loadu_ps(s->s3 + v), s4 = _mm_loadu_ps(s->s4 + v);
        for (int i = 0; i < frames; i++)
        {
            __m128 x = _mm_sub_ps(_mm_mul_ps(two, sse_phasor_next(&phase, dt)), one);
            __m128 S = _mm_mul_ps(b, _mm_add_ps(_mm_mul_ps(g, _mm_add_ps(_mm_mul_ps(g, _mm_add_ps(_mm_mul_ps(g, s1), s2)), s3)), s4));
            __m128 u = _mm_mul_ps(_mm_sub_ps(x, _mm_mul_ps(k, S)), den);
            __m128 y1 = sse_ladder_stage(sse_tanh(u), &s1, g);
            __m128 y2 = sse_ladder_stage(sse_tanh(y1), &s2, g);
            __m128 y3 = sse_ladder_stage(sse_tanh(y2), &s3, g);
            __m128 y4 = sse_ladder_stage(sse_tanh(y3), &s4, g);
            output[i] += sse_hsum(_mm_mul_ps(y4, gain));
        }
        _mm_storeu_ps(s->phase + v, phase);
        _mm_storeu_ps(s->s1 + v, s1); _mm_storeu_ps(s->s2 + v, s2);
        _mm_storeu_ps(s->s3 + v, s3); _mm_storeu_ps(s->s4 + v, s4);
    }
}

SPN_EXPORT void spn_k3_scalar(SpnK3State* s, const float* input, float* output, int32_t frames)
{
    float* buffer = s->buffer;
    const float feedback = s->feedback, inputGain = s->inputGain, outputGain = s->outputGain;
    for (int i = 0; i < frames; i++)
    {
        float d[8];
        for (int j = 0; j < 8; j++) d[j] = buffer[s->offset[j] + s->position[j]];
        float a0 = d[0] + d[1], a1 = d[0] - d[1], a2 = d[2] + d[3], a3 = d[2] - d[3];
        float a4 = d[4] + d[5], a5 = d[4] - d[5], a6 = d[6] + d[7], a7 = d[6] - d[7];
        float b0 = a0 + a2, b1 = a1 + a3, b2 = a0 - a2, b3 = a1 - a3;
        float b4 = a4 + a6, b5 = a5 + a7, b6 = a4 - a6, b7 = a5 - a7;
        float c[8] = { b0 + b4, b1 + b5, b2 + b6, b3 + b7, b0 - b4, b1 - b5, b2 - b6, b3 - b7 };
        float x = input[i] * inputGain;
        for (int j = 0; j < 8; j++)
        {
            buffer[s->offset[j] + s->position[j]] = c[j] * feedback + x;
            int p = s->position[j] + 1;
            s->position[j] = p == s->length[j] ? 0 : p;
        }
        output[i] = c[0] * outputGain;
    }
}

SPN_EXPORT void spn_k3_sse(SpnK3State* s, const float* input, float* output, int32_t frames)
{
    float* buffer = s->buffer;
    const __m128 feedback = _mm_set1_ps(s->feedback);
    const __m128 alternate = _mm_setr_ps(1.0f, -1.0f, 1.0f, -1.0f);
    const __m128 halves = _mm_setr_ps(1.0f, 1.0f, -1.0f, -1.0f);
    const float inputGain = s->inputGain, outputGain = s->outputGain;
    for (int i = 0; i < frames; i++)
    {
        __m128 lo = _mm_setr_ps(buffer[s->offset[0] + s->position[0]], buffer[s->offset[1] + s->position[1]],
                                buffer[s->offset[2] + s->position[2]], buffer[s->offset[3] + s->position[3]]);
        __m128 hi = _mm_setr_ps(buffer[s->offset[4] + s->position[4]], buffer[s->offset[5] + s->position[5]],
                                buffer[s->offset[6] + s->position[6]], buffer[s->offset[7] + s->position[7]]);
        // Stage 1: (d0 + d1, d0 - d1, d2 + d3, d2 - d3) in each half.
        __m128 alo = _mm_add_ps(_mm_shuffle_ps(lo, lo, _MM_SHUFFLE(2, 2, 0, 0)),
                                _mm_mul_ps(_mm_shuffle_ps(lo, lo, _MM_SHUFFLE(3, 3, 1, 1)), alternate));
        __m128 ahi = _mm_add_ps(_mm_shuffle_ps(hi, hi, _MM_SHUFFLE(2, 2, 0, 0)),
                                _mm_mul_ps(_mm_shuffle_ps(hi, hi, _MM_SHUFFLE(3, 3, 1, 1)), alternate));
        // Stage 2: (a0 + a2, a1 + a3, a0 - a2, a1 - a3).
        __m128 blo = _mm_add_ps(_mm_shuffle_ps(alo, alo, _MM_SHUFFLE(1, 0, 1, 0)),
                                _mm_mul_ps(_mm_shuffle_ps(alo, alo, _MM_SHUFFLE(3, 2, 3, 2)), halves));
        __m128 bhi = _mm_add_ps(_mm_shuffle_ps(ahi, ahi, _MM_SHUFFLE(1, 0, 1, 0)),
                                _mm_mul_ps(_mm_shuffle_ps(ahi, ahi, _MM_SHUFFLE(3, 2, 3, 2)), halves));
        // Stage 3: across halves.
        __m128 clo = _mm_add_ps(blo, bhi);
        __m128 chi = _mm_sub_ps(blo, bhi);
        __m128 x = _mm_set1_ps(input[i] * inputGain);
        alignas(16) float w[8];
        _mm_store_ps(w, _mm_add_ps(_mm_mul_ps(clo, feedback), x));
        _mm_store_ps(w + 4, _mm_add_ps(_mm_mul_ps(chi, feedback), x));
        for (int j = 0; j < 8; j++)
        {
            buffer[s->offset[j] + s->position[j]] = w[j];
            int p = s->position[j] + 1;
            s->position[j] = p == s->length[j] ? 0 : p;
        }
        output[i] = _mm_cvtss_f32(clo) * outputGain;
    }
}

// ---------------------------------------------------------------------------------------------

SPN_EXPORT int64_t spn_qpc(void)
{
#ifdef _WIN32
    LARGE_INTEGER value;
    QueryPerformanceCounter(&value);
    return value.QuadPart;
#else
    return 0;
#endif
}

SPN_EXPORT int64_t spn_qpc_frequency(void)
{
#ifdef _WIN32
    LARGE_INTEGER value;
    QueryPerformanceFrequency(&value);
    return value.QuadPart;
#else
    return 0;
#endif
}

#define SPN_STR2(x) #x
#define SPN_STR(x) SPN_STR2(x)

SPN_EXPORT const char* spn_compiler(void)
{
#if defined(__clang__)
    return "clang-cl " __clang_version__ " " SPN_FLAVOR;
#elif defined(_MSC_FULL_VER)
    return "MSVC " SPN_STR(_MSC_FULL_VER) " " SPN_FLAVOR;
#else
    return "unknown " SPN_FLAVOR;
#endif
}
