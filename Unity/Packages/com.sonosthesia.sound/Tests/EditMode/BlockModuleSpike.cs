// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §6, M1, spike S3): what a voice made of block
// modules costs against the same voice written by hand as one loop per sample. Phase 8's
// semi-modular instrument and phase 9's graph both rest on the answer. Explicit: about twenty seconds.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The wavetable instrument's Plain voice (three oscillators, two 12 dB filters, serial and
    /// parallel mix, pan) in the two forms, fed by one control update, so that only the arrangement
    /// of the loop differs. The block form is what phase 8 plans: every module a case of one switch
    /// per block, its state behind a pointer of bytes, its cells ramped from a context, working on
    /// buffers of 32 samples.
    /// </summary>
    internal unsafe struct BlockSpikeVoice
    {
        public const int Block = 32;
        const float Inv = 1f / Block;
        const float AntiDenormal = 1e-18f;

        public WavetableOscillator osc0, osc1, osc2;
        public StateVariableFilter filter1, filter2;
        public float4 c1From, c1To, c2From, c2To;
        public bool moving1, moving2;
        public float3 level, balance;
        public float mix, serial, filterLevel1, filterLevel2, amp, left, right;
        public float hz, sampleRate, cutoff1, cutoff2, q1, q2, wobble;
        public int updates;

        /// <summary>The control update both forms share: three oscillator blocks and two filters' coefficients.</summary>
        void Update()
        {
            float t = 0.5f + 0.5f * math.sin(updates++ * 0.01f);
            osc0.SetBlock(hz, 0.66f, 0f);
            osc1.SetBlock(hz * 1.4983f, 0.3f, 0f);
            osc2.SetBlock(hz * 0.5f, 0.5f, 0f);
            float octaves = wobble * t;
            Control(ref filter1, cutoff1, q1, octaves, ref c1From, ref c1To, out moving1);
            Control(ref filter2, cutoff2, q2, octaves, ref c2From, ref c2To, out moving2);
        }

        void Control(ref StateVariableFilter f, float cutoff, float q, float octaves, ref float4 from, ref float4 to, out bool moving)
        {
            from = to;
            if (octaves != 0f || updates == 1)
            {
                StateVariableFilter scratch = f;
                scratch.SetCoefficients(cutoff * math.exp2(octaves), q);
                to = scratch.Coefficients;
                if (updates == 1) from = to;
            }
            moving = math.any(from != to);
            f.Coefficients = to;
        }

        // ---------------------------------------------------------------- by hand, one loop per sample

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Filter(ref StateVariableFilter f, float x, in float4 from, in float4 to, bool moving, float ramp)
        {
            if (moving) f.Coefficients = from + (to - from) * ramp;
            f.Next(x + AntiDenormal, out float low, out _, out _);
            return low;
        }

        public void RenderByHand(float* l, float* r, int frames)
        {
            for (int done = 0; done < frames; done += Block)
            {
                Update();
                // A local copy, as WavetableVoice does, so that the output cannot alias the state.
                BlockSpikeVoice u = this;
                for (int s = 0; s < Block; s++)
                {
                    float ramp = (s + 1) * Inv;
                    float x0 = u.osc0.Next(ramp) * u.level.x;
                    float x1 = u.osc1.Next(ramp) * u.level.y;
                    float x2 = u.osc2.Next(ramp) * u.level.z;
                    float in1 = x0 - x0 * u.balance.x, in2 = x0 * u.balance.x;
                    in1 += x1 - x1 * u.balance.y;
                    in2 += x1 * u.balance.y;
                    in1 += x2 - x2 * u.balance.z;
                    in2 += x2 * u.balance.z;
                    float g1 = (1f - u.serial) * math.min(1f, 2f - 2f * u.mix);
                    float g2 = (1f - u.serial) * math.min(1f, 2f * u.mix) + u.serial;
                    float y1 = Filter(ref u.filter1, in1, u.c1From, u.c1To, u.moving1, ramp) * u.filterLevel1;
                    float y2 = Filter(ref u.filter2, in2 + u.serial * y1, u.c2From, u.c2To, u.moving2, ramp) * u.filterLevel2;
                    float y = (g1 * y1 + g2 * y2) * u.amp;
                    l[done + s] += y * u.left;
                    r[done + s] += y * u.right;
                }
                osc0 = u.osc0;
                osc1 = u.osc1;
                osc2 = u.osc2;
                filter1 = u.filter1;
                filter2 = u.filter2;
            }
        }

        // ---------------------------------------------------------------- block modules

        internal enum Kind { Off, Wave, LowPass, BandPass, HighPass, Gain, Drive }

        /// <summary>What a module sees besides its buffers: ranges of cells, from and to.</summary>
        internal struct Cells
        {
            public float4 from, to;
            public bool moving;
        }

        /// <summary>One module, one block: the switch every slot goes through.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Process(Kind kind, void* state, in Cells cells, [NoAlias] float* x, [NoAlias] float* y, int n)
        {
            switch (kind)
            {
                case Kind.Off:
                    for (int s = 0; s < n; s++) y[s] = x[s];
                    break;
                case Kind.Wave:
                {
                    WavetableOscillator o = *(WavetableOscillator*)state;
                    for (int s = 0; s < n; s++) y[s] = o.Next((s + 1) * Inv);
                    *(WavetableOscillator*)state = o;
                    break;
                }
                case Kind.LowPass:
                case Kind.BandPass:
                case Kind.HighPass:
                {
                    StateVariableFilter f = *(StateVariableFilter*)state;
                    float4 from = cells.from, d = cells.to - cells.from;
                    bool moving = cells.moving;
                    for (int s = 0; s < n; s++)
                    {
                        if (moving) f.Coefficients = from + d * ((s + 1) * Inv);
                        f.Next(x[s] + AntiDenormal, out float low, out float band, out float high);
                        y[s] = kind == Kind.LowPass ? low : kind == Kind.BandPass ? band : high;
                    }
                    *(StateVariableFilter*)state = f;
                    break;
                }
                case Kind.Gain:
                {
                    float g = cells.from.x, dg = (cells.to.x - g) * Inv;
                    for (int s = 0; s < n; s++) y[s] = x[s] * (g + dg * (s + 1));
                    break;
                }
                case Kind.Drive:
                {
                    float g = cells.from.x;
                    for (int s = 0; s < n; s++) y[s] = LadderFilter.Tanh(x[s] * g);
                    break;
                }
            }
        }

        /// <summary>y += x times a ramped gain: what every connection between slots is.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Add([NoAlias] float* x, [NoAlias] float* y, float from, float to, int n)
        {
            float d = (to - from) * Inv;
            for (int s = 0; s < n; s++) y[s] += x[s] * (from + d * (s + 1));
        }

        static void Clear(float* y, int n)
        {
            for (int s = 0; s < n; s++) y[s] = 0f;
        }

        /// <param name="kinds">Sources 0 to 2 and filters 3 and 4, chosen at run time, as slots are.</param>
        public void RenderBlocks(float* l, float* r, int frames, int* kinds)
        {
            float* a = stackalloc float[Block], in1 = stackalloc float[Block], in2 = stackalloc float[Block], y1 = stackalloc float[Block], y2 = stackalloc float[Block];
            fixed (WavetableOscillator* o = &osc0)
            fixed (StateVariableFilter* f = &filter1)
            {
                for (int done = 0; done < frames; done += Block)
                {
                    Update();
                    Clear(in1, Block);
                    Clear(in2, Block);
                    var none = new Cells();
                    for (int k = 0; k < 3; k++)
                    {
                        Process((Kind)kinds[k], o + k, none, null, a, Block);
                        float g = level[k], b = balance[k];
                        Add(a, in1, g * (1f - b), g * (1f - b), Block);
                        Add(a, in2, g * b, g * b, Block);
                    }
                    Process((Kind)kinds[3], f, new Cells { from = c1From, to = c1To, moving = moving1 }, in1, y1, Block);
                    Add(y1, in2, serial * filterLevel1, serial * filterLevel1, Block);
                    Process((Kind)kinds[4], f + 1, new Cells { from = c2From, to = c2To, moving = moving2 }, in2, y2, Block);
                    float g1 = (1f - serial) * math.min(1f, 2f - 2f * mix) * filterLevel1 * amp;
                    float g2 = ((1f - serial) * math.min(1f, 2f * mix) + serial) * filterLevel2 * amp;
                    Add(y1, l + done, g1 * left, g1 * left, Block);
                    Add(y1, r + done, g1 * right, g1 * right, Block);
                    Add(y2, l + done, g2 * left, g2 * left, Block);
                    Add(y2, r + done, g2 * right, g2 * right, Block);
                }
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    internal static unsafe class BlockSpikeBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void ByHand(BlockSpikeVoice* voices, int count, float* left, float* right, int frames)
        {
            UnsafeUtility.MemClear(left, sizeof(float) * frames);
            UnsafeUtility.MemClear(right, sizeof(float) * frames);
            for (int v = 0; v < count; v++) voices[v].RenderByHand(left, right, frames);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void Blocks(BlockSpikeVoice* voices, int count, float* left, float* right, int frames, int* kinds)
        {
            UnsafeUtility.MemClear(left, sizeof(float) * frames);
            UnsafeUtility.MemClear(right, sizeof(float) * frames);
            for (int v = 0; v < count; v++) voices[v].RenderBlocks(left, right, frames, kinds);
        }
    }

    public unsafe class BlockModuleSpike
    {
        const int Sr = 48000, HostBlock = 256, Voices = 8;
        static readonly int[] Pitches = { 36, 43, 48, 52, 55, 60, 64, 67 };

        WavetableTestBank _bank;

        [OneTimeSetUp]
        public void SetUp() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void TearDown() => _bank?.Dispose();

        void Make(BlockSpikeVoice* voices, float wobble)
        {
            UnsafeUtility.MemClear(voices, sizeof(BlockSpikeVoice) * Voices);
            for (int v = 0; v < Voices; v++)
            {
                ref BlockSpikeVoice u = ref voices[v];
                u.osc0.Init(Sr);
                u.osc1.Init(Sr);
                u.osc2.Init(Sr);
                u.osc0.SetTable(_bank.Bank[0]);
                u.osc1.SetTable(_bank.Bank[1]);
                u.osc2.SetTable(_bank.Bank[2]);
                u.filter1.Init(Sr);
                u.filter2.Init(Sr);
                u.level = new float3(1f, 0.7f, 0.5f);
                u.balance = new float3(0f, 1f, 0.5f);
                u.mix = 0.5f;
                u.filterLevel1 = u.filterLevel2 = 1f;
                u.amp = 0.1f;
                u.left = u.right = 0.70710678f;
                u.hz = 440f * math.exp2((Pitches[v] - 69) / 12f);
                u.sampleRate = Sr;
                u.cutoff1 = 2500f;
                u.cutoff2 = 1200f;
                u.q1 = 2f;
                u.q2 = 4f;
                u.wobble = wobble;
            }
        }

        delegate void Renderer(BlockSpikeVoice* voices, float* left, float* right);

        double Time(float wobble, Renderer render, float[] output)
        {
            const int Seconds = 5;
            var voices = (BlockSpikeVoice*)UnsafeUtility.Malloc(sizeof(BlockSpikeVoice) * Voices, 64, Allocator.Persistent);
            var buffer = (float*)UnsafeUtility.Malloc(sizeof(float) * HostBlock * 2, 64, Allocator.Persistent);
            double best = double.MaxValue;
            try
            {
                for (int run = 0; run < 5; run++)
                {
                    Make(voices, wobble);
                    var watch = Stopwatch.StartNew();
                    for (int f = 0; f < Seconds * Sr; f += HostBlock) render(voices, buffer, buffer + HostBlock);
                    best = Math.Min(best, watch.Elapsed.TotalSeconds);
                }
                Make(voices, wobble);
                for (int f = 0; f + HostBlock <= output.Length; f += HostBlock)
                {
                    render(voices, buffer, buffer + HostBlock);
                    for (int s = 0; s < HostBlock; s++) output[f + s] = buffer[s];
                }
            }
            finally
            {
                UnsafeUtility.Free(voices, Allocator.Persistent);
                UnsafeUtility.Free(buffer, Allocator.Persistent);
            }
            return best * 1e9 / ((double)Seconds * Sr * Voices);
        }

        /// <summary>
        /// The two forms sound the same and what each costs, with the cutoffs still and moving. The
        /// real instrument's Plain figure is beside them for scale: it also does the work of its
        /// modulation, its envelopes and the branches of what Plain leaves off.
        /// </summary>
        [Test, Explicit, Category("SoundSpike"), Timeout(600000)] // Phase 8, M1
        public void BlocksAgainstTheHandWrittenVoice()
        {
            int* kinds = stackalloc int[5];
            kinds[0] = kinds[1] = kinds[2] = (int)BlockSpikeVoice.Kind.Wave;
            kinds[3] = kinds[4] = (int)BlockSpikeVoice.Kind.LowPass;
            int* chosen = kinds;
            var lines = new List<string>();
            double worst = 0;
            foreach (float wobble in new[] { 0f, 2f })
            {
                float[] byHand = new float[Sr / HostBlock * HostBlock], blocks = new float[byHand.Length];
                Renderer hand = (v, l, r) => BlockSpikeBurst.ByHand(v, Voices, l, r, HostBlock);
                Renderer modules = (v, l, r) => BlockSpikeBurst.Blocks(v, Voices, l, r, HostBlock, chosen);
                Time(wobble, hand, byHand); // The first timed comes out slower: dropped.
                // Taken in turn, so that neither form has the machine to itself.
                double a = double.MaxValue, b = double.MaxValue;
                for (int turn = 0; turn < 3; turn++)
                {
                    a = Math.Min(a, Time(wobble, hand, byHand));
                    b = Math.Min(b, Time(wobble, modules, blocks));
                }
                double largest = 0, peak = 0;
                for (int s = 0; s < byHand.Length; s++)
                {
                    largest = Math.Max(largest, Math.Abs(byHand[s] - blocks[s]));
                    peak = Math.Max(peak, Math.Abs(byHand[s]));
                }
                worst = Math.Max(worst, b / a);
                lines.Add(Inv($"cutoffs {(wobble == 0f ? "still" : "moving")}: by hand {a:F1} ns per note-sample, blocks {b:F1} ns, ratio {b / a:F2}; largest difference {largest:E1} of a peak of {peak:F2}"));
                Assert.That(peak, Is.GreaterThan(0.05), "silent");
                Assert.That(largest, Is.LessThan(1e-4 * peak), "the two forms differ");
            }
            double engine = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, WavetableSynthTests.PlainSetup(), WavetableSynthTests.EightHeld()) * 1e9 / Sr / Voices;
            lines.Add(Inv($"the wavetable instrument's Plain, whole engine: {engine:F1} ns per note-sample"));
            Debug.Log("P8M1 S3 (eight notes, Editor, best of fifteen 5 s runs):\n" + string.Join("\n", lines));
            Assert.That(worst, Is.LessThan(1.5), "the stop rule of the plan: tell the owner");
        }
    }
}
