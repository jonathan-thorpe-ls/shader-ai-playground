// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Phase 2 rule 1 (plan §3, M10): with every new feature at its neutral setting the output is
    /// bit-identical to phase 1. The hashes were recorded from the phase 1 engine on 2026-12-13,
    /// before any stage C change. They are tied to this machine's floating point and this Burst
    /// version: if a Burst or Unity upgrade changes them while every other test passes, record
    /// them again from the commit before the change, not from the changed engine.
    /// </summary>
    public unsafe class GoldenRenderTests
    {
        const int Sr = 48000;

        /// <summary>FNV-1a over the bits of every sample.</summary>
        public static ulong Hash(float[] samples)
        {
            ulong h = 14695981039346656037UL;
            foreach (float s in samples)
            {
                uint bits = (uint)BitConverter.SingleToInt32Bits(s);
                for (int b = 0; b < 4; b++)
                {
                    h ^= (bits >> (8 * b)) & 0xFF;
                    h *= 1099511628211UL;
                }
            }
            return h;
        }

        static List<SynthEvent> SequenceInputEvents()
        {
            var go = new GameObject("Sequence");
            go.SetActive(false);
            try { return SynthPatchTests.LoopEvents(go.AddComponent<SequenceSynthInput>(), Sr); }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>Renders both channels; the golden values are the phase 1 mono signal, which each channel must equal at centre pan.</summary>
        public static (float[] left, float[] right) RenderStereo(List<SynthEvent> events, int frames, int hostBlock = 256) =>
            OfflineRenderer.RenderStereo(events, frames, hostBlock);

        static void AssertGolden(string what, float[] samples, ulong hash, (int frame, float value)[] probes)
        {
            foreach (var (frame, value) in probes)
                Assert.That(BitConverter.SingleToInt32Bits(samples[frame]), Is.EqualTo(BitConverter.SingleToInt32Bits(value)),
                    $"{what}: sample {frame} is {samples[frame]:R}, golden {value:R}");
            Assert.That(Hash(samples), Is.EqualTo(hash), $"{what}: rendered {Describe(samples)}");
        }

        static readonly int[] ProbeFrames = { 1000, 30017, 61111, 99999, 150500, 200001 };

        static string Describe(float[] s)
        {
            var parts = new List<string>();
            foreach (int f in ProbeFrames) if (f < s.Length) parts.Add(FormattableString.Invariant($"({f}, {s[f]:R}f)"));
            return $"0x{Hash(s):X16}UL, {{ {string.Join(", ", parts)} }}";
        }

        // Recorded on 2026-12-13 from commit ebb8bdf (the phase 1 engine), Burst 2.0.0 as resolved in 6000.7.0f1, x64 Windows.
        const ulong EngineSequenceHash = 0x706442A4928C0968UL;
        static readonly (int, float)[] EngineSequenceProbes =
            { (1000, -0.0288683753f), (30017, -0.0336834341f), (61111, -0.0572666526f), (99999, -0.04847915f), (150500, -0.05617402f), (200001, -0.164459646f) };
        const ulong InputSequenceHash = 0xED8137506AA64ACCUL;
        static readonly (int, float)[] InputSequenceProbes =
            { (1000, -0.08197936f), (30017, -0.200307086f), (61111, -0.159157753f), (99999, 0.0125557547f), (150500, 0.000231587037f), (200001, 0f) };

        [Test]
        public void BlockInvarianceSequenceMatchesPhase1([Values(256, 37)] int hostBlock)
        {
            var (left, right) = RenderStereo(SubtractiveSynthTests.Sequence(), 5 * Sr, hostBlock);
            Debug.Log("Golden engine sequence: " + Describe(left));
            AssertGolden("left", left, EngineSequenceHash, EngineSequenceProbes);
            AssertGolden("right", right, EngineSequenceHash, EngineSequenceProbes);
        }

        [Test]
        public void SequenceInputMatchesPhase1()
        {
            var (left, right) = RenderStereo(SequenceInputEvents(), Sr * 9 / 2);
            Debug.Log("Golden input sequence: " + Describe(left));
            AssertGolden("left", left, InputSequenceHash, InputSequenceProbes);
            AssertGolden("right", right, InputSequenceHash, InputSequenceProbes);
        }
    }
}
