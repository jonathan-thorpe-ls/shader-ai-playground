// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M6), on the shape of SubtractiveSynth:
// the event queue, control blocks cut at event times, nine slots for eight notes and the same
// stealing are written again here, and SubtractiveSynth is left as it was (plan §3, rule 3).

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The wavetable synthesizer (phase 5 plan §5.6): eight notes in nine slots, each up to four
    /// unison parts of three wavetable oscillators and a coloured noise into two filters, in poly,
    /// mono or legato mode. Lives in native memory: <see cref="Create"/> on the control side,
    /// <see cref="Destroy"/> to free it. <see cref="Enqueue"/> and <see cref="Render"/> allocate
    /// nothing and may run on the audio thread. The tables are read through a bank of
    /// <see cref="WavetableParameters.TableSlots"/> descriptors the caller owns
    /// (<see cref="SetBank"/>), written before any event names a slot.
    /// </summary>
    /// <remarks>
    /// Timing as <see cref="SubtractiveSynth"/>: events at their frame; global parameters advance at
    /// engine frames that are multiples of <see cref="ControlBlockFrames"/>; each note updates every
    /// <see cref="ControlBlockFrames"/> frames from its own start; rendering is cut at control
    /// boundaries and event times, so the output does not depend on the host's block size.
    /// Built at M6: the voice, its modes and the master gain and limiter. The modulation
    /// oscillator, feedback and inserts (M7), envelopes 1 to 3, modulators, routes, expressions and
    /// per-voice offsets (M8) and the effects (M9) have their parameters and do nothing yet.
    /// </remarks>
    public unsafe struct WavetableSynth
    {
        public const int ControlBlockFrames = SubtractiveSynth.ControlBlockFrames;
        public const int MaxVoices = 8;
        public const int SlotCount = MaxVoices + 1;
        public const int MaxUnison = 4;
        public const float StealFadeSeconds = SubtractiveSynth.StealFadeSeconds;
        /// <summary>Notes held in mono and legato modes, newest last.</summary>
        public const int StackDepth = 8;
        const int MonoChunk = 256;
        const float InvControlBlock = 1f / ControlBlockFrames;

        float _sampleRate;
        float _updateRate;
        long _frame;
        long _lastGlobalUpdate;

        WavetableVoice* _voices;
        LinearSmoother* _smoothers;
        WavetableShared* _shared;
        /// <summary>The indices of the smoothed parameters: only they advance at each global update.</summary>
        int* _smoothed;
        int _smoothedCount;
        SynthEvent* _queueStorage;
        EventQueue _queue;
        float* _monoLeft;
        float* _monoRight;
        float* _combMemory;
        /// <summary>The free-running modulators (M8): one phase for every note.</summary>
        WavetableModulator _free0, _free1, _free2, _free3;
        fixed float _freeOctaves[WavetableParameters.Modulators];

        // After the notes (M9): chorus, delay and reverb with the subtractive synth's parameters and gates, then the EQ.
        StereoChorus _chorus;
        StereoDelay _delay;
        FdnReverb _reverb;
        WavetableEq _eq;
        float* _effectMemory;
        EffectGate _chorusGate, _delayGate, _reverbGate, _eqGate;
        float _effectStep;

        PeakLimiter _limiter;
        /// <summary>The output limiter, after the master gain. The generator turns it on; offline renders choose.</summary>
        public bool limiterOn;

        float _masterFrom, _masterTo;
        long _ageCounter;
        float _lastPitch;
        bool _hasLastPitch;
        long _resets;
        long _steals;
        long _firstSteal;
        long _voiceEventsUnmatched;
        VoiceEventSink* _sink;

        // Mono and legato: the notes held, oldest first.
        fixed int _stackId[StackDepth];
        fixed float _stackPitch[StackDepth];
        fixed float _stackVelocity[StackDepth];
        int _stackCount;

        internal int tapSlot;
        internal float* tap;
        internal long tapLength;

        public float SampleRate => _sampleRate;
        public long Frame => _frame;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;
        public long Steals => _steals;
        public long FirstStealFrame => _firstSteal;
        public long VoiceEventsUnmatched => _voiceEventsUnmatched;
        /// <summary>Whether an effect is running: 0 chorus, 1 delay, 2 reverb, 3 the EQ (M9).</summary>
        public bool EffectActive(int effect) => effect == 0 ? _chorusGate.active : effect == 1 ? _delayGate.active : effect == 2 ? _reverbGate.active : _eqGate.active;
        public long VoiceEventsDropped => _sink->dropped;
        public int PendingVoiceEvents => _sink->count;
        public long LimitedFrames => _limiter.LimitedFrames;
        public float LowestLimiterGain => _limiter.LowestGain;
        /// <summary>Notes held in mono or legato mode.</summary>
        public int HeldNotes => _stackCount;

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

        public WavetableVoice Voice(int slot) => _voices[slot];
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

        public float Value(WavetableParam parameter) => _shared->values[(int)parameter];
        public float Target(WavetableParam parameter) => _smoothers[(int)parameter].Target;

        static T* Alloc<T>(long count) where T : unmanaged
        {
            long bytes = sizeof(T) * count;
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        static void Free(void* p)
        {
            if (p != null) UnsafeUtility.Free(p, Allocator.Persistent);
        }

        /// <summary>Allocates and initialises a synthesizer. Not real-time safe; main thread (the oscillators read the sinc kernel).</summary>
        public static WavetableSynth* Create(float sampleRate, uint seed = 1)
        {
            WavetableSynth* s = Alloc<WavetableSynth>(1);
            s->_sampleRate = sampleRate;
            s->_updateRate = sampleRate / ControlBlockFrames;
            s->_lastGlobalUpdate = -1;
            s->_shared = Alloc<WavetableShared>(1);
            s->_shared->values = Alloc<float>(WavetableParameters.Count);
            s->_shared->globalSources = Alloc<float>(WavetableParameters.SourceCount);
            s->_shared->sampleRate = sampleRate;
            s->_shared->updateRate = s->_updateRate;
            s->_smoothers = Alloc<LinearSmoother>(WavetableParameters.Count);
            s->_smoothed = Alloc<int>(WavetableParameters.Count);
            for (int p = 0; p < WavetableParameters.Count; p++)
            {
                ParamSpec spec = WavetableParameters.Spec((WavetableParam)p);
                s->_smoothers[p].Init(s->_updateRate, spec.smoothingSeconds, spec.defaultValue);
                s->_shared->values[p] = spec.defaultValue;
                if (spec.smoothingSeconds > 0f) s->_smoothed[s->_smoothedCount++] = p;
            }
            s->_queueStorage = Alloc<SynthEvent>(EventQueue.Capacity);
            s->_queue.Init(s->_queueStorage);
            s->_monoLeft = Alloc<float>(MonoChunk);
            s->_monoRight = Alloc<float>(MonoChunk);
            int chorus = StereoChorus.LineLength(sampleRate), delay = StereoDelay.LineLength(sampleRate);
            s->_effectMemory = Alloc<float>(2 * chorus + 2 * delay + FdnReverb.RequiredFloats(sampleRate));
            float* m = s->_effectMemory;
            s->_chorus.Init(m, m + chorus, sampleRate);
            m += 2 * chorus;
            s->_delay.Init(m, m + delay, sampleRate);
            m += 2 * delay;
            s->_reverb.Init(m, sampleRate);
            s->_effectStep = 1f / math.max(1f, SubtractiveSynth.EffectFadeSeconds * sampleRate);
            s->_limiter.Init(sampleRate);
            s->_sink = Alloc<VoiceEventSink>(1);
            s->_sink->items = Alloc<VoiceEvent>(VoiceEventSink.Capacity);
            s->tapSlot = -1;
            s->_firstSteal = -1;
            int combPerSlot = MaxUnison * 2 * CombFilter.BufferLength;
            s->_combMemory = Alloc<float>((long)SlotCount * combPerSlot);
            s->_voices = Alloc<WavetableVoice>(SlotCount);
            // The noise colour measures its filters once (a long loop); every part takes a copy.
            var noise = new NoiseColour();
            noise.Init(sampleRate, 1);
            for (int v = 0; v < SlotCount; v++)
                s->_voices[v].Init(s->_shared, seed * MaxVoices + (uint)v, noise, s->_combMemory + v * combPerSlot, s->_sink, v);
            WavetableModulator* free = &s->_free0;
            for (int k = 0; k < WavetableParameters.Modulators; k++)
            {
                free[k].Init(s->_updateRate);
                free[k].Restart(seed * 2654435769u + (uint)(2 * k + 1));
            }
            s->_masterFrom = s->_masterTo = DbToGain(s->_shared->values[(int)WavetableParam.MasterGainDb]);
            return s;
        }

        public static void Destroy(WavetableSynth* s)
        {
            if (s == null) return;
            Free(s->_voices);
            Free(s->_smoothers);
            Free(s->_smoothed);
            Free(s->_shared->values);
            Free(s->_shared->globalSources);
            Free(s->_shared);
            Free(s->_queueStorage);
            Free(s->_monoLeft);
            Free(s->_monoRight);
            Free(s->_combMemory);
            Free(s->_effectMemory);
            Free(s->_sink->items);
            Free(s->_sink);
            Free(s);
        }

        /// <summary>Bytes of native memory one instance holds at 48 kHz (the comb lines and the effects' lines are most of it).</summary>
        public static long MemoryBytes =>
            sizeof(WavetableSynth) + sizeof(WavetableShared) + (long)WavetableParameters.Count * (sizeof(float) + sizeof(LinearSmoother) + sizeof(int))
            + (long)EventQueue.Capacity * sizeof(SynthEvent) + 2L * MonoChunk * sizeof(float)
            + (long)SlotCount * MaxUnison * 2 * CombFilter.BufferLength * sizeof(float) + (long)SlotCount * sizeof(WavetableVoice)
            + sizeof(VoiceEventSink) + (long)VoiceEventSink.Capacity * sizeof(VoiceEvent)
            + (long)WavetableParameters.SourceCount * sizeof(float)
            + (2L * StereoChorus.LineLength(48000f) + 2L * StereoDelay.LineLength(48000f) + FdnReverb.RequiredFloats(48000f)) * sizeof(float);

        public static float DbToGain(float db) => math.pow(10f, db * 0.05f);

        /// <summary>The bank of table descriptors the oscillators read (<see cref="WavetableParameters.TableSlots"/> of them); null for none. The caller owns it and keeps it alive.</summary>
        public void SetBank(WavetableDescriptor* bank) => _shared->bank = bank;

        /// <summary>Sets a parameter's value and target at once, clamped, without smoothing. Control side, before rendering starts.</summary>
        public void Initialise(WavetableParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return;
            float v = WavetableParameters.Spec(parameter).Clamp(value);
            _smoothers[p].Reset(v);
            _shared->values[p] = v;
            if (WavetableParameters.IsEnvelope(parameter)) _shared->envelopeVersion++;
            if (parameter == WavetableParam.MasterGainDb) _masterFrom = _masterTo = DbToGain(v);
        }

        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        /// <summary>For tests of a host's safety stage (phase 5, M10): the output is not finite until <see cref="Reset"/>.</summary>
        public void PoisonForTest() => _limiter.PoisonForTest();

        /// <summary>Silences every voice at once and clears filter states (the host's safety stage). Parameters, queue and clock are kept.</summary>
        public void Reset()
        {
            for (int v = 0; v < SlotCount; v++)
            {
                int id = _voices[v].SlotNoteId;
                if (id >= 0) _voices[v].Emit(VoiceEventKind.Ended, _frame, id);
                _voices[v].Reset();
            }
            _stackCount = 0;
            ClearEffect(ref _chorusGate, 0);
            ClearEffect(ref _delayGate, 1);
            ClearEffect(ref _reverbGate, 2);
            ClearEffect(ref _eqGate, 3);
            _limiter.Reset();
            _resets++;
        }

        /// <summary>Renders <paramref name="frames"/> samples of the mid signal, (left + right) / 2.</summary>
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
                    _voices[v].Render(l, r, t, n, _frame);
                }
                ProcessEffects(l, r, n);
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
            float* values = _shared->values;
            for (int k = 0; k < _smoothedCount; k++)
            {
                int p = _smoothed[k];
                values[p] = _smoothers[p].Next();
            }
            UpdateGlobalSources();
            _masterFrom = _masterTo;
            _masterTo = DbToGain(values[(int)WavetableParam.MasterGainDb]);

            Switch(ref _chorusGate, WavetableParam.ChorusOn);
            Switch(ref _delayGate, WavetableParam.DelayOn);
            Switch(ref _reverbGate, WavetableParam.ReverbOn);
            Switch(ref _eqGate, WavetableParam.EqOn);
            _chorus.SetRate(values[(int)WavetableParam.ChorusRateHz]);
            _chorus.depth = values[(int)WavetableParam.ChorusDepth];
            _reverb.SetDecay(values[(int)WavetableParam.ReverbDecaySeconds]);
            _reverb.SetDamping(values[(int)WavetableParam.ReverbDamping]);
            if (_eqGate.active)
                _eq.Set(_sampleRate, values[(int)WavetableParam.EqLowGainDb], values[(int)WavetableParam.EqMidHz],
                    values[(int)WavetableParam.EqMidGainDb], values[(int)WavetableParam.EqHighGainDb]);
        }

        /// <summary>
        /// The sources every note shares (M8): the mod wheel, the macros, and the free-running
        /// modulators, which advance once an update whether a note sounds or not. A free
        /// modulator's rate takes the routes to it whose sources (and scales) are shared too, at the
        /// next update; a route from a note's own source cannot reach it.
        /// </summary>
        void UpdateGlobalSources()
        {
            float* values = _shared->values;
            float* g = _shared->globalSources;
            g[(int)WavetableSource.ModWheel] = values[(int)WavetableParam.ModWheel];
            for (int m = 0; m < WavetableParameters.Macros; m++)
                g[(int)WavetableSource.Macro1 + m] = values[(int)WavetableParam.Macro1 + m];
            fixed (WavetableModulator* free = &_free0)
                for (int k = 0; k < WavetableParameters.Modulators; k++)
                {
                    float v = free[k].Next(values, k, _freeOctaves[k]);
                    g[(int)WavetableSource.Modulator1 + k] = WavetableModulator.Trigger(values, k) == ModulatorTrigger.Free ? v : 0f;
                }
            for (int k = 0; k < WavetableParameters.Modulators; k++) _freeOctaves[k] = 0f;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                int b = (int)WavetableParameters.RouteSource(r);
                int from = (int)values[b], scale = (int)values[b + 1], to = (int)values[b + 2];
                float amount = values[b + 3];
                int k = to - (int)WavetableDestination.Modulator1Rate;
                if (amount == 0f || k < 0 || k >= WavetableParameters.Modulators) continue;
                if (!IsShared(values, from) || (scale > 0 && !IsShared(values, scale))) continue;
                float v = amount * g[from];
                if (scale > 0 && scale < WavetableParameters.SourceCount) v *= g[scale];
                _freeOctaves[k] += v * WavetableModulation.Unit(WavetableDestination.Modulator1Rate);
            }
        }

        static bool IsShared(float* values, int source)
        {
            if (source <= 0 || source >= WavetableParameters.SourceCount) return false;
            if (WavetableModulation.IsGlobal((WavetableSource)source)) return true;
            int k = source - (int)WavetableSource.Modulator1;
            return k >= 0 && k < WavetableParameters.Modulators && WavetableModulator.Trigger(values, k) == ModulatorTrigger.Free;
        }

        /// <summary>An effect switched on starts from a cleared state with its wet part at 0 (as the subtractive synth's).</summary>
        void Switch(ref EffectGate gate, WavetableParam on)
        {
            gate.on = _shared->values[(int)on] >= 0.5f;
            if (gate.on && !gate.active)
            {
                gate.active = true;
                gate.level = 0f;
            }
        }

        void ClearEffect(ref EffectGate gate, int effect)
        {
            gate.active = false;
            gate.level = 0f;
            if (effect == 0) _chorus.Clear();
            else if (effect == 1) _delay.Clear();
            else if (effect == 2) _reverb.Clear();
            else _eq.Reset();
        }

        /// <summary>Moves the gate one frame towards on or off; false once an off gate has faded out (the effect is then cleared).</summary>
        bool StepGate(ref EffectGate gate, int effect)
        {
            if (gate.on) gate.level = math.min(1f, gate.level + _effectStep);
            else
            {
                gate.level -= _effectStep;
                if (gate.level <= 0f)
                {
                    ClearEffect(ref gate, effect);
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Chorus, delay and reverb in series, in place, as the subtractive synth runs them (M9), then
        /// the EQ, faded in and out over the same 20 ms. A skipped stage leaves the samples untouched.
        /// </summary>
        void ProcessEffects(float* l, float* r, int n)
        {
            float* values = _shared->values;
            if (_chorusGate.active)
            {
                float mix = values[(int)WavetableParam.ChorusMix];
                for (int i = 0; i < n; i++)
                {
                    if (!StepGate(ref _chorusGate, 0)) break;
                    _chorus.Next(l[i], r[i], out float wl, out float wr);
                    float m = mix * _chorusGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
            if (_delayGate.active)
            {
                float mix = values[(int)WavetableParam.DelayMix];
                float time = values[(int)WavetableParam.DelayTimeSeconds] * _sampleRate;
                float feedback = values[(int)WavetableParam.DelayFeedback];
                for (int i = 0; i < n; i++)
                {
                    if (!StepGate(ref _delayGate, 1)) break;
                    _delay.Next(l[i], r[i], time, feedback, out float wl, out float wr);
                    float m = mix * _delayGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
            if (_reverbGate.active)
            {
                float mix = values[(int)WavetableParam.ReverbMix];
                for (int i = 0; i < n; i++)
                {
                    if (!StepGate(ref _reverbGate, 2)) break;
                    _reverb.Next(0.5f * (l[i] + r[i]), out float wl, out float wr);
                    float m = mix * _reverbGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
            if (_eqGate.active)
            {
                for (int i = 0; i < n; i++)
                {
                    if (!StepGate(ref _eqGate, 3)) break;
                    float el = l[i], er = r[i];
                    _eq.Next(ref el, ref er);
                    float m = _eqGate.level;
                    l[i] += (el - l[i]) * m;
                    r[i] += (er - r[i]) * m;
                }
            }
        }

        void Set(int p, float value, int rampUpdates)
        {
            ParamSpec spec = WavetableParameters.Spec((WavetableParam)p);
            float v = spec.Clamp(value);
            // A parameter that is not smoothed (a choice, a toggle, a count, a time, an envelope point) changes at once.
            if (rampUpdates <= 0 || spec.smoothingSeconds <= 0f) _smoothers[p].SetTarget(v);
            else _smoothers[p].SetTargetOver(v, rampUpdates);
            _shared->values[p] = _smoothers[p].Value;
            if (WavetableParameters.IsEnvelope((WavetableParam)p)) _shared->envelopeVersion++;
        }

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn:
                    if (Mode == WavetableVoiceMode.Poly) NoteOn(e.voiceId, e.value0, e.value1);
                    else MonoNoteOn(e.voiceId, e.value0, e.value1);
                    break;
                case SynthEventKind.NoteOff:
                    if (RemoveHeld(e.voiceId, out bool wasTop) && wasTop && _stackCount > 0 && Mode != WavetableVoiceMode.Poly)
                    {
                        // The note sounding was released while others are held: return to the newest of them.
                        int slot = MonoSlot();
                        if (slot >= 0 && _voices[slot].Id == e.voiceId)
                        {
                            int top = _stackCount - 1;
                            MonoRetarget(slot, _stackId[top], _stackPitch[top], _stackVelocity[top], Mode == WavetableVoiceMode.Mono);
                            break;
                        }
                    }
                    for (int v = 0; v < SlotCount; v++)
                        if (_voices[v].NoteOff(e.voiceId)) _voices[v].Emit(VoiceEventKind.Released, _frame, e.voiceId);
                    break;
                case SynthEventKind.AllNotesOff:
                    _stackCount = 0;
                    for (int v = 0; v < SlotCount; v++)
                        if (_voices[v].AllNotesOff()) _voices[v].Emit(VoiceEventKind.Released, _frame, _voices[v].SlotNoteId);
                    break;
                case SynthEventKind.SetParameter:
                    if (e.parameter >= 0 && e.parameter < WavetableParameters.Count) Set(e.parameter, e.value0, 0);
                    break;
                case SynthEventKind.RampParameter:
                    if (e.parameter >= 0 && e.parameter < WavetableParameters.Count) Set(e.parameter, e.value0, SubtractiveSynth.RampUpdates(e.value1));
                    break;
                case SynthEventKind.VoiceParameter:
                {
                    bool matched = false;
                    int updates = SubtractiveSynth.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++) matched |= _voices[v].SetOffset(e.voiceId, e.parameter, e.value0, updates);
                    // A stream that runs a frame past its note's end is normal; the count is for diagnosis.
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
                case SynthEventKind.VoiceValue:
                {
                    bool matched = false;
                    int updates = SubtractiveSynth.RampUpdates(e.value1);
                    for (int v = 0; v < SlotCount; v++) matched |= _voices[v].SetValue(e.voiceId, e.parameter, e.value0, updates);
                    if (!matched) _voiceEventsUnmatched++;
                    break;
                }
                case SynthEventKind.NoteExpression:
                    for (int v = 0; v < SlotCount; v++) _voices[v].SetExpression(e.voiceId, e.parameter, e.value0);
                    break;
            }
        }

        WavetableVoiceMode Mode => (WavetableVoiceMode)(int)_shared->values[(int)WavetableParam.VoiceMode];

        // ------------------------------------------------------------------ poly

        /// <summary>Starts a note in poly mode: as <see cref="SubtractiveSynth"/> does, stealing the oldest released note, else the oldest, at full polyphony.</summary>
        void NoteOn(int id, float pitch, float velocity)
        {
            long age = ++_ageCounter;
            float glideFrom = _hasLastPitch ? _lastPitch : pitch;
            _lastPitch = pitch;
            _hasLastPitch = true;

            int free = -1, notes = 0;
            for (int v = 0; v < SlotCount; v++)
            {
                ref WavetableVoice voice = ref _voices[v];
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
                ref WavetableVoice voice = ref _voices[v];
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

        void StartIn(int slot, int id, float pitch, float velocity, long age, float glideFrom)
        {
            _voices[slot].Start(id, pitch, velocity, age, glideFrom);
            _voices[slot].MarkStart(_frame);
            _voices[slot].Emit(VoiceEventKind.Started, _frame, id, pitch, math.saturate(velocity));
        }

        // ------------------------------------------------------------------ mono and legato

        /// <summary>The slot of the newest note sounding and not fading, or -1.</summary>
        int MonoSlot()
        {
            int best = -1;
            for (int v = 0; v < SlotCount; v++)
            {
                if (!_voices[v].IsActive || _voices[v].IsFading) continue;
                if (best < 0 || _voices[v].Age > _voices[best].Age) best = v;
            }
            return best;
        }

        /// <summary>Removes a note from the held stack. True when it was there; <paramref name="wasTop"/> when it was the newest.</summary>
        bool RemoveHeld(int id, out bool wasTop)
        {
            wasTop = false;
            for (int k = 0; k < _stackCount; k++)
            {
                if (_stackId[k] != id) continue;
                wasTop = k == _stackCount - 1;
                for (int j = k + 1; j < _stackCount; j++)
                {
                    _stackId[j - 1] = _stackId[j];
                    _stackPitch[j - 1] = _stackPitch[j];
                    _stackVelocity[j - 1] = _stackVelocity[j];
                }
                _stackCount--;
                return true;
            }
            return false;
        }

        void PushHeld(int id, float pitch, float velocity)
        {
            RemoveHeld(id, out _);
            if (_stackCount == StackDepth) RemoveHeld(_stackId[0], out _);
            _stackId[_stackCount] = id;
            _stackPitch[_stackCount] = pitch;
            _stackVelocity[_stackCount] = velocity;
            _stackCount++;
        }

        /// <summary>
        /// A note in mono or legato mode (phase 5 plan §5.6): it joins the held stack and takes the
        /// sounding note's slot, gliding there. Mono restarts the envelopes; legato keeps them while
        /// a note is held, and restarts them when the sounding note was already released.
        /// </summary>
        void MonoNoteOn(int id, float pitch, float velocity)
        {
            bool anyHeld = _stackCount > 0;
            PushHeld(id, pitch, velocity);
            float glideFrom = _hasLastPitch ? _lastPitch : pitch;
            _lastPitch = pitch;
            _hasLastPitch = true;
            int slot = MonoSlot();
            if (slot < 0)
            {
                int free = -1;
                for (int v = 0; v < SlotCount && free < 0; v++) if (!_voices[v].IsActive) free = v;
                if (free < 0)
                {
                    // Every slot fades (a switch from poly): wait for one.
                    for (int v = 0; v < SlotCount; v++)
                    {
                        if (_voices[v].HasPending) continue;
                        _voices[v].SetPending(id, pitch, velocity, ++_ageCounter, glideFrom);
                        return;
                    }
                    return;
                }
                StartIn(free, id, pitch, velocity, ++_ageCounter, glideFrom);
                return;
            }
            bool restart = Mode == WavetableVoiceMode.Mono || !anyHeld || _voices[slot].IsReleased;
            MonoRetarget(slot, id, pitch, velocity, restart);
        }

        void MonoRetarget(int slot, int id, float pitch, float velocity, bool restart)
        {
            ref WavetableVoice voice = ref _voices[slot];
            int old = voice.SlotNoteId;
            if (old == id)
            {
                voice.Retarget(id, pitch, velocity, voice.Age, restart);
                return;
            }
            // The note that sounded ends here and the new one starts in the same slot (voice events as two notes).
            if (old >= 0) voice.Emit(VoiceEventKind.Ended, _frame, old);
            voice.Retarget(id, pitch, velocity, ++_ageCounter, restart);
            voice.MarkStart(_frame);
            voice.Emit(VoiceEventKind.Started, _frame, id, pitch, math.saturate(velocity));
        }
    }

    /// <summary>Burst-compiled entry points, so offline renders run the same code as the audio thread.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class WavetableSynthBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(WavetableSynth* synth, float* output, int frames) => synth->Render(output, frames);

        [BurstCompile(CompileSynchronously = true)]
        public static void RenderStereo(WavetableSynth* synth, float* left, float* right, int frames) => synth->Render(left, right, frames);
    }
}
