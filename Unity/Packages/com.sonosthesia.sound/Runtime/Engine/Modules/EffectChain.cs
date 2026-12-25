// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M2).

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The parameters of an <see cref="EffectChain"/>: twelve for each slot (its type, a switch,
    /// mix, level and eight cells), then the gains and the tempo. What a cell means depends on the
    /// module in its slot: <see cref="Spec(int, ModuleType)"/> takes it.
    /// </summary>
    public static class EffectChainParameters
    {
        public const int Slots = 4;
        public const int PerSlot = 4 + ModuleContext.CellCount;
        public const int Type = 0, On = 1, Mix = 2, LevelDb = 3, Cell1 = 4;
        public const int InputGainDb = Slots * PerSlot, OutputGainDb = InputGainDb + 1, TempoBpm = InputGainDb + 2;
        public const int Count = InputGainDb + 3;

        public static int Of(int slot, int parameter) => slot * PerSlot + parameter;
        public static int Cell(int slot, int cell) => slot * PerSlot + Cell1 + cell;
        /// <summary>The slot a parameter belongs to; -1 for the chain's own.</summary>
        public static int SlotOf(int parameter) => parameter >= 0 && parameter < InputGainDb ? parameter / PerSlot : -1;

        /// <summary>The range, default and smoothing of a parameter while its slot holds <paramref name="module"/>.</summary>
        public static ParamSpec Spec(int parameter, ModuleType module)
        {
            if (SlotOf(parameter) < 0)
            {
                switch (parameter)
                {
                    case InputGainDb: return new ParamSpec(-24f, 24f, 0f, 0.02f);
                    case OutputGainDb: return new ParamSpec(-60f, 12f, 0f, 0.02f);
                    case TempoBpm: return new ParamSpec(20f, 300f, 120f, 0f);
                    default: return new ParamSpec(0f, 0f, 0f, 0f);
                }
            }
            int k = parameter % PerSlot;
            switch (k)
            {
                case Type: return new ParamSpec(0f, (float)ModuleCatalogue.LastEffect, 0f, 0f);
                case On: return new ParamSpec(0f, 1f, 1f, 0f);
                case Mix: return new ParamSpec(0f, 1f, ModuleCatalogue.DefaultMix(module), 0.01f);
                case LevelDb: return new ParamSpec(-24f, 12f, 0f, 0.01f);
                default: return ModuleCatalogue.Cell(module, k - Cell1);
            }
        }
    }

    /// <summary>
    /// Four effects in a row, then the limiter (phase 8 plan §5.3): what an effect beside an
    /// <c>AudioSource</c> and the shared bus both run. It works in place on two channels and is
    /// driven by <see cref="SynthEventKind.SetParameter"/> and <see cref="SynthEventKind.RampParameter"/>
    /// events at frames of its own clock, as the instruments are, so its sound does not depend on
    /// how the host cuts its blocks.
    /// <para>
    /// <b>Untouched when it does nothing.</b> With every slot off and both gains at 0 dB the input
    /// comes out bit for bit, and is not limited.
    /// </para>
    /// Create and destroy on the main thread; everything else allocates nothing.
    /// </summary>
    public unsafe struct EffectChain
    {
        const int Block = EngineLimits.ControlBlockFrames;

        float _sampleRate;
        long _frame, _lastUpdate;
        bool _touched;
        SynthEvent* _queueStorage;
        EventQueue _queue;
        EffectSlot* _slots;
        LinearSmoother _input, _output;
        float _inputFrom, _inputTo, _outputFrom, _outputTo;
        float _beatSeconds;
        PeakLimiter _limiter;

        public float SampleRate => _sampleRate;
        /// <summary>The next frame to be processed, from 0 at the start.</summary>
        public long Frame => _frame;
        /// <summary>Whether the last <see cref="Process"/> changed anything; false when its input came out bit for bit.</summary>
        public bool Touched => _touched;
        public int QueuedEvents => _queue.Count;
        public long EventsDropped => _queue.Dropped;
        public long LimitedFrames => _limiter.LimitedFrames;

        public static EffectChain* Create(float sampleRate)
        {
            EffectChain* chain = EngineMemory.Alloc<EffectChain>(1);
            chain->_sampleRate = sampleRate;
            chain->_queueStorage = EngineMemory.Alloc<SynthEvent>(EventQueue.Capacity);
            chain->_queue.Init(chain->_queueStorage);
            chain->_slots = EngineMemory.Alloc<EffectSlot>(EffectChainParameters.Slots);
            for (int i = 0; i < EffectChainParameters.Slots; i++) chain->_slots[i].Allocate(sampleRate);
            float updateRate = sampleRate / Block;
            chain->_input.Init(updateRate, 0.02f, 1f);
            chain->_output.Init(updateRate, 0.02f, 1f);
            chain->_beatSeconds = 0.5f;
            chain->_limiter.Init(sampleRate);
            chain->_lastUpdate = -1;
            return chain;
        }

        public static void Destroy(EffectChain* chain)
        {
            if (chain == null) return;
            for (int i = 0; i < EffectChainParameters.Slots; i++) chain->_slots[i].Free();
            EngineMemory.Free(chain->_slots);
            EngineMemory.Free(chain->_queueStorage);
            EngineMemory.Free(chain);
        }

        /// <summary>The memory a chain owns, for the documentation and its test.</summary>
        public static long BytesFor(float sampleRate) => sizeof(EffectChain) + (long)sizeof(SynthEvent) * EventQueue.Capacity +
            EffectChainParameters.Slots * EffectSlot.BytesFor(sampleRate);

        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        /// <summary>The module sounding in a slot.</summary>
        public ModuleType ModuleIn(int slot) => _slots[slot].Type;
        /// <summary>Whether a slot changes the sound at this moment.</summary>
        public bool IsSlotActive(int slot) => _slots[slot].IsActive;

        /// <summary>The value a parameter is going to.</summary>
        public float Target(int parameter)
        {
            int slot = EffectChainParameters.SlotOf(parameter), k = parameter % EffectChainParameters.PerSlot;
            if (slot < 0) return parameter == EffectChainParameters.InputGainDb ? Decibels(_input.Target) : parameter == EffectChainParameters.OutputGainDb ? Decibels(_output.Target) : 60f / _beatSeconds;
            if (k == EffectChainParameters.Type) return (float)_slots[slot].Wanted;
            if (k == EffectChainParameters.Mix) return _slots[slot].Mix;
            return k >= EffectChainParameters.Cell1 ? _slots[slot].Cell(k - EffectChainParameters.Cell1) : float.NaN;
        }

        static float Decibels(float gain) => 20f * math.log10(gain);
        static float Linear(float decibels) => decibels == 0f ? 1f : math.pow(10f, decibels * 0.05f);

        /// <summary>Applies a parameter at once: before the first block, or from an event at its frame.</summary>
        public void Set(int parameter, float value, int rampFrames = 0)
        {
            if ((uint)parameter >= EffectChainParameters.Count || !math.isfinite(value)) return;
            int updates = rampFrames <= 0 ? 0 : math.max(1, (rampFrames + Block / 2) / Block);
            int slot = EffectChainParameters.SlotOf(parameter), k = parameter % EffectChainParameters.PerSlot;
            if (slot >= 0)
            {
                ref EffectSlot s = ref _slots[slot];
                if (k >= EffectChainParameters.Cell1) s.SetCell(k - EffectChainParameters.Cell1, value, updates);
                else
                {
                    value = EffectChainParameters.Spec(parameter, s.Wanted).Clamp(value);
                    if (k == EffectChainParameters.Type) s.SetType((ModuleType)(int)math.round(value));
                    else if (k == EffectChainParameters.On) s.SetOn(value >= 0.5f);
                    else if (k == EffectChainParameters.Mix) s.SetMix(value, updates);
                    else s.SetLevel(Linear(value), updates);
                }
                return;
            }
            value = EffectChainParameters.Spec(parameter, ModuleType.Off).Clamp(value);
            if (parameter == EffectChainParameters.TempoBpm) _beatSeconds = 60f / value;
            else
            {
                ref LinearSmoother gain = ref parameter == EffectChainParameters.InputGainDb ? ref _input : ref _output;
                if (_frame == 0) gain.Reset(Linear(value));
                else if (updates > 0) gain.SetTargetOver(Linear(value), updates);
                else gain.SetTarget(Linear(value));
            }
        }

        void Apply(in SynthEvent e)
        {
            if (e.kind == SynthEventKind.SetParameter) Set(e.parameter, e.value0);
            else if (e.kind == SynthEventKind.RampParameter) Set(e.parameter, e.value0, (int)e.value1);
        }

        /// <summary>Silence in every module and the limiter open (after a sample that was not finite); what is set stays set.</summary>
        public void Clear()
        {
            for (int i = 0; i < EffectChainParameters.Slots; i++) _slots[i].Clear();
            _limiter.Reset();
        }

        /// <summary>
        /// Moves the clock on by at least <paramref name="frames"/> that were not processed, to the same
        /// place in a control block, and starts from silence.
        /// </summary>
        public void Skip(long frames)
        {
            if (frames <= 0) return;
            _frame += (frames + Block - 1) / Block * Block;
            Clear();
        }

        void Update()
        {
            _inputFrom = _input.Value;
            _inputTo = _input.Next();
            _outputFrom = _output.Value;
            _outputTo = _output.Next();
            for (int i = 0; i < EffectChainParameters.Slots; i++) _slots[i].Update(_beatSeconds);
        }

        static void Gain(float* left, float* right, float from, float to, int step, int n)
        {
            if (from == 1f && to == 1f) return;
            for (int s = 0; s < n; s++)
            {
                float g = from + (to - from) * ((step + s + 1) * ModuleContext.InvBlock);
                left[s] *= g;
                right[s] *= g;
            }
        }

        public void Process(float* left, float* right, int frames)
        {
            _touched = false;
            int done = 0;
            while (done < frames)
            {
                while (_queue.TryPopDue(_frame, out SynthEvent e)) Apply(e);
                int step = (int)(_frame & (Block - 1));
                if (step == 0 && _lastUpdate != _frame)
                {
                    Update();
                    _lastUpdate = _frame;
                }
                int n = math.min(frames - done, Block - step);
                long next = _queue.NextTime;
                if (next > _frame && next - _frame < n) n = (int)(next - _frame);

                float* l = left + done;
                float* r = right + done;
                bool touched = _inputFrom != 1f || _inputTo != 1f || _outputFrom != 1f || _outputTo != 1f;
                Gain(l, r, _inputFrom, _inputTo, step, n);
                for (int i = 0; i < EffectChainParameters.Slots; i++)
                {
                    if (!_slots[i].IsActive) continue;
                    touched = true;
                    _slots[i].Process(l, r, step, n);
                }
                Gain(l, r, _outputFrom, _outputTo, step, n);
                // Once nothing touches the sound the limiter only finishes its release.
                if (touched || _limiter.Gain < 1f)
                {
                    _limiter.Process(l, r, n);
                    _touched = true;
                }

                _frame += n;
                done += n;
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class EffectChainBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Process(EffectChain* chain, float* left, float* right, int frames) => chain->Process(left, right, frames);
    }
}
