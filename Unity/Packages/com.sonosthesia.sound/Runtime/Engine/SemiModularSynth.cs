// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M10 and M11).

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The semi-modular instrument (phase 8 plan §5.5): eight notes in nine slots, each of three
    /// channels whose sources and inserts are chosen from <see cref="ModuleCatalogue"/>, then three
    /// slots shared by the notes, the master gain and the limiter. Lives in native memory, as
    /// <see cref="WavetableSynth"/>: <see cref="Create"/> and <see cref="Destroy"/> on the control
    /// side; <see cref="Enqueue"/> and <see cref="Render(float*,float*,int)"/> allocate nothing.
    /// </summary>
    /// <remarks>
    /// <para>Timing as the other instruments: events at their frame, global parameters at frames that
    /// are multiples of the control block, each note from its own start; the output does not depend
    /// on the host's block.</para>
    /// <para><b>A slot's module.</b> Setting a slot's type gives its cells and mix the defaults of the
    /// new module, so a patch sets the types first. Every note that sounds fades its slot out, swaps
    /// and fades in; so does another choice in a cell that a module does not take live.</para>
    /// <para><b>Envelopes</b> are read from a bank the caller owns (<see cref="SetShapeBank"/>) when an
    /// event names a cell of it, and copied: <see cref="ShapesTaken"/> counts them, and a cell can be
    /// written again once its event is counted.</para>
    /// </remarks>
    public unsafe struct SemiModularSynth : IRenderedEngine
    {
        const int Block = EngineLimits.ControlBlockFrames, SlotCount = EngineLimits.SlotCount;
        const int Slots = SemiModularParameters.Slots, VoiceSlots = SemiModularParameters.VoiceSlots, Outputs = SemiModularParameters.OutputSlots;
        const int Modulators = SemiModularParameters.Modulators, Envelopes = SemiModularParameters.Envelopes;
        const int MonoChunk = 256;

        float _sampleRate, _updateRate;
        long _frame, _lastGlobalUpdate;
        ParameterBlock _parameters;
        SemiModularShared* _shared;
        SemiModularVoice* _voices;
        NoteAllocator<SemiModularVoice> _notes;
        VoiceModule* _voiceSlots;
        byte* _states;
        float* _lines;
        EffectSlot* _outputs;
        fixed float _outputAmounts[Outputs * SemiModularParameters.PerOutput];
        SynthEvent* _queueStorage;
        EventQueue _queue;
        float* _mono;
        WavetableModulator _free0, _free1, _free2, _free3;
        fixed float _freeOctaves[Modulators];

        EnvelopeShape* _shapes;
        EnvelopeShape* _shapeBank;
        int _shapeBankCount;
        long _shapesTaken;
        fixed bool _shapeStale[Envelopes];
        fixed float _shapeMacros[SemiModularParameters.Macros];
        float _shapeBeat;

        PeakLimiter _limiter;
        /// <summary>The output limiter, after the master gain. The generator turns it on; offline renders choose.</summary>
        public bool limiterOn;
        float _masterFrom, _masterTo;
        long _resets, _voiceEventsUnmatched;
        VoiceEventSink* _sink;

        internal int tapSlot;
        internal float* tap;
        internal long tapLength;

        public float SampleRate => _sampleRate;
        public long Frame => _frame;
        public VoiceEventSink* VoiceEvents => _sink;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;
        public long Steals => _notes.steals;
        public long FirstStealFrame => _notes.firstSteal;
        public long VoiceEventsUnmatched => _voiceEventsUnmatched;
        public long VoiceEventsDropped => _sink->dropped;
        public int PendingVoiceEvents => _sink->count;
        public long LimitedFrames => _limiter.LimitedFrames;
        public float LowestLimiterGain => _limiter.LowestGain;
        public int HeldNotes => _notes.Held;
        /// <summary>The envelope events taken since the start.</summary>
        public long ShapesTaken => _shapesTaken;

        public int SortReadyVoiceEvents() => _sink->SortReady(_frame);
        public VoiceEvent ReadyVoiceEvent(int index) => _sink->items[index];
        public void ConsumeVoiceEvents(int count) => _sink->Consume(count);

        public int ActiveVoices
        {
            get
            {
                int n = 0;
                for (int v = 0; v < SlotCount; v++) if (_voices[v].IsActive) n++;
                return n;
            }
        }

        public SemiModularVoice Voice(int slot) => _voices[slot];

        public VoiceState VoiceStateAt(int slot)
        {
            VoiceState s = _voices[slot].State;
            if (s.voiceId < 0) return s;
            fixed (WavetableModulator* free = &_free0)
                for (int k = 0; k < Modulators; k++)
                {
                    float* p = ModulatorAt(k);
                    s.steps[k] = WavetableModulator.Trigger(p) == ModulatorTrigger.Free ? free[k].PlayingStep(p) : _voices[slot].PlayingStep(k);
                }
            return s;
        }

        public VoiceState TakeVoiceState(int slot)
        {
            VoiceState s = VoiceStateAt(slot);
            _voices[slot].TakePeak();
            return s;
        }

        public void ClearVoicePeaks()
        {
            for (int v = 0; v < SlotCount; v++) _voices[v].TakePeak();
        }

        public float Value(int parameter) => _shared->values[parameter];
        public float Target(int parameter) => _parameters.Target(parameter);
        /// <summary>The module a slot was last told to hold.</summary>
        public ModuleType Module(int slot) => _shared->Module(slot);
        /// <summary>Whether an output slot changes the sound at this moment.</summary>
        public bool IsOutputActive(int output) => _outputs[output].IsActive;

        // ------------------------------------------------------------------ memory

        /// <summary>The state and lines of every slot of one note.</summary>
        static void VoiceMemory(float sampleRate, out long state, out long lines)
        {
            state = lines = 0;
            for (int s = 0; s < VoiceSlots; s++)
            {
                SlotKind kind = SemiModularParameters.KindOf(s);
                state += VoiceModule.StateBytes(kind);
                lines += VoiceModule.LineFloats(kind, sampleRate);
            }
        }

        /// <summary>Allocates and initialises an instrument. Not real-time safe.</summary>
        public static SemiModularSynth* Create(float sampleRate, uint seed = 1)
        {
            // A slot takes its module on the audio thread, which cannot build this.
            _ = WavetableKernel.Table;
            SemiModularSynth* s = EngineMemory.Alloc<SemiModularSynth>(1);
            s->_sampleRate = sampleRate;
            s->_updateRate = sampleRate / Block;
            s->_lastGlobalUpdate = -1;
            s->tapSlot = -1;
            SemiModularShared* shared = s->_shared = EngineMemory.Alloc<SemiModularShared>(1);
            s->_parameters.Allocate(SemiModularParameters.Count, s->_updateRate);
            shared->values = s->_parameters.Values;
            shared->sources = EngineMemory.Alloc<float>(SemiModularParameters.SourceCount);
            shared->destinations = EngineMemory.Alloc<DestinationSpec>(SemiModularParameters.DestinationCount);
            shared->shapes = EngineMemory.Alloc<PlayedShape>(Envelopes);
            shared->sampleRate = sampleRate;
            shared->updateRate = s->_updateRate;
            shared->beatSeconds = 0.5f;
            for (int p = 0; p < SemiModularParameters.Count; p++)
            {
                int slot = SemiModularParameters.SlotOf(p);
                ModuleType first = slot == 0 ? SemiModularParameters.ModuleAt(SlotKind.Source, 1) : ModuleType.Off;
                bool cell = slot >= 0 && p % SemiModularParameters.PerSlot >= SemiModularParameters.Cell1;
                // A cell is smoothed or not as the module in its slot says, and that changes.
                s->_parameters.Define(p, SemiModularParameters.Spec(p, first), cell);
            }
            for (int slot = 0; slot < Slots; slot++)
            {
                shared->module[slot] = (int)(slot == 0 ? SemiModularParameters.ModuleAt(SlotKind.Source, 1) : ModuleType.Off);
                shared->level[slot] = 1f;
            }
            for (int d = 0; d < SemiModularParameters.DestinationCount; d++) s->Learn(d);

            s->_shapes = EngineMemory.Alloc<EnvelopeShape>(Envelopes);
            for (int k = 0; k < Envelopes; k++)
            {
                s->_shapes[k] = EnvelopeShape.Default();
                shared->shapes[k].endsAtZero = k < SemiModularParameters.Channels;
                s->_shapeStale[k] = true;
            }
            s->WorkShapes();

            s->_queueStorage = EngineMemory.Alloc<SynthEvent>(EventQueue.Capacity);
            s->_queue.Init(s->_queueStorage);
            s->_mono = EngineMemory.Alloc<float>(2 * MonoChunk);
            s->_limiter.Init(sampleRate);
            s->_sink = EngineMemory.Alloc<VoiceEventSink>(1);
            s->_sink->items = EngineMemory.Alloc<VoiceEvent>(VoiceEventSink.Capacity);

            VoiceMemory(sampleRate, out long state, out long lines);
            s->_states = (byte*)EngineMemory.Alloc<float4>(SlotCount * state / sizeof(float4));
            s->_lines = EngineMemory.Alloc<float>(SlotCount * lines);
            s->_voiceSlots = EngineMemory.Alloc<VoiceModule>(SlotCount * VoiceSlots);
            s->_voices = EngineMemory.Alloc<SemiModularVoice>(SlotCount);
            byte* nextState = s->_states;
            float* nextLines = s->_lines;
            for (int v = 0; v < SlotCount; v++)
            {
                VoiceModule* slots = s->_voiceSlots + v * VoiceSlots;
                for (int k = 0; k < VoiceSlots; k++)
                {
                    SlotKind kind = SemiModularParameters.KindOf(k);
                    slots[k].Init(kind, nextState, nextLines, sampleRate);
                    nextState += VoiceModule.StateBytes(kind);
                    nextLines += VoiceModule.LineFloats(kind, sampleRate);
                }
                s->_voices[v].Init(shared, slots, seed * EngineLimits.MaxVoices + (uint)v, s->_sink, v);
            }
            s->_notes.Init(s->_voices);
            s->_outputs = EngineMemory.Alloc<EffectSlot>(Outputs);
            for (int k = 0; k < Outputs; k++) s->_outputs[k].Allocate(sampleRate);
            WavetableModulator* free = &s->_free0;
            for (int k = 0; k < Modulators; k++)
            {
                free[k].Init(s->_updateRate);
                free[k].Restart(seed * 2654435769u + (uint)(2 * k + 1));
            }
            s->_masterFrom = s->_masterTo = EngineMath.DbToGain(shared->values[SemiModularParameters.MasterGainDb]);
            return s;
        }

        public static void Destroy(SemiModularSynth* s)
        {
            if (s == null) return;
            for (int k = 0; k < Outputs; k++) s->_outputs[k].Free();
            EngineMemory.Free(s->_outputs);
            EngineMemory.Free(s->_voices);
            EngineMemory.Free(s->_voiceSlots);
            EngineMemory.Free(s->_states);
            EngineMemory.Free(s->_lines);
            s->_parameters.Free();
            EngineMemory.Free(s->_shared->sources);
            EngineMemory.Free(s->_shared->destinations);
            EngineMemory.Free(s->_shared->shapes);
            EngineMemory.Free(s->_shared);
            EngineMemory.Free(s->_shapes);
            EngineMemory.Free(s->_queueStorage);
            EngineMemory.Free(s->_mono);
            EngineMemory.Free(s->_sink->items);
            EngineMemory.Free(s->_sink);
            EngineMemory.Free(s);
        }

        /// <summary>The native memory an instance owns.</summary>
        public static long BytesFor(float sampleRate)
        {
            VoiceMemory(sampleRate, out long state, out long lines);
            return sizeof(SemiModularSynth) + sizeof(SemiModularShared) + ParameterBlock.BytesFor(SemiModularParameters.Count)
                + (long)SemiModularParameters.DestinationCount * sizeof(DestinationSpec) + (long)SemiModularParameters.SourceCount * sizeof(float)
                + (long)Envelopes * (sizeof(PlayedShape) + sizeof(EnvelopeShape))
                + SlotCount * (state + lines * sizeof(float) + sizeof(SemiModularVoice) + (long)VoiceSlots * sizeof(VoiceModule))
                + Outputs * EffectSlot.BytesFor(sampleRate)
                + (long)EventQueue.Capacity * sizeof(SynthEvent) + 2L * MonoChunk * sizeof(float)
                + sizeof(VoiceEventSink) + (long)VoiceEventSink.Capacity * sizeof(VoiceEvent);
        }

        // ------------------------------------------------------------------ what the caller owns

        /// <summary>The tables the sources and the table shaper read; null for none. The caller keeps them alive.</summary>
        public void SetBank(WavetableDescriptor* tables, int count)
        {
            _shared->tables = tables;
            _shared->tableCount = tables != null ? count : 0;
            for (int k = 0; k < Outputs; k++) _outputs[k].SetTables(_shared->tables, _shared->tableCount);
        }

        /// <summary>The samples the sources read; null for none. The caller keeps them alive.</summary>
        public void SetSamples(SampleDescriptor* samples, int count)
        {
            _shared->samples = samples;
            _shared->sampleCount = samples != null ? count : 0;
        }

        /// <summary>Where the shapes are that envelope events name.</summary>
        public void SetShapeBank(EnvelopeShape* bank, int count)
        {
            _shapeBank = bank;
            _shapeBankCount = bank != null ? count : 0;
        }

        /// <summary>Gives envelope <paramref name="envelope"/> (from 0) a shape at once. Control side, before rendering starts.</summary>
        public void InitialiseShape(int envelope, in EnvelopeShape shape)
        {
            if ((uint)envelope >= Envelopes) return;
            _shapes[envelope] = shape;
            _shapes[envelope].Clamp();
            _shapeStale[envelope] = true;
            WorkShapes();
        }

        // ------------------------------------------------------------------ parameters

        /// <summary>Sets a parameter's value and target at once, without smoothing. Control side, before rendering starts; a slot's type before its cells.</summary>
        public void Initialise(int parameter, float value)
        {
            Set(parameter, value, 0, true);
            if (parameter == SemiModularParameters.MasterGainDb) _masterFrom = _masterTo = EngineMath.DbToGain(_shared->values[parameter]);
            if (parameter == SemiModularParameters.Tempo) _shared->beatSeconds = 60f / _shared->values[parameter];
            WorkShapes();
        }

        /// <summary>The way destination <paramref name="d"/> moves with the module its slot holds.</summary>
        void Learn(int d)
        {
            bool cell = SemiModularParameters.CellOf(d, out int slot, out _);
            _shared->destinations[d] = SemiModularParameters.Destination(d, cell ? _shared->Module(slot) : ModuleType.Off);
        }

        void SetModule(int slot, int index)
        {
            SlotKind kind = SemiModularParameters.KindOf(slot);
            ModuleType module = SemiModularParameters.ModuleAt(kind, index);
            if (module == _shared->Module(slot)) return;
            _shared->module[slot] = (int)module;
            _shared->version[slot]++;
            for (int k = 0; k < ModuleContext.CellCount; k++)
                _parameters.Redefine(SemiModularParameters.Cell(slot, k), ModuleCatalogue.Cell(module, k));
            if (kind != SlotKind.Source)
            {
                int mix = SemiModularParameters.Of(slot, SemiModularParameters.Mix);
                _parameters.Redefine(mix, SemiModularParameters.Spec(mix, module));
            }
            int first = SemiModularParameters.DestinationOf(slot, 0);
            for (int d = first; d < first + (kind == SlotKind.Output ? SemiModularParameters.PerOutput : SemiModularParameters.MovableCells(kind)); d++) Learn(d);
            if (kind == SlotKind.Output) _outputs[slot - SemiModularParameters.FirstOutputSlot].SetType(module);
        }

        void Set(int p, float value, int updates, bool atOnce)
        {
            if ((uint)p >= SemiModularParameters.Count || !math.isfinite(value)) return;
            int slot = SemiModularParameters.SlotOf(p), k = slot >= 0 ? p % SemiModularParameters.PerSlot : -1;
            ModuleType module = slot >= 0 ? _shared->Module(slot) : ModuleType.Off;
            ParamSpec spec = SemiModularParameters.Spec(p, module);
            value = spec.Clamp(value);
            float before = _shared->values[p];
            if (atOnce) _parameters.Initialise(p, value);
            else _parameters.Set(p, spec, value, updates);
            if (slot < 0) return;
            if (k == SemiModularParameters.Type)
            {
                SetModule(slot, (int)math.round(value));
                return;
            }
            SlotKind kind = SemiModularParameters.KindOf(slot);
            if (kind == SlotKind.Output)
            {
                ref EffectSlot o = ref _outputs[slot - SemiModularParameters.FirstOutputSlot];
                if (k == SemiModularParameters.On) o.SetOn(value >= 0.5f);
                else if (k == SemiModularParameters.Mix) o.SetMix(value, updates);
                else if (k == SemiModularParameters.LevelDb) o.SetLevel(EngineMath.DbToGain(value), updates);
                else o.SetCell(k - SemiModularParameters.Cell1, value, updates);
                return;
            }
            if (value == before) return;
            // A choice cannot be ramped: every note fades the slot for it, unless its module takes it by itself.
            bool choice = k >= SemiModularParameters.Cell1
                ? spec.smoothingSeconds <= 0f && !ModuleCatalogue.TakesChoiceLive(module, k - SemiModularParameters.Cell1)
                : kind == SlotKind.Source && k == SemiModularParameters.CrossFrom;
            if (choice) _shared->version[slot]++;
        }

        // ------------------------------------------------------------------ events

        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        WavetableVoiceMode Mode => (WavetableVoiceMode)(int)_shared->values[SemiModularParameters.VoiceMode];

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn: _notes.NoteOn(Mode, _frame, e.voiceId, e.value0, e.value1); break;
                case SynthEventKind.NoteOff: _notes.NoteOff(Mode, _frame, e.voiceId); break;
                case SynthEventKind.AllNotesOff: _notes.AllNotesOff(_frame); break;
                case SynthEventKind.SetParameter: Set(e.parameter, e.value0, 0, false); break;
                case SynthEventKind.RampParameter: Set(e.parameter, e.value0, EngineMath.RampUpdates(e.value1), false); break;
                case SynthEventKind.VoiceParameter:
                case SynthEventKind.VoiceValue:
                {
                    bool matched = false;
                    int updates = EngineMath.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++)
                        matched |= e.kind == SynthEventKind.VoiceValue
                            ? _voices[v].SetValue(e.voiceId, e.parameter, e.value0, updates)
                            : _voices[v].SetOffset(e.voiceId, e.parameter, e.value0, updates);
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
                case SynthEventKind.NoteExpression:
                    for (int v = 0; v < SlotCount; v++) _voices[v].SetExpression(e.voiceId, e.parameter, e.value0);
                    break;
                case SynthEventKind.EnvelopeShape:
                {
                    int cell = (int)e.value0;
                    _shapesTaken++;
                    if ((uint)e.parameter >= Envelopes || (uint)cell >= (uint)_shapeBankCount) break;
                    _shapes[e.parameter] = _shapeBank[cell];
                    _shapes[e.parameter].Clamp();
                    _shapeStale[e.parameter] = true;
                    WorkShapes();
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ the control update

        float* ModulatorAt(int k) => _shared->values + SemiModularParameters.Modulator(k);

        /// <summary>Works out again the envelopes whose shape, tempo or macros have moved.</summary>
        void WorkShapes()
        {
            float* macros = _shared->values + SemiModularParameters.Macro1;
            bool moved = _shapeBeat != _shared->beatSeconds;
            _shapeBeat = _shared->beatSeconds;
            bool macrosMoved = false;
            for (int m = 0; m < SemiModularParameters.Macros; m++)
            {
                macrosMoved |= _shapeMacros[m] != macros[m];
                _shapeMacros[m] = macros[m];
            }
            for (int k = 0; k < Envelopes; k++)
            {
                if (!_shapeStale[k] && !moved && !(macrosMoved && _shapes[k].FollowsMacros)) continue;
                _shared->shapes[k].Work(_shapes[k], _shared->beatSeconds, macros);
                _shapeStale[k] = false;
            }
        }

        bool IsShared(int source)
        {
            if (SemiModularParameters.IsShared(source)) return true;
            int k = source - (int)SemiModularSource.Modulator1;
            return k >= 0 && k < Modulators && WavetableModulator.Trigger(ModulatorAt(k)) == ModulatorTrigger.Free;
        }

        /// <summary>
        /// The sources every note shares, and the routes from them to what the notes share: the free
        /// modulators' rates, in force at the next update, and the output slots.
        /// </summary>
        void GlobalSources()
        {
            float* values = _shared->values;
            float* sources = _shared->sources;
            sources[(int)SemiModularSource.ModWheel] = values[SemiModularParameters.ModWheel];
            for (int m = 0; m < SemiModularParameters.Macros; m++) sources[(int)SemiModularSource.Macro1 + m] = values[SemiModularParameters.Macro1 + m];
            fixed (WavetableModulator* free = &_free0)
                for (int k = 0; k < Modulators; k++)
                {
                    float* p = ModulatorAt(k);
                    float v = free[k].Next(p, values[SemiModularParameters.Tempo], _freeOctaves[k]);
                    sources[(int)SemiModularSource.Modulator1 + k] = WavetableModulator.Trigger(p) == ModulatorTrigger.Free ? v : 0f;
                }
            for (int k = 0; k < Modulators; k++) _freeOctaves[k] = 0f;
            for (int k = 0; k < Outputs * SemiModularParameters.PerOutput; k++) _outputAmounts[k] = 0f;
            const int rates = (int)SemiModularDestination.Modulator1Rate;
            for (int r = 0; r < SemiModularParameters.Routes; r++)
            {
                float* route = values + SemiModularParameters.Route(r);
                int from = (int)route[0], scale = (int)route[1], to = (int)route[2];
                if (route[3] == 0f || !IsShared(from) || (scale > 0 && !IsShared(scale))) continue;
                bool rate = to >= rates && to < rates + Modulators, output = to >= SemiModularParameters.VoiceDestinations;
                if (!rate && !output) continue;
                float v = route[3] * sources[from] * (scale > 0 ? SemiModularParameters.AsScale(scale, sources[scale]) : 1f) * _shared->destinations[to].unit;
                if (rate) _freeOctaves[to - rates] += v;
                else _outputAmounts[to - SemiModularParameters.VoiceDestinations] += v;
            }
        }

        void GlobalUpdate()
        {
            _parameters.Advance();
            float* values = _shared->values;
            _shared->beatSeconds = 60f / values[SemiModularParameters.Tempo];
            WorkShapes();
            GlobalSources();
            for (int s = SemiModularParameters.FirstInsert; s < VoiceSlots; s++)
            {
                float db = _shared->Value(s, SemiModularParameters.LevelDb);
                _shared->level[s] = db == 0f ? 1f : EngineMath.DbToGain(db);
            }
            fixed (float* amounts = _outputAmounts)
                for (int k = 0; k < Outputs; k++) _outputs[k].Update(_shared->beatSeconds, amounts + k * SemiModularParameters.PerOutput);
            _masterFrom = _masterTo;
            _masterTo = EngineMath.DbToGain(values[SemiModularParameters.MasterGainDb]);
        }

        // ------------------------------------------------------------------ the sound

        /// <summary>For tests of a host's safety stage: the output is not finite until <see cref="Reset"/>.</summary>
        public void PoisonForTest() => _limiter.PoisonForTest();

        /// <summary>Silences everything at once (the host's safety stage). Parameters, envelopes, queue and clock are kept.</summary>
        public void Reset()
        {
            for (int v = 0; v < SlotCount; v++)
            {
                int id = _voices[v].SlotNoteId;
                if (id >= 0) _voices[v].Emit(VoiceEventKind.Ended, _frame, id);
                _voices[v].Reset();
            }
            _notes.Forget();
            for (int k = 0; k < Outputs; k++) _outputs[k].Clear();
            _limiter.Reset();
            _resets++;
        }

        /// <summary>Renders the mid signal, (left + right) / 2.</summary>
        public void Render(float* output, int frames)
        {
            for (int done = 0; done < frames;)
            {
                int n = math.min(MonoChunk, frames - done);
                Render(_mono, _mono + MonoChunk, n);
                for (int i = 0; i < n; i++) output[done + i] = 0.5f * (_mono[i] + _mono[MonoChunk + i]);
                done += n;
            }
        }

        /// <summary>Renders both channels, overwriting <paramref name="left"/> and <paramref name="right"/>.</summary>
        public void Render(float* left, float* right, int frames)
        {
            int done = 0;
            while (done < frames)
            {
                while (_queue.TryPopDue(_frame, out SynthEvent e)) Apply(e);
                int step = (int)(_frame & (Block - 1));
                if (step == 0 && _lastGlobalUpdate != _frame)
                {
                    GlobalUpdate();
                    _lastGlobalUpdate = _frame;
                }
                int n = math.min(frames - done, Block - step);
                long next = _queue.NextTime;
                if (next > _frame && next - _frame < n) n = (int)(next - _frame);

                float* l = left + done;
                float* r = right + done;
                for (int i = 0; i < n; i++) l[i] = r[i] = 0f;
                for (int v = 0; v < SlotCount; v++)
                {
                    if (!_voices[v].IsActive) continue;
                    float* t = v == tapSlot && tap != null && _frame + n <= tapLength ? tap + _frame : null;
                    _voices[v].Render(l, r, t, n, _frame);
                }
                for (int k = 0; k < Outputs; k++) _outputs[k].Process(l, r, step, n);
                float from = _masterFrom, by = _masterTo - _masterFrom;
                for (int i = 0; i < n; i++)
                {
                    float gain = from + by * ((step + i + 1) * ModuleContext.InvBlock);
                    l[i] *= gain;
                    r[i] *= gain;
                }
                if (limiterOn) _limiter.Process(l, r, n);
                _frame += n;
                done += n;
            }
        }
    }

    /// <summary>The instrument's events, as <see cref="WavetableEvents"/>. A parameter is an index of <see cref="SemiModularParameters"/>.</summary>
    public static class SemiModularEvents
    {
        public static SynthEvent Set(long time, int parameter, float value) =>
            new SynthEvent { time = time, kind = SynthEventKind.SetParameter, parameter = parameter, value0 = value };

        public static SynthEvent Ramp(long time, int parameter, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.RampParameter, parameter = parameter, value0 = value, value1 = rampFrames };

        /// <summary>One note's offset on a destination ramps to <paramref name="value"/>.</summary>
        public static SynthEvent Voice(long time, int voiceId, SemiModularDestination destination, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = voiceId, parameter = (int)destination, value0 = value, value1 = rampFrames };

        /// <summary>Envelope <paramref name="envelope"/> (from 0) takes the shape in a cell of the bank.</summary>
        public static SynthEvent Shape(long time, int envelope, int cell) =>
            new SynthEvent { time = time, kind = SynthEventKind.EnvelopeShape, parameter = envelope, value0 = cell };
    }

    /// <summary>Burst-compiled entry points, so offline renders run the same code as the audio thread.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class SemiModularSynthBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(SemiModularSynth* synth, float* output, int frames) => synth->Render(output, frames);

        [BurstCompile(CompileSynchronously = true)]
        public static void RenderStereo(SemiModularSynth* synth, float* left, float* right, int frames) => synth->Render(left, right, frames);
    }
}
