// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1 and rule 4, M2).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A place for one effect, or since M10 for an insert on both sides: which module, whether it is on, its mix, its level and its eight
    /// cells. It owns state and memory enough for any effect, so a change allocates nothing.
    /// <para>
    /// <b>Changes.</b> Switching off fades the module out over <see cref="FadeSeconds"/>; a change of
    /// type, or of a cell that holds a choice, fades out, swaps at the next control block and fades in. A new module starts at its own
    /// defaults, cells and mix, whatever was there before; what is set after the change waits for it.
    /// What enters a module that has just opened fades in over the same time: its lines are empty, and
    /// the start of a sound cut anywhere in its wave would be heard at the end of the first delay.
    /// A slot that is off, empty or faded out leaves its input untouched, bit for bit.
    /// </para>
    /// </summary>
    unsafe struct EffectSlot
    {
        public const float FadeSeconds = 0.005f;
        const int Cells = ModuleContext.CellCount;
        const int MixAt = Cells, LevelAt = Cells + 1, Smoothers = Cells + 2;
        const float MixSeconds = 0.01f;

        ModuleType _type, _wanted;
        bool _on, _changing, _running;
        float _gate, _entry, _gateStep, _sampleRate;
        void* _state;
        float* _lines;
        LinearSmoother* _smoothers;
        ModuleContext _context;
        float _mixFrom, _mixTo, _levelFrom, _levelTo, _heldMix;
        // What the module that is awaited will start with.
        fixed float _waiting[Smoothers];
        /// <summary>Where <see cref="Move"/> left the cells.</summary>
        fixed float _moved[ModuleCatalogue.MovableInsertCells];

        /// <summary>The module sounding now; during a change, the one going out.</summary>
        public ModuleType Type => _type;
        /// <summary>The module asked for last.</summary>
        public ModuleType Wanted => _wanted;
        /// <summary>Whether the slot changes what passes through it.</summary>
        public bool IsActive => _running;

        bool Opening => _on && !_changing;

        public void Allocate(float sampleRate)
        {
            _sampleRate = sampleRate;
            _state = EngineMemory.Alloc<float4>((ModuleCatalogue.LargestOutputState() + sizeof(float4) - 1) / sizeof(float4));
            _lines = EngineMemory.Alloc<float>(ModuleCatalogue.LongestOutputLines(sampleRate));
            _smoothers = EngineMemory.Alloc<LinearSmoother>(Smoothers);
            _gateStep = 1f / math.max(1f, FadeSeconds * sampleRate);
            _context.sampleRate = sampleRate;
            _type = _wanted = ModuleType.Off;
            _on = true;
            Defaults(ModuleType.Off);
            Swap();
        }

        /// <summary>The native memory a slot needs, itself counted.</summary>
        public static long BytesFor(float sampleRate) =>
            sizeof(EffectSlot) + ModuleCatalogue.LargestOutputState() + sizeof(float) * ModuleCatalogue.LongestOutputLines(sampleRate) + Smoothers * sizeof(LinearSmoother);

        /// <summary>The tables a table shaper reads; the caller keeps them alive.</summary>
        public void SetTables(WavetableDescriptor* tables, int count)
        {
            _context.tables = tables;
            _context.tableCount = count;
        }

        public void Free()
        {
            EngineMemory.Free(_state);
            EngineMemory.Free(_lines);
            EngineMemory.Free(_smoothers);
            _state = null;
            _lines = null;
            _smoothers = null;
        }

        /// <summary>Silence in the module and no fade in progress; what is set stays set.</summary>
        public void Clear()
        {
            if (_changing) Swap();
            _gate = 0f;
            _running = false;
        }

        void Defaults(ModuleType type)
        {
            for (int k = 0; k < Cells; k++) _waiting[k] = ModuleCatalogue.Cell(type, k).defaultValue;
            _waiting[MixAt] = ModuleCatalogue.DefaultMix(type);
        }

        /// <summary>The awaited module takes the slot, from silence, its cells where they were set.</summary>
        void Swap()
        {
            _type = _wanted;
            _changing = false;
            _gate = 0f;
            float updateRate = _sampleRate / EngineLimits.ControlBlockFrames;
            for (int k = 0; k < Cells; k++) _smoothers[k].Init(updateRate, ModuleCatalogue.Cell(_type, k).smoothingSeconds, _waiting[k]);
            _smoothers[MixAt].Init(updateRate, MixSeconds, _waiting[MixAt]);
            _smoothers[LevelAt].Init(updateRate, MixSeconds, _waiting[LevelAt] == 0f ? 1f : _waiting[LevelAt]);
            ModuleCatalogue.InitOutput(_type, _state, _lines, _sampleRate);
            _running = false;
        }

        public void SetType(ModuleType type)
        {
            if ((type != ModuleType.Off && !ModuleCatalogue.IsOutput(type)) || type == _wanted) return;
            _wanted = type;
            _changing = true;
            _waiting[LevelAt] = _smoothers[LevelAt].Target;
            Defaults(type);
        }

        /// <summary>A change that keeps the module and all it was set to.</summary>
        void HoldForChange()
        {
            for (int k = 0; k < Smoothers; k++) _waiting[k] = _smoothers[k].Target;
            _changing = true;
        }

        public void SetOn(bool on) => _on = on;

        /// <summary>Takes the value as the wanted module's range allows it. <paramref name="updates"/> of 0 smooths as the cell says.</summary>
        public void SetCell(int cell, float value, int updates = 0)
        {
            if ((uint)cell >= Cells) return;
            ParamSpec spec = ModuleCatalogue.Cell(_wanted, cell);
            value = spec.Clamp(value);
            // A choice cannot be ramped: the module fades out, takes it, and fades in, as for a change of module.
            if (_running && !_changing && spec.smoothingSeconds <= 0f && value != _smoothers[cell].Target) HoldForChange();
            Set(cell, value, updates);
        }

        public void SetMix(float mix, int updates = 0) => Set(MixAt, math.saturate(mix), updates);

        /// <param name="gain">Linear, above 0.</param>
        public void SetLevel(float gain, int updates = 0) => Set(LevelAt, math.max(1e-4f, gain), updates);

        void Set(int k, float value, int updates)
        {
            if (_changing) _waiting[k] = value;
            else if (!IsActive) _smoothers[k].Reset(value);
            else if (updates > 0 && IsRamped(k)) _smoothers[k].SetTargetOver(value, updates);
            else _smoothers[k].SetTarget(value);
        }

        bool IsRamped(int k) => k >= Cells || ModuleCatalogue.Cell(_type, k).smoothingSeconds > 0f;

        /// <summary>The value a cell is going to.</summary>
        public float Cell(int cell) => _changing ? _waiting[cell] : _smoothers[cell].Target;
        public float Mix => _changing ? _waiting[MixAt] : _smoothers[MixAt].Target;

        /// <summary>
        /// The control update: swaps once faded out, advances the cells, and lets the module work out its
        /// block. <paramref name="amounts"/> (null for none) move the first three cells, each in octaves
        /// or in its own unit (<see cref="SemiModularParameters.Destination"/>), and then the mix.
        /// </summary>
        public void Update(float beatSeconds, float* amounts = null)
        {
            if (_changing && _gate <= 0f) Swap();
            _context.beatSeconds = beatSeconds;
            for (int k = 0; k < Cells; k++)
            {
                _context.from[k] = _smoothers[k].Value;
                _context.to[k] = _smoothers[k].Next();
            }
            _mixFrom = _smoothers[MixAt].Value;
            _mixTo = _smoothers[MixAt].Next();
            _levelFrom = _smoothers[LevelAt].Value;
            _levelTo = _smoothers[LevelAt].Next();
            if (amounts != null) Move(amounts);
            if (!_running)
            {
                // A slot opens here and nowhere else, so that its module always starts a block at its
                // beginning, and from silence: what its lines held when it closed is not heard again.
                if (_type == ModuleType.Off || !Opening) return;
                ModuleCatalogue.ResetOutput(_type, _state);
                _context.fresh = true;
                _entry = 0f;
                _running = true;
            }
            _context.mixFrom = _mixFrom;
            _context.mixTo = _mixTo;
            ModuleCatalogue.BeginOutput(_type, _state, _context);
            _context.fresh = false;
        }

        /// <summary>The cells and the mix moved, each block starting where the last one ended.</summary>
        void Move(float* amounts)
        {
            for (int k = 0; k < ModuleCatalogue.MovableInsertCells; k++)
            {
                ParamSpec spec = ModuleCatalogue.Cell(_type, k);
                if (spec.smoothingSeconds <= 0f) continue;
                float to = _context.to[k];
                // While another module is awaited, what moves the cells is meant for that one.
                if (_changing) to = _moved[k];
                else if (amounts[k] != 0f) to = math.clamp(ModuleCatalogue.MovesByOctaves(spec) ? to * math.exp2(amounts[k]) : to + amounts[k], spec.min, spec.max);
                _context.from[k] = _running ? _moved[k] : to;
                _context.to[k] = _moved[k] = to;
            }
            float mix = math.saturate(_mixTo + amounts[ModuleCatalogue.MovableInsertCells]);
            _mixFrom = _running ? _heldMix : mix;
            _mixTo = _heldMix = mix;
        }

        /// <summary>A fade with no corner at either end; exactly 0 and 1 there.</summary>
        static float Smooth(float x) => x * x * (3f - 2f * x);

        /// <summary><paramref name="n"/> frames in place, from sample <paramref name="step"/> of the control block.</summary>
        public void Process(float* left, float* right, int step, int n)
        {
            if (!_running) return;
            float* wetLeft = stackalloc float[EngineLimits.ControlBlockFrames];
            float* wetRight = stackalloc float[EngineLimits.ControlBlockFrames];
            float entry = _entry;
            for (int s = 0; s < n; s++)
            {
                entry = math.min(1f, entry + _gateStep);
                float open = Smooth(entry);
                wetLeft[s] = left[s] * open;
                wetRight[s] = right[s] * open;
            }
            _entry = entry;
            ModuleCatalogue.ProcessOutput(_type, _state, _context, wetLeft, wetRight, step, n);
            bool itself = ModuleCatalogue.MixesItself(_type);
            float gate = _gate, toward = Opening ? _gateStep : -_gateStep;
            for (int s = 0; s < n; s++)
            {
                gate = math.saturate(gate + toward);
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float m = (itself ? 1f : _mixFrom + (_mixTo - _mixFrom) * ramp) * Smooth(gate);
                float wet = m * (_levelFrom + (_levelTo - _levelFrom) * ramp);
                left[s] = left[s] * (1f - m) + wetLeft[s] * wet;
                right[s] = right[s] * (1f - m) + wetRight[s] * wet;
            }
            _gate = gate;
            if (gate <= 0f && !Opening) _running = false;
        }
    }
}
