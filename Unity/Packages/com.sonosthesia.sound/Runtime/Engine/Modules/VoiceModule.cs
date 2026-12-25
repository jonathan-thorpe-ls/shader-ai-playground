// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and rule 4, M10).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A slot of one note: a source, or an insert on one channel or two. The engine says which
    /// module it should hold and what its cells are; this holds the module's memory, takes a change
    /// with a fade, and mixes.
    /// <para>
    /// <b>Changes while the note sounds</b> are those of <see cref="EffectSlot"/>: out over
    /// <see cref="EffectSlot.FadeSeconds"/>, the swap at the next control update, and in again. The
    /// module that goes out keeps the cells it had. A note that starts has its modules at once.
    /// </para>
    /// </summary>
    unsafe struct VoiceModule
    {
        ModuleType _type;
        int _version;
        SlotKind _kind;
        bool _changing, _open, _running, _entering;
        float _gate, _entry, _gateStep, _sampleRate;
        void* _state;
        float* _lines;
        int _stride;
        public ModuleContext context;
        float _mixFrom, _mixTo, _levelFrom, _levelTo;

        public ModuleType Type => _type;
        /// <summary>Whether it makes or changes a sound now.</summary>
        public bool IsRunning => _running;
        /// <summary>Whether it still holds the module that is on its way out: its cells are then left alone.</summary>
        public bool IsChanging => _changing;

        static int Stride(SlotKind kind) => ((kind == SlotKind.Source ? ModuleCatalogue.LargestSourceState() : ModuleCatalogue.LargestInsertState()) + 15) & ~15;

        /// <summary>The memory a slot of a kind needs: state in bytes, lines in floats.</summary>
        public static int StateBytes(SlotKind kind) => Stride(kind) * (kind == SlotKind.Note ? 2 : 1);
        public static long LineFloats(SlotKind kind, float sampleRate) =>
            kind == SlotKind.Source ? ModuleCatalogue.LongestSourceLines(sampleRate) : ModuleCatalogue.LongestInsertLines() * (kind == SlotKind.Note ? 2 : 1);

        public void Init(SlotKind kind, void* state, float* lines, float sampleRate)
        {
            _kind = kind;
            _state = state;
            _lines = lines;
            _stride = Stride(kind);
            _sampleRate = sampleRate;
            _gateStep = 1f / math.max(1f, EffectSlot.FadeSeconds * sampleRate);
            context.sampleRate = sampleRate;
            Silence();
        }

        /// <summary>Nothing sounds here.</summary>
        public void Silence(bool changing = false)
        {
            _running = false;
            _changing = changing;
            _gate = 0f;
        }

        /// <summary>A note starts, with the module the slot holds now.</summary>
        public void Start(ModuleType type, int version, bool on, uint seed)
        {
            Take(type, version, seed);
            _open = on && type != ModuleType.Off;
            _running = _open;
            _gate = _open ? 1f : 0f;
            _entry = 1f;
            _entering = false;
        }

        void Take(ModuleType type, int version, uint seed)
        {
            _type = type;
            _version = version;
            _changing = false;
            Clear(seed);
        }

        /// <summary>The module's memory as a new one's, and its cells taken without a ramp at the next update.</summary>
        void Clear(uint seed)
        {
            context.fresh = true;
            if (_type == ModuleType.Off) return;
            if (_kind == SlotKind.Source)
            {
                ModuleCatalogue.InitSource(_type, _state, _lines, _sampleRate);
                ModuleCatalogue.ResetSource(_type, _state, seed);
                return;
            }
            ModuleCatalogue.InitInsert(_type, _state, _lines, _sampleRate);
            ModuleCatalogue.ResetInsert(_type, _state);
            if (_kind != SlotKind.Note) return;
            ModuleCatalogue.InitInsert(_type, Right, _lines + ModuleCatalogue.InsertLineFloats(_type), _sampleRate);
            ModuleCatalogue.ResetInsert(_type, Right);
        }

        void* Right => (byte*)_state + _stride;

        /// <summary>
        /// The first part of a control update: whether the slot still holds what it should. True when
        /// it has just taken another module, and what the note sent to the cells of the last one is
        /// not for this one. With <paramref name="idle"/> nothing of it was heard in the last block, and there is nothing to fade.
        /// </summary>
        public bool Check(ModuleType type, int version, bool on, uint seed, bool idle)
        {
            bool taken = false;
            if (version != _version)
            {
                _changing = true;
                if (idle) Silence(true);
            }
            if (_changing && !_running)
            {
                taken = type != _type;
                Take(type, version, seed);
            }
            _open = on && !_changing && _type != ModuleType.Off;
            if (_open && !_running)
            {
                if (!taken) Clear(seed);
                _running = true;
                _gate = 0f;
                // What enters a module that opens under a sound fades in too: its lines are empty.
                _entry = 0f;
                _entering = _kind != SlotKind.Source;
            }
            return taken;
        }

        /// <summary>
        /// The second part: the module works out its block. <paramref name="cells"/> are where the
        /// block should end; <paramref name="mix"/> and <paramref name="level"/> are an insert's.
        /// </summary>
        public void Begin(float* cells, float mix, float level)
        {
            if (!_running) return;
            bool fresh = context.fresh;
            for (int k = 0; k < ModuleContext.CellCount; k++)
            {
                context.from[k] = context.to[k];
                // The module going out plays on with what it had.
                if (_changing) continue;
                context.to[k] = cells[k];
                if (fresh) context.from[k] = cells[k];
            }
            _mixFrom = _mixTo;
            _levelFrom = _levelTo;
            if (!_changing)
            {
                _mixTo = mix;
                _levelTo = level;
            }
            if (fresh)
            {
                _mixFrom = _mixTo;
                _levelFrom = _levelTo;
                context.modFrom = context.modTo;
            }
            context.mixFrom = _mixFrom;
            context.mixTo = _mixTo;
            if (_kind == SlotKind.Source) ModuleCatalogue.BeginSource(_type, _state, context);
            else
            {
                ModuleCatalogue.BeginInsert(_type, _state, context);
                if (_kind == SlotKind.Note) ModuleCatalogue.BeginInsert(_type, Right, context);
            }
            context.fresh = false;
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        bool Closed => _gate <= 0f && !_open;

        /// <summary>A source's sound, written over <paramref name="output"/>.</summary>
        public void Source(float* mod, float* output, int step, int n)
        {
            ModuleCatalogue.ProcessSource(_type, _state, context, mod, output, step, n);
            if (_gate >= 1f && _open) return;
            float gate = _gate, toward = _open ? _gateStep : -_gateStep;
            for (int s = 0; s < n; s++)
            {
                gate = math.saturate(gate + toward);
                output[s] *= Smooth(gate);
            }
            _gate = gate;
            if (Closed) _running = false;
        }

        /// <summary>An insert, in place; <paramref name="right"/> is null on one channel.</summary>
        public void Insert(float* left, float* right, int step, int n)
        {
            if (!_running) return;
            float* wetLeft = stackalloc float[EngineLimits.ControlBlockFrames];
            float* wetRight = stackalloc float[EngineLimits.ControlBlockFrames];
            float* open = stackalloc float[EngineLimits.ControlBlockFrames];
            for (int s = 0; s < n; s++) wetLeft[s] = left[s];
            if (right != null) for (int s = 0; s < n; s++) wetRight[s] = right[s];
            if (_entering)
            {
                float entry = _entry;
                for (int s = 0; s < n; s++)
                {
                    entry = math.min(1f, entry + _gateStep);
                    open[s] = Smooth(entry);
                }
                for (int s = 0; s < n; s++) wetLeft[s] *= open[s];
                if (right != null) for (int s = 0; s < n; s++) wetRight[s] *= open[s];
                _entry = entry;
                _entering = entry < 1f;
            }
            ModuleCatalogue.ProcessInsert(_type, _state, context, wetLeft, step, n);
            if (right != null) ModuleCatalogue.ProcessInsert(_type, Right, context, wetRight, step, n);

            bool itself = ModuleCatalogue.MixesItself(_type);
            float mixFrom = itself ? 1f : _mixFrom, mixBy = itself ? 0f : _mixTo - _mixFrom;
            bool steady = _gate >= 1f && _open;
            if (steady && mixFrom == 1f && mixBy == 0f && _levelFrom == 1f && _levelTo == 1f)
            {
                for (int s = 0; s < n; s++) left[s] = wetLeft[s];
                if (right != null) for (int s = 0; s < n; s++) right[s] = wetRight[s];
                return;
            }
            if (steady) for (int s = 0; s < n; s++) open[s] = 1f;
            else
            {
                float gate = _gate, toward = _open ? _gateStep : -_gateStep;
                for (int s = 0; s < n; s++)
                {
                    gate = math.saturate(gate + toward);
                    open[s] = Smooth(gate);
                }
                _gate = gate;
            }
            Blend(left, wetLeft, open, mixFrom, mixBy, step, n);
            if (right != null) Blend(right, wetRight, open, mixFrom, mixBy, step, n);
            if (Closed) _running = false;
        }

        void Blend(float* x, float* wet, float* open, float mixFrom, float mixBy, int step, int n)
        {
            float levelFrom = _levelFrom, levelBy = _levelTo - _levelFrom;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float m = (mixFrom + mixBy * ramp) * open[s];
                x[s] = x[s] * (1f - m) + wet[s] * (m * (levelFrom + levelBy * ramp));
            }
        }
    }
}
