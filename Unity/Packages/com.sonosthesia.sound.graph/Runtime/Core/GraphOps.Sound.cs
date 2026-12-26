// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M3 and M4).

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    static unsafe partial class GraphOps
    {
        /// <summary>Works <paramref name="n"/> frames, from <paramref name="step"/> of the control block; <paramref name="offset"/> is where they are in the shared buffers.</summary>
        public static void Process(ref GraphRun run, in NativeOp native, int step, int n, int offset)
        {
            ref readonly SoundOp op = ref native.op;
            float* x = op.in0 >= 0 ? run.Buffer(op.in0) : null;
            float* y = op.out0 >= 0 ? run.Buffer(op.out0) : null;
            switch (op.code)
            {
                case GraphOp.Oscillator: Oscillate(run.State<OscillatorState>(native), y, step, n); break;
                case GraphOp.Noise:
                {
                    WhiteNoise noise = *run.State<WhiteNoise>(native);
                    for (int s = 0; s < n; s++) y[s] = noise.Next();
                    *run.State<WhiteNoise>(native) = noise;
                    break;
                }
                case GraphOp.Filter: Filter(run.State<FilterState>(native), x, y, step, n); break;
                case GraphOp.Ladder: Filter(run.State<LadderState>(native), x, y, step, n); break;
                case GraphOp.Amp:
                {
                    RampState r = *run.State<RampState>(native);
                    float from = r.from.x, by = r.to.x - from;
                    for (int s = 0; s < n; s++) y[s] = x[s] * (from + by * ((step + s + 1) * InvBlock));
                    break;
                }
                case GraphOp.Mix: Mix(ref run, native, y, step, n); break;
                case GraphOp.MultiplyAudio:
                {
                    float* b = run.Buffer(op.in1);
                    for (int s = 0; s < n; s++) y[s] = x[s] * b[s];
                    break;
                }
                case GraphOp.Pan:
                {
                    RampState r = *run.State<RampState>(native);
                    float* right = run.Buffer(op.out1);
                    for (int s = 0; s < n; s++)
                    {
                        float2 gain = r.from.xy + (r.to.xy - r.from.xy) * ((step + s + 1) * InvBlock);
                        float v = x[s];
                        y[s] = v * gain.x;
                        right[s] = v * gain.y;
                    }
                    break;
                }
                case GraphOp.Crossfade:
                {
                    RampState r = *run.State<RampState>(native);
                    float* b = op.in1 >= 0 ? run.Buffer(op.in1) : null;
                    for (int s = 0; s < n; s++)
                    {
                        float2 gain = r.from.xy + (r.to.xy - r.from.xy) * ((step + s + 1) * InvBlock);
                        y[s] = (x != null ? x[s] * gain.x : 0f) + (b != null ? b[s] * gain.y : 0f);
                    }
                    break;
                }
                case GraphOp.ToAudio:
                {
                    RampState r = *run.State<RampState>(native);
                    float from = r.from.x, by = r.to.x - from;
                    for (int s = 0; s < n; s++) y[s] = from + by * ((step + s + 1) * InvBlock);
                    break;
                }
                case GraphOp.DcBlock:
                {
                    var state = run.State<DcState>(native);
                    float mean = state->mean, by = state->step;
                    for (int s = 0; s < n; s++)
                    {
                        float v = x[s];
                        mean += by * (v - mean) + AntiDenormal;
                        y[s] = v - mean;
                    }
                    state->mean = mean;
                    break;
                }
                case GraphOp.Follower:
                {
                    var state = run.State<FollowerState>(native);
                    float value = state->value, attack = state->attack, release = state->release;
                    for (int s = 0; s < n; s++)
                    {
                        float loud = math.abs(x[s]);
                        value += (loud > value ? attack : release) * (loud - value) + AntiDenormal;
                    }
                    state->value = value;
                    break;
                }
                case GraphOp.DelayLine:
                {
                    var state = run.State<RingState>(native);
                    float* ring = run.lines + native.lines;
                    for (int s = 0; s < n; s++) ring[(state->written + s) & state->mask] = x[s];
                    Read(state, ring, y, step, n, n);
                    state->written += n;
                    break;
                }
                case GraphOp.FeedbackRead: Read(run.State<RingState>(native), run.lines + native.lines, y, step, n, 0); break;
                case GraphOp.Align:
                {
                    int length = (int)op.length, at = run.State<AlignState>(native)->at;
                    float* line = run.lines + native.lines;
                    for (int s = 0; s < n; s++)
                    {
                        float held = line[at];
                        line[at] = x[s];
                        y[s] = held;
                        if (++at == length) at = 0;
                    }
                    run.State<AlignState>(native)->at = at;
                    break;
                }
                case GraphOp.Source:
                    ModuleCatalogue.ProcessSource(op.module, ModuleMemory(ref run, native), run.State<ModuleState>(native)->context, Moved(ref run, native) ? x : null, y, step, n);
                    break;
                case GraphOp.Insert: Insert(ref run, native, x, y, step, n); break;
                case GraphOp.Effect: Effect(ref run, native, x, op.in1 >= 0 ? run.Buffer(op.in1) : x, y, run.Buffer(op.out1), step, n); break;
                case GraphOp.VoiceMix: AddNote(ref run, native, x, op.in1 >= 0 ? run.Buffer(op.in1) : x, step, n, offset); break;
                case GraphOp.AudioIn:
                {
                    float* right = run.Buffer(op.out1);
                    for (int s = 0; s < n; s++)
                    {
                        y[s] = run.inLeft[offset + s];
                        right[s] = run.inRight[offset + s];
                    }
                    break;
                }
                case GraphOp.Output:
                {
                    float* right = op.in1 >= 0 ? run.Buffer(op.in1) : x;
                    for (int s = 0; s < n; s++)
                    {
                        run.outLeft[offset + s] = x[s];
                        run.outRight[offset + s] = right[s];
                    }
                    break;
                }
            }
        }

        /// <summary>What goes into a feedback: written in the ring of the operation that reads it.</summary>
        public static void WriteFeedback(ref GraphRun run, in NativeOp reader, float* x, int step, int n)
        {
            var state = run.State<RingState>(reader);
            float* ring = run.lines + reader.lines;
            float from = state->gainFrom, by = state->gainTo - from;
            for (int s = 0; s < n; s++)
                ring[(state->written + s) & state->mask] = LadderFilter.Tanh(x[s] * (from + by * ((step + s + 1) * InvBlock)) + AntiDenormal);
            state->written += n;
        }

        /// <summary>
        /// Reads a ring behind the frames of this block. <paramref name="ahead"/> frames of it are
        /// written already. What is older than the start is silence.
        /// </summary>
        static void Read(RingState* state, float* ring, float* y, int step, int n, int ahead)
        {
            long at = state->written, last = at + ahead - 1;
            int mask = state->mask;
            float from = state->from, by = state->to - from;
            for (int s = 0; s < n; s++)
            {
                float delay = from + by * ((step + s + 1) * InvBlock);
                int whole = (int)delay;
                float f = delay - whole;
                long i = at + s - whole;
                // i + 1 is the newest of the four; a delay of exactly 1 reads it only with no weight.
                float y0 = i + 1 <= last && i + 1 >= 0 ? ring[(i + 1) & mask] : 0f;
                float y1 = i >= 0 ? ring[i & mask] : 0f, y2 = i >= 1 ? ring[(i - 1) & mask] : 0f, y3 = i >= 2 ? ring[(i - 2) & mask] : 0f;
                float c1 = 0.5f * (y2 - y0), c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3, c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
                y[s] = ((c3 * f + c2) * f + c1) * f + y1;
            }
        }

        static bool Moved(ref GraphRun run, in NativeOp native)
        {
            ref ModuleContext c = ref run.State<ModuleState>(native)->context;
            return native.op.in0 >= 0 && (c.modFrom != 0f || c.modTo != 0f);
        }

        /// <summary>
        /// The phases one after the other, as the fixed instruments' oscillator takes them, then their
        /// wave four samples at a time: the same values, and the processor can start the next
        /// operation while the phases of this one are still being added.
        /// </summary>
        static void Oscillate(OscillatorState* state, float* y, int step, int n)
        {
            float4* dt = stackalloc float4[Block / 4];
            float4* t = stackalloc float4[Block / 4];
            float from = state->from, by = state->to - from;
            float4 first = step + new float4(1f, 2f, 3f, 4f);
            int groups = (n + 3) >> 2;
            for (int g = 0; g < groups; g++) dt[g] = from + by * ((first + 4 * g) * InvBlock);
            float* increments = (float*)dt;
            float* phases = (float*)t;
            float phase = state->osc.phasor.phase;
            for (int s = 0; s < n; s++)
            {
                phases[s] = phase;
                phase += increments[s];
                phase = math.select(phase, phase - 1f, phase >= 1f);
            }
            state->osc.phasor.phase = phase;
            // The last group may be part empty: what is there is worked and not heard.
            for (int s = n; s < 4 * groups; s++) phases[s] = 0f;

            var wave = new PolyBlepOscillator4 { shape = state->osc.shape };
            var output = (float4*)y;
            switch (state->osc.shape)
            {
                case OscillatorShape.Saw:
                    for (int g = 0; g < groups; g++) output[g] = 2f * t[g] - 1f - PolyBlepOscillator4.PolyBlep4(t[g], dt[g]);
                    break;
                case OscillatorShape.Pulse:
                {
                    float width = state->widthFrom, widthBy = state->widthTo - width;
                    for (int g = 0; g < groups; g++)
                    {
                        float4 w = math.clamp(width + widthBy * ((first + 4 * g) * InvBlock), PolyBlepOscillator.MinPulseWidth, PolyBlepOscillator.MaxPulseWidth);
                        float4 fall = t[g] - w;
                        fall -= math.floor(fall);
                        output[g] = math.select(new float4(-1f), new float4(1f), t[g] < w) + PolyBlepOscillator4.PolyBlep4(t[g], dt[g]) - PolyBlepOscillator4.PolyBlep4(fall, dt[g]);
                    }
                    break;
                }
                default:
                    for (int g = 0; g < groups; g++)
                    {
                        wave.phase = t[g];
                        wave.increment = dt[g];
                        output[g] = wave.Next();
                    }
                    break;
            }
        }

        static void Filter(FilterState* state, float* x, float* y, int step, int n)
        {
            switch (state->filter.mode)
            {
                case SvfMode.LowPass: Filter(state, SvfMode.LowPass, x, y, step, n); break;
                case SvfMode.BandPass: Filter(state, SvfMode.BandPass, x, y, step, n); break;
                default: Filter(state, SvfMode.HighPass, x, y, step, n); break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Filter(FilterState* state, SvfMode mode, float* x, float* y, int step, int n)
        {
            StateVariableFilter f = state->filter;
            f.mode = mode;
            float4 from = state->from, by = state->to - from;
            bool moving = math.any(by != 0f);
            for (int s = 0; s < n; s++)
            {
                if (moving) f.Coefficients = from + by * ((step + s + 1) * InvBlock);
                y[s] = f.Next(x[s] + AntiDenormal);
            }
            state->filter = f;
        }

        static void Filter(LadderState* state, float* x, float* y, int step, int n)
        {
            LadderFilter f = state->filter;
            float4 from = state->from, by = state->to - from;
            bool moving = math.any(by != 0f);
            for (int s = 0; s < n; s++)
            {
                if (moving) f.Coefficients = from + by * ((step + s + 1) * InvBlock);
                y[s] = f.Next(x[s] + AntiDenormal);
            }
            state->filter = f;
        }

        static void Mix(ref GraphRun run, in NativeOp native, float* y, int step, int n)
        {
            RampState r = *run.State<RampState>(native);
            int* inputs = stackalloc int[4] { native.op.in0, native.op.in1, native.op.in2, native.op.in3 };
            bool first = true;
            for (int k = 0; k < 4; k++)
            {
                if (inputs[k] < 0) continue;
                float* x = run.Buffer(inputs[k]);
                float from = r.from[k], by = r.to[k] - from;
                if (first)
                {
                    if (by == 0f) for (int s = 0; s < n; s++) y[s] = x[s] * from;
                    else for (int s = 0; s < n; s++) y[s] = x[s] * (from + by * ((step + s + 1) * InvBlock));
                }
                else if (by == 0f) for (int s = 0; s < n; s++) y[s] += x[s] * from;
                else for (int s = 0; s < n; s++) y[s] += x[s] * (from + by * ((step + s + 1) * InvBlock));
                first = false;
            }
            if (first) for (int s = 0; s < n; s++) y[s] = 0f;
        }

        static void Insert(ref GraphRun run, in NativeOp native, float* x, float* y, int step, int n)
        {
            var state = run.State<ModuleState>(native);
            ref ModuleContext c = ref state->context;
            ModuleType module = native.op.module;
            bool itself = ModuleCatalogue.MixesItself(module), plain = (itself || (c.mixFrom == 1f && c.mixTo == 1f)) && state->levelFrom == 1f && state->levelTo == 1f;
            float* dry = stackalloc float[Block];
            if (!plain) for (int s = 0; s < n; s++) dry[s] = x[s];
            if (y != x) for (int s = 0; s < n; s++) y[s] = x[s];
            ModuleCatalogue.ProcessInsert(module, ModuleMemory(ref run, native), c, y, step, n);
            if (!plain) Blend(state, itself, dry, y, step, n);
        }

        static void Effect(ref GraphRun run, in NativeOp native, float* left, float* right, float* outLeft, float* outRight, int step, int n)
        {
            var state = run.State<ModuleState>(native);
            ref ModuleContext c = ref state->context;
            float* dryLeft = stackalloc float[Block];
            float* dryRight = stackalloc float[Block];
            // The right side first: with one input for both, the left is written over it.
            for (int s = 0; s < n; s++)
            {
                dryLeft[s] = left[s];
                dryRight[s] = right[s];
            }
            for (int s = 0; s < n; s++)
            {
                outLeft[s] = dryLeft[s];
                outRight[s] = dryRight[s];
            }
            ModuleCatalogue.Process(native.op.module, ModuleMemory(ref run, native), c, outLeft, outRight, step, n);
            Blend(state, false, dryLeft, outLeft, step, n);
            Blend(state, false, dryRight, outRight, step, n);
        }

        /// <summary>What phase 8's slots do after a module: the dry sound, less of it the more the module is heard, and the module's at its level.</summary>
        static void Blend(ModuleState* state, bool itself, float* dry, float* wet, int step, int n)
        {
            float mixFrom = itself ? 1f : state->context.mixFrom, mixBy = itself ? 0f : state->context.mixTo - mixFrom;
            float levelFrom = state->levelFrom, levelBy = state->levelTo - levelFrom;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * InvBlock, m = mixFrom + mixBy * ramp;
                wet[s] = dry[s] * (1f - m) + wet[s] * (m * (levelFrom + levelBy * ramp));
            }
        }

        static void AddNote(ref GraphRun run, in NativeOp native, float* left, float* right, int step, int n, int offset)
        {
            RampState r = *run.State<RampState>(native);
            float* l = run.mixes + native.op.out0 * Block + offset;
            float* t = run.mixes + native.op.out1 * Block + offset;
            float2 from = r.from.xy * run.levelFrom, by = r.to.xy * run.levelTo - from;
            float peak = run.peak;
            float4 peaks = peak, first = step + new float4(1f, 2f, 3f, 4f);
            int s = 0;
            if (run.fading)
                for (; s < n; s++)
                {
                    float2 v = new float2(left[s], right[s]) * (from + by * ((step + s + 1) * InvBlock)) * ((run.fadeRemaining - s - 1) * run.inverseFade);
                    l[s] += v.x;
                    t[s] += v.y;
                    peak = math.max(peak, math.cmax(math.abs(v)));
                }
            for (; s + 4 <= n; s += 4)
            {
                float4 ramp = (first + s) * InvBlock;
                float4 a = *(float4*)(left + s) * (from.x + by.x * ramp), b = *(float4*)(right + s) * (from.y + by.y * ramp);
                *(float4*)(l + s) += a;
                *(float4*)(t + s) += b;
                peaks = math.max(peaks, math.max(math.abs(a), math.abs(b)));
            }
            for (; s < n; s++)
            {
                float2 v = new float2(left[s], right[s]) * (from + by * ((step + s + 1) * InvBlock));
                l[s] += v.x;
                t[s] += v.y;
                peak = math.max(peak, math.cmax(math.abs(v)));
            }
            peak = math.max(peak, math.cmax(peaks));
            run.peak = peak;
        }
    }
}
