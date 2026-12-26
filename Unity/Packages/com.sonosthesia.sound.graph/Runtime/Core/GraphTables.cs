// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M2 and M4).

using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// The samples by which a module is late, so that a sound that goes round it can wait. The
    /// catalogue does not say it; a test measures it (<c>GraphDelayTests</c>).
    /// </summary>
    static class GraphDelays
    {
        /// <summary>The modules that work at twice the rate: a half-band filter up and one down, 2.48 samples below 5 kHz, measured (<c>GraphEngineTests</c>). The Frequency Shift turns every tone's phase by another amount, which no wait makes up for.</summary>
        public const int Doubled = 2;

        public static int Of(ModuleType module)
        {
            switch (module)
            {
                case ModuleType.Shaper:
                case ModuleType.TableShaper: return Doubled;
                default: return 0;
            }
        }
    }

    /// <summary>What an operation costs, about, in nanoseconds a sample on the development machine: measured at eight notes (<c>OperationCostTests</c>; the sources that read tables and samples, phase 8 §10.7).</summary>
    static class GraphCosts
    {
        static float Of(in SoundOp op)
        {
            switch (op.code)
            {
                case GraphOp.Oscillator: return 1.6f;
                case GraphOp.Noise: return 1.2f;
                case GraphOp.Filter: return 3.2f;
                case GraphOp.Ladder: return 49f;
                case GraphOp.DelayLine:
                case GraphOp.FeedbackRead:
                case GraphOp.DcBlock: return 2f;
                case GraphOp.FeedbackWrite: return 1f;
                case GraphOp.Source:
                case GraphOp.Insert:
                case GraphOp.Effect: return OfModule(op.module);
                // Values are worked out once in 32 samples.
                default: return op.out0 >= 0 || op.in0 >= 0 ? 0.6f : 0.1f;
            }
        }

        static float OfModule(ModuleType m)
        {
            switch (m)
            {
                case ModuleType.Wave: return 7.4f;
                case ModuleType.Double: return 15.4f;
                case ModuleType.Fm: return 20f;
                case ModuleType.Ring: return 16f;
                case ModuleType.Cascade: return 42f;
                case ModuleType.CycleGrains: return 19f;
                case ModuleType.Noise: return 5.5f;
                case ModuleType.Sample: return 9f;
                case ModuleType.Grains: return 30f;
                case ModuleType.Filter: return 4.2f;
                case ModuleType.Ladder: return 54f;
                case ModuleType.Drive: return 13.6f;
                case ModuleType.Comb: return 7.3f;
                case ModuleType.LoopFilter: return 22.5f;
                case ModuleType.RingMod: return 5.8f;
                case ModuleType.FreqShift: return 18.8f;
                case ModuleType.Shaper: return 19.1f;
                case ModuleType.TableShaper: return 20f;
                case ModuleType.InsertPhaser: return 23.4f;
                case ModuleType.Plate: return 43.3f;
                case ModuleType.CombBank: return 33.5f;
                case ModuleType.Phaser: return 26.2f;
                case ModuleType.Echoes: return 23.6f;
                case ModuleType.Flanger: return 22.8f;
                case ModuleType.Compressor: return 17.9f;
                case ModuleType.Bodies: return 17.1f;
                case ModuleType.Chorus: return 16.6f;
                case ModuleType.Tube: return 16f;
                case ModuleType.Reverb: return 13.9f;
                case ModuleType.GrainDelay: return 12.2f;
                case ModuleType.Delay: return 8.1f;
                default: return 7.1f;
            }
        }

        public static void Estimate(SoundProgram p)
        {
            // Every note: its own place in the engine.
            p.voiceCost = p.voiceOps.Length > 0 ? 3f : 0f;
            foreach (SoundOp op in p.voiceOps) p.voiceCost += Of(op);
            p.sharedCost = 2f;
            foreach (SoundOp op in p.sharedOps) p.sharedCost += Of(op);
        }

        /// <summary>The nodes that take the most, dearest first.</summary>
        public static IEnumerable<string> Dearest(SoundProgram p, int count) =>
            p.voiceOps.Concat(p.sharedOps).Where(o => o.node >= 0).GroupBy(o => p.nodes[o.node]).OrderByDescending(g => g.Sum(o => Of(o))).Take(count).Select(g => g.Key);
    }

    /// <summary>The memory a program needs, which the sample rate decides.</summary>
    static class GraphMemory
    {
        public static void Of(in SoundOp op, float sampleRate, out long state, out long lines)
        {
            state = (GraphOps.StateBytes(op) + 15L) & ~15L;
            lines = (GraphOps.LineFloats(op, sampleRate) + 3L) & ~3L;
        }

        static long BytesOf(SoundOp op, float sampleRate)
        {
            Of(op, sampleRate, out long state, out long lines);
            return state + lines * sizeof(float);
        }

        /// <summary>The states and lines of a program's operations, each note's nine times, and the engine around them.</summary>
        public static long BytesFor(SoundProgram p, float sampleRate) =>
            GraphEngine.FixedBytes(p) + EngineLimits.SlotCount * p.voiceOps.Sum(o => BytesOf(o, sampleRate)) + p.sharedOps.Sum(o => BytesOf(o, sampleRate));

        public static IEnumerable<string> Largest(SoundProgram p, float sampleRate, int count) =>
            p.voiceOps.Where(o => o.node >= 0).Select(o => (p.nodes[o.node], EngineLimits.SlotCount * BytesOf(o, sampleRate)))
                .Concat(p.sharedOps.Where(o => o.node >= 0).Select(o => (p.nodes[o.node], BytesOf(o, sampleRate))))
                .GroupBy(x => x.Item1).OrderByDescending(g => g.Sum(x => x.Item2)).Take(count).Select(g => g.Key);
    }
}
