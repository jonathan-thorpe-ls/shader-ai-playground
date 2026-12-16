// SPDX-License-Identifier: MIT
//
// POC 0 comparison kernels in C# (Phase 1 plan, M6). Benchmark material, not engine code.
//   K1  64 voices of PolyBLEP saw into the trapezoidal SVF low-pass (Dsp primitives; float4 port).
//   K2  16 voices of the tanh ladder fed by a naive saw (Dsp primitives; float4 port).
//   K3  Eight-line feedback delay network with an unnormalised Hadamard feedback matrix, written from
//       J.-M. Jot and A. Chaigne, "Digital delay networks for designing artificial reverberators"
//       (AES 1991) and G. Smith, "Let's Write A Reverb" (Signalsmith Audio, 2021).
// K3Scalar keeps its positions, line starts and lengths in locals for the block (Sound phase 3, M15):
// held in the state, LLVM reloaded the eight positions as one vector right after storing them one by
// one, which stalls store forwarding on every sample. The arithmetic and output are unchanged.
// The float4 kernels and Native/kernels.cpp repeat the same expressions in the same order. Output
// is overwritten; voices are summed in voice order, and a float4 is summed as (x + z) + (y + w).

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Probe.Kernels
{
    public static unsafe class KernelCode
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Clear(float* output, int frames)
        {
            for (int i = 0; i < frames; i++) output[i] = 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Sum(float4 v) => (v.x + v.z) + (v.y + v.w);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 PhasorNext(ref float4 phase, float4 increment)
        {
            float4 p = phase;
            float4 n = p + increment;
            n -= (float4)(int4)n;
            n += math.select(float4.zero, new float4(1f), n < 0f);
            phase = n;
            return p;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 PolyBlep(float4 t, float4 dt)
        {
            float4 one = new float4(1f);
            float4 x1 = t / dt;
            float4 r1 = x1 + x1 - x1 * x1 - one;
            float4 x2 = (t - one) / dt;
            float4 r2 = x2 * x2 + x2 + x2 + one;
            return math.select(math.select(float4.zero, r2, t > one - dt), r1, t < dt);
        }

        public static void K1Scalar(K1Voices* s, float* output, int frames)
        {
            Clear(output, frames);
            float gain = s->gain;
            for (int v = 0; v < K1State.Voices; v++)
            {
                PolyBlepOscillator oscillator = s->oscillators[v];
                StateVariableFilter filter = s->filters[v];
                for (int i = 0; i < frames; i++)
                    output[i] += filter.Next(oscillator.Next()) * gain;
                s->oscillators[v] = oscillator;
                s->filters[v] = filter;
            }
        }

        public static void K1Vector(K1State* s, float* output, int frames)
        {
            Clear(output, frames);
            float4 two = new float4(2f), one = new float4(1f), gain = new float4(s->gain);
            for (int v = 0; v < K1State.Voices; v += 4)
            {
                float4 phase = *(float4*)(s->phase + v), dt = *(float4*)(s->increment + v);
                float4 a1 = *(float4*)(s->a1 + v), a2 = *(float4*)(s->a2 + v), a3 = *(float4*)(s->a3 + v);
                float4 ic1 = *(float4*)(s->ic1 + v), ic2 = *(float4*)(s->ic2 + v);
                for (int i = 0; i < frames; i++)
                {
                    float4 t = PhasorNext(ref phase, dt);
                    float4 v0 = two * t - one - PolyBlep(t, dt);
                    float4 v3 = v0 - ic2;
                    float4 v1 = a1 * ic1 + a2 * v3;
                    float4 v2 = ic2 + a2 * ic1 + a3 * v3;
                    ic1 = two * v1 - ic1;
                    ic2 = two * v2 - ic2;
                    output[i] += Sum(v2 * gain);
                }
                *(float4*)(s->phase + v) = phase;
                *(float4*)(s->ic1 + v) = ic1;
                *(float4*)(s->ic2 + v) = ic2;
            }
        }

        public static void K2Scalar(K2Voices* s, float* output, int frames)
        {
            Clear(output, frames);
            float gain = s->gain;
            for (int v = 0; v < K2State.Voices; v++)
            {
                Phasor phasor = s->phasors[v];
                LadderFilter ladder = s->ladders[v];
                for (int i = 0; i < frames; i++)
                    output[i] += ladder.Next(2f * phasor.Next() - 1f) * gain;
                s->phasors[v] = phasor;
                s->ladders[v] = ladder;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 LadderStage(float4 x, ref float4 s, float4 g)
        {
            float4 v = (x - s) * g;
            float4 y = v + s;
            s = y + v;
            return y;
        }

        public static void K2Vector(K2State* s, float* output, int frames)
        {
            Clear(output, frames);
            float4 two = new float4(2f), one = new float4(1f), gain = new float4(s->gain);
            for (int v = 0; v < K2State.Voices; v += 4)
            {
                float4 phase = *(float4*)(s->phase + v), dt = *(float4*)(s->increment + v);
                float4 g = *(float4*)(s->g + v), b = *(float4*)(s->beta + v);
                float4 k = *(float4*)(s->k + v), den = *(float4*)(s->denominator + v);
                float4 s1 = *(float4*)(s->s1 + v), s2 = *(float4*)(s->s2 + v);
                float4 s3 = *(float4*)(s->s3 + v), s4 = *(float4*)(s->s4 + v);
                for (int i = 0; i < frames; i++)
                {
                    float4 x = two * PhasorNext(ref phase, dt) - one;
                    float4 S = b * (g * (g * (g * s1 + s2) + s3) + s4);
                    float4 u = (x - k * S) * den;
                    float4 y1 = LadderStage(math.tanh(u), ref s1, g);
                    float4 y2 = LadderStage(math.tanh(y1), ref s2, g);
                    float4 y3 = LadderStage(math.tanh(y2), ref s3, g);
                    float4 y4 = LadderStage(math.tanh(y3), ref s4, g);
                    output[i] += Sum(y4 * gain);
                }
                *(float4*)(s->phase + v) = phase;
                *(float4*)(s->s1 + v) = s1;
                *(float4*)(s->s2 + v) = s2;
                *(float4*)(s->s3 + v) = s3;
                *(float4*)(s->s4 + v) = s4;
            }
        }

        public static void K3Scalar(K3State* s, float* input, float* output, int frames)
        {
            float* buffer = s->buffer;
            float feedback = s->feedback, inputGain = s->inputGain, outputGain = s->outputGain;
            float* d = stackalloc float[8];
            float* c = stackalloc float[8];
            // Phase 3 M15, change 1: positions in locals for the block (written back at the end).
            int* position = stackalloc int[8];
            for (int j = 0; j < 8; j++) position[j] = s->position[j];
            // Change 2: line starts and lengths in locals; one pointer per line and sample, read then written.
            float** line = stackalloc float*[8];
            float** at = stackalloc float*[8];
            int* length = stackalloc int[8];
            for (int j = 0; j < 8; j++) { line[j] = buffer + s->offset[j]; length[j] = s->length[j]; }
            for (int i = 0; i < frames; i++)
            {
                for (int j = 0; j < 8; j++) { at[j] = line[j] + position[j]; d[j] = *at[j]; }
                float a0 = d[0] + d[1], a1 = d[0] - d[1], a2 = d[2] + d[3], a3 = d[2] - d[3];
                float a4 = d[4] + d[5], a5 = d[4] - d[5], a6 = d[6] + d[7], a7 = d[6] - d[7];
                float b0 = a0 + a2, b1 = a1 + a3, b2 = a0 - a2, b3 = a1 - a3;
                float b4 = a4 + a6, b5 = a5 + a7, b6 = a4 - a6, b7 = a5 - a7;
                c[0] = b0 + b4; c[1] = b1 + b5; c[2] = b2 + b6; c[3] = b3 + b7;
                c[4] = b0 - b4; c[5] = b1 - b5; c[6] = b2 - b6; c[7] = b3 - b7;
                float x = input[i] * inputGain;
                for (int j = 0; j < 8; j++)
                {
                    *at[j] = c[j] * feedback + x;
                    int p = position[j] + 1;
                    position[j] = p == length[j] ? 0 : p;
                }
                output[i] = c[0] * outputGain;
            }
            for (int j = 0; j < 8; j++) s->position[j] = position[j];
        }

        public static void K3Vector(K3State* s, float* input, float* output, int frames)
        {
            float* buffer = s->buffer;
            float4 feedback = new float4(s->feedback);
            float4 alternate = new float4(1f, -1f, 1f, -1f);
            float4 halves = new float4(1f, 1f, -1f, -1f);
            float inputGain = s->inputGain, outputGain = s->outputGain;
            float* w = stackalloc float[8];
            for (int i = 0; i < frames; i++)
            {
                var lo = new float4(buffer[s->offset[0] + s->position[0]], buffer[s->offset[1] + s->position[1]],
                                    buffer[s->offset[2] + s->position[2]], buffer[s->offset[3] + s->position[3]]);
                var hi = new float4(buffer[s->offset[4] + s->position[4]], buffer[s->offset[5] + s->position[5]],
                                    buffer[s->offset[6] + s->position[6]], buffer[s->offset[7] + s->position[7]]);
                float4 alo = lo.xxzz + lo.yyww * alternate;
                float4 ahi = hi.xxzz + hi.yyww * alternate;
                float4 blo = alo.xyxy + alo.zwzw * halves;
                float4 bhi = ahi.xyxy + ahi.zwzw * halves;
                float4 clo = blo + bhi;
                float4 chi = blo - bhi;
                float4 x = new float4(input[i] * inputGain);
                *(float4*)w = clo * feedback + x;
                *(float4*)(w + 4) = chi * feedback + x;
                for (int j = 0; j < 8; j++)
                {
                    buffer[s->offset[j] + s->position[j]] = w[j];
                    int p = s->position[j] + 1;
                    s->position[j] = p == s->length[j] ? 0 : p;
                }
                output[i] = clo.x * outputGain;
            }
        }

        /// <summary>Runs one kernel for one block. K0 does nothing.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Run(KernelId kernel, void* state, float* input, float* output, int frames)
        {
            switch (kernel)
            {
                case KernelId.K1Scalar: K1Scalar((K1Voices*)state, output, frames); break;
                case KernelId.K1Vector: K1Vector((K1State*)state, output, frames); break;
                case KernelId.K2Scalar: K2Scalar((K2Voices*)state, output, frames); break;
                case KernelId.K2Vector: K2Vector((K2State*)state, output, frames); break;
                case KernelId.K3Scalar: K3Scalar((K3State*)state, input, output, frames); break;
                case KernelId.K3Vector: K3Vector((K3State*)state, input, output, frames); break;
            }
        }
    }
}
