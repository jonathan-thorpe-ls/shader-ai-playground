// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M10 and M11).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What every note of the instrument reads, written by the engine at its control updates and when an event says so.</summary>
    unsafe struct SemiModularShared
    {
        const int Slots = SemiModularParameters.Slots;

        public float* values;
        /// <summary>The sources every note shares: the mod wheel, the macros, the free modulators.</summary>
        public float* sources;
        /// <summary>How each destination moves with the modules the slots hold now.</summary>
        public DestinationSpec* destinations;
        /// <summary>The eight envelopes as they are played.</summary>
        public PlayedShape* shapes;
        public WavetableDescriptor* tables;
        public int tableCount;
        public SampleDescriptor* samples;
        public int sampleCount;
        public float sampleRate, updateRate, beatSeconds;
        public fixed int module[Slots];
        /// <summary>Raised by a change a slot must fade for: another module, or another choice.</summary>
        public fixed int version[Slots];
        /// <summary>Each insert's level, linear.</summary>
        public fixed float level[Slots];

        public ModuleType Module(int slot) => (ModuleType)module[slot];
        public float Value(int slot, int parameter) => values[SemiModularParameters.Of(slot, parameter)];
    }

    /// <summary>
    /// One note of the semi-modular instrument (phase 8 plan §5.5): three channels, each a source and
    /// two inserts with an amplitude envelope, a level and a pan, then two slots on the sum in
    /// stereo. Channel B's source can be moved by A's, and C's by A's or B's, sample by sample.
    /// </summary>
    /// <remarks>
    /// Updated every <see cref="EngineLimits.ControlBlockFrames"/> frames from its own start, as the
    /// other instruments' voices. A channel whose amplitude is 0 is not worked out: its source runs
    /// on only while another listens to it, and its inserts start from silence when it returns. The
    /// note ends when the envelope of every channel that has a source has ended, and then what its
    /// note slots still ring with, for at most <see cref="TailSeconds"/>.
    /// </remarks>
    public unsafe struct SemiModularVoice : INoteVoice
    {
        const int Block = EngineLimits.ControlBlockFrames;
        const int Channels = SemiModularParameters.Channels, Inserts = SemiModularParameters.InsertsPerChannel;
        const int Slots = SemiModularParameters.VoiceSlots, NoteSlots = SemiModularParameters.NoteSlots, FirstNoteSlot = SemiModularParameters.FirstNoteSlot;
        const int Destinations = SemiModularParameters.VoiceDestinations;
        const int Sources = SemiModularParameters.SourceCount, Envelopes = SemiModularParameters.Envelopes;
        const int Factors = (int)StageFactor.Peak + 1, FirstFactor = (int)SemiModularDestination.Attack;

        /// <summary>The longest a note's slots may ring once its envelopes have ended.</summary>
        public const float TailSeconds = 4f;
        /// <summary>A tail is over when it stays under -90 dB for this long.</summary>
        const float QuietSeconds = 0.06f, Quiet = 3.2e-5f;

        SemiModularShared* _shared;
        NoteSlot _note;
        LinearSmoother _glide;
        /// <summary>The note's slots: three sources, six inserts, two on the sum.</summary>
        VoiceModule* _slots;
        EnvelopeRun _env0, _env1, _env2, _env3, _env4, _env5, _env6, _env7;
        fixed float _sinceTrigger[Envelopes];
        WavetableModulator _modulator0, _modulator1, _modulator2, _modulator3;
        fixed float _modulatorOctaves[SemiModularParameters.Modulators];

        /// <summary>The sources as this update has them; before it advances anything, as the last one had.</summary>
        fixed float _source[Sources];
        fixed float _mod[Destinations];
        fixed float _offsetValue[Destinations];
        fixed float _offsetTarget[Destinations];
        fixed float _offsetStep[Destinations];
        fixed int _offsetLeft[Destinations];
        bool _offsetsOn;
        fixed float _pendingOffsets[Destinations];
        bool _pendingHasOffsets;
        bool _factorsOn;

        // Each channel's gain to either side, and how much of another it hears.
        fixed float _leftFrom[Channels];
        fixed float _leftTo[Channels];
        fixed float _rightFrom[Channels];
        fixed float _rightTo[Channels];
        /// <summary>The channel's sound is worked out in this block; its source alone may be, for another.</summary>
        fixed bool _heard[Channels];
        fixed bool _needed[Channels];
        fixed int _crossFrom[Channels];

        bool _gate, _fresh, _tail;
        int _untilUpdate, _tailLeft, _quietLeft;
        float _blockPeak;
        uint _random;
        float _level, _pan, _soundingPitch;

        public bool IsActive => _note.active;
        public bool IsFading => _note.fading;
        public bool HasPending => _note.hasPending;
        public long Age => _note.age;
        public long PendingAge => _note.pendingAge;
        public int SlotNoteId => _note.NoteId;
        public int Id => _note.SoundingId;
        public bool IsReleased => !_gate || _tail;
        /// <summary>Whether only what the note slots ring with is left.</summary>
        public bool IsTail => _tail;
        public bool HasOffsets => _offsetsOn;
        public bool HasStageFactors => _factorsOn;
        public bool HasAbsoluteValues => _note.absolute.mask != 0;

        /// <summary>The module sounding in one of the note's slots.</summary>
        public ModuleType ModuleIn(int slot) => _slots[slot].Type;
        /// <summary>Whether a slot makes or changes a sound now.</summary>
        public bool IsSlotRunning(int slot) => _slots[slot].IsRunning;
        /// <summary>The value a slot's cell reaches at the end of the block, everything counted.</summary>
        public float Cell(int slot, int cell) => _slots[slot].context.to[cell];
        public float Envelope(int k) => _source[(int)SemiModularSource.Envelope1 + k];
        /// <summary>The last update's modulation of a destination, routes and offset together, in its real unit.</summary>
        public float Modulation(SemiModularDestination destination) => (uint)destination < Destinations ? _mod[(int)destination] : 0f;
        public float Offset(SemiModularDestination destination) => (uint)destination < Destinations ? _offsetValue[(int)destination] : 0f;

        public bool TryGetAbsolute(SemiModularDestination destination, out float value)
        {
            value = 0f;
            return (int)destination < Destinations && _note.absolute.TryGet((int)destination, out value);
        }

        EnvelopeStage Stage
        {
            get
            {
                if (!_note.active) return EnvelopeStage.Idle;
                if (!_gate || _tail) return EnvelopeStage.Release;
                return _env0.TargetPoint <= 1 ? EnvelopeStage.Attack : EnvelopeStage.Decay;
            }
        }

        public VoiceState State => new VoiceState
        {
            voiceId = _note.active ? _note.id : -1,
            stage = Stage,
            level = _note.active ? _level : 0f,
            pitch = _glide.Value,
            flags = _note.Flags(IsReleased),
            soundingPitch = _soundingPitch,
            pan = _pan,
            velocity = _note.velocity,
            startFrame = _note.startFrame,
            outputPeak = _note.peak,
            position = _note.active ? _slots[0].context.to[0] : 0f,
            envelopes = _note.active ? new float4(Envelope(0), Envelope(1), Envelope(2), Envelope(3)) : 0f,
            steps = -1,
        };

        internal int PlayingStep(int k)
        {
            if (!_note.active) return -1;
            fixed (WavetableModulator* m = &_modulator0) return m[k].PlayingStep(_shared->values + SemiModularParameters.Modulator(k));
        }

        internal void Init(SemiModularShared* shared, VoiceModule* slots, uint seed, VoiceEventSink* sink, int index)
        {
            _shared = shared;
            _slots = slots;
            _note.Init(shared->sampleRate, shared->updateRate, sink, index);
            _glide.Init(shared->updateRate, 0f, 60f);
            fixed (EnvelopeRun* e = &_env0) for (int k = 0; k < Envelopes; k++) e[k].Init(shared->updateRate);
            fixed (WavetableModulator* m = &_modulator0) for (int k = 0; k < SemiModularParameters.Modulators; k++) m[k].Init(shared->updateRate);
            _random = seed * 747796405u + 2891336453u;
            if (_random == 0) _random = 1;
            Reset();
        }

        internal float TakePeak() => _note.TakePeak();
        void INoteVoice.Emit(VoiceEventKind kind, long frame, int id, float value0, float value1, int other) => _note.Emit(kind, frame, id, value0, value1, other);
        internal void Emit(VoiceEventKind kind, long frame, int id) => _note.Emit(kind, frame, id);
        void INoteVoice.MarkStart(long frame) => _note.startFrame = frame;

        /// <summary>Silences the voice at once.</summary>
        internal void Reset()
        {
            _note.Reset();
            fixed (EnvelopeRun* e = &_env0) for (int k = 0; k < Envelopes; k++) e[k].Reset();
            for (int s = 0; s < Slots; s++) _slots[s].Silence();
            for (int k = 0; k < Sources; k++) _source[k] = 0f;
            for (int d = 0; d < Destinations; d++) _mod[d] = 0f;
            ResetOffsets(null);
            _factorsOn = _gate = _tail = false;
        }

        // ------------------------------------------------------------------ the note

        uint Draw()
        {
            // xorshift32 (G. Marsaglia, 2003).
            uint x = _random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return _random = x;
        }

        public void Start(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _note.Begin(id, velocity, age);
            _glide.Init(_shared->updateRate, _shared->values[SemiModularParameters.GlideSeconds], glideFrom);
            _glide.SetTarget(pitch);
            _soundingPitch = glideFrom;
            for (int s = 0; s < Slots; s++) _slots[s].Start(_shared->Module(s), _shared->version[s], IsOn(s), Draw());
            for (int k = 0; k < Sources; k++) _source[k] = 0f;
            for (int d = 0; d < Destinations; d++) _mod[d] = 0f;
            for (int k = 0; k < Channels; k++)
            {
                _leftTo[k] = _rightTo[k] = 0f;
                _heard[k] = _needed[k] = true;
                _crossFrom[k] = CrossOf(k);
            }
            ResetOffsets(null);
            fixed (EnvelopeRun* e = &_env0) for (int k = 0; k < Envelopes; k++) e[k].Reset();
            _factorsOn = false;
            _source[(int)SemiModularSource.Random] = Draw() * (2f / 4294967296f) - 1f;
            GateOn();
            _fresh = true;
            _untilUpdate = 0;
        }

        /// <summary>The channel a slot is in; -1 for one on their sum.</summary>
        static int ChannelOf(int slot) => slot < Channels ? slot : slot < FirstNoteSlot ? (slot - Channels) / Inserts : -1;

        bool IsOn(int slot) => slot < Channels || _shared->Value(slot, SemiModularParameters.On) >= 0.5f;

        /// <summary>The envelopes and the note's own modulators start.</summary>
        void GateOn()
        {
            fixed (EnvelopeRun* e = &_env0)
                for (int k = 0; k < Envelopes; k++)
                {
                    e[k].GateOn(_shared->shapes[k].Points());
                    _sinceTrigger[k] = 0f;
                }
            fixed (WavetableModulator* m = &_modulator0)
                for (int k = 0; k < SemiModularParameters.Modulators; k++)
                {
                    m[k].Restart(Draw() | 1u);
                    _modulatorOctaves[k] = 0f;
                }
            _gate = true;
            _tail = false;
        }

        void GateOff()
        {
            fixed (EnvelopeRun* e = &_env0) for (int k = 0; k < Envelopes; k++) e[k].GateOff(_shared->shapes[k].Points());
            _gate = false;
        }

        public void Retarget(int id, float pitch, float velocity, long age, bool restart)
        {
            if (id != _note.id)
            {
                ResetOffsets(null);
                _note.ClearControls();
                _source[(int)SemiModularSource.Random] = Draw() * (2f / 4294967296f) - 1f;
            }
            _note.id = id;
            _note.age = age;
            _note.velocity = math.saturate(velocity);
            _glide.SetTime(_shared->values[SemiModularParameters.GlideSeconds]);
            _glide.SetTarget(pitch);
            if (restart) GateOn();
        }

        public void Fade() => _note.Fade();

        public void SetPending(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _note.SetPending(id, pitch, velocity, age, glideFrom);
            for (int d = 0; d < Destinations; d++) _pendingOffsets[d] = 0f;
            _pendingHasOffsets = false;
        }

        public bool NoteOff(int id) => _note.TakeNoteOff(id) && Release();
        public bool AllNotesOff() => _note.TakeAllNotesOff() && Release();

        bool Release()
        {
            if (!_gate) return false;
            GateOff();
            return true;
        }

        internal void SetExpression(int id, int expression, float value) => _note.SetExpression(id, expression, value);

        // ------------------------------------------------------------------ what the note was sent

        /// <summary>Every offset to <paramref name="values"/> (null: 0), in force at once.</summary>
        void ResetOffsets(float* values)
        {
            bool any = false;
            for (int d = 0; d < Destinations; d++)
            {
                float v = values != null && d > 0 ? values[d] : 0f;
                _offsetValue[d] = _offsetTarget[d] = v;
                _offsetStep[d] = 0f;
                _offsetLeft[d] = 0;
                any |= v != 0f;
            }
            _offsetsOn = any;
        }

        /// <summary>
        /// The offset of a destination on the note with this identifier, in the destination's real
        /// unit, reached over <paramref name="updates"/> control updates. False when no note matches.
        /// </summary>
        internal bool SetOffset(int id, int destination, float value, int updates)
        {
            if (VoiceMacros.TryMacro(destination, out int macro)) return _note.SetMacro(id, macro, value, updates);
            if (destination <= 0 || destination >= Destinations || !math.isfinite(value)) return false;
            float limit = _shared->destinations[destination].limit;
            value = math.clamp(value, -limit, limit);
            bool matched = false;
            if (_note.Sounds(id))
            {
                int n = math.max(1, updates);
                _offsetTarget[destination] = value;
                _offsetStep[destination] = (value - _offsetValue[destination]) / n;
                _offsetLeft[destination] = n;
                _offsetsOn = matched = true;
            }
            if (_note.Waits(id))
            {
                _pendingOffsets[destination] = value;
                _pendingHasOffsets = matched = true;
            }
            return matched;
        }

        /// <summary>The note's own base value of a destination, in the unit of the parameter it replaces; NaN returns it to the patch.</summary>
        internal bool SetValue(int id, int destination, float value, int updates)
        {
            if (destination <= 0 || destination >= Destinations || math.isinf(value)) return false;
            DestinationSpec spec = _shared->destinations[destination];
            if (spec.unit == 0f) value = float.NaN;
            else if (!math.isnan(value)) value = math.clamp(value, spec.min, spec.max);
            return _note.SetAbsolute(id, destination, value, updates, Base(destination, spec));
        }

        /// <summary>What a destination starts from without a value of the note's own.</summary>
        float Base(int destination, in DestinationSpec spec) =>
            spec.parameter >= 0 ? _shared->values[spec.parameter]
            : destination == (int)SemiModularDestination.Pitch ? _glide.Value
            : destination == (int)SemiModularDestination.Level ? 1f : 0f;

        void AdvanceOffsets()
        {
            if (!_offsetsOn) return;
            bool any = false;
            for (int d = 1; d < Destinations; d++)
            {
                if (_offsetLeft[d] > 0)
                {
                    _offsetValue[d] += _offsetStep[d];
                    if (--_offsetLeft[d] == 0) _offsetValue[d] = _offsetTarget[d];
                    any = true;
                }
                else any |= _offsetValue[d] != 0f;
            }
            _offsetsOn = any;
        }

        /// <summary>A destination's value now: the note's own or the patch's, moved by the routes and the offset.</summary>
        float Value(int destination)
        {
            ref DestinationSpec spec = ref _shared->destinations[destination];
            float value = _note.absolute.Has(destination) ? _note.absolute.value[destination] : Base(destination, spec);
            return spec.Moved(value, _mod[destination]);
        }

        float Value(SemiModularDestination destination) => Value((int)destination);

        // ------------------------------------------------------------------ the control update

        bool Trigger(int modulator) => WavetableModulator.Trigger(_shared->values + SemiModularParameters.Modulator(modulator)) == ModulatorTrigger.Note;

        /// <summary>The routes that reach a range of destinations, summed into <see cref="_mod"/> in real units from the sources as they stand.</summary>
        void Route(int first, int last)
        {
            float* values = _shared->values + SemiModularParameters.Route1;
            for (int d = first; d <= last; d++) _mod[d] = _offsetsOn ? _offsetValue[d] : 0f;
            for (int r = 0; r < SemiModularParameters.Routes; r++, values += SemiModularParameters.RouteStride)
            {
                int from = (int)values[0], scale = (int)values[1], to = (int)values[2];
                float amount = values[3];
                if (from <= 0 || amount == 0f || to < first || to > last) continue;
                float v = amount * _source[from];
                if (scale > 0) v *= SemiModularParameters.AsScale(scale, _source[scale]);
                _mod[to] += v * _shared->destinations[to].unit;
            }
        }

        /// <summary>The stage factors, from the sources before anything advances, so that one sent with the note acts from its first update.</summary>
        void StageFactorsOfTheNote()
        {
            Route(FirstFactor, FirstFactor + Factors - 1);
            bool any = false;
            for (int k = 0; k < Factors; k++)
            {
                if (_note.absolute.Has(FirstFactor + k)) _mod[FirstFactor + k] += _note.absolute.value[FirstFactor + k];
                any |= _mod[FirstFactor + k] != 0f;
            }
            if (!any && !_factorsOn) return;
            fixed (EnvelopeRun* e = &_env0)
                for (int k = 0; k < Envelopes; k++)
                    e[k].SetStageFactors(Factor(StageFactor.Attack), Factor(StageFactor.Decay), Factor(StageFactor.Release),
                        Factor(StageFactor.AttackCurve), Factor(StageFactor.ReleaseCurve));
            _factorsOn = any;
        }

        float Factor(StageFactor f) => _mod[FirstFactor + (int)f];

        void AdvanceSources(float basePitch)
        {
            for (int s = (int)SemiModularSource.ModWheel; s < Sources; s++) _source[s] = _shared->sources[s];
            if (_note.macros.On)
                for (int m = 0; m < SemiModularParameters.Macros; m++)
                    _source[(int)SemiModularSource.Macro1 + m] = _note.macros.Of(m, _source[(int)SemiModularSource.Macro1 + m]);
            _source[(int)SemiModularSource.Velocity] = _note.velocity;
            _source[(int)SemiModularSource.Key] = (basePitch - 60f) * (1f / 60f);
            StageFactorsOfTheNote();
            float peak = _factorsOn ? StageFactors.PeakGain(Factor(StageFactor.Peak)) : 1f, seconds = 1f / _shared->updateRate;
            fixed (EnvelopeRun* e = &_env0)
                for (int k = 0; k < Envelopes; k++)
                {
                    ref PlayedShape shape = ref _shared->shapes[k];
                    EnvelopePoints points = shape.Points();
                    if (_gate && shape.retriggerSeconds > 0f)
                    {
                        _sinceTrigger[k] += seconds;
                        if (_sinceTrigger[k] >= shape.retriggerSeconds)
                        {
                            _sinceTrigger[k] -= shape.retriggerSeconds;
                            if (_sinceTrigger[k] >= shape.retriggerSeconds) _sinceTrigger[k] = 0f;
                            e[k].GateOn(points);
                        }
                    }
                    _source[(int)SemiModularSource.Envelope1 + k] = e[k].Next(points) * peak;
                }
            _source[(int)SemiModularSource.NoteX] = _note.expressionX.Next();
            _source[(int)SemiModularSource.NoteY] = _note.expressionY.Next();
            fixed (WavetableModulator* m = &_modulator0)
                for (int k = 0; k < SemiModularParameters.Modulators; k++)
                {
                    int s = (int)SemiModularSource.Modulator1 + k;
                    _source[s] = Trigger(k)
                        ? m[k].Next(_shared->values + SemiModularParameters.Modulator(k), _shared->values[SemiModularParameters.Tempo], _modulatorOctaves[k])
                        : _shared->sources[s];
                }
        }

        /// <summary>The octaves a note's modulator is moved by: its routes' and offset's, and an absolute rate's distance from the patch's.</summary>
        float RateOctaves(int k)
        {
            int d = (int)SemiModularDestination.Modulator1Rate + k;
            float octaves = _mod[d];
            if (_note.absolute.Has(d)) octaves += math.log2(_note.absolute.value[d] / _shared->values[_shared->destinations[d].parameter]);
            return octaves;
        }

        int CrossOf(int channel) => channel == 0 ? 0 : math.clamp((int)_shared->Value(channel, SemiModularParameters.CrossFrom), 0, channel);

        /// <summary>True when the note has ended, or only its tail is left and that has ended too.</summary>
        bool Finished()
        {
            fixed (EnvelopeRun* e = &_env0)
                for (int k = 0; k < Channels; k++)
                    if ((_shared->Module(k) != ModuleType.Off || _slots[k].IsRunning) && (e[k].IsActive || _leftTo[k] != 0f || _rightTo[k] != 0f)) return false;
            if (_note.fading) return false;
            bool rings = false;
            for (int s = 0; s < NoteSlots; s++) rings |= _slots[FirstNoteSlot + s].IsRunning;
            if (!rings) return true;
            int updates = (int)(QuietSeconds * _shared->updateRate);
            if (!_tail)
            {
                _tail = true;
                _tailLeft = (int)(TailSeconds * _shared->updateRate);
                _quietLeft = updates;
            }
            else
            {
                _quietLeft = _blockPeak > Quiet ? updates : _quietLeft - 1;
                if (_quietLeft <= 0) return true;
                // What has not ended by now goes as a stolen note does.
                if (--_tailLeft <= 0) _note.Fade();
            }
            return false;
        }

        void Update()
        {
            bool fresh = _fresh;
            _fresh = false;
            if (!fresh && Finished())
            {
                _note.active = false;
                return;
            }
            _blockPeak = 0f;
            _note.absolute.Advance();
            AdvanceOffsets();
            _note.macros.Advance();
            float basePitch = _glide.Next();
            const int pitch = (int)SemiModularDestination.Pitch;
            if (_note.absolute.Has(pitch)) basePitch = _note.absolute.value[pitch];
            for (int s = 0; s < Slots; s++)
            {
                int channel = ChannelOf(s);
                bool idle = channel >= 0 && !(s < Channels ? _needed[channel] : _heard[channel]);
                if (_slots[s].Check(_shared->Module(s), _shared->version[s], IsOn(s), _random + (uint)s, idle)) ForgetCells(s);
            }
            AdvanceSources(basePitch);
            Route(1, FirstFactor - 1);
            for (int k = 0; k < SemiModularParameters.Modulators; k++) _modulatorOctaves[k] = RateOctaves(k);

            float* values = _shared->values;
            float sensitivity = values[SemiModularParameters.VelocitySensitivity];
            float note = Value(SemiModularDestination.Level) * (1f - sensitivity + sensitivity * _note.velocity);
            _soundingPitch = basePitch + values[SemiModularParameters.PitchBend] * values[SemiModularParameters.BendRange] + _mod[pitch];
            _level = 0f;
            float widest = 0f;
            float* hz = stackalloc float[Channels];
            for (int k = 0; k < Channels; k++)
            {
                hz[k] = math.min(EngineMath.MidiToHz(_soundingPitch + Value((int)SemiModularDestination.PitchA + k)), 0.49f * _shared->sampleRate);
                float amp = _source[(int)SemiModularSource.Envelope1 + k] * Value((int)SemiModularDestination.LevelA + k) * note;
                float pan = Value((int)SemiModularDestination.PanA + k);
                _leftFrom[k] = _leftTo[k];
                _rightFrom[k] = _rightTo[k];
                EngineMath.PanGains(pan, out float l, out float r);
                _leftTo[k] = amp * l;
                _rightTo[k] = amp * r;
                bool heard = _slots[k].Type != ModuleType.Off && (_leftFrom[k] != 0f || _leftTo[k] != 0f || _rightFrom[k] != 0f || _rightTo[k] != 0f);
                // What a channel's inserts held when it fell silent is not heard again.
                if (heard && !_heard[k]) Refresh(k);
                _heard[k] = heard;
                _needed[k] = heard;
                if (amp > widest)
                {
                    widest = amp;
                    _pan = pan;
                }
                _level += amp;
            }
            _level = math.min(1f, _level);
            for (int k = Channels - 1; k > 0; k--)
            {
                ref ModuleContext c = ref _slots[k].context;
                // Another channel to listen to is a choice: it changes with the source's fade.
                if (!_slots[k].IsChanging) _crossFrom[k] = CrossOf(k);
                int from = _crossFrom[k];
                c.modFrom = c.modTo;
                c.modTo = from == 0 ? 0f : Value((int)SemiModularDestination.CrossB + k - 1);
                if (from == 0) continue;
                c.modHz = hz[from - 1];
                if (_needed[k] && (c.modFrom != 0f || c.modTo != 0f || c.fresh)) _needed[from - 1] = true;
            }

            float* cells = stackalloc float[ModuleContext.CellCount];
            for (int s = 0; s < Slots; s++)
            {
                int channel = ChannelOf(s);
                if (!_slots[s].IsRunning || (channel >= 0 && !(s < Channels ? _needed[channel] : _heard[channel]))) continue;
                for (int k = 0; k < ModuleContext.CellCount; k++) cells[k] = values[SemiModularParameters.Cell(s, k)];
                if (!_slots[s].IsChanging)
                {
                    int movable = SemiModularParameters.MovableCells(SemiModularParameters.KindOf(s)), first = SemiModularParameters.DestinationOf(s, 0);
                    for (int k = 0; k < movable; k++) cells[k] = Value(first + k);
                }
                ref ModuleContext c = ref _slots[s].context;
                c.beatSeconds = _shared->beatSeconds;
                c.hz = channel >= 0 ? hz[channel] : EngineMath.MidiToHz(_soundingPitch);
                c.tables = _shared->tables;
                c.tableCount = _shared->tableCount;
                c.samples = _shared->samples;
                c.sampleCount = _shared->sampleCount;
                _slots[s].Begin(cells, _shared->Value(s, SemiModularParameters.Mix), _shared->level[s]);
            }
        }

        /// <summary>A channel is heard again: its inserts from silence.</summary>
        void Refresh(int channel)
        {
            for (int i = 0; i < Inserts; i++)
            {
                int s = SemiModularParameters.InsertOf(channel, i);
                _slots[s].Start(_shared->Module(s), _shared->version[s], IsOn(s), 0);
            }
        }

        /// <summary>A slot took another module: what the note was sent for the cells of the last one is not for this one.</summary>
        void ForgetCells(int slot)
        {
            int first = SemiModularParameters.DestinationOf(slot, 0);
            for (int d = first; d < first + SemiModularParameters.MovableCells(SemiModularParameters.KindOf(slot)); d++)
            {
                _offsetValue[d] = _offsetTarget[d] = _offsetStep[d] = 0f;
                _offsetLeft[d] = 0;
                _note.absolute.mask &= ~(1UL << d);
            }
        }

        // ------------------------------------------------------------------ the sound

        /// <summary>Adds <paramref name="count"/> frames to both sides; <paramref name="tap"/> (null for none) receives the note's own mid signal.</summary>
        internal void Render(float* left, float* right, float* tap, int count, long frame)
        {
            _note.renderFrame = frame;
            float* l = stackalloc float[Block];
            float* r = stackalloc float[Block];
            float* raw = stackalloc float[Channels * Block];
            float* sound = stackalloc float[Block];
            float peak = _note.peak;
            for (int i = 0; i < count && _note.active;)
            {
                if (_untilUpdate == 0)
                {
                    Update();
                    if (!_note.active)
                    {
                        // This frame is the first silent one.
                        _note.Emit(VoiceEventKind.Ended, frame + i, _note.id);
                        break;
                    }
                    _untilUpdate = Block;
                }
                int step = Block - _untilUpdate, n = math.min(count - i, _untilUpdate);
                if (_note.fading) n = math.min(n, _note.fadeRemaining);
                for (int s = 0; s < n; s++) l[s] = r[s] = 0f;
                for (int k = 0; k < Channels; k++)
                {
                    float* own = raw + k * Block;
                    if (!_needed[k] || !_slots[k].IsRunning)
                    {
                        for (int s = 0; s < n; s++) own[s] = 0f;
                        if (!_heard[k]) continue;
                    }
                    else
                    {
                        ref ModuleContext c = ref _slots[k].context;
                        bool crossed = _crossFrom[k] > 0 && (c.modFrom != 0f || c.modTo != 0f);
                        _slots[k].Source(crossed ? raw + (_crossFrom[k] - 1) * Block : null, own, step, n);
                    }
                    if (!_heard[k]) continue;
                    for (int s = 0; s < n; s++) sound[s] = own[s];
                    for (int insert = 0; insert < Inserts; insert++) _slots[SemiModularParameters.InsertOf(k, insert)].Insert(sound, null, step, n);
                    float lf = _leftFrom[k], lb = _leftTo[k] - lf, rf = _rightFrom[k], rb = _rightTo[k] - rf;
                    for (int s = 0; s < n; s++)
                    {
                        float ramp = (step + s + 1) * ModuleContext.InvBlock;
                        l[s] += sound[s] * (lf + lb * ramp);
                        r[s] += sound[s] * (rf + rb * ramp);
                    }
                }
                for (int s = 0; s < NoteSlots; s++) _slots[FirstNoteSlot + s].Insert(l, r, step, n);

                if (_note.fading)
                {
                    float invFade = 1f / _note.fadeFrames;
                    int remaining = _note.fadeRemaining;
                    for (int s = 0; s < n; s++)
                    {
                        float g = (remaining - s - 1) * invFade;
                        l[s] *= g;
                        r[s] *= g;
                    }
                }
                float loudest = 0f;
                for (int s = 0; s < n; s++) loudest = math.max(loudest, math.max(math.abs(l[s]), math.abs(r[s])));
                peak = math.max(peak, loudest);
                _blockPeak = math.max(_blockPeak, loudest);
                for (int s = 0; s < n; s++)
                {
                    left[i + s] += l[s];
                    right[i + s] += r[s];
                }
                if (tap != null) for (int s = 0; s < n; s++) tap[i + s] = 0.5f * (l[s] + r[s]);

                _untilUpdate -= n;
                i += n;
                if (!_note.fading || (_note.fadeRemaining -= n) > 0) continue;
                if (_note.EndFade(frame + i)) StartPending(frame + i);
            }
            _note.peak = peak;
        }

        void StartPending(long frame)
        {
            Start(_note.pendingId, _note.pendingPitch, _note.pendingVelocity, _note.pendingAge, _note.pendingGlideFrom);
            // The offsets sent to the note while it waited are in force from its first sample.
            if (_pendingHasOffsets) fixed (float* pending = _pendingOffsets) ResetOffsets(pending);
            _pendingHasOffsets = false;
            _note.BeginPending(frame);
        }
    }
}
