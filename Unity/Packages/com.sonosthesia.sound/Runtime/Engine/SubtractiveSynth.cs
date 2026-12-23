// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Eight-voice subtractive synthesizer (plan §6.5), rendering stereo through chorus, delay and
    /// reverb (phase 2 plan §7.7), with per-note expressions and eight modulation slots evaluated
    /// per note at the control rate (§7.8). Lives in native memory:
    /// create it with <see cref="Create"/> on the control side and free it with
    /// <see cref="Destroy"/>. <see cref="Enqueue"/> and <see cref="Render"/> allocate nothing and
    /// may run on the audio thread.
    /// </summary>
    /// <remarks>
    /// Timing. The engine counts frames rendered since creation (<see cref="Frame"/>). Events are
    /// applied at their frame (time 0 or a past time: at the next block start). Global parameters
    /// and the LFO advance at engine frames that are multiples of <see cref="ControlBlockFrames"/>,
    /// after the events due at that frame; a parameter's ramp therefore starts at the first such
    /// frame at or after its event. Each voice updates its pitch, envelopes and filter every
    /// <see cref="ControlBlockFrames"/> frames from its own start and interpolates its amplitude
    /// linearly within that block. Rendering is cut at control boundaries and event times, so
    /// the output does not depend on how the host divides it into blocks. Effects run inside the
    /// same cutting, after the voices and before the master gain; the chorus LFO and the effects'
    /// on and off fades advance per engine frame.
    /// </remarks>
    public unsafe struct SubtractiveSynth : IRenderedEngine
    {
        public const int ControlBlockFrames = EngineLimits.ControlBlockFrames;
        /// <summary>Notes that can sound at once.</summary>
        public const int MaxVoices = EngineLimits.MaxVoices;
        /// <summary>See <see cref="EngineLimits.SlotCount"/>.</summary>
        public const int SlotCount = EngineLimits.SlotCount;
        /// <summary>Unison voices per note at most (phase 2 plan §7.9).</summary>
        public const int MaxUnison = EngineLimits.MaxUnison;
        public const float StealFadeSeconds = EngineLimits.StealFadeSeconds;
        /// <summary>Time for an effect's wet part to fade in or out when it is switched on or off.</summary>
        public const float EffectFadeSeconds = EngineLimits.EffectFadeSeconds;
        const int MonoChunk = 256;
        const float InvControlBlock = 1f / ControlBlockFrames;

        float _sampleRate;
        float _updateRate;
        long _frame;
        long _lastGlobalUpdate;

        SubtractiveVoice* _voices;
        /// <summary>Whether a slot reaches a stage factor (sound phase 6), found at each global update.</summary>
        bool _factorSlots;
        ParameterBlock _parameters;
        SynthEvent* _queueStorage;
        EventQueue _queue;

        float* _monoLeft;
        float* _monoRight;
        EffectRack _effects;

        PeakLimiter _limiter;
        /// <summary>The output limiter (phase 3 plan §5.5, M10), after the master gain. The generator turns it on; offline renders choose.</summary>
        public bool limiterOn;

        /// <summary>
        /// Processes the unison parts of every note one by one, as before phase 3 (M14), instead
        /// of in <c>float4</c> lanes. Takes effect for notes started afterwards. For tests and
        /// measurements, which compare the two.
        /// </summary>
        public void SetScalarParts(bool scalar)
        {
            for (int v = 0; v < SlotCount; v++) _voices[v].scalarParts = scalar;
        }

        /// <summary>
        /// Modulated pitch and pulse width step at each control block, as before phase 3 (M16),
        /// instead of ramping across it. For comparison in tests.
        /// </summary>
        public void SetSteppedDestinations(bool stepped)
        {
            for (int v = 0; v < SlotCount; v++) _voices[v].steppedDestinations = stepped;
        }

        Lfo _lfo;
        float _lfoValue;
        float _masterFrom, _masterTo;
        long _ageCounter;
        float _lastPitch;
        bool _hasLastPitch;
        long _resets;
        long _steals;
        long _firstSteal;
        long _voiceEventsUnmatched;
        /// <summary>What happened to notes since the host last took them (phase 4, M6).</summary>
        VoiceEventSink* _sink;

        /// <summary>Test tap: the slot whose own output is copied to <see cref="tap"/>, indexed by engine frame.</summary>
        internal int tapSlot;
        internal float* tap;
        internal long tapLength;

        public float SampleRate => _sampleRate;
        /// <summary>Frames rendered since creation.</summary>
        public long Frame => _frame;
        public VoiceEventSink* VoiceEvents => _sink;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;
        /// <summary>Notes that started at full polyphony, taking a sounding note's place.</summary>
        public long Steals => _steals;
        /// <summary>Engine frame of the first steal; -1 before one.</summary>
        public long FirstStealFrame => _firstSteal;
        /// <summary>Per-voice events for an identifier that was neither sounding nor waiting (phase 4, M3): ignored and counted.</summary>
        public long VoiceEventsUnmatched => _voiceEventsUnmatched;
        /// <summary>Voice events that did not fit the engine's buffer (the host did not take them): dropped and counted (phase 4, M6).</summary>
        public long VoiceEventsDropped => _sink->dropped;
        /// <summary>Voice events recorded and not taken yet.</summary>
        public int PendingVoiceEvents => _sink->count;

        /// <summary>
        /// Orders the voice events that are complete (a frame before <see cref="Frame"/>) by frame,
        /// then slot, and returns how many there are; read them with <see cref="ReadyVoiceEvent"/>
        /// and remove them with <see cref="ConsumeVoiceEvents"/> (phase 4, M6). Events of the frame
        /// about to render stay for the next call, so the list is the same for every host block size.
        /// </summary>
        public int SortReadyVoiceEvents() => _sink->SortReady(_frame);

        public VoiceEvent ReadyVoiceEvent(int index) => _sink->items[index];

        public void ConsumeVoiceEvents(int count) => _sink->Consume(count);

        /// <summary>Frames the limiter turned down since creation.</summary>
        public long LimitedFrames => _limiter.LimitedFrames;
        /// <summary>The lowest gain the limiter applied since creation (1 when it never worked).</summary>
        public float LowestLimiterGain => _limiter.LowestGain;

        public int ActiveVoices
        {
            get
            {
                int n = 0;
                for (int v = 0; v < SlotCount; v++) if (_voices[v].IsActive) n++;
                return n;
            }
        }

        public SubtractiveVoice Voice(int slot) => _voices[slot];

        /// <summary>Whether an effect is processed (on, or fading out): 0 chorus, 1 delay, 2 reverb.</summary>
        public bool EffectActive(int effect) => _effects.IsActive(effect);

        /// <summary>A slot's state for display, read in place (no copy of the voice).</summary>
        public VoiceState VoiceStateAt(int slot) => _voices[slot].State;

        /// <summary>
        /// A slot's state, then clears its output peak (phase 4, M5): the host calls this for every
        /// slot at the end of each block, so <see cref="VoiceState.outputPeak"/> is that block's.
        /// </summary>
        public VoiceState TakeVoiceState(int slot)
        {
            VoiceState s = _voices[slot].State;
            _voices[slot].TakePeak();
            return s;
        }

        /// <summary>Clears every slot's output peak without reading it (a host with no monitor; phase 4, M5).</summary>
        public void ClearVoicePeaks()
        {
            for (int v = 0; v < SlotCount; v++) _voices[v].TakePeak();
        }

        /// <summary>Current (smoothed) value of a parameter.</summary>
        public float Value(SubtractiveParam parameter) => _parameters.Values[(int)parameter];

        /// <summary>Target of a parameter.</summary>
        public float Target(SubtractiveParam parameter) => _parameters.Target((int)parameter);

        /// <summary>Allocates and initialises a synthesizer. Not real-time safe.</summary>
        public static SubtractiveSynth* Create(float sampleRate, uint seed = 1)
        {
            SubtractiveSynth* s = EngineMemory.Alloc<SubtractiveSynth>(1);
            s->_sampleRate = sampleRate;
            s->_updateRate = sampleRate / ControlBlockFrames;
            s->_lastGlobalUpdate = -1;
            s->_voices = EngineMemory.Alloc<SubtractiveVoice>(SlotCount);
            s->_parameters.Allocate(SubtractiveParameters.Count, s->_updateRate);
            s->_queueStorage = EngineMemory.Alloc<SynthEvent>(EventQueue.Capacity);
            s->_queue.Init(s->_queueStorage);
            s->_monoLeft = EngineMemory.Alloc<float>(MonoChunk);
            s->_monoRight = EngineMemory.Alloc<float>(MonoChunk);
            s->_effects.Allocate(sampleRate);
            s->_limiter.Init(sampleRate);
            s->_sink = EngineMemory.Alloc<VoiceEventSink>(1);
            s->_sink->items = EngineMemory.Alloc<VoiceEvent>(VoiceEventSink.Capacity);
            s->tapSlot = -1;
            s->_firstSteal = -1;
            for (int p = 0; p < SubtractiveParameters.Count; p++) s->_parameters.Define(p, SubtractiveParameters.Spec((SubtractiveParam)p));
            for (int v = 0; v < SlotCount; v++)
                s->_voices[v].Init(sampleRate, s->_updateRate, seed * MaxVoices + (uint)v, s->_sink, v);
            s->_lfo.Init(s->_updateRate);
            s->_lfo.shape = LfoShape.Sine;
            s->_masterFrom = s->_masterTo = EngineMath.DbToGain(s->_parameters.Values[(int)SubtractiveParam.MasterGainDb]);
            return s;
        }

        public static void Destroy(SubtractiveSynth* s)
        {
            if (s == null) return;
            EngineMemory.Free(s->_voices);
            s->_parameters.Free();
            EngineMemory.Free(s->_queueStorage);
            EngineMemory.Free(s->_monoLeft);
            EngineMemory.Free(s->_monoRight);
            s->_effects.Free();
            EngineMemory.Free(s->_sink->items);
            EngineMemory.Free(s->_sink);
            EngineMemory.Free(s);
        }

        /// <summary>
        /// Sets a parameter's value and target at once, clamped, without smoothing. For the
        /// control side, before rendering starts (initial values of a host component).
        /// </summary>
        public void Initialise(SubtractiveParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _parameters.Initialise(p, v);
            if (parameter == SubtractiveParam.MasterGainDb) _masterFrom = _masterTo = EngineMath.DbToGain(v);
        }

        /// <summary>Queues an event. False when the queue is full: the event is dropped and counted.</summary>
        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        /// <summary>
        /// Silences every voice at once and clears filter states (used by the host's safety stage
        /// after a non-finite sample). Parameters, queue and clock are kept.
        /// </summary>
        public void Reset()
        {
            for (int v = 0; v < SlotCount; v++)
            {
                // Every note sounding or fading ends here (phase 4, M6); a waiting one never started.
                int id = _voices[v].SlotNoteId;
                if (id >= 0) _voices[v].Emit(VoiceEventKind.Ended, _frame, id);
                _voices[v].Reset();
            }
            _effects.Clear();
            _limiter.Reset();
            _resets++;
        }

        /// <summary>
        /// Renders <paramref name="frames"/> samples of the mid signal, (left + right) / 2, overwriting
        /// <paramref name="output"/>. With every note centred and the effects off, both channels
        /// and this are the phase 1 mono signal, bit for bit.
        /// </summary>
        public void Render(float* output, int frames)
        {
            for (int done = 0; done < frames;)
            {
                int n = math.min(MonoChunk, frames - done);
                Render(_monoLeft, _monoRight, n);
                for (int i = 0; i < n; i++) output[done + i] = 0.5f * (_monoLeft[i] + _monoRight[i]);
                done += n;
            }
        }

        /// <summary>Renders <paramref name="frames"/> frames of both channels, overwriting <paramref name="left"/> and <paramref name="right"/>.</summary>
        public void Render(float* left, float* right, int frames)
        {
            float* values = _parameters.Values;
            int done = 0;
            while (done < frames)
            {
                while (_queue.TryPopDue(_frame, out SynthEvent e)) Apply(e);

                int phase = (int)(_frame & (ControlBlockFrames - 1));
                if (phase == 0 && _lastGlobalUpdate != _frame)
                {
                    GlobalUpdate();
                    _lastGlobalUpdate = _frame;
                }

                int n = math.min(frames - done, ControlBlockFrames - phase);
                long next = _queue.NextTime;
                if (next > _frame && next - _frame < n) n = (int)(next - _frame);

                float* l = left + done;
                float* r = right + done;
                for (int i = 0; i < n; i++) l[i] = r[i] = 0f;
                for (int v = 0; v < SlotCount; v++)
                {
                    if (!_voices[v].IsActive) continue;
                    float* t = v == tapSlot && tap != null && _frame + n <= tapLength ? tap + _frame : null;
                    _voices[v].factorSlots = _factorSlots;
                    _voices[v].Render(l, r, t, n, values, _lfoValue, _updateRate, _frame);
                }
                _effects.Process(values + (int)SubtractiveParam.ChorusOn, l, r, n);
                float from = _masterFrom, delta = _masterTo - _masterFrom;
                for (int i = 0; i < n; i++)
                {
                    float gain = from + delta * ((phase + i + 1) * InvControlBlock);
                    l[i] *= gain;
                    r[i] *= gain;
                }
                if (limiterOn) _limiter.Process(l, r, n);

                _frame += n;
                done += n;
            }
        }

        void GlobalUpdate()
        {
            _parameters.Advance();
            float* values = _parameters.Values;
            _factorSlots = SubtractiveParameters.AnySlotReachesAFactor(values);
            _lfo.SetRate(values[(int)SubtractiveParam.LfoRateHz]);
            _lfoValue = _lfo.Next();
            _masterFrom = _masterTo;
            _masterTo = EngineMath.DbToGain(values[(int)SubtractiveParam.MasterGainDb]);
            _effects.Update(values + (int)SubtractiveParam.ChorusOn);
        }

        void Set(int p, float value, int rampUpdates)
        {
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            ParamSpec spec = SubtractiveParameters.Spec((SubtractiveParam)p);
            _parameters.Set(p, spec, spec.Clamp(value), rampUpdates);
        }

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn:
                    NoteOn(e.voiceId, e.value0, e.value1);
                    break;
                case SynthEventKind.NoteOff:
                    for (int v = 0; v < SlotCount; v++)
                        if (_voices[v].NoteOff(e.voiceId)) _voices[v].Emit(VoiceEventKind.Released, _frame, e.voiceId);
                    break;
                case SynthEventKind.AllNotesOff:
                    for (int v = 0; v < SlotCount; v++)
                        if (_voices[v].AllNotesOff()) _voices[v].Emit(VoiceEventKind.Released, _frame, _voices[v].SlotNoteId);
                    break;
                case SynthEventKind.SetParameter:
                    Set(e.parameter, e.value0, 0);
                    break;
                case SynthEventKind.NoteExpression:
                    for (int v = 0; v < SlotCount; v++) _voices[v].SetExpression(e.voiceId, e.parameter, e.value0);
                    break;
                case SynthEventKind.RampParameter:
                    Set(e.parameter, e.value0, EngineMath.RampUpdates(e.value1));
                    break;
                case SynthEventKind.VoiceParameter:
                {
                    bool matched = false;
                    int updates = EngineMath.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++) matched |= _voices[v].SetOffset(e.voiceId, e.parameter, e.value0, updates);
                    // A stream that runs a frame past its note's end is normal; the count is for diagnosis.
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
                case SynthEventKind.VoiceValue:
                {
                    bool matched = false;
                    int updates = EngineMath.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++) matched |= _voices[v].SetValue(e.voiceId, e.parameter, e.value0, updates, _parameters.Values);
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
            }
        }

        /// <summary>
        /// Starts a note. Below full polyphony it takes a free slot. At full polyphony (eight notes
        /// sounding or waiting) it steals: the oldest released note, else the oldest note, fades out
        /// over 5 ms in its slot while the new note starts at once in the spare slot (phase 3 plan
        /// §5.6, M11). With no slot free (a burst of steals within one fade), the new note waits for
        /// a fade to end, as before: in the victim's slot, or, with no note left to steal, in place
        /// of the oldest waiting note.
        /// </summary>
        void NoteOn(int id, float pitch, float velocity)
        {
            long age = ++_ageCounter;
            float glideFrom = _hasLastPitch ? _lastPitch : pitch;
            _lastPitch = pitch;
            _hasLastPitch = true;

            int free = -1, notes = 0;
            for (int v = 0; v < SlotCount; v++)
            {
                ref SubtractiveVoice voice = ref _voices[v];
                if (!voice.IsActive)
                {
                    if (free < 0) free = v;
                    continue;
                }
                if (!voice.IsFading) notes++;
                if (voice.HasPending) notes++;
            }

            if (notes < MaxVoices)
            {
                if (free >= 0)
                {
                    StartIn(free, id, pitch, velocity, age, glideFrom);
                    return;
                }
                // Every slot is busy and some are fading: wait for a fade without a note waiting.
                for (int v = 0; v < SlotCount; v++)
                {
                    if (!_voices[v].IsFading || _voices[v].HasPending) continue;
                    _voices[v].SetPending(id, pitch, velocity, age, glideFrom);
                    return;
                }
            }

            _steals++;
            if (_firstSteal < 0) _firstSteal = _frame;
            int victim = -1;
            bool victimReleased = false;
            for (int v = 0; v < SlotCount; v++)
            {
                ref SubtractiveVoice voice = ref _voices[v];
                if (!voice.IsActive || voice.IsFading) continue;
                bool released = voice.IsReleased;
                if (victim < 0 || (released && !victimReleased) ||
                    (released == victimReleased && voice.Age < _voices[victim].Age))
                {
                    victim = v;
                    victimReleased = released;
                }
            }
            if (victim >= 0)
            {
                _voices[victim].Emit(VoiceEventKind.Stolen, _frame, _voices[victim].SlotNoteId, other: id);
                if (free >= 0)
                {
                    _voices[victim].Fade();
                    StartIn(free, id, pitch, velocity, age, glideFrom);
                }
                else _voices[victim].Steal(id, pitch, velocity, age, glideFrom);
                return;
            }

            int replace = -1;
            for (int v = 0; v < SlotCount; v++)
            {
                if (!_voices[v].HasPending) continue;
                if (replace < 0 || _voices[v].PendingAge < _voices[replace].PendingAge) replace = v;
            }
            if (replace < 0) replace = 0;
            _voices[replace].SetPending(id, pitch, velocity, age, glideFrom);
        }

        /// <summary>Starts a note in a free slot now, with its start frame and its <see cref="VoiceEventKind.Started"/> event (phase 4, M5, M6).</summary>
        void StartIn(int slot, int id, float pitch, float velocity, long age, float glideFrom)
        {
            _voices[slot].Start(id, pitch, velocity, age, glideFrom, _parameters.Values, _updateRate);
            _voices[slot].MarkStart(_frame);
            _voices[slot].Emit(VoiceEventKind.Started, _frame, id, pitch, math.saturate(velocity));
        }
    }

    /// <summary>Burst-compiled entry points, so offline renders run the same code as the audio thread.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class SubtractiveSynthBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(SubtractiveSynth* synth, float* output, int frames) => synth->Render(output, frames);

        [BurstCompile(CompileSynchronously = true)]
        public static void RenderStereo(SubtractiveSynth* synth, float* left, float* right, int frames) => synth->Render(left, right, frames);
    }
}
