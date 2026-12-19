// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    [System.Flags]
    public enum VoiceFlags : byte
    {
        None = 0,
        /// <summary>The slot is producing sound (also while released or fading).</summary>
        Active = 1,
        /// <summary>The note was released (its amplitude envelope is in release).</summary>
        Released = 2,
        /// <summary>The note is fading out because another note took its slot.</summary>
        Stolen = 4,
        /// <summary>A note waits for the fade to end to start in this slot.</summary>
        Pending = 8,
    }

    /// <summary>A voice slot as seen from outside: for monitors and tests.</summary>
    public struct VoiceState
    {
        /// <summary>Identifier of the note in the slot (also while it fades after a steal); -1 when free.</summary>
        public int voiceId;
        public EnvelopeStage stage;
        /// <summary>Amplitude envelope times velocity, 0..1.</summary>
        public float level;
        /// <summary>Base pitch (MIDI note, after glide, before bend and LFO).</summary>
        public float pitch;
        public VoiceFlags flags;
        /// <summary>The pitch sounding (MIDI note units): after glide, bend, LFO, slots and offsets, before unison detune (phase 4, M5).</summary>
        public float soundingPitch;
        /// <summary>The cutoff the filter was given at the last control update, in Hz (phase 4, M5).</summary>
        public float cutoffHz;
        /// <summary>Pan in -1..1 after slots and offsets (phase 4, M5).</summary>
        public float pan;
        /// <summary>The note's velocity, 0..1 (phase 4, M5).</summary>
        public float velocity;
        /// <summary>The engine frame of the note's first sample (phase 4, M5).</summary>
        public long startFrame;
        /// <summary>
        /// The peak of the slot's own signal (the sum of its unison voices, after the filter and the
        /// envelope, before pan, master gain and effects) over the host block just rendered (phase 4,
        /// M5). The host takes it at the end of each block, which clears it.
        /// </summary>
        public float outputPeak;
        /// <summary>The wavetable synthesizer's oscillator 1 table position after modulation, 0..1 (phase 5, M8); 0 for the other instruments.</summary>
        public float position;
    }

    /// <summary>
    /// One unison voice of a note (phase 2 plan §7.9): its own oscillators, noise and filter, and
    /// its pan gains. The note owns everything else.
    /// </summary>
    struct UnisonPart
    {
        public PolyBlepOscillator osc1;
        public PolyBlepOscillator osc2;
        public WhiteNoise noise;
        public StateVariableFilter svf;
        public LadderFilter ladder;
        public float leftFrom, leftTo, rightFrom, rightTo;
    }

    /// <summary>
    /// The per-voice offsets of a note (phase 4 plan §5.2, M3), one per
    /// <see cref="ModDestination"/> from <see cref="ModDestination.Pitch"/>, in that order: reached
    /// as an array from <see cref="o0"/>. Since sound phase 6 (M4), eighteen: the ten of phase 4
    /// and the stage factors of the two envelopes.
    /// </summary>
    struct VoiceOffsets
    {
        public LinearSmoother o0, o1, o2, o3, o4, o5, o6, o7, o8, o9;
        public LinearSmoother o10, o11, o12, o13, o14, o15, o16, o17;
    }

    /// <summary>
    /// One note slot of <see cref="SubtractiveSynth"/>: per unison voice, osc1 + osc2 + noise into
    /// the filter; times the amplitude envelope and velocity. The note owns the envelopes, glide,
    /// expressions and modulation; up to <see cref="SubtractiveSynth.MaxUnison"/> unison voices
    /// own their oscillators, noise and filter (phase 2 plan §7.9). The voice updates its control
    /// values every <see cref="SubtractiveSynth.ControlBlockFrames"/> frames counted from its own
    /// note start, so a note starts on its exact frame whatever the host block. At unison 1 the
    /// arithmetic is phase 1's.
    /// </summary>
    public unsafe struct SubtractiveVoice
    {
        /// <summary>Small constant added to the filter input so feedback states never decay into denormals (plan M4).</summary>
        const float AntiDenormal = 1e-18f;
        const float InvControlBlock = 1f / SubtractiveSynth.ControlBlockFrames;
        const float MinQ = 0.70710678f;
        /// <summary>log2(25 / 0.70710678): resonance 1 gives Q 25.</summary>
        const float QOctaves = 5.1438562f;

        int _id;
        bool _active;
        long _age;
        float _velocity;
        LinearSmoother _glide;

        // Four parts, laid out one after the other: reached as an array from _part0.
        UnisonPart _part0;
        UnisonPart _part1;
        UnisonPart _part2;
        UnisonPart _part3;
        /// <summary>
        /// The filters of the four parts as <c>float4</c> lanes (phase 3, M14), used instead of
        /// each part's own filter when <see cref="_lanes"/> is set.
        /// </summary>
        LadderFilter4 _ladder4;
        StateVariableFilter4 _svf4;
        /// <summary>The parts' oscillators as lanes (phase 3, M14); the noise stays per part.</summary>
        PolyBlepOscillator4 _osc1x4, _osc2x4;
        /// <summary>The lanes in use: lane k for k below the unison count. The others stay at 0.</summary>
        bool4 _laneUsed;
        /// <summary>The sounding note filters its parts in lanes: unison 2 or more, and lanes allowed. Fixed when it starts.</summary>
        bool _lanes;
        /// <summary>Set by the synthesizer: parts are filtered one by one, as before M14 (tests compare both).</summary>
        internal bool scalarParts;
        /// <summary>Unison voices of the sounding note, fixed when it starts.</summary>
        int _unison;
        /// <summary>1 / sqrt(<see cref="_unison"/>).</summary>
        float _unisonGain;
        SynthFilterType _filterType;
        AdsrEnvelope _amp;
        AdsrEnvelope _filterEnvelope;

        float _level1, _level2, _levelNoise;
        int _untilUpdate;
        float _ampFrom, _ampTo;
        /// <summary>Pan in -1..1: 0 unless a modulation slot moves it. Unison spread pans each voice around it.</summary>
        float _pan;

        /// <summary>The note's own LFO, a modulation source, restarted at note start.</summary>
        Lfo _lfo2;
        LinearSmoother _expressionX, _expressionY;

        // Smooth destinations (phase 3, M16): while a slot moves the pitch or the pulse width, the
        // oscillators' phase increments and pulse width ramp across each control block from the
        // previous block's values, as the amplitude does, instead of stepping at its start.
        bool _rampPitch, _rampWidth;
        /// <summary>The first update of a note: its values are taken at once.</summary>
        bool _rampFresh;
        /// <summary>Phase increments per part (or lane) of each oscillator: the last block's and this block's.</summary>
        float4 _inc1From, _inc1To, _inc2From, _inc2To;
        float _widthFrom, _widthTo;
        /// <summary>While a slot moves the cutoff: the filter's coefficients (<see cref="LadderFilter.Coefficients"/>, <see cref="StateVariableFilter.Coefficients"/>), last block's and this block's.</summary>
        bool _rampCutoff;
        float4 _coefficientsFrom, _coefficientsTo;
        /// <summary>Set by the synthesizer: destinations step at each control block, as before M16 (tests compare both).</summary>
        internal bool steppedDestinations;

        bool _fading;
        int _fadeRemaining;
        int _fadeFrames;

        bool _hasPending;
        int _pendingId;
        long _pendingAge;
        float _pendingPitch, _pendingVelocity, _pendingGlideFrom;
        float _pendingX, _pendingY;

        /// <summary>Destinations a per-voice offset can move: every <see cref="ModDestination"/> but None.</summary>
        public const int OffsetCount = 18;
        /// <summary>The first stage factor's offset (sound phase 6): amp attack, decay, release, peak, then the filter envelope's four.</summary>
        const int FirstFactorOffset = (int)ModDestination.AmpAttack - 1;
        const int FactorCount = 8;
        /// <summary>The stage factors of this update, in <see cref="ModDestination"/> order from <c>AmpAttack</c>, in their real units (sound phase 6).</summary>
        fixed float _factor[FactorCount];
        /// <summary>Set while any stage factor is not 0; clear, the envelopes run at the patch's times.</summary>
        bool _factorsOn;
        /// <summary>LFO 2's last value: a source of the factors, read before it advances.</summary>
        float _lfo2Last;

        // Absolute values (sound phase 6, M5, D9), by destination index: the note's own base, ramped
        // as an offset is. A note with any on a parameter works from its own copy of the parameters.
        const int Destinations = OffsetCount + 1;
        fixed float _absValue[Destinations];
        fixed float _absTarget[Destinations];
        fixed float _absStep[Destinations];
        fixed int _absLeft[Destinations];
        /// <summary>Bit d is set while destination d has an absolute value.</summary>
        uint _absMask;
        fixed float _ownValues[SubtractiveParameters.Count];
        fixed float _pendingAbs[Destinations];
        uint _pendingAbsMask;
        const uint FactorBits = ((1u << FactorCount) - 1u) << (int)ModDestination.AmpAttack;
        VoiceOffsets _offsets;
        /// <summary>Set while any offset is non-zero or moving; clear, the voice skips them (phase 4 plan §5.2).</summary>
        bool _offsetsOn;
        /// <summary>Offsets sent to the note waiting for this slot; it starts with them in force.</summary>
        fixed float _pendingOffsets[OffsetCount];
        bool _pendingHasOffsets;

        // Published state (phase 4, M5): the last update's sounding pitch and cutoff, the frame of the
        // note's first sample, and the peak of the slot's signal since the host last took it.
        float _soundingPitch, _cutoffHz;
        long _startFrame;
        float _peak;
        /// <summary>The engine frame of the first sample of the render in progress.</summary>
        long _renderFrame;
        /// <summary>Where the voice records what happens to its notes (phase 4, M6), and its slot; null in a voice made alone.</summary>
        VoiceEventSink* _sink;
        int _slot;

        /// <summary>Time for a note expression to reach a new value.</summary>
        public const float ExpressionSeconds = 0.02f;

        public bool IsActive => _active;
        /// <summary>Identifier of the note in the slot, also while it fades after a steal; -1 when free.</summary>
        internal int SlotNoteId => _active ? _id : -1;
        /// <summary>Identifier of the note sounding, -1 when free or stolen.</summary>
        public int Id => _active && !_fading ? _id : -1;
        public long Age => _age;
        public bool IsFading => _fading;
        public bool HasPending => _hasPending;
        public int PendingId => _hasPending ? _pendingId : -1;
        internal long PendingAge => _pendingAge;
        public EnvelopeStage AmpStage => _amp.Stage;
        /// <summary>Released or finished: the first choice when stealing.</summary>
        public bool IsReleased => _amp.Stage == EnvelopeStage.Release || _amp.Stage == EnvelopeStage.Idle;
        /// <summary>Current (smoothed) value of an expression of the note.</summary>
        public float Expression(NoteExpression expression) => expression == NoteExpression.X ? _expressionX.Value : _expressionY.Value;
        public float Pan => _pan;
        /// <summary>Unison voices of the sounding note.</summary>
        public int Unison => _unison;
        /// <summary>Whether any per-voice offset is non-zero or moving (phase 4, M3).</summary>
        public bool HasOffsets => _offsetsOn;
        /// <summary>Whether any stage factor of the note is not 0 (sound phase 6).</summary>
        public bool HasStageFactors => _factorsOn;
        /// <summary>Whether the note holds any absolute value (sound phase 6, M5).</summary>
        public bool HasAbsoluteValues => _absMask != 0;

        /// <summary>The note's absolute value of a destination (sound phase 6, M5); false when it follows the patch.</summary>
        public bool TryGetAbsolute(ModDestination destination, out float value)
        {
            int d = (int)destination;
            value = 0f;
            if (d <= 0 || d >= Destinations || (_absMask & (1u << d)) == 0) return false;
            value = _absValue[d];
            return true;
        }

        /// <summary>The amplitude envelope as the note plays it (sound phase 6; tests and graphs).</summary>
        public AdsrEnvelope AmpEnvelope => _amp;
        /// <summary>The filter envelope as the note plays it (sound phase 6).</summary>
        public AdsrEnvelope FilterEnvelope => _filterEnvelope;

        /// <summary>The current value of the note's offset on a destination, in its real unit (phase 4, M3); 0 for None.</summary>
        public float Offset(ModDestination destination)
        {
            int k = (int)destination - 1;
            if (k < 0 || k >= OffsetCount) return 0f;
            fixed (LinearSmoother* o = &_offsets.o0) return o[k].Value;
        }

        /// <summary>
        /// The range an offset on <paramref name="destination"/> is clamped to when it is sent (phase 4
        /// plan §5.2): pitch ±96 semitones, oscillator 2 pitch ±48, pulse width ±0.49, the levels and
        /// resonance ±1, cutoff ±10 octaves, level −1..1, pan ±2; since sound phase 6 a stage time
        /// ±6 octaves and a peak ±1.
        /// </summary>
        public static void OffsetLimits(ModDestination destination, out float min, out float max)
        {
            float m;
            switch (destination)
            {
                case ModDestination.Pitch: m = 96f; break;
                case ModDestination.Osc2Pitch: m = 48f; break;
                case ModDestination.PulseWidth: m = 0.49f; break;
                case ModDestination.Cutoff: m = 10f; break;
                case ModDestination.Pan: m = 2f; break;
                case ModDestination.None: m = 0f; break;
                case ModDestination.AmpAttack:
                case ModDestination.AmpDecay:
                case ModDestination.AmpRelease:
                case ModDestination.FilterAttack:
                case ModDestination.FilterDecay:
                case ModDestination.FilterRelease: m = BreakpointEnvelope.MaxTimeOctaves; break;
                default: m = 1f; break;
            }
            min = -m;
            max = m;
        }

        /// <summary>Oscillator 1's phase increment in part <paramref name="part"/>, as the next sample will use it (tests, phase 3 M16).</summary>
        internal float Increment1(int part)
        {
            if (_lanes) return _osc1x4.increment[part];
            fixed (UnisonPart* parts = &_part0) return parts[part].osc1.phasor.increment;
        }

        /// <summary>
        /// Where unison voice <paramref name="k"/> of <paramref name="n"/> sits, -1..1: its detune is
        /// this times the detune setting and its pan offset this times the spread. 0 for one voice.
        /// </summary>
        public static float UnisonFactor(int k, int n) => n <= 1 ? 0f : 2f * k / (n - 1) - 1f;

        /// <summary>The noise seed of unison voice <paramref name="k"/> of a slot; voice 0 keeps the slot's seed.</summary>
        static uint PartSeed(uint noiseSeed, int k) => k == 0 ? noiseSeed : noiseSeed ^ (0x9E3779B9u * (uint)k);

        /// <summary>What the slot is doing, for display (phase 2 plan §7.4). Reads only.</summary>
        public VoiceState State
        {
            get
            {
                VoiceFlags flags = VoiceFlags.None;
                if (_active) flags |= VoiceFlags.Active;
                if (_active && IsReleased) flags |= VoiceFlags.Released;
                if (_fading) flags |= VoiceFlags.Stolen;
                if (_hasPending) flags |= VoiceFlags.Pending;
                return new VoiceState
                {
                    voiceId = _active ? _id : -1,
                    stage = _active ? _amp.Stage : EnvelopeStage.Idle,
                    level = _active ? _amp.Value * _velocity : 0f,
                    pitch = _glide.Value,
                    flags = flags,
                    soundingPitch = _soundingPitch,
                    cutoffHz = _cutoffHz,
                    pan = _pan,
                    velocity = _velocity,
                    startFrame = _startFrame,
                    outputPeak = _peak,
                };
            }
        }

        internal void Init(float sampleRate, float updateRate, uint noiseSeed, VoiceEventSink* sink = null, int slot = 0)
        {
            _sink = sink;
            _slot = slot;
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < SubtractiveSynth.MaxUnison; k++)
                {
                    parts[k].osc1.Init(sampleRate);
                    parts[k].osc2.Init(sampleRate);
                    parts[k].noise.Init(PartSeed(noiseSeed, k));
                    parts[k].svf.Init(sampleRate);
                    parts[k].ladder.Init(sampleRate);
                }
            }
            _ladder4.Init(sampleRate);
            _svf4.Init(sampleRate);
            _osc1x4.Init(sampleRate);
            _osc2x4.Init(sampleRate);
            _unison = 1;
            _unisonGain = 1f;
            _amp.Init(updateRate);
            _filterEnvelope.Init(updateRate);
            _glide.Init(updateRate, 0f, 60f);
            _lfo2.Init(updateRate);
            _lfo2.shape = LfoShape.Sine;
            _expressionX.Init(updateRate, ExpressionSeconds, 0f);
            _expressionY.Init(updateRate, ExpressionSeconds, 0f);
            _fadeFrames = math.max(1, (int)math.round(SubtractiveSynth.StealFadeSeconds * sampleRate));
            fixed (LinearSmoother* o = &_offsets.o0)
                for (int k = 0; k < OffsetCount; k++) o[k].Init(updateRate, 0f, 0f);
            Reset();
        }

        /// <summary>Every offset to <paramref name="values"/> (null: 0), in force at once.</summary>
        void ResetOffsets(float* values)
        {
            bool any = false;
            fixed (LinearSmoother* o = &_offsets.o0)
            {
                for (int k = 0; k < OffsetCount; k++)
                {
                    float v = values != null ? values[k] : 0f;
                    o[k].Reset(v);
                    any |= v != 0f;
                }
            }
            _offsetsOn = any;
        }

        /// <summary>The slot's peak since the last call, which clears it (the host, at the end of each block; phase 4, M5).</summary>
        internal float TakePeak()
        {
            float p = _peak;
            _peak = 0f;
            return p;
        }

        /// <summary>Records a voice event for this slot (phase 4, M6).</summary>
        internal void Emit(VoiceEventKind kind, long frame, int id, float value0 = 0f, float value1 = 0f, int other = -1)
        {
            if (_sink != null) _sink->Add(VoiceEvent.Make(kind, frame, id, _slot, value0, value1, other));
        }

        /// <summary>Records the engine frame of the note's first sample (the synthesizer, at a note start; phase 4, M5).</summary>
        internal void MarkStart(long frame) => _startFrame = frame;

        /// <summary>Silences the voice at once and clears its filter states.</summary>
        internal void Reset()
        {
            _active = false;
            _peak = 0f;
            _fading = false;
            _hasPending = false;
            _id = -1;
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < SubtractiveSynth.MaxUnison; k++)
                {
                    parts[k].svf.Reset();
                    parts[k].ladder.Reset();
                }
            }
            _ladder4.Reset();
            _svf4.Reset();
            _amp.Reset();
            _filterEnvelope.Reset();
            _ampFrom = _ampTo = 0f;
            ResetOffsets(null);
            ClearFactors();
            _absMask = 0;
            _pendingAbsMask = 0;
        }

        void ClearFactors()
        {
            for (int k = 0; k < FactorCount; k++) _factor[k] = 0f;
            _factorsOn = false;
            _lfo2Last = 0f;
        }

        /// <param name="x">, <paramref name="y"/>: expressions sent while the note waited for a steal fade; the note starts at 0 and moves to them.</param>
        internal void Start(int id, float pitch, float velocity, long age, float glideFrom, float* values, float updateRate, float x = 0f, float y = 0f)
        {
            _lfo2.Reset();
            _expressionX.Reset(0f);
            _expressionY.Reset(0f);
            if (x != 0f) _expressionX.SetTarget(x);
            if (y != 0f) _expressionY.SetTarget(y);
            _active = true;
            _fading = false;
            _hasPending = false;
            _id = id;
            _age = age;
            _velocity = math.saturate(velocity);
            // The unison count is read when the note starts; detune and spread follow their parameters.
            _unison = math.clamp((int)math.round(values[(int)SubtractiveParam.UnisonVoices]), 1, SubtractiveSynth.MaxUnison);
            _unisonGain = _unison == 1 ? 1f : math.rsqrt(_unison);
            _lanes = _unison > 1 && !scalarParts;
            _ladder4.Reset();
            _svf4.Reset();
            _laneUsed = new int4(0, 1, 2, 3) < _unison;
            // Voice k starts k / n of a cycle along, as the parts' own oscillators below.
            float4 lanePhase = math.select(float4.zero, new float4(0f, 1f, 2f, 3f) / _unison, _laneUsed);
            _osc1x4.Reset(lanePhase);
            _osc2x4.Reset(lanePhase);
            ReadEnvelopeParameters(values);
            _amp.Reset();
            _amp.GateOn();
            _filterEnvelope.Reset();
            _filterEnvelope.GateOn();
            _glide.Init(updateRate, values[(int)SubtractiveParam.GlideSeconds], glideFrom);
            _glide.SetTarget(pitch);
            _ampFrom = _ampTo = 0f;
            _pan = 0f;
            _soundingPitch = glideFrom;
            _cutoffHz = values[(int)SubtractiveParam.CutoffHz];
            // A note starts with every offset at 0 (phase 4 plan §5.2); a waiting note's are set after.
            ResetOffsets(null);
            ClearFactors();
            _absMask = 0;
            _rampPitch = _rampWidth = _rampCutoff = false;
            _rampFresh = true;
            float spread = values[(int)SubtractiveParam.UnisonSpread];
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    // Voice k starts its oscillators k / n of a cycle along, so the sum is deterministic.
                    float phase = k / (float)_unison;
                    parts[k].osc1.Reset(phase);
                    parts[k].osc2.Reset(phase);
                    parts[k].svf.Reset();
                    parts[k].ladder.Reset();
                    PanGains(_pan + spread * UnisonFactor(k, _unison), out parts[k].leftTo, out parts[k].rightTo);
                    parts[k].leftFrom = parts[k].leftTo;
                    parts[k].rightFrom = parts[k].rightTo;
                }
            }
            _untilUpdate = 0;
        }

        /// <summary>Fades this voice out over <see cref="SubtractiveSynth.StealFadeSeconds"/>, then starts the given note in this slot.</summary>
        internal void Steal(int id, float pitch, float velocity, long age, float glideFrom)
        {
            if (!_fading)
            {
                _fading = true;
                _fadeRemaining = _fadeFrames;
            }
            SetPending(id, pitch, velocity, age, glideFrom);
        }

        /// <summary>Fades this voice out over <see cref="SubtractiveSynth.StealFadeSeconds"/>; the slot is free afterwards (phase 3, M11).</summary>
        internal void Fade()
        {
            if (_fading) return;
            _fading = true;
            _fadeRemaining = _fadeFrames;
        }

        internal void SetPending(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _hasPending = true;
            _pendingId = id;
            _pendingPitch = pitch;
            _pendingVelocity = velocity;
            _pendingAge = age;
            _pendingGlideFrom = glideFrom;
            _pendingX = _pendingY = 0f;
            for (int k = 0; k < OffsetCount; k++) _pendingOffsets[k] = 0f;
            _pendingHasOffsets = false;
            _pendingAbsMask = 0;
        }

        /// <summary>
        /// Moves the offset of <paramref name="destination"/> (a <see cref="ModDestination"/>) on the note
        /// with this identifier to <paramref name="value"/>, clamped to <see cref="OffsetLimits"/>, over
        /// <paramref name="updates"/> control updates (phase 4 plan §5.2, M3). A sounding note takes it
        /// on its ramp, release included; a note waiting for this slot keeps it and starts with it in
        /// force. False when neither has this identifier.
        /// </summary>
        internal bool SetOffset(int id, int destination, float value, int updates)
        {
            int k = destination - 1;
            if (k < 0 || k >= OffsetCount) return false;
            OffsetLimits((ModDestination)destination, out float min, out float max);
            value = math.clamp(value, min, max);
            bool matched = false;
            if (_active && !_fading && _id == id)
            {
                fixed (LinearSmoother* o = &_offsets.o0) o[k].SetTargetOver(value, updates);
                _offsetsOn = true;
                matched = true;
            }
            if (_hasPending && _pendingId == id)
            {
                _pendingOffsets[k] = value;
                _pendingHasOffsets = true;
                matched = true;
            }
            return matched;
        }

        /// <summary>
        /// Gives the note with this identifier its own base value of <paramref name="destination"/>
        /// (sound phase 6, M5, D9), in the unit of the parameter it replaces
        /// (<see cref="SubtractiveParameters.BaseParameter"/>; a gain for <c>Level</c>, −1..1 for
        /// <c>Pan</c>), clamped, reached over <paramref name="updates"/> control updates from the
        /// value in force; NaN returns the note to the patch at the next update. Routes and offsets
        /// still add to it. A note waiting for a steal fade keeps it. False when no note matches.
        /// </summary>
        internal bool SetValue(int id, int destination, float value, int updates, float* values)
        {
            if (destination <= 0 || destination >= Destinations) return false;
            bool clear = math.isnan(value);
            var d = (ModDestination)destination;
            if (!clear) value = SubtractiveParameters.ClampAbsolute(d, value);
            uint bit = 1u << destination;
            bool matched = false;
            if (_active && !_fading && _id == id)
            {
                if (clear) _absMask &= ~bit;
                else
                {
                    if ((_absMask & bit) == 0)
                        _absValue[destination] = d == ModDestination.Pitch ? _glide.Value
                            : SubtractiveParameters.BaseParameter(d, out SubtractiveParam p) ? values[(int)p]
                            : SubtractiveParameters.ConstantBase(d);
                    int n = math.max(1, updates);
                    _absTarget[destination] = value;
                    _absStep[destination] = (value - _absValue[destination]) / n;
                    _absLeft[destination] = n;
                    _absMask |= bit;
                }
                matched = true;
            }
            if (_hasPending && _pendingId == id)
            {
                if (clear) _pendingAbsMask &= ~bit;
                else
                {
                    _pendingAbs[destination] = value;
                    _pendingAbsMask |= bit;
                }
                matched = true;
            }
            return matched;
        }

        void AdvanceAbsolutes()
        {
            if (_absMask == 0) return;
            for (int d = 1; d < Destinations; d++)
            {
                if (_absLeft[d] <= 0) continue;
                _absValue[d] += _absStep[d];
                if (--_absLeft[d] == 0) _absValue[d] = _absTarget[d];
            }
        }

        bool HasAbsolute(ModDestination d) => (_absMask & (1u << (int)d)) != 0;

        /// <summary>The value an absolute destination without a parameter adds to the offsets: its value less its constant base.</summary>
        float AbsoluteDelta(ModDestination d) => HasAbsolute(d) ? _absValue[(int)d] - SubtractiveParameters.ConstantBase(d) : 0f;

        /// <summary>Sets an expression of the note with this identifier, sounding or waiting for a steal fade.</summary>
        internal void SetExpression(int id, int expression, float value)
        {
            value = math.clamp(value, -1f, 1f);
            if (_active && !_fading && _id == id)
            {
                if (expression == (int)NoteExpression.X) _expressionX.SetTarget(value);
                else if (expression == (int)NoteExpression.Y) _expressionY.SetTarget(value);
            }
            if (_hasPending && _pendingId == id)
            {
                if (expression == (int)NoteExpression.X) _pendingX = value;
                else if (expression == (int)NoteExpression.Y) _pendingY = value;
            }
        }

        /// <summary>Releases the note with this identifier, or cancels it if it is waiting for a steal fade.</summary>
        /// <summary>Releases the note with this identifier; cancels it if it waits for this slot. True when a sounding note went into release (phase 4, M6).</summary>
        internal bool NoteOff(int id)
        {
            if (_hasPending && _pendingId == id) _hasPending = false;
            if (!_active || _fading || _id != id) return false;
            bool released = !IsReleased;
            Release();
            return released;
        }

        /// <summary>True when a sounding note went into release (phase 4, M6).</summary>
        internal bool AllNotesOff()
        {
            _hasPending = false;
            if (!_active || _fading) return false;
            bool released = !IsReleased;
            Release();
            return released;
        }

        void Release()
        {
            _amp.GateOff();
            _filterEnvelope.GateOff();
        }

        void ReadEnvelopeParameters(float* values)
        {
            _amp.attackSeconds = values[(int)SubtractiveParam.AmpAttack];
            _amp.decaySeconds = values[(int)SubtractiveParam.AmpDecay];
            _amp.sustainLevel = values[(int)SubtractiveParam.AmpSustain];
            _amp.releaseSeconds = values[(int)SubtractiveParam.AmpRelease];
            _filterEnvelope.attackSeconds = values[(int)SubtractiveParam.FilterAttack];
            _filterEnvelope.decaySeconds = values[(int)SubtractiveParam.FilterDecay];
            _filterEnvelope.sustainLevel = values[(int)SubtractiveParam.FilterSustain];
            _filterEnvelope.releaseSeconds = values[(int)SubtractiveParam.FilterRelease];
        }

        /// <summary>
        /// Balance law (phase 2 plan §7.7): both gains are 1 at the centre; towards a side, the
        /// other channel falls linearly to 0 at the far end. <paramref name="pan"/> is clamped to -1..1.
        /// </summary>
        public static void PanGains(float pan, out float left, out float right)
        {
            pan = math.clamp(pan, -1f, 1f);
            left = math.min(1f, 1f - pan);
            right = math.min(1f, 1f + pan);
        }

        static float MidiToHz(float pitch) => 440f * math.exp2((pitch - 69f) * (1f / 12f));

        /// <summary>Sum of the active modulation slots' contributions, per destination, in units of amount.</summary>
        struct ModOffsets
        {
            public float pitch, osc2Pitch, pulseWidth, osc1Level, osc2Level, noiseLevel, cutoff, resonance, level, pan;

            public void Add(ModDestination destination, float m)
            {
                switch (destination)
                {
                    case ModDestination.Pitch: pitch += m; break;
                    case ModDestination.Osc2Pitch: osc2Pitch += m; break;
                    case ModDestination.PulseWidth: pulseWidth += m; break;
                    case ModDestination.Osc1Level: osc1Level += m; break;
                    case ModDestination.Osc2Level: osc2Level += m; break;
                    case ModDestination.NoiseLevel: noiseLevel += m; break;
                    case ModDestination.Cutoff: cutoff += m; break;
                    case ModDestination.Resonance: resonance += m; break;
                    case ModDestination.Level: level += m; break;
                    case ModDestination.Pan: pan += m; break;
                }
            }
        }

        float SourceValue(ModSource source, float* values, float basePitch, float ampEnvelope, float filterEnvelope,
            float lfo, float lfo2, float noteX, float noteY)
        {
            switch (source)
            {
                case ModSource.Velocity: return _velocity;
                case ModSource.Key: return (basePitch - 60f) * (1f / 60f);
                case ModSource.AmpEnvelope: return ampEnvelope;
                case ModSource.FilterEnvelope: return filterEnvelope;
                case ModSource.Lfo1: return lfo;
                case ModSource.Lfo2: return lfo2;
                case ModSource.NoteX: return noteX;
                case ModSource.NoteY: return noteY;
                case ModSource.ModWheel: return values[(int)SubtractiveParam.ModWheel];
                case ModSource.Macro1: return values[(int)SubtractiveParam.Macro1];
                case ModSource.Macro2: return values[(int)SubtractiveParam.Macro2];
                case ModSource.Macro3: return values[(int)SubtractiveParam.Macro3];
                case ModSource.Macro4: return values[(int)SubtractiveParam.Macro4];
                default: return 0f;
            }
        }

        static float Clamped(SubtractiveParam p, float value) => SubtractiveParameters.Spec(p).Clamp(value);

        /// <summary>The amplitude envelope's peak factor this update, within ±1 (sound phase 6).</summary>
        float AmpPeak => math.clamp(_factor[(int)ModDestination.AmpPeak - 1 - FirstFactorOffset], -1f, 1f);

        static bool IsFactor(ModDestination d) => d >= ModDestination.AmpAttack && d <= ModDestination.FilterPeak;

        /// <summary>
        /// Whether a slot of the patch reaches a stage factor (sound phase 6), set by the synth before
        /// each render from <see cref="SubtractiveParameters.AnySlotReachesAFactor"/>, so that the
        /// voices of a patch without one do not each look.
        /// </summary>
        internal bool factorSlots;

        /// <summary>
        /// The stage factors of this update (sound phase 6, M4): each factor's offset plus the slots
        /// that reach it, in its real unit, set on the two envelopes before they advance. Sources are
        /// read before anything advances: velocity, key, LFO 1 and the macros are this update's; the
        /// envelopes, LFO 2 and the expressions the last update's. With none, nothing is computed.
        /// </summary>
        void UpdateStageFactors(float* values, float basePitch, float lfo, bool offsets)
        {
            // Whether a slot reaches a factor is the patch's: the synth finds it once per control block.
            bool routed = factorSlots;
            bool offsetted = (_absMask & FactorBits) != 0;
            if (offsets)
                fixed (LinearSmoother* o = &_offsets.o0)
                    for (int k = 0; k < FactorCount && !offsetted; k++) offsetted = o[FirstFactorOffset + k].Value != 0f;
            if (!routed && !offsetted)
            {
                if (!_factorsOn) return;
                _amp.SetTimeScales(0f, 0f, 0f);
                _filterEnvelope.SetTimeScales(0f, 0f, 0f);
                for (int k = 0; k < FactorCount; k++) _factor[k] = 0f;
                _factorsOn = false;
                return;
            }
            fixed (LinearSmoother* o = &_offsets.o0)
                for (int k = 0; k < FactorCount; k++) _factor[k] = offsets ? o[FirstFactorOffset + k].Value : 0f;
            // An absolute stage factor is the note's base in place of the patch's 0 (phase 6, M5).
            if ((_absMask & FactorBits) != 0)
                for (int k = 0; k < FactorCount; k++)
                    if ((_absMask & (1u << ((int)ModDestination.AmpAttack + k))) != 0) _factor[k] += _absValue[(int)ModDestination.AmpAttack + k];
            if (routed)
            {
                float ampEnvelope = _amp.Value, filterEnvelope = _filterEnvelope.Value;
                float noteX = _expressionX.Value, noteY = _expressionY.Value;
                for (int k = 0; k < SubtractiveParameters.ModSlots; k++)
                {
                    int p = (int)SubtractiveParam.Mod1Source + 3 * k;
                    var source = (ModSource)(int)values[p];
                    var destination = (ModDestination)(int)values[p + 1];
                    if (source == ModSource.None || !IsFactor(destination)) continue;
                    float m = values[p + 2] * SourceValue(source, values, basePitch, ampEnvelope, filterEnvelope, lfo, _lfo2Last, noteX, noteY);
                    var scale = (ModSource)(int)values[(int)SubtractiveParam.Mod1Scale + k];
                    if (scale != ModSource.None) m *= SourceValue(scale, values, basePitch, ampEnvelope, filterEnvelope, lfo, _lfo2Last, noteX, noteY);
                    _factor[(int)destination - 1 - FirstFactorOffset] += m * SubtractiveParameters.DestinationScale(destination, out _);
                }
            }
            bool any = false;
            for (int k = 0; k < FactorCount; k++) any |= _factor[k] != 0f;
            _amp.SetTimeScales(_factor[0], _factor[1], _factor[2]);
            _filterEnvelope.SetTimeScales(_factor[4], _factor[5], _factor[6]);
            _factorsOn = any;
        }

        /// <summary>
        /// Control-rate update: envelopes, the note's sources, the modulation slots (phase 2 plan
        /// §7.8), then pitch, shapes, levels, pan and filter coefficients. With no active slot the
        /// arithmetic is phase 1's exactly, so the golden renders hold.
        /// </summary>
        void Update(float* values, float lfo)
        {
            AdvanceAbsolutes();
            if (_absMask == 0)
            {
                UpdateWith(values, lfo);
                return;
            }
            fixed (float* own = _ownValues)
            {
                // The note's own parameters: the patch's, with its absolute values over the ones they replace (phase 6, M5).
                for (int p = 0; p < SubtractiveParameters.Count; p++) own[p] = values[p];
                for (int d = 1; d < Destinations; d++)
                    if ((_absMask & (1u << d)) != 0 && SubtractiveParameters.BaseParameter((ModDestination)d, out SubtractiveParam p))
                        own[(int)p] = _absValue[d];
                UpdateWith(own, lfo);
            }
        }

        void UpdateWith(float* values, float lfo)
        {
            // Per-voice offsets (phase 4, M3), in real units, advanced only while one is set; since
            // sound phase 6 before anything reads them, since the stage factors are worked out before
            // the envelopes advance. One that moved at this update ramps its destination across the
            // block as a slot does (M16).
            bool offsets = _offsetsOn;
            bool offsetPitch = false, offsetWidth = false, offsetCutoff = false;
            if (offsets)
            {
                bool any = false;
                fixed (LinearSmoother* o = &_offsets.o0)
                {
                    for (int k = 0; k < OffsetCount; k++)
                    {
                        float before = o[k].Value;
                        float v = o[k].Next();
                        any |= v != 0f || o[k].IsMoving;
                        if (v == before) continue;
                        var d = (ModDestination)(k + 1);
                        offsetPitch |= d == ModDestination.Pitch || d == ModDestination.Osc2Pitch;
                        offsetWidth |= d == ModDestination.PulseWidth;
                        offsetCutoff |= d == ModDestination.Cutoff;
                    }
                }
                _offsetsOn = any;
            }

            float basePitch = _glide.Next();
            // An absolute pitch replaces the note's, glide included (phase 6, M5).
            if (_absMask != 0 && HasAbsolute(ModDestination.Pitch)) basePitch = _absValue[(int)ModDestination.Pitch];
            ReadEnvelopeParameters(values);
            UpdateStageFactors(values, basePitch, lfo, offsets);
            _ampFrom = _ampTo;
            float ampEnvelope = _amp.Next();
            float filterEnvelope = _filterEnvelope.Next();
            // The filter envelope's peak factor scales it wherever it goes (phase 6); the amplitude's is added to Level.
            if (_factorsOn) filterEnvelope *= StageFactors.PeakGain(_factor[(int)ModDestination.FilterPeak - 1 - FirstFactorOffset]);
            _lfo2.SetRate(values[(int)SubtractiveParam.Lfo2RateHz]);
            float lfo2 = _lfo2.Next();
            _lfo2Last = lfo2;
            float noteX = _expressionX.Next();
            float noteY = _expressionY.Next();

            ModOffsets mod = default;
            bool modulated = false, pitchRouted = false, widthRouted = false, cutoffRouted = false;
            for (int k = 0; k < SubtractiveParameters.ModSlots; k++)
            {
                int p = (int)SubtractiveParam.Mod1Source + 3 * k;
                var source = (ModSource)(int)values[p];
                var destination = (ModDestination)(int)values[p + 1];
                if (source == ModSource.None || destination == ModDestination.None) continue;
                float m = values[p + 2] * SourceValue(source, values, basePitch, ampEnvelope, filterEnvelope, lfo, lfo2, noteX, noteY);
                // The scale source multiplies the contribution (phase 3, M16); None leaves it as it was.
                var scale = (ModSource)(int)values[(int)SubtractiveParam.Mod1Scale + k];
                if (scale != ModSource.None) m *= SourceValue(scale, values, basePitch, ampEnvelope, filterEnvelope, lfo, lfo2, noteX, noteY);
                mod.Add(destination, m);
                modulated = true;
                pitchRouted |= destination == ModDestination.Pitch || destination == ModDestination.Osc2Pitch;
                widthRouted |= destination == ModDestination.PulseWidth;
                cutoffRouted |= destination == ModDestination.Cutoff;
            }
            pitchRouted |= offsetPitch;
            widthRouted |= offsetWidth;
            cutoffRouted |= offsetCutoff;
            bool fresh = _rampFresh;
            _rampFresh = false;
            _rampPitch = pitchRouted && !steppedDestinations && !fresh;
            _rampWidth = widthRouted && !steppedDestinations && !fresh;
            float4 previous1 = _inc1To, previous2 = _inc2To;

            float pitch = basePitch + values[(int)SubtractiveParam.PitchBendSemitones]
                                    + lfo * values[(int)SubtractiveParam.LfoToPitchSemitones];
            float osc2Semitones = values[(int)SubtractiveParam.Osc2Semitones];
            float width = values[(int)SubtractiveParam.PulseWidth];
            _level1 = values[(int)SubtractiveParam.Osc1Level];
            _level2 = values[(int)SubtractiveParam.Osc2Level];
            _levelNoise = values[(int)SubtractiveParam.NoiseLevel];
            float cutoffBase = values[(int)SubtractiveParam.CutoffHz];
            float resonance = values[(int)SubtractiveParam.Resonance];
            _ampTo = ampEnvelope;
            _pan = 0f;
            // Absolute Level and Pan have no parameter: they move the note's gain and pan from their constant bases (phase 6, M5).
            bool absConstant = _absMask != 0 && (HasAbsolute(ModDestination.Level) || HasAbsolute(ModDestination.Pan));
            if (modulated || offsets || absConstant)
            {
                // The slots' sums scaled to real units; with no offset each is the slots' term alone,
                // so the arithmetic of a modulated note is unchanged (phase 4 plan §3, rule 2).
                float dPitch = 24f * mod.pitch, dOsc2 = 24f * mod.osc2Pitch, dWidth = 0.49f * mod.pulseWidth;
                float d1 = mod.osc1Level, d2 = mod.osc2Level, dNoise = mod.noiseLevel;
                float dCutoff = 8f * mod.cutoff, dResonance = mod.resonance, dLevel = mod.level, dPan = mod.pan;
                if (offsets)
                {
                    fixed (LinearSmoother* o = &_offsets.o0)
                    {
                        dPitch += o[0].Value;
                        dOsc2 += o[1].Value;
                        dWidth += o[2].Value;
                        d1 += o[3].Value;
                        d2 += o[4].Value;
                        dNoise += o[5].Value;
                        dCutoff += o[6].Value;
                        dResonance += o[7].Value;
                        dLevel += o[8].Value;
                        dPan += o[9].Value;
                    }
                }
                if (absConstant)
                {
                    dLevel += AbsoluteDelta(ModDestination.Level);
                    dPan += AbsoluteDelta(ModDestination.Pan);
                }
                pitch += dPitch;
                osc2Semitones = Clamped(SubtractiveParam.Osc2Semitones, osc2Semitones + dOsc2);
                width = Clamped(SubtractiveParam.PulseWidth, width + dWidth);
                _level1 = Clamped(SubtractiveParam.Osc1Level, _level1 + d1);
                _level2 = Clamped(SubtractiveParam.Osc2Level, _level2 + d2);
                _levelNoise = Clamped(SubtractiveParam.NoiseLevel, _levelNoise + dNoise);
                cutoffBase = Clamped(SubtractiveParam.CutoffHz, cutoffBase * math.exp2(dCutoff));
                resonance = Clamped(SubtractiveParam.Resonance, resonance + dResonance);
                _ampTo = ampEnvelope * math.max(0f, _factorsOn ? 1f + dLevel + AmpPeak : 1f + dLevel);
                _pan = math.clamp(dPan, -1f, 1f);
            }
            else if (_factorsOn) _ampTo = ampEnvelope * math.max(0f, 1f + AmpPeak);

            var shape1 = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc1Shape];
            var shape2 = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc2Shape];
            if (_lanes)
            {
                _osc1x4.shape = shape1;
                _osc2x4.shape = shape2;
                _osc1x4.SetPulseWidth(width);
                _osc2x4.SetPulseWidth(width);
            }
            float detune = values[(int)SubtractiveParam.UnisonDetuneCents];
            float spread = values[(int)SubtractiveParam.UnisonSpread];
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    ref UnisonPart u = ref parts[k];
                    float factor = UnisonFactor(k, _unison);
                    // Voice k is detuned by detune x factor cents; at one voice the factor is 0 and the pitch is exact.
                    float partPitch = pitch + 0.01f * detune * factor;
                    float hz1 = MidiToHz(partPitch);
                    float hz2 = MidiToHz(partPitch + osc2Semitones + 0.01f * values[(int)SubtractiveParam.Osc2DetuneCents]);
                    if (_lanes)
                    {
                        _osc1x4.SetFrequency(k, hz1);
                        _osc2x4.SetFrequency(k, hz2);
                    }
                    else
                    {
                        u.osc1.shape = shape1;
                        u.osc2.shape = shape2;
                        u.osc1.SetPulseWidth(width);
                        u.osc2.SetPulseWidth(width);
                        u.osc1.SetFrequency(hz1);
                        u.osc2.SetFrequency(hz2);
                        _inc1To[k] = u.osc1.phasor.increment;
                        _inc2To[k] = u.osc2.phasor.increment;
                    }
                    u.leftFrom = u.leftTo;
                    u.rightFrom = u.rightTo;
                    PanGains(_pan + spread * factor, out u.leftTo, out u.rightTo);
                    // An offset in force when the note starts is in force from its first sample (phase 4
                    // plan §5.2): no glide from the centre. Without offsets nothing changes (rule 2).
                    if (fresh && offsets)
                    {
                        u.leftFrom = u.leftTo;
                        u.rightFrom = u.rightTo;
                    }
                }
            }
            if (_lanes)
            {
                _inc1To = _osc1x4.increment;
                _inc2To = _osc2x4.increment;
            }
            // The ramps start from the last block's targets, where the previous ramp ended.
            _inc1From = _rampPitch ? previous1 : _inc1To;
            _inc2From = _rampPitch ? previous2 : _inc2To;
            _widthFrom = _rampWidth ? _widthTo : width;
            _widthTo = width;
            if (!_amp.IsActive && _ampFrom == 0f && !_fading)
            {
                _active = false;
                return;
            }

            var type = (SynthFilterType)(int)values[(int)SubtractiveParam.FilterType];
            bool typeChanged = type != _filterType;
            SynthFilterType previousType = _filterType;
            _filterType = type;
            float octaves = filterEnvelope * values[(int)SubtractiveParam.FilterEnvOctaves]
                          + lfo * values[(int)SubtractiveParam.LfoToCutoffOctaves]
                          + values[(int)SubtractiveParam.FilterKeyTrack] * (basePitch - 60f) * (1f / 12f);
            float cutoff = cutoffBase * math.exp2(octaves);
            _soundingPitch = pitch;
            _cutoffHz = cutoff;
            bool ladder = type == SynthFilterType.LadderLowPass;
            // The coefficients ramp too while a slot moves the cutoff (phase 3, M16), unless the type just changed.
            _rampCutoff = cutoffRouted && !steppedDestinations && !fresh && !typeChanged;
            float4 previousCoefficients = _coefficientsTo;
            if (_lanes)
            {
                // One set of coefficients for the four lanes: every part of a note has the same.
                if (typeChanged)
                {
                    if (ladder) _ladder4.Reset();
                    else if (previousType == SynthFilterType.LadderLowPass) _svf4.Reset();
                }
                if (ladder)
                {
                    _ladder4.SetCoefficients(cutoff, resonance * LadderFilter.MaxFeedback);
                    _coefficientsTo = _ladder4.Coefficients;
                }
                else
                {
                    _svf4.mode = type == SynthFilterType.SvfBandPass ? SvfMode.BandPass
                               : type == SynthFilterType.SvfHighPass ? SvfMode.HighPass : SvfMode.LowPass;
                    _svf4.SetCoefficients(cutoff, MinQ * math.exp2(resonance * QOctaves));
                    _coefficientsTo = _svf4.Coefficients;
                }
            }
            else
            {
                fixed (UnisonPart* parts = &_part0)
                {
                    for (int k = 0; k < _unison; k++)
                    {
                        ref UnisonPart u = ref parts[k];
                        if (typeChanged)
                        {
                            if (ladder) u.ladder.Reset();
                            else if (previousType == SynthFilterType.LadderLowPass) u.svf.Reset();
                        }
                        if (ladder)
                        {
                            u.ladder.SetCoefficients(cutoff, resonance * LadderFilter.MaxFeedback);
                        }
                        else
                        {
                            u.svf.mode = type == SynthFilterType.SvfBandPass ? SvfMode.BandPass
                                       : type == SynthFilterType.SvfHighPass ? SvfMode.HighPass : SvfMode.LowPass;
                            u.svf.SetCoefficients(cutoff, MinQ * math.exp2(resonance * QOctaves));
                        }
                    }
                    _coefficientsTo = ladder ? parts[0].ladder.Coefficients : parts[0].svf.Coefficients;
                }
            }
            _coefficientsFrom = _rampCutoff ? previousCoefficients : _coefficientsTo;
        }

        /// <summary>
        /// Adds <paramref name="count"/> frames to <paramref name="left"/> and <paramref name="right"/>:
        /// each unison voice's sample times its own channel gains (interpolated over the control
        /// block like the amplitude); writes the note's signal, the sum of its unison voices before
        /// pan, to <paramref name="tap"/> when not null, and keeps its peak (phase 4, M5).
        /// <paramref name="frame"/> is the engine frame of the buffers' first sample.
        /// </summary>
        internal void Render(float* left, float* right, float* tap, int count, float* values, float lfo, float updateRate, long frame)
        {
            // Each loop runs until the end, until the note ends, or until a waiting note starts
            // (which may change the path): then the right loop takes over (phase 3, M14).
            int i = 0;
            _renderFrame = frame;
            while (i < count && _active)
                i = _lanes ? RenderLanes(left, right, tap, i, count, values, lfo, updateRate)
                           : RenderParts(left, right, tap, i, count, values, lfo, updateRate);
        }

        /// <summary>
        /// The per-sample work around the parts: the control update when due, the amplitude ramp
        /// and the steal fade. False when the note ended at the update.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        bool BeginSample(float* values, float lfo, int i, out float ramp, out float amp, out float fade)
        {
            ramp = amp = 0f;
            fade = 1f;
            if (_untilUpdate == 0)
            {
                Update(values, lfo);
                if (!_active)
                {
                    // The update found the envelope finished: this frame is the first silent one (phase 4, M6).
                    Emit(VoiceEventKind.Ended, _renderFrame + i, _id);
                    return false;
                }
                _untilUpdate = SubtractiveSynth.ControlBlockFrames;
            }
            int step = SubtractiveSynth.ControlBlockFrames - _untilUpdate;
            _untilUpdate--;
            ramp = (step + 1) * InvControlBlock;
            if (_rampPitch | _rampWidth | _rampCutoff) ApplyRamps(ramp);
            // Divided by the square root of the unison count; times 1 exactly at one voice.
            amp = (_ampFrom + (_ampTo - _ampFrom) * ramp) * _unisonGain;
            if (_fading)
            {
                _fadeRemaining--;
                fade = _fadeRemaining / (float)_fadeFrames;
            }
            return true;
        }

        /// <summary>
        /// The ramped destinations for this sample (phase 3, M16): phase increments interpolated
        /// linearly (no exponential per sample), the pulse width linearly, the filter's coefficients
        /// linearly (no tangent per sample). At the block's last sample they reach the values
        /// <see cref="Update"/> computed.
        /// </summary>
        void ApplyRamps(float ramp)
        {
            float width = _widthFrom + (_widthTo - _widthFrom) * ramp;
            bool ladder = _filterType == SynthFilterType.LadderLowPass;
            float4 coefficients = _coefficientsFrom + (_coefficientsTo - _coefficientsFrom) * ramp;
            if (_lanes)
            {
                if (_rampCutoff)
                {
                    if (ladder) _ladder4.Coefficients = coefficients;
                    else _svf4.Coefficients = coefficients;
                }
                if (_rampPitch)
                {
                    _osc1x4.increment = _inc1From + (_inc1To - _inc1From) * ramp;
                    _osc2x4.increment = _inc2From + (_inc2To - _inc2From) * ramp;
                }
                if (_rampWidth)
                {
                    _osc1x4.SetPulseWidth(width);
                    _osc2x4.SetPulseWidth(width);
                }
                return;
            }
            float4 inc1 = _inc1From + (_inc1To - _inc1From) * ramp;
            float4 inc2 = _inc2From + (_inc2To - _inc2From) * ramp;
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    if (_rampPitch)
                    {
                        parts[k].osc1.phasor.increment = inc1[k];
                        parts[k].osc2.phasor.increment = inc2[k];
                    }
                    if (_rampWidth)
                    {
                        parts[k].osc1.SetPulseWidth(width);
                        parts[k].osc2.SetPulseWidth(width);
                    }
                    if (_rampCutoff)
                    {
                        if (ladder) parts[k].ladder.Coefficients = coefficients;
                        else parts[k].svf.Coefficients = coefficients;
                    }
                }
            }
        }

        /// <summary>After a sample: the end of a steal fade, which frees the slot or starts the waiting note. True when a note started.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        bool EndSample(float* values, float updateRate, int i)
        {
            if (!_fading || _fadeRemaining != 0) return false;
            _fading = false;
            // The stolen note's fade is over: the next sample is its first silent one (phase 4, M6).
            Emit(VoiceEventKind.Ended, _renderFrame + i + 1, _id);
            if (!_hasPending)
            {
                _active = false;
                return false;
            }
            Start(_pendingId, _pendingPitch, _pendingVelocity, _pendingAge, _pendingGlideFrom, values, updateRate, _pendingX, _pendingY);
            // The waiting note's first sample is the next one.
            _startFrame = _renderFrame + i + 1;
            Emit(VoiceEventKind.Started, _startFrame, _id, _pendingPitch, _velocity);
            if (_pendingHasOffsets)
                fixed (float* pending = _pendingOffsets) ResetOffsets(pending);
            _pendingHasOffsets = false;
            // Absolute values sent to the waiting note are in force from its first sample (phase 6).
            _absMask = _pendingAbsMask;
            for (int d = 1; d < Destinations; d++)
                if ((_absMask & (1u << d)) != 0)
                {
                    _absValue[d] = _absTarget[d] = _pendingAbs[d];
                    _absLeft[d] = 0;
                }
            _pendingAbsMask = 0;
            return true;
        }

        /// <summary>The parts one by one, each through its own filter. Returns the next frame to render.</summary>
        int RenderParts(float* left, float* right, float* tap, int i, int count, float* values, float lfo, float updateRate)
        {
            float peak = _peak;
            fixed (UnisonPart* parts = &_part0)
            {
                for (; i < count; i++)
                {
                    if (!BeginSample(values, lfo, i, out float ramp, out float amp, out float fade)) { _peak = peak; return i; }
                    float sum = 0f;
                    bool ladder = _filterType == SynthFilterType.LadderLowPass;
                    for (int k = 0; k < _unison; k++)
                    {
                        ref UnisonPart u = ref parts[k];
                        float gainLeft = u.leftFrom + (u.leftTo - u.leftFrom) * ramp;
                        float gainRight = u.rightFrom + (u.rightTo - u.rightFrom) * ramp;
                        float x = u.osc1.Next() * _level1 + u.osc2.Next() * _level2 + u.noise.Next() * _levelNoise + AntiDenormal;
                        float y = ladder ? u.ladder.Next(x) : u.svf.Next(x);
                        float s = y * amp * _velocity;
                        if (_fading) s *= fade;
                        left[i] += s * gainLeft;
                        right[i] += s * gainRight;
                        sum += s;
                    }
                    if (tap != null) tap[i] = sum;
                    peak = math.max(peak, math.abs(sum));
                    if (EndSample(values, updateRate, i)) { _peak = peak; return i + 1; }
                    if (!_active) { _peak = peak; return i + 1; }
                }
            }
            _peak = peak;
            return count;
        }

        /// <summary>The parts' inputs in lanes, one filter call for all (phase 3, M14); unused lanes stay 0. Returns the next frame to render.</summary>
        int RenderLanes(float* left, float* right, float* tap, int i, int count, float* values, float lfo, float updateRate)
        {
            float peak = _peak;
            fixed (UnisonPart* parts = &_part0)
            {
                for (; i < count; i++)
                {
                    if (!BeginSample(values, lfo, i, out float ramp, out float amp, out float fade)) { _peak = peak; return i; }
                    bool ladder = _filterType == SynthFilterType.LadderLowPass;
                    float4 noise = float4.zero;
                    for (int k = 0; k < _unison; k++) noise[k] = parts[k].noise.Next();
                    float4 x4 = _osc1x4.Next() * _level1 + _osc2x4.Next() * _level2 + noise * _levelNoise + AntiDenormal;
                    x4 = math.select(float4.zero, x4, _laneUsed);
                    float4 y4 = ladder ? _ladder4.Next(x4) : _svf4.Next(x4);
                    float sum = 0f;
                    for (int k = 0; k < _unison; k++)
                    {
                        ref UnisonPart u = ref parts[k];
                        float gainLeft = u.leftFrom + (u.leftTo - u.leftFrom) * ramp;
                        float gainRight = u.rightFrom + (u.rightTo - u.rightFrom) * ramp;
                        float s = y4[k] * amp * _velocity;
                        if (_fading) s *= fade;
                        left[i] += s * gainLeft;
                        right[i] += s * gainRight;
                        sum += s;
                    }
                    if (tap != null) tap[i] = sum;
                    peak = math.max(peak, math.abs(sum));
                    if (EndSample(values, updateRate, i)) { _peak = peak; return i + 1; }
                    if (!_active) { _peak = peak; return i + 1; }
                }
            }
            _peak = peak;
            return count;
        }
    }
}
