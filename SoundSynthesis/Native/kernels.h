// SPDX-License-Identifier: MIT
//
// POC 0 C++ comparison kernels (Docs/Sound/Done/Phase1-PipelineProbeAndSubtractiveSynth.md, M6).
// Benchmark material, not part of the engine. The state layouts match the C# structs in
// Assets/Probe/Kernels/KernelStates.cs field for field.

#pragma once
#include <stdint.h>

#ifdef _WIN32
#define SPN_EXPORT extern "C" __declspec(dllexport)
#else
#define SPN_EXPORT extern "C"
#endif

#define SPN_K1_VOICES 64
#define SPN_K2_VOICES 16
#define SPN_K3_LINES 8

// K1: PolyBLEP saw into a trapezoidal SVF low-pass, one voice per lane.
typedef struct
{
    float phase[SPN_K1_VOICES];
    float increment[SPN_K1_VOICES];
    float a1[SPN_K1_VOICES];
    float a2[SPN_K1_VOICES];
    float a3[SPN_K1_VOICES];
    float ic1[SPN_K1_VOICES];
    float ic2[SPN_K1_VOICES];
    float gain;
} SpnK1State;

// K2: naive saw into a four-pole TPT ladder with tanh at each stage input.
typedef struct
{
    float phase[SPN_K2_VOICES];
    float increment[SPN_K2_VOICES];
    float g[SPN_K2_VOICES];
    float beta[SPN_K2_VOICES];
    float k[SPN_K2_VOICES];
    float denominator[SPN_K2_VOICES];
    float s1[SPN_K2_VOICES];
    float s2[SPN_K2_VOICES];
    float s3[SPN_K2_VOICES];
    float s4[SPN_K2_VOICES];
    float gain;
} SpnK2State;

// K3: eight-line feedback delay network with a Hadamard feedback matrix.
typedef struct
{
    float* buffer;
    int32_t offset[SPN_K3_LINES];
    int32_t length[SPN_K3_LINES];
    int32_t position[SPN_K3_LINES];
    float feedback;   // decay times 1/sqrt(8), applied after the unnormalised Hadamard transform
    float inputGain;
    float outputGain;
} SpnK3State;

SPN_EXPORT void spn_k0(void* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k1_scalar(SpnK1State* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k1_sse(SpnK1State* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k2_scalar(SpnK2State* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k2_sse(SpnK2State* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k3_scalar(SpnK3State* state, const float* input, float* output, int32_t frames);
SPN_EXPORT void spn_k3_sse(SpnK3State* state, const float* input, float* output, int32_t frames);

// QueryPerformanceCounter and its frequency, to check the clock used by the M4 measurements.
SPN_EXPORT int64_t spn_qpc(void);
SPN_EXPORT int64_t spn_qpc_frequency(void);
// Compiler identification, for the log.
SPN_EXPORT const char* spn_compiler(void);
