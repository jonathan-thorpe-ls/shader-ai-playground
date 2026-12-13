// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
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
    public unsafe struct SubtractiveSynth
    {
        public const int ControlBlockFrames = 32;
        /// <summary>Notes that can sound at once (note slots).</summary>
        public const int MaxVoices = 8;
        /// <summary>Unison voices per note at most (phase 2 plan §7.9).</summary>
        public const int MaxUnison = 4;
        public const float StealFadeSeconds = 0.005f;
        /// <summary>Time for an effect's wet part to fade in or out when it is switched on or off.</summary>
        public const float EffectFadeSeconds = 0.02f;
        const int MonoChunk = 256;
        const float InvControlBlock = 1f / ControlBlockFrames;

        float _sampleRate;
        float _updateRate;
        long _frame;
        long _lastGlobalUpdate;

        SubtractiveVoice* _voices;
        LinearSmoother* _smoothers;
        float* _values;
        SynthEvent* _queueStorage;
        EventQueue _queue;

        float* _monoLeft;
        float* _monoRight;
        float* _effectMemory;
        StereoChorus _chorus;
        StereoDelay _delay;
        FdnReverb _reverb;
        EffectGate _chorusGate, _delayGate, _reverbGate;
        float _effectStep;

        Lfo _lfo;
        float _lfoValue;
        float _masterFrom, _masterTo;
        long _ageCounter;
        float _lastPitch;
        bool _hasLastPitch;
        long _resets;

        /// <summary>Test tap: the slot whose own output is copied to <see cref="tap"/>, indexed by engine frame.</summary>
        internal int tapSlot;
        internal float* tap;
        internal long tapLength;

        public float SampleRate => _sampleRate;
        /// <summary>Frames rendered since creation.</summary>
        public long Frame => _frame;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;

        public int ActiveVoices
        {
            get
            {
                int n = 0;
                for (int v = 0; v < MaxVoices; v++) if (_voices[v].IsActive) n++;
                return n;
            }
        }

        public SubtractiveVoice Voice(int slot) => _voices[slot];

        /// <summary>Whether an effect is processed (on, or fading out): 0 chorus, 1 delay, 2 reverb.</summary>
        public bool EffectActive(int effect) => effect == 0 ? _chorusGate.active : effect == 1 ? _delayGate.active : _reverbGate.active;

        /// <summary>A slot's state for display, read in place (no copy of the voice).</summary>
        public VoiceState VoiceStateAt(int slot) => _voices[slot].State;

        /// <summary>Current (smoothed) value of a parameter.</summary>
        public float Value(SubtractiveParam parameter) => _values[(int)parameter];

        /// <summary>Target of a parameter.</summary>
        public float Target(SubtractiveParam parameter) => _smoothers[(int)parameter].Target;

        static T* Alloc<T>(int count) where T : unmanaged
        {
            long bytes = sizeof(T) * (long)count;
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        /// <summary>Allocates and initialises a synthesizer. Not real-time safe.</summary>
        public static SubtractiveSynth* Create(float sampleRate, uint seed = 1)
        {
            SubtractiveSynth* s = Alloc<SubtractiveSynth>(1);
            s->_sampleRate = sampleRate;
            s->_updateRate = sampleRate / ControlBlockFrames;
            s->_lastGlobalUpdate = -1;
            s->_voices = Alloc<SubtractiveVoice>(MaxVoices);
            s->_smoothers = Alloc<LinearSmoother>(SubtractiveParameters.Count);
            s->_values = Alloc<float>(SubtractiveParameters.Count);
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
            s->_effectStep = 1f / math.max(1f, EffectFadeSeconds * sampleRate);
            s->tapSlot = -1;
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                ParamSpec spec = SubtractiveParameters.Spec((SubtractiveParam)p);
                s->_smoothers[p].Init(s->_updateRate, spec.smoothingSeconds, spec.defaultValue);
                s->_values[p] = spec.defaultValue;
            }
            for (int v = 0; v < MaxVoices; v++)
                s->_voices[v].Init(sampleRate, s->_updateRate, seed * MaxVoices + (uint)v);
            s->_lfo.Init(s->_updateRate);
            s->_lfo.shape = LfoShape.Sine;
            s->_masterFrom = s->_masterTo = DbToGain(s->_values[(int)SubtractiveParam.MasterGainDb]);
            return s;
        }

        public static void Destroy(SubtractiveSynth* s)
        {
            if (s == null) return;
            UnsafeUtility.Free(s->_voices, Allocator.Persistent);
            UnsafeUtility.Free(s->_smoothers, Allocator.Persistent);
            UnsafeUtility.Free(s->_values, Allocator.Persistent);
            UnsafeUtility.Free(s->_queueStorage, Allocator.Persistent);
            UnsafeUtility.Free(s->_monoLeft, Allocator.Persistent);
            UnsafeUtility.Free(s->_monoRight, Allocator.Persistent);
            UnsafeUtility.Free(s->_effectMemory, Allocator.Persistent);
            UnsafeUtility.Free(s, Allocator.Persistent);
        }

        public static float DbToGain(float db) => math.pow(10f, db * 0.05f);

        /// <summary>
        /// Sets a parameter's value and target at once, clamped, without smoothing. For the
        /// control side, before rendering starts (initial values of a host component).
        /// </summary>
        public void Initialise(SubtractiveParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _smoothers[p].Reset(v);
            _values[p] = v;
            if (parameter == SubtractiveParam.MasterGainDb) _masterFrom = _masterTo = DbToGain(v);
        }

        /// <summary>Queues an event. False when the queue is full: the event is dropped and counted.</summary>
        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        /// <summary>
        /// Silences every voice at once and clears filter states (used by the host's safety stage
        /// after a non-finite sample). Parameters, queue and clock are kept.
        /// </summary>
        public void Reset()
        {
            for (int v = 0; v < MaxVoices; v++) _voices[v].Reset();
            ClearEffect(ref _chorusGate, 0);
            ClearEffect(ref _delayGate, 1);
            ClearEffect(ref _reverbGate, 2);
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
                for (int v = 0; v < MaxVoices; v++)
                {
                    if (!_voices[v].IsActive) continue;
                    float* t = v == tapSlot && tap != null && _frame + n <= tapLength ? tap + _frame : null;
                    _voices[v].Render(l, r, t, n, _values, _lfoValue, _updateRate);
                }
                ProcessEffects(l, r, n);
                float from = _masterFrom, delta = _masterTo - _masterFrom;
                for (int i = 0; i < n; i++)
                {
                    float gain = from + delta * ((phase + i + 1) * InvControlBlock);
                    l[i] *= gain;
                    r[i] *= gain;
                }

                _frame += n;
                done += n;
            }
        }

        void GlobalUpdate()
        {
            for (int p = 0; p < SubtractiveParameters.Count; p++) _values[p] = _smoothers[p].Next();
            _lfo.SetRate(_values[(int)SubtractiveParam.LfoRateHz]);
            _lfoValue = _lfo.Next();
            _masterFrom = _masterTo;
            _masterTo = DbToGain(_values[(int)SubtractiveParam.MasterGainDb]);

            Switch(ref _chorusGate, SubtractiveParam.ChorusOn);
            Switch(ref _delayGate, SubtractiveParam.DelayOn);
            Switch(ref _reverbGate, SubtractiveParam.ReverbOn);
            _chorus.SetRate(_values[(int)SubtractiveParam.ChorusRateHz]);
            _chorus.depth = _values[(int)SubtractiveParam.ChorusDepth];
            _reverb.SetDecay(_values[(int)SubtractiveParam.ReverbDecaySeconds]);
            _reverb.SetDamping(_values[(int)SubtractiveParam.ReverbDamping]);
        }

        /// <summary>An effect switched on starts processing from a cleared state with its wet part at 0.</summary>
        void Switch(ref EffectGate gate, SubtractiveParam on)
        {
            gate.on = _values[(int)on] >= 0.5f;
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
            else _reverb.Clear();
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

        /// <summary>Chorus, delay and reverb in series, in place. A skipped effect leaves the samples untouched.</summary>
        void ProcessEffects(float* l, float* r, int n)
        {
            if (_chorusGate.active)
            {
                float mix = _values[(int)SubtractiveParam.ChorusMix];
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
                float mix = _values[(int)SubtractiveParam.DelayMix];
                float time = _values[(int)SubtractiveParam.DelayTimeSeconds] * _sampleRate;
                float feedback = _values[(int)SubtractiveParam.DelayFeedback];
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
                float mix = _values[(int)SubtractiveParam.ReverbMix];
                for (int i = 0; i < n; i++)
                {
                    if (!StepGate(ref _reverbGate, 2)) break;
                    _reverb.Next(0.5f * (l[i] + r[i]), out float wl, out float wr);
                    float m = mix * _reverbGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
        }

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn:
                    NoteOn(e.voiceId, e.value0, e.value1);
                    break;
                case SynthEventKind.NoteOff:
                    for (int v = 0; v < MaxVoices; v++) _voices[v].NoteOff(e.voiceId);
                    break;
                case SynthEventKind.AllNotesOff:
                    for (int v = 0; v < MaxVoices; v++) _voices[v].AllNotesOff();
                    break;
                case SynthEventKind.SetParameter:
                    if (e.parameter >= 0 && e.parameter < SubtractiveParameters.Count)
                    {
                        float value = SubtractiveParameters.Spec((SubtractiveParam)e.parameter).Clamp(e.value0);
                        _smoothers[e.parameter].SetTarget(value);
                        _values[e.parameter] = _smoothers[e.parameter].Value;
                    }
                    break;
                case SynthEventKind.NoteExpression:
                    for (int v = 0; v < MaxVoices; v++) _voices[v].SetExpression(e.voiceId, e.parameter, e.value0);
                    break;
            }
        }

        /// <summary>
        /// Starts a note in a free slot. With none free, steals the oldest released voice, else the
        /// oldest voice: it fades out over 5 ms and the note starts in its slot after the fade. With
        /// every voice already fading, the note replaces the oldest waiting note.
        /// </summary>
        void NoteOn(int id, float pitch, float velocity)
        {
            long age = ++_ageCounter;
            float glideFrom = _hasLastPitch ? _lastPitch : pitch;
            _lastPitch = pitch;
            _hasLastPitch = true;

            for (int v = 0; v < MaxVoices; v++)
            {
                if (_voices[v].IsActive) continue;
                _voices[v].Start(id, pitch, velocity, age, glideFrom, _values, _updateRate);
                return;
            }

            int victim = -1;
            bool victimReleased = false;
            for (int v = 0; v < MaxVoices; v++)
            {
                ref SubtractiveVoice voice = ref _voices[v];
                if (voice.IsFading) continue;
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
                _voices[victim].Steal(id, pitch, velocity, age, glideFrom);
                return;
            }

            int replace = -1;
            for (int v = 0; v < MaxVoices && replace < 0; v++)
                if (!_voices[v].HasPending) replace = v;
            if (replace < 0)
            {
                replace = 0;
                for (int v = 1; v < MaxVoices; v++)
                    if (_voices[v].PendingAge < _voices[replace].PendingAge) replace = v;
            }
            _voices[replace].SetPending(id, pitch, velocity, age, glideFrom);
        }
    }

    /// <summary>On and off state of one effect: processed while active; the wet part follows <see cref="level"/>.</summary>
    struct EffectGate
    {
        public bool on;
        public bool active;
        public float level;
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
