// SPDX-License-Identifier: MIT
//
// State for the POC 0 comparison kernels (Phase 1 plan, M6). The SoA layouts match
// Native/kernels.h field for field; they are shared by the C# float4 kernels and all C++ kernels.
// The scalar C# kernels run the Sonosthesia.Sound.Dsp primitives themselves (K1Voices, K2Voices).

using Sonosthesia.Sound.Dsp;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Probe.Kernels
{
    public enum KernelId
    {
        K0 = 0,
        K1Scalar = 1,
        K1Vector = 2,
        K2Scalar = 3,
        K2Vector = 4,
        K3Scalar = 5,
        K3Vector = 6,
    }

    public unsafe struct K1State
    {
        public const int Voices = 64;
        public fixed float phase[Voices];
        public fixed float increment[Voices];
        public fixed float a1[Voices];
        public fixed float a2[Voices];
        public fixed float a3[Voices];
        public fixed float ic1[Voices];
        public fixed float ic2[Voices];
        public float gain;
    }

    public unsafe struct K2State
    {
        public const int Voices = 16;
        public fixed float phase[Voices];
        public fixed float increment[Voices];
        public fixed float g[Voices];
        public fixed float beta[Voices];
        public fixed float k[Voices];
        public fixed float denominator[Voices];
        public fixed float s1[Voices];
        public fixed float s2[Voices];
        public fixed float s3[Voices];
        public fixed float s4[Voices];
        public float gain;
    }

    public unsafe struct K3State
    {
        public const int Lines = 8;
        public float* buffer;
        public fixed int offset[Lines];
        public fixed int length[Lines];
        public fixed int position[Lines];
        public float feedback;
        public float inputGain;
        public float outputGain;
    }

    /// <summary>K1 as Dsp primitives, one oscillator and one filter per voice.</summary>
    public unsafe struct K1Voices
    {
        public PolyBlepOscillator* oscillators;
        public StateVariableFilter* filters;
        public float gain;
    }

    /// <summary>K2 as Dsp primitives: a phasor driving a naive saw, and a ladder, per voice.</summary>
    public unsafe struct K2Voices
    {
        public Phasor* phasors;
        public LadderFilter* ladders;
        public float gain;
    }

    /// <summary>
    /// Builds kernel states in native memory. Every coefficient is computed in managed code by the
    /// same expressions as the Dsp primitives, so the SoA states and the primitive states start equal.
    /// </summary>
    public static unsafe class KernelSetup
    {
        public const float SampleRate = 48000f;

        public static float K1Frequency(int v) => 55f * math.pow(2f, v / 12f);
        public static float K1Cutoff(int v) => 500f + 100f * v;
        public static float K1Q(int v) => 0.707f + 0.05f * v;
        public static float K2Frequency(int v) => 55f * math.pow(2f, v / 6f);
        public static float K2Cutoff(int v) => 300f + 200f * v;
        public static float K2Feedback(int v) => 0.25f * v;
        public static int K3Length(int line) => line switch
        {
            0 => 3203, 1 => 3733, 2 => 4111, 3 => 4507, 4 => 4799, 5 => 5309, 6 => 5791, _ => 6217,
        };

        static T* Alloc<T>(int count = 1) where T : unmanaged
        {
            var p = (T*)UnsafeUtility.Malloc(sizeof(T) * (long)count, 64, Allocator.Persistent);
            UnsafeUtility.MemClear(p, sizeof(T) * (long)count);
            return p;
        }

        public static void Free(void* p)
        {
            if (p != null) UnsafeUtility.Free(p, Allocator.Persistent);
        }

        public static K1State* CreateK1State()
        {
            K1State* s = Alloc<K1State>();
            for (int v = 0; v < K1State.Voices; v++)
            {
                s->increment[v] = K1Frequency(v) / SampleRate;
                float g = math.tan(math.PI * K1Cutoff(v) / SampleRate);
                float k = 1f / K1Q(v);
                float a1 = 1f / (1f + g * (g + k));
                s->a1[v] = a1;
                s->a2[v] = g * a1;
                s->a3[v] = g * s->a2[v];
            }
            s->gain = 1f / K1State.Voices;
            return s;
        }

        public static K1Voices* CreateK1Voices()
        {
            K1Voices* s = Alloc<K1Voices>();
            s->oscillators = Alloc<PolyBlepOscillator>(K1State.Voices);
            s->filters = Alloc<StateVariableFilter>(K1State.Voices);
            for (int v = 0; v < K1State.Voices; v++)
            {
                s->oscillators[v].Init(SampleRate);
                s->oscillators[v].shape = OscillatorShape.Saw;
                s->oscillators[v].SetFrequency(K1Frequency(v));
                s->filters[v].Init(SampleRate);
                s->filters[v].mode = SvfMode.LowPass;
                s->filters[v].SetCoefficients(K1Cutoff(v), K1Q(v));
            }
            s->gain = 1f / K1State.Voices;
            return s;
        }

        public static void FreeK1Voices(K1Voices* s)
        {
            if (s == null) return;
            Free(s->oscillators);
            Free(s->filters);
            Free(s);
        }

        public static K2State* CreateK2State()
        {
            K2State* s = Alloc<K2State>();
            for (int v = 0; v < K2State.Voices; v++)
            {
                s->increment[v] = K2Frequency(v) / SampleRate;
                float g = math.tan(math.PI * K2Cutoff(v) / SampleRate);
                float G = g / (1f + g);
                s->g[v] = G;
                s->beta[v] = 1f - G;
                float k = K2Feedback(v);
                s->k[v] = k;
                float g2 = G * G;
                s->denominator[v] = 1f / (1f + k * g2 * g2);
            }
            s->gain = 1f / K2State.Voices;
            return s;
        }

        public static K2Voices* CreateK2Voices()
        {
            K2Voices* s = Alloc<K2Voices>();
            s->phasors = Alloc<Phasor>(K2State.Voices);
            s->ladders = Alloc<LadderFilter>(K2State.Voices);
            for (int v = 0; v < K2State.Voices; v++)
            {
                s->phasors[v].Init(SampleRate);
                s->phasors[v].SetFrequency(K2Frequency(v));
                s->ladders[v].Init(SampleRate);
                s->ladders[v].SetCoefficients(K2Cutoff(v), K2Feedback(v));
            }
            s->gain = 1f / K2State.Voices;
            return s;
        }

        public static void FreeK2Voices(K2Voices* s)
        {
            if (s == null) return;
            Free(s->phasors);
            Free(s->ladders);
            Free(s);
        }

        public static K3State* CreateK3State()
        {
            K3State* s = Alloc<K3State>();
            int total = 0;
            for (int j = 0; j < K3State.Lines; j++)
            {
                s->offset[j] = total;
                s->length[j] = K3Length(j);
                total += K3Length(j);
            }
            s->buffer = Alloc<float>(total);
            s->feedback = 0.85f / math.sqrt(8f);
            s->inputGain = 0.5f;
            s->outputGain = 0.125f;
            return s;
        }

        public static void FreeK3State(K3State* s)
        {
            if (s == null) return;
            Free(s->buffer);
            Free(s);
        }

        /// <summary>A deterministic input block for K3: uniform noise in [-1, 1], seeded.</summary>
        public static float* CreateInput(int frames, int seed = 3)
        {
            float* input = Alloc<float>(frames);
            var random = new Random((uint)seed);
            for (int i = 0; i < frames; i++) input[i] = random.NextFloat(-1f, 1f);
            return input;
        }
    }
}
