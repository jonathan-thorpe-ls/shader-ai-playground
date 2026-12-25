// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1, M2).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Burst entry points for the module tests: a module alone, and the primitives the first four wrap.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal static unsafe class ModulePrimitivesBurst
    {
        /// <summary>A module from a reset, its cells held at <paramref name="cells"/>, in place.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void RunModule(int type, void* state, float* cells, float sampleRate, float* left, float* right, int frames)
        {
            var c = new ModuleContext { sampleRate = sampleRate, beatSeconds = 0.5f, fresh = true };
            for (int k = 0; k < ModuleContext.CellCount; k++) c.from[k] = c.to[k] = cells[k];
            ModuleCatalogue.Reset((ModuleType)type, state);
            const int Block = EngineLimits.ControlBlockFrames;
            for (int f = 0; f < frames; f += Block)
            {
                ModuleCatalogue.Begin((ModuleType)type, state, c);
                c.fresh = false;
                ModuleCatalogue.Process((ModuleType)type, state, c, left + f, right + f, 0, math.min(Block, frames - f));
            }
        }

        /// <summary>
        /// A source from a reset, in pieces of <paramref name="piece"/> frames that ignore the control
        /// blocks, as a host's do. Its cells go in a straight line from <paramref name="cells"/> to
        /// <paramref name="cellsTo"/>, its note from <paramref name="hz"/> to <paramref name="hzTo"/>.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void RunSource(int type, void* state, float* cells, float* cellsTo, float sampleRate, float hz, float hzTo, WavetableDescriptor* tables, int tableCount,
            SampleDescriptor* samples, int sampleCount, float* mod, float modDepth, float modHz, float* output, int frames, int piece, uint seed)
        {
            var c = new ModuleContext { sampleRate = sampleRate, beatSeconds = 0.5f, fresh = true, tables = tables, tableCount = tableCount, samples = samples, sampleCount = sampleCount, modFrom = modDepth, modTo = modDepth, modHz = modHz };
            for (int k = 0; k < ModuleContext.CellCount; k++) c.to[k] = cells[k];
            ModuleCatalogue.ResetSource((ModuleType)type, state, seed);
            const int Block = EngineLimits.ControlBlockFrames;
            int step = Block;
            for (int f = 0; f < frames;)
            {
                if (step == Block)
                {
                    step = 0;
                    float t = math.min(1f, (f + Block) / (float)frames);
                    for (int k = 0; k < ModuleContext.CellCount; k++)
                    {
                        c.from[k] = c.to[k];
                        c.to[k] = cells[k] + (cellsTo[k] - cells[k]) * t;
                    }
                    c.hz = hz + (hzTo - hz) * t;
                    ModuleCatalogue.BeginSource((ModuleType)type, state, c);
                    c.fresh = false;
                }
                int n = math.min(math.min(Block - step, piece - f % piece), frames - f);
                ModuleCatalogue.ProcessSource((ModuleType)type, state, c, mod != null ? mod + f : null, output + f, step, n);
                f += n;
                step += n;
            }
        }

        /// <summary>An insert from a reset, in place, as <see cref="RunSource"/> runs a source.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void RunInsert(int type, void* state, float* cells, float* cellsTo, float sampleRate, float hz, float hzTo, WavetableDescriptor* tables, int tableCount,
            float mix, float* io, int frames, int piece)
        {
            var c = new ModuleContext { sampleRate = sampleRate, beatSeconds = 0.5f, fresh = true, tables = tables, tableCount = tableCount, mixFrom = mix, mixTo = mix };
            for (int k = 0; k < ModuleContext.CellCount; k++) c.to[k] = cells[k];
            ModuleCatalogue.ResetInsert((ModuleType)type, state);
            const int Block = EngineLimits.ControlBlockFrames;
            int step = Block;
            for (int f = 0; f < frames;)
            {
                if (step == Block)
                {
                    step = 0;
                    float t = math.min(1f, (f + Block) / (float)frames);
                    for (int k = 0; k < ModuleContext.CellCount; k++)
                    {
                        c.from[k] = c.to[k];
                        c.to[k] = cells[k] + (cellsTo[k] - cells[k]) * t;
                    }
                    c.hz = hz + (hzTo - hz) * t;
                    ModuleCatalogue.BeginInsert((ModuleType)type, state, c);
                    c.fresh = false;
                }
                int n = math.min(math.min(Block - step, piece - f % piece), frames - f);
                ModuleCatalogue.ProcessInsert((ModuleType)type, state, c, io + f, step, n);
                f += n;
                step += n;
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void Process(int type, float* lines, float* left, float* right, int frames, float sampleRate, float a, float b, float c, float d)
        {
            switch ((ModuleType)type)
            {
                case ModuleType.Chorus:
                {
                    var chorus = new StereoChorus();
                    chorus.Init(lines, lines + StereoChorus.LineLength(sampleRate), sampleRate);
                    chorus.SetRate(a);
                    chorus.depth = b;
                    for (int i = 0; i < frames; i++) chorus.Next(left[i], right[i], out left[i], out right[i]);
                    break;
                }
                case ModuleType.Delay:
                {
                    var delay = new StereoDelay();
                    delay.Init(lines, lines + StereoDelay.LineLength(sampleRate), sampleRate);
                    for (int i = 0; i < frames; i++) delay.Next(left[i], right[i], a * sampleRate, b, out left[i], out right[i]);
                    break;
                }
                case ModuleType.Reverb:
                {
                    var reverb = new FdnReverb();
                    reverb.Init(lines, sampleRate);
                    reverb.SetDecay(a);
                    reverb.SetDamping(b);
                    for (int i = 0; i < frames; i++) reverb.Next(0.5f * (left[i] + right[i]), out left[i], out right[i]);
                    break;
                }
                case ModuleType.Equaliser:
                {
                    var eq = new WavetableEq();
                    eq.Set(sampleRate, a, b, c, d);
                    for (int i = 0; i < frames; i++) eq.Next(ref left[i], ref right[i]);
                    break;
                }
            }
        }
    }
}
