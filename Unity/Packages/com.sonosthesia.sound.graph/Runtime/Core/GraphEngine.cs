// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M3 and M4). The loop, the queue and the
// notes' slots are those of the fixed instruments (WavetableSynth, SemiModularSynth).

using System;
using System.Threading;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// Runs a <see cref="SoundProgram"/>: eight notes in nine slots, then what they share, the master
    /// gain and the limiter; or, with no notes, a drone or an effect. Lives in native memory, made
    /// for one program and never changed: another program is another engine (<see cref="GraphPlayer"/>).
    /// <see cref="Enqueue"/> and <see cref="Render"/> allocate nothing.
    /// </summary>
    /// <remarks>
    /// Timing as the other instruments: events at their frame, shared values at frames that are
    /// multiples of the control block, each note from its own start; the output does not depend on
    /// the host's block.
    /// </remarks>
    public unsafe struct GraphEngine : IRenderedEngine
    {
        const int Block = EngineLimits.ControlBlockFrames, SlotCount = EngineLimits.SlotCount;

        long _frame, _lastUpdate;
        ParameterBlock _cells;
        ParamSpec* _specs;
        int _cellCount;
        GraphShared* _shared;
        GraphVoice* _voices;
        NoteAllocator<GraphVoice> _notes;
        WavetableVoiceMode _mode;
        SoundGraphKind _kind;

        // The shared side's operations.
        GraphRun _run;
        NativeOp* _ops;
        int _opCount, _soundCount, _updateCount;
        int* _updates;
        bool _fresh;

        float* _values, _voiceValues, _voiceBuffers, _lines, _voiceLines, _numbers, _mono;
        byte* _states, _voiceStates;
        int* _args;
        int _sharedBuffers;
        EnvelopeShape* _shapes;
        int _shapeCount;
        EnvelopeShape* _shapeBank;
        int _shapeBankCount;
        long _shapesTaken;
        float _shapeBeat;

        SynthEvent* _queueStorage;
        EventQueue _queue;
        VoiceEventSink* _sink;
        float* _levels;
        PeakLimiter _limiter;
        /// <summary>The output limiter, after the master gain. The host turns it on; offline renders choose.</summary>
        public bool limiterOn;
        float _masterFrom, _masterTo;
        long _resets, _voiceEventsUnmatched;

        public float SampleRate => _run.sampleRate;
        public long Frame => _frame;
        public SoundGraphKind Kind => _kind;
        public VoiceEventSink* VoiceEvents => _sink;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;
        public long Steals => _notes.steals;
        public long FirstStealFrame => _notes.firstSteal;
        public long VoiceEventsUnmatched => _voiceEventsUnmatched;
        public long VoiceEventsDropped => _sink->Dropped;
        public int PendingVoiceEvents => _sink->Count;
        public long LimitedFrames => _limiter.LimitedFrames;
        public float LowestLimiterGain => _limiter.LowestGain;
        public long ShapesTaken => Volatile.Read(ref _shapesTaken);
        public int CellCount => _cellCount;

        public int SortReadyVoiceEvents() => _sink->SortReady(_frame);
        public VoiceEvent ReadyVoiceEvent(int index) => (*_sink)[index];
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

        internal ref GraphVoice Voice(int slot) => ref _voices[slot];
        public VoiceState VoiceStateAt(int slot) => _voices[slot].State;

        public VoiceState TakeVoiceState(int slot)
        {
            VoiceState s = _voices[slot].State;
            _voices[slot].TakePeak();
            return s;
        }

        public void ClearVoicePeaks()
        {
            for (int v = 0; v < SlotCount; v++) _voices[v].TakePeak();
        }

        /// <summary>The value of a cell now, and what it moves to.</summary>
        public float Value(int cell) => _values[cell];
        public float Target(int cell) => _cells.Target(cell);
        // ------------------------------------------------------------------ for a window that shows them

        /// <summary>Whether how loud each operation is gets noted. Main thread, while the engine may render.</summary>
        internal void Watch(bool on)
        {
            _run.levels = on ? _levels + 2 * _shared->opCount : null;
            for (int v = 0; v < SlotCount; v++) _voices[v].SetLevels(on ? _levels : null);
        }

        /// <summary>The slot of the note that began last; -1 for none.</summary>
        internal int NewestVoice()
        {
            int newest = -1;
            for (int v = 0; v < SlotCount; v++)
                if (_voices[v].IsActive && !_voices[v].IsFading && (newest < 0 || _voices[v].Age > _voices[newest].Age)) newest = v;
            return newest;
        }

        /// <summary>
        /// A value or a level as it is now, a note's from the slot given; a level is the loudest sample
        /// since it was last read. False for a note's value without a note. Any thread: a number may be
        /// of one update and the next of another.
        /// </summary>
        internal bool TryRead(GraphReading r, int voice, out float value)
        {
            value = 0f;
            switch (r.kind)
            {
                case GraphReadingKind.Shared: value = _values[r.at]; return true;
                case GraphReadingKind.Note:
                    if (voice >= 0) value = _voices[voice].Value(r.at);
                    return voice >= 0;
                case GraphReadingKind.NoteLevel:
                case GraphReadingKind.SharedLevel:
                {
                    float* level = _levels + r.at + (r.kind == GraphReadingKind.SharedLevel ? 2 * _shared->opCount : 0);
                    value = *level;
                    *level = 0f;
                    return true;
                }
                default: return false;
            }
        }

        /// <summary>A value the shared side works out.</summary>
        internal float SharedOutput(int control) => _values[_cellCount + control];

        // ------------------------------------------------------------------ memory

        static NativeOp* Copy(SoundOp[] ops, float sampleRate, out long states, out long lines)
        {
            var native = EngineMemory.Alloc<NativeOp>(math.max(1, ops.Length));
            states = lines = 0;
            for (int k = 0; k < ops.Length; k++)
            {
                GraphMemory.Of(ops[k], sampleRate, out long state, out long line);
                native[k] = new NativeOp { op = ops[k], state = states, lines = lines, lineCount = line };
                states += state;
                lines += line;
            }
            return native;
        }

        static T* Copy<T>(T[] items) where T : unmanaged
        {
            var native = EngineMemory.Alloc<T>(math.max(1, items.Length));
            for (int k = 0; k < items.Length; k++) native[k] = items[k];
            return native;
        }

        /// <summary>The memory around the operations' states and lines.</summary>
        public static long FixedBytes(SoundProgram p) =>
            sizeof(GraphEngine) + sizeof(GraphShared) + SlotCount * (long)sizeof(GraphVoice) + ParameterBlock.BytesFor(p.cells.Length)
            + (p.sharedControls + SlotCount * (long)p.voiceControls + (long)Block * (p.voiceBuffers + p.sharedBuffers)) * sizeof(float)
            + (p.voiceOps.Length + p.sharedOps.Length) * (long)(sizeof(NativeOp) + 2 * sizeof(float)) + p.envelopes.Length * (long)(sizeof(EnvelopeShape) + sizeof(PlayedShape))
            + EventQueue.Capacity * (long)sizeof(SynthEvent) + VoiceEventSink.Capacity * (long)sizeof(VoiceEvent);

        /// <summary>Makes the engine of a program. Not real-time safe. Throws for a program of another version.</summary>
        public static GraphEngine* Create(SoundProgram program, float sampleRate, uint seed = 1)
        {
            if (program == null) throw new ArgumentNullException(nameof(program));
            if (program.version != SoundProgram.CurrentVersion)
                throw new InvalidOperationException("The sound graph \"" + program.name + "\" was compiled as version " + program.version + ", and this is version " + SoundProgram.CurrentVersion + ". Import it again.");
            // A module takes its kernel on the audio thread, which cannot build it.
            _ = WavetableKernel.Table;
            var e = EngineMemory.Alloc<GraphEngine>(1);
            e->_lastUpdate = -1;
            e->_fresh = true;
            e->_kind = program.kind;
            e->_mode = (WavetableVoiceMode)program.voiceMode;
            float updateRate = sampleRate / Block;

            e->_cellCount = program.cells.Length;
            e->_specs = EngineMemory.Alloc<ParamSpec>(e->_cellCount);
            e->_cells.Allocate(e->_cellCount, updateRate);
            e->_values = EngineMemory.Alloc<float>(e->_cellCount + program.sharedControls);
            for (int c = 0; c < e->_cellCount; c++)
            {
                e->_specs[c] = program.cells[c].Spec;
                e->_cells.Define(c, e->_specs[c]);
                e->_values[c] = e->_cells.Values[c];
            }

            e->_args = Copy(program.args);
            e->_numbers = Copy(program.numbers);
            e->_shapeCount = program.envelopes.Length;
            e->_shapes = EngineMemory.Alloc<EnvelopeShape>(math.max(1, e->_shapeCount));
            GraphShared* shared = e->_shared = EngineMemory.Alloc<GraphShared>(1);
            var played = EngineMemory.Alloc<PlayedShape>(math.max(1, e->_shapeCount));
            for (int k = 0; k < e->_shapeCount; k++)
            {
                if (!EnvelopeText.TryParse(program.envelopes[k].text, out e->_shapes[k], out string problem)) throw new InvalidOperationException("An envelope of the program cannot be read: " + problem);
            }
            // One that a note's loudness follows ends in silence, whatever its last point says.
            foreach (SoundOp op in program.voiceOps) if (op.code == GraphOp.Envelope && op.ends) played[op.data].endsAtZero = true;

            var run = new GraphRun
            {
                sampleRate = sampleRate, updateRate = updateRate, tempo = e->_values[GraphLayout.Tempo], beatSeconds = 60f / e->_values[GraphLayout.Tempo],
                shared = e->_values, args = e->_args, numbers = e->_numbers, shapes = played, peakFactor = 1f, levelFrom = 1f, levelTo = 1f,
            };

            e->_sharedBuffers = program.sharedBuffers;
            float* sharedBuffers = EngineMemory.Alloc<float>(Block * (long)math.max(1, program.sharedBuffers));
            e->_voiceBuffers = EngineMemory.Alloc<float>(Block * (long)math.max(1, program.voiceBuffers));

            shared->run = run;
            shared->run.buffers = e->_voiceBuffers;
            shared->run.mixes = sharedBuffers;
            shared->ops = Copy(program.voiceOps, sampleRate, out long voiceStates, out long voiceLines);
            shared->opCount = program.voiceOps.Length;
            shared->soundCount = program.voiceSounds;
            shared->updates = Copy(program.voiceUpdates);
            shared->updateCount = program.voiceUpdates.Length;
            shared->glide = program.glide;
            shared->tailSeconds = program.tailSeconds;
            shared->gated = program.gated;
            shared->rings = program.rings;
            shared->endings = EngineMemory.Alloc<int>(math.max(1, program.voiceOps.Length));
            for (int k = 0; k < program.voiceOps.Length; k++) if (program.voiceOps[k].ends) shared->endings[shared->endingCount++] = k;
            e->LearnDestinations(program);

            e->_queueStorage = EngineMemory.Alloc<SynthEvent>(EventQueue.Capacity);
            e->_queue.Init(e->_queueStorage);
            e->_sink = VoiceEventSink.Create();
            e->_limiter.Init(sampleRate);
            e->_mono = EngineMemory.Alloc<float>(2 * Block);

            // A drone has no notes and needs no memory for them.
            int notes = program.kind == SoundGraphKind.Instrument ? SlotCount : 0;
            int valuesPerNote = math.max(program.voiceControls, GraphLayout.NoteValues);
            e->_voices = EngineMemory.Alloc<GraphVoice>(SlotCount);
            e->_voiceStates = (byte*)EngineMemory.Alloc<float4>(math.max(1, notes * voiceStates / sizeof(float4)));
            e->_voiceLines = EngineMemory.Alloc<float>(math.max(1, notes * voiceLines));
            e->_voiceValues = EngineMemory.Alloc<float>(SlotCount * valuesPerNote);
            for (int v = 0; v < SlotCount; v++)
                e->_voices[v].Init(shared, e->_voiceStates + (notes > 0 ? v * voiceStates : 0), e->_voiceLines + (notes > 0 ? v * voiceLines : 0),
                    e->_voiceValues + v * valuesPerNote, seed * EngineLimits.MaxVoices + (uint)v, e->_sink, v);
            e->_notes.Init(e->_voices);

            e->_ops = Copy(program.sharedOps, sampleRate, out long states, out long lines);
            e->_opCount = program.sharedOps.Length;
            e->_soundCount = program.sharedSounds;
            e->_updates = Copy(program.sharedUpdates);
            e->_updateCount = program.sharedUpdates.Length;
            e->_states = (byte*)EngineMemory.Alloc<float4>(math.max(1, states / sizeof(float4)));
            e->_lines = EngineMemory.Alloc<float>(math.max(1, lines));
            e->_levels = EngineMemory.Alloc<float>(2 * math.max(1, program.voiceOps.Length + program.sharedOps.Length));
            e->_run = run;
            e->_run.outputs = e->_values + e->_cellCount;
            e->_run.buffers = sharedBuffers;
            e->_run.states = e->_states;
            e->_run.lines = e->_lines;
            for (int k = 0; k < e->_opCount; k++) GraphOps.Create(ref e->_run, e->_ops[k], seed * 2654435769u + (uint)(2 * k + 1));
            e->StartShared(seed);
            e->WorkShapes(true);
            e->_masterFrom = e->_masterTo = EngineMath.DbToGain(e->_values[GraphLayout.MasterGainDb]);
            return e;
        }

        void StartShared(uint seed)
        {
            for (int k = 0; k < _opCount; k++) GraphOps.Start(ref _run, _ops[k], seed * 2654435769u + (uint)(2 * k + 1));
            _fresh = true;
        }

        void LearnDestinations(SoundProgram program)
        {
            int count = _shared->destinationCount = program.Destinations;
            DestinationSpec* d = _shared->destinations = EngineMemory.Alloc<DestinationSpec>(AbsoluteValues.Capacity);
            for (int k = 0; k < GraphLayout.ReservedDestinations; k++) d[k] = ReservedDestination(k);
            foreach (SoundParameter p in program.parameters)
            {
                if (!p.PerNote || p.destination >= count) continue;
                d[p.destination] = DestinationOf(p);
            }
        }

        /// <summary>The destinations every program has: the pitch, the level and the stage factors.</summary>
        public static DestinationSpec ReservedDestination(int destination)
        {
            switch (destination)
            {
                case 0: return new DestinationSpec { parameter = -1 };
                case GraphLayout.PitchDestination: return new DestinationSpec { parameter = -1, min = 0f, max = WavetableModulation.MaxAbsolutePitch, unit = 24f, limit = 96f };
                case GraphLayout.LevelDestination: return new DestinationSpec { parameter = -1, min = 0f, max = 2f, unit = 1f, limit = 2f };
            }
            float limit = StageFactors.OffsetLimit((StageFactor)(destination - GraphLayout.FirstFactor));
            return new DestinationSpec { parameter = -1, min = -limit, max = limit, unit = limit, limit = limit };
        }

        /// <summary>How a parameter moves for one note: by octaves when its taper is exponential, else in its own unit.</summary>
        public static DestinationSpec DestinationOf(in SoundParameter p)
        {
            bool octaves = p.taper == ParamTaper.Exponential;
            return new DestinationSpec { parameter = p.cell, min = p.min, max = p.max, octaves = octaves, unit = octaves ? ModuleCatalogue.OctavesOfARoute : p.max - p.min, limit = octaves ? 10f : p.max - p.min };
        }

        public static void Destroy(GraphEngine* e)
        {
            if (e == null) return;
            EngineMemory.Free(e->_shared->run.shapes);
            EngineMemory.Free(e->_shared->ops);
            EngineMemory.Free(e->_shared->updates);
            EngineMemory.Free(e->_shared->endings);
            EngineMemory.Free(e->_shared->destinations);
            EngineMemory.Free(e->_shared);
            EngineMemory.Free(e->_run.buffers);
            EngineMemory.Free(e->_voiceBuffers);
            EngineMemory.Free(e->_voices);
            EngineMemory.Free(e->_voiceStates);
            EngineMemory.Free(e->_voiceLines);
            EngineMemory.Free(e->_voiceValues);
            EngineMemory.Free(e->_ops);
            EngineMemory.Free(e->_updates);
            EngineMemory.Free(e->_states);
            EngineMemory.Free(e->_lines);
            EngineMemory.Free(e->_args);
            EngineMemory.Free(e->_numbers);
            EngineMemory.Free(e->_shapes);
            EngineMemory.Free(e->_values);
            EngineMemory.Free(e->_specs);
            e->_cells.Free();
            EngineMemory.Free(e->_queueStorage);
            VoiceEventSink.Destroy(e->_sink);
            EngineMemory.Free(e->_mono);
            EngineMemory.Free(e->_levels);
            EngineMemory.Free(e);
        }

        // ------------------------------------------------------------------ what the caller owns

        /// <summary>The tables the program names, in its order; null for none. The caller keeps them alive.</summary>
        public void SetBank(WavetableDescriptor* tables, int count)
        {
            _run.tables = _shared->run.tables = tables;
            _run.tableCount = _shared->run.tableCount = tables != null ? count : 0;
            for (int v = 0; v < SlotCount; v++) _voices[v].SetBank(_shared->run);
        }

        /// <summary>The samples the program names, in its order; null for none. The caller keeps them alive.</summary>
        public void SetSamples(SampleDescriptor* samples, int count)
        {
            _run.samples = _shared->run.samples = samples;
            _run.sampleCount = _shared->run.sampleCount = samples != null ? count : 0;
            for (int v = 0; v < SlotCount; v++) _voices[v].SetBank(_shared->run);
        }

        /// <summary>Where the shapes are that envelope events name.</summary>
        public void SetShapeBank(EnvelopeShape* bank, int count)
        {
            _shapeBank = bank;
            _shapeBankCount = bank != null ? count : 0;
        }

        /// <summary>Gives an envelope a shape at once. Control side, before rendering starts.</summary>
        public void InitialiseShape(int envelope, in EnvelopeShape shape)
        {
            if ((uint)envelope >= (uint)_shapeCount) return;
            _shapes[envelope] = shape;
            _shapes[envelope].Clamp();
            WorkShapes(true);
        }

        /// <summary>Sets a cell's value and target at once, without smoothing. Control side, before rendering starts.</summary>
        public void Initialise(int cell, float value)
        {
            if ((uint)cell >= (uint)_cellCount || !math.isfinite(value)) return;
            _cells.Initialise(cell, _specs[cell].Clamp(value));
            _values[cell] = _cells.Values[cell];
            if (cell == GraphLayout.MasterGainDb) _masterFrom = _masterTo = EngineMath.DbToGain(_values[cell]);
        }

        // ------------------------------------------------------------------ events

        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        void Set(int cell, float value, int updates)
        {
            if ((uint)cell >= (uint)_cellCount || !math.isfinite(value)) return;
            _cells.Set(cell, _specs[cell], _specs[cell].Clamp(value), updates);
            _values[cell] = _cells.Values[cell];
        }

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn:
                    if (_kind == SoundGraphKind.Instrument) _notes.NoteOn(_mode, _frame, e.voiceId, e.value0, e.value1);
                    break;
                case SynthEventKind.NoteOff: _notes.NoteOff(_mode, _frame, e.voiceId); break;
                case SynthEventKind.AllNotesOff: _notes.AllNotesOff(_frame); break;
                case SynthEventKind.SetParameter: Set(e.parameter, e.value0, 0); break;
                case SynthEventKind.RampParameter: Set(e.parameter, e.value0, EngineMath.RampUpdates(e.value1)); break;
                case SynthEventKind.VoiceParameter:
                case SynthEventKind.VoiceValue:
                {
                    bool matched = false;
                    int updates = EngineMath.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++)
                        matched |= e.kind == SynthEventKind.VoiceValue ? _voices[v].SetValue(e.voiceId, e.parameter, e.value0, updates) : _voices[v].SetOffset(e.voiceId, e.parameter, e.value0, updates);
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
                case SynthEventKind.NoteExpression:
                    for (int v = 0; v < SlotCount; v++) _voices[v].SetExpression(e.voiceId, e.parameter, e.value0);
                    break;
                case SynthEventKind.EnvelopeShape:
                {
                    int bank = (int)e.value0;
                    if ((uint)e.parameter < (uint)_shapeCount && (uint)bank < (uint)_shapeBankCount)
                    {
                        _shapes[e.parameter] = _shapeBank[bank];
                        _shapes[e.parameter].Clamp();
                        WorkShapes(true);
                    }
                    // Its place in the bank may be written again from here on.
                    Volatile.Write(ref _shapesTaken, _shapesTaken + 1);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ the control update

        void WorkShapes(bool changed)
        {
            if (!changed && _shapeBeat == _run.beatSeconds) return;
            _shapeBeat = _run.beatSeconds;
            float* none = stackalloc float[SemiModularParameters.Macros];
            for (int m = 0; m < SemiModularParameters.Macros; m++) none[m] = 0f;
            for (int k = 0; k < _shapeCount; k++) _run.shapes[k].Work(_shapes[k], _run.beatSeconds, none);
        }

        void SharedUpdate()
        {
            _cells.Advance();
            for (int c = 0; c < _cellCount; c++) _values[c] = _cells.Values[c];
            _run.tempo = _shared->run.tempo = _values[GraphLayout.Tempo];
            _run.beatSeconds = _shared->run.beatSeconds = 60f / _run.tempo;
            WorkShapes(false);
            _run.fresh = _fresh;
            _fresh = false;
            for (int k = 0; k < _updateCount; k++) GraphOps.Update(ref _run, _ops[_updates[k]]);
            _masterFrom = _masterTo;
            _masterTo = EngineMath.DbToGain(_values[GraphLayout.MasterGainDb]);
        }

        // ------------------------------------------------------------------ the sound

        /// <summary>For tests of a host's safety stage: the output is not finite until <see cref="Reset"/>.</summary>
        public void PoisonForTest() => _limiter.PoisonForTest();

        /// <summary>Silences everything at once (the host's safety stage). Values, envelopes, queue and clock are kept.</summary>
        public void Reset()
        {
            for (int v = 0; v < SlotCount; v++)
            {
                int id = _voices[v].SlotNoteId;
                if (id >= 0) _voices[v].Emit(VoiceEventKind.Ended, _frame, id);
                _voices[v].Reset();
            }
            _notes.Forget();
            StartShared(1);
            // The shared operations take their values again at the next update: until then they have none.
            for (int k = 0; k < _updateCount; k++)
            {
                _run.fresh = true;
                GraphOps.Update(ref _run, _ops[_updates[k]]);
            }
            _limiter.Reset();
            _resets++;
        }

        /// <summary>The clock goes on over frames that are not rendered (an effect whose source stood still); what was left of a tail is not heard again.</summary>
        public void Skip(long frames)
        {
            if (frames <= 0) return;
            Reset();
            _resets--;
            _frame += (frames + Block - 1) / Block * Block;
        }

        /// <summary>Renders both channels, overwriting them. For an effect they hold the sound it is applied to.</summary>
        public void Render(float* left, float* right, int frames)
        {
            float* inLeft = _mono, inRight = _mono + Block;
            int done = 0;
            while (done < frames)
            {
                while (_queue.TryPopDue(_frame, out SynthEvent e)) Apply(e);
                int step = (int)(_frame & (Block - 1));
                if (step == 0 && _lastUpdate != _frame)
                {
                    SharedUpdate();
                    _lastUpdate = _frame;
                }
                int n = math.min(frames - done, Block - step);
                long next = _queue.NextTime;
                if (next > _frame && next - _frame < n) n = (int)(next - _frame);

                float* l = left + done;
                float* r = right + done;
                if (_kind == SoundGraphKind.Effect)
                {
                    for (int i = 0; i < n; i++)
                    {
                        inLeft[i] = l[i];
                        inRight[i] = r[i];
                    }
                    _run.inLeft = inLeft;
                    _run.inRight = inRight;
                }
                else if (_kind == SoundGraphKind.Instrument)
                {
                    // What the notes are added into is among the first of the shared buffers.
                    for (int k = 0; k < _shared->soundCount; k++)
                    {
                        ref SoundOp op = ref _shared->ops[k].op;
                        if (op.code != GraphOp.VoiceMix) continue;
                        float* a = _run.Buffer(op.out0);
                        float* b = _run.Buffer(op.out1);
                        for (int i = 0; i < n; i++) a[i] = b[i] = 0f;
                    }
                    for (int v = 0; v < SlotCount; v++) if (_voices[v].IsActive) _voices[v].Render(n, _frame);
                }
                _run.outLeft = l;
                _run.outRight = r;
                GraphVoice.Sound(_ops, _soundCount, ref _run, step, n, 0);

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

        // ------------------------------------------------------------------ taking over from another engine

        /// <summary>
        /// Goes on where another engine is (<see cref="GraphPlayer"/>): at its frame, with the notes
        /// that are held, begun again, and with what waits in its queue but for the cells, whose
        /// numbers are the other's. <paramref name="destinations"/> gives, for each of the other's
        /// destinations, this one's; 0 for none.
        /// </summary>
        internal void TakeOver(GraphEngine* other, int* destinations)
        {
            _frame = other->_frame;
            _lastUpdate = -1;
            _notes.steals = other->_notes.steals;
            _notes.firstSteal = other->_notes.firstSteal;
            // What happened and was not told yet is told from here.
            for (int i = 0; i < other->_sink->Count; i++) _sink->Add((*other->_sink)[i]);
            other->_sink->Truncate(0);
            // An engine works its shared values out at whole blocks; until the next, from here.
            if ((_frame & (Block - 1)) != 0) SharedUpdate();
            if (_kind == SoundGraphKind.Instrument)
                // The oldest first, so that the order in which notes are taken stays.
                for (long after = long.MinValue;;)
                {
                    int slot = -1;
                    for (int v = 0; v < SlotCount; v++)
                    {
                        ref GraphVoice o = ref other->_voices[v];
                        if (!o.IsActive || o.IsFading || o.IsReleased || o.Age <= after) continue;
                        if (slot < 0 || o.Age < other->_voices[slot].Age) slot = v;
                    }
                    if (slot < 0) break;
                    after = other->_voices[slot].Age;
                    Continue(ref other->_voices[slot], destinations, other->_shared->destinationCount);
                }
            // Those that waited for a slot, which begin here: there is a slot for each.
            if (_kind == SoundGraphKind.Instrument)
                for (long after = long.MinValue;;)
                {
                    int slot = -1;
                    for (int v = 0; v < SlotCount; v++)
                    {
                        ref GraphVoice o = ref other->_voices[v];
                        if (o.PendingId < 0 || o.PendingAge <= after) continue;
                        if (slot < 0 || o.PendingAge < other->_voices[slot].PendingAge) slot = v;
                    }
                    if (slot < 0) break;
                    ref GraphVoice from = ref other->_voices[slot];
                    after = from.PendingAge;
                    _notes.NoteOn(_mode, _frame, from.PendingId, from.PendingPitch, from.PendingVelocity);
                    for (int d = 1; d < other->_shared->destinationCount; d++)
                    {
                        float offset = from.PendingOffset(d);
                        if (destinations[d] == 0 || offset == 0f) continue;
                        for (int v = 0; v < SlotCount; v++) _voices[v].SetOffset(from.PendingId, destinations[d], offset, 1);
                    }
                }
            // The notes that do not go on end here, as far as anyone who listens is told.
            for (int v = 0; v < SlotCount; v++)
            {
                ref GraphVoice o = ref other->_voices[v];
                int id = o.SlotNoteId;
                if (id >= 0 && (o.IsFading || o.IsReleased || _kind != SoundGraphKind.Instrument)) _sink->Add(VoiceEvent.Make(VoiceEventKind.Ended, _frame, id, v));
            }
            while (other->_queue.TryPopDue(long.MaxValue, out SynthEvent e))
            {
                if (e.kind == SynthEventKind.SetParameter || e.kind == SynthEventKind.RampParameter || e.kind == SynthEventKind.EnvelopeShape) continue;
                if (e.kind == SynthEventKind.VoiceParameter || e.kind == SynthEventKind.VoiceValue)
                {
                    e.parameter = (uint)e.parameter < (uint)other->_shared->destinationCount ? destinations[e.parameter] : 0;
                    if (e.parameter == 0) continue;
                }
                _queue.Push(e);
            }
        }

        void Continue(ref GraphVoice from, int* destinations, int count)
        {
            int id = from.SlotNoteId;
            int before = _sink->Count;
            _notes.NoteOn(_mode, _frame, id, from.TargetPitch, from.Velocity);
            // It was started long ago: no one is told again.
            _sink->Truncate(before);
            for (int v = 0; v < SlotCount; v++)
            {
                ref GraphVoice to = ref _voices[v];
                if (to.Id != id) continue;
                to.TakeOver(from.State.startFrame, from.ExpressionX, from.ExpressionY);
                for (int d = 1; d < count; d++)
                {
                    if (destinations[d] == 0) continue;
                    if (from.TryGetAbsolute(d, out float value)) to.SetValue(id, destinations[d], value, 1);
                    float offset = from.OffsetTarget(d);
                    if (offset != 0f) to.SetOffset(id, destinations[d], offset, 1);
                }
            }
        }
    }

    /// <summary>Burst-compiled entry points, so offline renders run the same code as the audio thread.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class GraphEngineBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(GraphEngine* engine, float* left, float* right, int frames) => engine->Render(left, right, frames);
    }
}
