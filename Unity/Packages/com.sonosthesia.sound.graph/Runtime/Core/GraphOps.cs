// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M3 and M4). The sounds are those of the Dsp
// primitives and of the module catalogue; nothing here is a new algorithm.

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// The operations: how much memory each has, how it starts, what it takes at a control update and
    /// what it does to a block of sound. One <c>switch</c> per operation and block (D3).
    /// </summary>
    static unsafe partial class GraphOps
    {
        const int Block = GraphRun.Block;
        const float InvBlock = 1f / Block;
        const float AntiDenormal = 1e-18f;
        /// <summary>What a sound written late can be read back at: a block, and what the interpolation needs around it.</summary>
        public const int LeastLoop = Block + 2;

        // The values of a module, in the builder's order.
        const int SourceCells = 4, ModuleCells = 3;

        // ------------------------------------------------------------------ states

        struct OscillatorState
        {
            public PolyBlepOscillator osc;
            public float from, to, widthFrom, widthTo;
        }

        struct FilterState
        {
            public StateVariableFilter filter;
            public float4 from, to;
        }

        struct LadderState
        {
            public LadderFilter filter;
            public float4 from, to;
        }

        /// <summary>Up to four values that move across a block.</summary>
        struct RampState
        {
            public float4 from, to;
        }

        /// <summary>A ring over the operation's lines. <c>written</c> is where the next sample goes, counted from the start.</summary>
        struct RingState
        {
            public long written;
            public int mask;
            public float from, to, gainFrom, gainTo;
        }

        struct AlignState
        {
            public int at;
        }

        struct DcState
        {
            public float mean, step;
        }

        struct FollowerState
        {
            public float value, attack, release;
        }

        struct AdsrState
        {
            public AdsrEnvelope envelope;
            public GateReader gate;
        }

        struct EnvelopeState
        {
            public EnvelopeRun run;
            public GateReader gate;
            public float since;
            public bool on;
        }

        struct ModulatorState
        {
            public WavetableModulator modulator;
            public GateReader reset;
            public GateWriter gate;
            public float lastPhase;
            public int lastStep;
        }

        struct SlewState
        {
            public float value;
        }

        struct HoldState
        {
            public GateReader gate;
            public float value;
        }

        struct CompareState
        {
            public GateWriter gate;
        }

        /// <summary>What a slot does around a module (phase 8's <c>VoiceModule</c>), without its changes: a graph that changes is another program.</summary>
        struct ModuleState
        {
            public ModuleContext context;
            public float levelFrom, levelTo;
        }

        static int HeaderBytes => (sizeof(ModuleState) + 15) & ~15;

        public static long StateBytes(in SoundOp op)
        {
            switch (op.code)
            {
                case GraphOp.Oscillator: return sizeof(OscillatorState);
                case GraphOp.Noise: return sizeof(WhiteNoise);
                case GraphOp.Filter: return sizeof(FilterState);
                case GraphOp.Ladder: return sizeof(LadderState);
                case GraphOp.Mix:
                case GraphOp.Amp:
                case GraphOp.Pan:
                case GraphOp.Crossfade:
                case GraphOp.ToAudio:
                case GraphOp.VoiceMix: return sizeof(RampState);
                case GraphOp.DelayLine:
                case GraphOp.FeedbackRead: return sizeof(RingState);
                case GraphOp.Align: return sizeof(AlignState);
                case GraphOp.DcBlock: return sizeof(DcState);
                case GraphOp.Follower: return sizeof(FollowerState);
                case GraphOp.Adsr: return sizeof(AdsrState);
                case GraphOp.Envelope: return sizeof(EnvelopeState);
                case GraphOp.Modulator: return sizeof(ModulatorState);
                case GraphOp.Slew: return sizeof(SlewState);
                case GraphOp.SampleAndHold: return sizeof(HoldState);
                case GraphOp.Compare: return sizeof(CompareState);
                case GraphOp.Source: return HeaderBytes + ModuleCatalogue.SourceStateBytes(op.module);
                case GraphOp.Insert: return HeaderBytes + ModuleCatalogue.InsertStateBytes(op.module);
                case GraphOp.Effect: return HeaderBytes + ModuleCatalogue.StateBytes(op.module);
                default: return 0;
            }
        }

        public static long LineFloats(in SoundOp op, float sampleRate)
        {
            switch (op.code)
            {
                case GraphOp.DelayLine:
                case GraphOp.FeedbackRead: return math.ceilpow2((int)math.ceil(op.length * sampleRate) + 2 * Block + 4);
                case GraphOp.Align: return math.max(1, (int)op.length);
                case GraphOp.Source: return ModuleCatalogue.SourceLineFloats(op.module, sampleRate);
                case GraphOp.Insert: return ModuleCatalogue.InsertLineFloats(op.module);
                case GraphOp.Effect: return ModuleCatalogue.LineFloats(op.module, sampleRate);
                default: return 0;
            }
        }

        static void* ModuleMemory(ref GraphRun run, in NativeOp n) => run.states + n.state + HeaderBytes;

        /// <summary>Once, when the engine is made. <paramref name="seed"/> is the noise's, which plays on from note to note.</summary>
        public static void Create(ref GraphRun run, in NativeOp n, uint seed)
        {
            switch (n.op.code)
            {
                case GraphOp.Oscillator: run.State<OscillatorState>(n)->osc.Init(run.sampleRate); break;
                case GraphOp.Noise: run.State<WhiteNoise>(n)->Init(seed); break;
                case GraphOp.Filter: run.State<FilterState>(n)->filter.Init(run.sampleRate); break;
                case GraphOp.Ladder: run.State<LadderState>(n)->filter.Init(run.sampleRate); break;
                case GraphOp.DelayLine:
                case GraphOp.FeedbackRead: run.State<RingState>(n)->mask = (int)n.lineCount - 1; break;
                case GraphOp.DcBlock: run.State<DcState>(n)->step = 2f * math.PI * 5f / run.sampleRate; break;
                case GraphOp.Adsr: run.State<AdsrState>(n)->envelope.Init(run.updateRate); break;
                case GraphOp.Envelope: run.State<EnvelopeState>(n)->run.Init(run.updateRate); break;
                case GraphOp.Modulator: run.State<ModulatorState>(n)->modulator.Init(run.updateRate); break;
            }
        }

        /// <summary>At the start of a note, or of the engine for the shared side.</summary>
        public static void Start(ref GraphRun run, in NativeOp n, uint seed)
        {
            float* lines = run.lines + n.lines;
            switch (n.op.code)
            {
                case GraphOp.Oscillator:
                {
                    var s = run.State<OscillatorState>(n);
                    s->osc.Reset();
                    s->osc.shape = (OscillatorShape)n.op.choice;
                    break;
                }
                case GraphOp.Filter:
                {
                    var s = run.State<FilterState>(n);
                    s->filter.Reset();
                    s->filter.mode = n.op.choice == 1 ? SvfMode.BandPass : n.op.choice == 2 ? SvfMode.HighPass : SvfMode.LowPass;
                    break;
                }
                case GraphOp.Ladder: run.State<LadderState>(n)->filter.Reset(); break;
                case GraphOp.Mix:
                case GraphOp.Amp:
                case GraphOp.Pan:
                case GraphOp.Crossfade:
                case GraphOp.ToAudio:
                case GraphOp.VoiceMix: *run.State<RampState>(n) = default; break;
                // A ring need not be cleared: what is older than the start is not read.
                case GraphOp.DelayLine:
                case GraphOp.FeedbackRead: run.State<RingState>(n)->written = 0; break;
                case GraphOp.Align:
                    run.State<AlignState>(n)->at = 0;
                    UnsafeUtility.MemClear(lines, n.lineCount * sizeof(float));
                    break;
                case GraphOp.DcBlock: run.State<DcState>(n)->mean = 0f; break;
                case GraphOp.Follower: *run.State<FollowerState>(n) = default; break;
                case GraphOp.Adsr:
                    run.State<AdsrState>(n)->envelope.Reset();
                    run.State<AdsrState>(n)->gate.Reset();
                    break;
                case GraphOp.Envelope:
                {
                    var s = run.State<EnvelopeState>(n);
                    s->run.Reset();
                    s->gate.Reset();
                    s->since = 0f;
                    s->on = false;
                    break;
                }
                case GraphOp.Modulator:
                {
                    var s = run.State<ModulatorState>(n);
                    s->modulator.Restart(seed | 1u);
                    s->reset.Reset();
                    s->gate.Reset();
                    s->lastPhase = 1f;
                    s->lastStep = -1;
                    break;
                }
                case GraphOp.Slew: run.State<SlewState>(n)->value = 0f; break;
                case GraphOp.SampleAndHold: *run.State<HoldState>(n) = default; break;
                case GraphOp.Compare: run.State<CompareState>(n)->gate.Reset(); break;
                case GraphOp.Source:
                    *run.State<ModuleState>(n) = new ModuleState { context = new ModuleContext { sampleRate = run.sampleRate, fresh = true } };
                    ModuleCatalogue.InitSource(n.op.module, ModuleMemory(ref run, n), lines, run.sampleRate);
                    ModuleCatalogue.ResetSource(n.op.module, ModuleMemory(ref run, n), seed);
                    break;
                case GraphOp.Insert:
                    *run.State<ModuleState>(n) = new ModuleState { context = new ModuleContext { sampleRate = run.sampleRate, fresh = true } };
                    ModuleCatalogue.InitInsert(n.op.module, ModuleMemory(ref run, n), lines, run.sampleRate);
                    ModuleCatalogue.ResetInsert(n.op.module, ModuleMemory(ref run, n));
                    break;
                case GraphOp.Effect:
                    *run.State<ModuleState>(n) = new ModuleState { context = new ModuleContext { sampleRate = run.sampleRate, fresh = true } };
                    ModuleCatalogue.Init(n.op.module, ModuleMemory(ref run, n), lines, run.sampleRate);
                    ModuleCatalogue.Reset(n.op.module, ModuleMemory(ref run, n));
                    break;
            }
        }

        /// <summary>Whether an envelope that ends the note still runs.</summary>
        public static bool IsRunning(ref GraphRun run, in NativeOp n) =>
            n.op.code == GraphOp.Adsr ? run.State<AdsrState>(n)->envelope.IsActive : run.State<EnvelopeState>(n)->run.IsActive;

        /// <summary>The value and the stage of an envelope, for a display.</summary>
        public static EnvelopeStage Stage(ref GraphRun run, in NativeOp n)
        {
            if (n.op.code == GraphOp.Adsr) return run.State<AdsrState>(n)->envelope.Stage;
            EnvelopeRun e = run.State<EnvelopeState>(n)->run;
            return !e.IsActive ? EnvelopeStage.Idle : !e.Gate ? EnvelopeStage.Release : e.TargetPoint <= 1 ? EnvelopeStage.Attack : EnvelopeStage.Decay;
        }

        // ------------------------------------------------------------------ the control update

        public static void Update(ref GraphRun run, in NativeOp n)
        {
            ref readonly SoundOp op = ref n.op;
            switch (op.code)
            {
                case GraphOp.Add: run.outputs[op.control] = run.Value(op, 0) + run.Value(op, 1); break;
                case GraphOp.Times: run.outputs[op.control] = run.Value(op, 0) * run.Value(op, 1); break;
                case GraphOp.Scale:
                {
                    float low = run.Value(op, 1), span = run.Value(op, 2) - low, to = run.Value(op, 3);
                    run.outputs[op.control] = span == 0f ? to : to + (run.Value(op, 0) - low) / span * (run.Value(op, 4) - to);
                    break;
                }
                case GraphOp.Clamp: run.outputs[op.control] = math.max(run.Value(op, 1), math.min(run.Value(op, 2), run.Value(op, 0))); break;
                case GraphOp.Curve:
                {
                    float x = run.Value(op, 0), bend = run.Value(op, 1);
                    run.outputs[op.control] = bend == 0f || x == 0f ? x : math.sign(x) * math.pow(math.abs(x), math.exp2(3f * math.clamp(bend, -1f, 1f)));
                    break;
                }
                case GraphOp.Quantise:
                {
                    float x = run.Value(op, 0), size = run.Value(op, 1);
                    run.outputs[op.control] = size > 0f ? math.floor(x / size + 0.5f) * size : x;
                    break;
                }
                case GraphOp.Octaves: run.outputs[op.control] = run.Value(op, 0) * math.exp2(math.clamp(run.Value(op, 1), -32f, 32f)); break;
                case GraphOp.Decibels: run.outputs[op.control] = EngineMath.DbToGain(run.Value(op, 0)); break;
                case GraphOp.PitchToHz: run.outputs[op.control] = EngineMath.MidiToHz(run.Value(op, 0)); break;
                case GraphOp.Compare: run.outputs[op.control] = run.State<CompareState>(n)->gate.Next(run.Value(op, 0) > run.Value(op, 1)); break;
                case GraphOp.Slew:
                {
                    var s = run.State<SlewState>(n);
                    float x = run.Value(op, 0), seconds = run.Value(op, x > s->value ? 1 : 2);
                    // Within a hundredth of the way after the time given.
                    s->value = run.fresh || seconds <= 0f ? x : x + (s->value - x) * math.exp(-4.6051702f / (seconds * run.updateRate));
                    run.outputs[op.control] = s->value;
                    break;
                }
                case GraphOp.SampleAndHold:
                {
                    var s = run.State<HoldState>(n);
                    s->gate.Read(run.Value(op, 1), out bool started, out _);
                    if (started || run.fresh) s->value = run.Value(op, 0);
                    run.outputs[op.control] = s->value;
                    break;
                }
                case GraphOp.Adsr: UpdateAdsr(ref run, n); break;
                case GraphOp.Envelope: UpdateEnvelope(ref run, n); break;
                case GraphOp.Modulator: UpdateModulator(ref run, n); break;
                case GraphOp.Follower:
                {
                    var s = run.State<FollowerState>(n);
                    s->attack = 1f - math.exp(-1f / (math.max(1e-4f, run.Value(op, 0)) * run.sampleRate));
                    s->release = 1f - math.exp(-1f / (math.max(1e-4f, run.Value(op, 1)) * run.sampleRate));
                    run.outputs[op.control] = s->value;
                    break;
                }

                case GraphOp.Oscillator:
                {
                    var s = run.State<OscillatorState>(n);
                    s->osc.SetFrequency(math.min(EngineMath.MidiToHz(run.Value(op, 0) + run.Value(op, 1)), 0.49f * run.sampleRate));
                    s->from = s->to;
                    s->to = s->osc.phasor.increment;
                    s->widthFrom = s->widthTo;
                    s->widthTo = run.Value(op, 2);
                    if (!run.fresh) break;
                    s->from = s->to;
                    s->widthFrom = s->widthTo;
                    break;
                }
                case GraphOp.Filter:
                {
                    var s = run.State<FilterState>(n);
                    s->from = s->to;
                    s->filter.SetCoefficients(run.Value(op, 0), 0.70710678f * math.exp2(math.saturate(run.Value(op, 1)) * 5.1438562f));
                    s->to = s->filter.Coefficients;
                    if (run.fresh) s->from = s->to;
                    break;
                }
                case GraphOp.Ladder:
                {
                    var s = run.State<LadderState>(n);
                    s->from = s->to;
                    s->filter.SetCoefficients(run.Value(op, 0), math.saturate(run.Value(op, 1)) * LadderFilter.MaxFeedback);
                    s->to = s->filter.Coefficients;
                    if (run.fresh) s->from = s->to;
                    break;
                }
                case GraphOp.Mix: Ramp(ref run, n, new float4(run.Value(op, 0), run.Value(op, 1), run.Value(op, 2), run.Value(op, 3)), false); break;
                // A gain starts from nothing, so that no note begins with a click.
                case GraphOp.Amp: Ramp(ref run, n, run.Value(op, 0), true); break;
                case GraphOp.ToAudio: Ramp(ref run, n, run.Value(op, 0), false); break;
                case GraphOp.Pan:
                {
                    EngineMath.PanGains(run.Value(op, 0), out float l, out float r);
                    Ramp(ref run, n, new float4(l, r, 0f, 0f), false);
                    break;
                }
                case GraphOp.Crossfade:
                {
                    float x = math.saturate(run.Value(op, 0));
                    float4 to = new float4(1f - x, x, 0f, 0f);
                    if (op.choice == 1) math.sincos(0.5f * math.PI * x, out to.y, out to.x);
                    Ramp(ref run, n, to, false);
                    break;
                }
                case GraphOp.VoiceMix:
                {
                    float level = run.Value(op, 0);
                    run.pan = math.clamp(run.Value(op, 1), -1f, 1f);
                    EngineMath.PanGains(run.pan, out float l, out float r);
                    Ramp(ref run, n, new float4(l * level, r * level, 0f, 0f), false);
                    break;
                }
                case GraphOp.DelayLine:
                {
                    var s = run.State<RingState>(n);
                    s->from = s->to;
                    s->to = math.clamp(run.Value(op, 0) * run.sampleRate, 1f, op.length * run.sampleRate + 1f);
                    if (run.fresh) s->from = s->to;
                    break;
                }
                case GraphOp.FeedbackRead:
                {
                    var s = run.State<RingState>(n);
                    s->from = s->to;
                    s->gainFrom = s->gainTo;
                    float delay = op.choice == 1 ? run.sampleRate / EngineMath.MidiToHz(run.Value(op, 1)) : run.Value(op, 0) * run.sampleRate;
                    s->to = math.clamp(delay - op.data, LeastLoop, math.max(LeastLoop, op.length * run.sampleRate + 1f));
                    s->gainTo = run.Value(op, 2);
                    if (!run.fresh) break;
                    s->from = s->to;
                    s->gainFrom = s->gainTo;
                    break;
                }
                case GraphOp.Source:
                case GraphOp.Insert:
                case GraphOp.Effect: UpdateModule(ref run, n); break;
            }
        }

        static void Ramp(ref GraphRun run, in NativeOp n, float4 to, bool fromNothing)
        {
            var s = run.State<RampState>(n);
            s->from = !run.fresh ? s->to : fromNothing ? 0f : to;
            s->to = to;
        }

        static void UpdateAdsr(ref GraphRun run, in NativeOp n)
        {
            var s = run.State<AdsrState>(n);
            s->envelope.attackSeconds = run.Value(n.op, 1);
            s->envelope.decaySeconds = run.Value(n.op, 2);
            s->envelope.sustainLevel = run.Value(n.op, 3);
            s->envelope.releaseSeconds = run.Value(n.op, 4);
            if (run.factorsChanged) s->envelope.SetTimeScales(run.factors[(int)StageFactor.Attack], run.factors[(int)StageFactor.Decay], run.factors[(int)StageFactor.Release]);
            s->gate.Read(run.Value(n.op, 0), out bool started, out bool ended);
            if (started) s->envelope.GateOn();
            if (ended) s->envelope.GateOff();
            run.outputs[n.op.control] = s->envelope.Next() * run.peakFactor;
        }

        static void UpdateEnvelope(ref GraphRun run, in NativeOp n)
        {
            var s = run.State<EnvelopeState>(n);
            PlayedShape* shape = run.shapes + n.op.data;
            EnvelopePoints points = shape->Points();
            if (run.factorsChanged)
                s->run.SetStageFactors(run.factors[(int)StageFactor.Attack], run.factors[(int)StageFactor.Decay], run.factors[(int)StageFactor.Release],
                    run.factors[(int)StageFactor.AttackCurve], run.factors[(int)StageFactor.ReleaseCurve]);
            s->gate.Read(run.Value(n.op, 0), out bool started, out bool ended);
            if (started)
            {
                s->run.GateOn(points);
                s->since = 0f;
                s->on = true;
            }
            else if (s->on && shape->retriggerSeconds > 0f)
            {
                s->since += 1f / run.updateRate;
                if (s->since >= shape->retriggerSeconds)
                {
                    s->since -= shape->retriggerSeconds;
                    if (s->since >= shape->retriggerSeconds) s->since = 0f;
                    s->run.GateOn(points);
                }
            }
            if (ended)
            {
                s->run.GateOff(points);
                s->on = false;
            }
            run.outputs[n.op.control] = s->run.Next(points) * run.peakFactor;
        }

        static void UpdateModulator(ref GraphRun run, in NativeOp n)
        {
            var s = run.State<ModulatorState>(n);
            float* p = stackalloc float[WavetableParameters.ModulatorStride];
            for (int k = 0; k < WavetableParameters.ModulatorStride; k++) p[k] = run.numbers[n.op.data + k];
            p[2] = run.Value(n.op, 0);
            s->reset.Read(run.Value(n.op, 1), out bool started, out _);
            if (started)
            {
                s->modulator.lfo.Reset();
                s->modulator.steps.Reset();
                s->lastPhase = 1f;
                s->lastStep = -1;
            }
            bool again;
            float phase = s->modulator.lfo.phasor.phase;
            float value = s->modulator.Next(p, run.tempo, 0f);
            if (WavetableModulator.Kind(p) == ModulatorKind.Lfo)
            {
                again = phase < s->lastPhase;
                s->lastPhase = phase;
            }
            else
            {
                int step = s->modulator.steps.Playing;
                again = step != s->lastStep;
                s->lastStep = step;
            }
            run.outputs[n.op.control] = value;
            run.outputs[n.op.control + 1] = s->gate.Next(value > 0f, again);
        }

        static void UpdateModule(ref GraphRun run, in NativeOp n)
        {
            var s = run.State<ModuleState>(n);
            ref ModuleContext c = ref s->context;
            bool source = n.op.code == GraphOp.Source, fresh = c.fresh;
            int first = source ? SourceCells : ModuleCells;
            for (int k = 0; k < ModuleContext.CellCount; k++)
            {
                c.from[k] = c.to[k];
                c.to[k] = run.Value(n.op, first + k);
                if (fresh) c.from[k] = c.to[k];
            }
            c.beatSeconds = run.beatSeconds;
            c.tables = run.tables;
            c.tableCount = run.tableCount;
            c.samples = run.samples;
            c.sampleCount = run.sampleCount;
            float limit = 0.49f * run.sampleRate;
            void* memory = ModuleMemory(ref run, n);
            if (source)
            {
                c.hz = math.min(EngineMath.MidiToHz(run.Value(n.op, 0) + run.Value(n.op, 1)), limit);
                c.modFrom = c.modTo;
                c.modTo = n.op.in0 >= 0 ? run.Value(n.op, 2) : 0f;
                if (fresh) c.modFrom = c.modTo;
                c.modHz = n.op.in0 >= 0 ? math.min(EngineMath.MidiToHz(run.Value(n.op, 3)), limit) : 0f;
                ModuleCatalogue.BeginSource(n.op.module, memory, c);
            }
            else
            {
                c.hz = math.min(EngineMath.MidiToHz(run.Value(n.op, 0)), limit);
                c.mixFrom = c.mixTo;
                c.mixTo = math.saturate(run.Value(n.op, 1));
                s->levelFrom = s->levelTo;
                s->levelTo = run.Value(n.op, 2);
                if (fresh)
                {
                    c.mixFrom = c.mixTo;
                    s->levelFrom = s->levelTo;
                }
                if (n.op.code == GraphOp.Insert) ModuleCatalogue.BeginInsert(n.op.module, memory, c);
                else ModuleCatalogue.Begin(n.op.module, memory, c);
            }
            c.fresh = false;
        }
    }
}
