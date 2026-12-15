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

        bool _fading;
        int _fadeRemaining;
        int _fadeFrames;

        bool _hasPending;
        int _pendingId;
        long _pendingAge;
        float _pendingPitch, _pendingVelocity, _pendingGlideFrom;
        float _pendingX, _pendingY;

        /// <summary>Time for a note expression to reach a new value.</summary>
        public const float ExpressionSeconds = 0.02f;

        public bool IsActive => _active;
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
                };
            }
        }

        internal void Init(float sampleRate, float updateRate, uint noiseSeed)
        {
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
            Reset();
        }

        /// <summary>Silences the voice at once and clears its filter states.</summary>
        internal void Reset()
        {
            _active = false;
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
            _amp.Reset();
            _filterEnvelope.Reset();
            _ampFrom = _ampTo = 0f;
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
            ReadEnvelopeParameters(values);
            _amp.Reset();
            _amp.GateOn();
            _filterEnvelope.Reset();
            _filterEnvelope.GateOn();
            _glide.Init(updateRate, values[(int)SubtractiveParam.GlideSeconds], glideFrom);
            _glide.SetTarget(pitch);
            _ampFrom = _ampTo = 0f;
            _pan = 0f;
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

        internal void SetPending(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _hasPending = true;
            _pendingId = id;
            _pendingPitch = pitch;
            _pendingVelocity = velocity;
            _pendingAge = age;
            _pendingGlideFrom = glideFrom;
            _pendingX = _pendingY = 0f;
        }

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
        internal void NoteOff(int id)
        {
            if (_hasPending && _pendingId == id) _hasPending = false;
            if (_active && !_fading && _id == id) Release();
        }

        internal void AllNotesOff()
        {
            _hasPending = false;
            if (_active && !_fading) Release();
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

        /// <summary>
        /// Control-rate update: envelopes, the note's sources, the modulation slots (phase 2 plan
        /// §7.8), then pitch, shapes, levels, pan and filter coefficients. With no active slot the
        /// arithmetic is phase 1's exactly, so the golden renders hold.
        /// </summary>
        void Update(float* values, float lfo)
        {
            float basePitch = _glide.Next();
            ReadEnvelopeParameters(values);
            _ampFrom = _ampTo;
            float ampEnvelope = _amp.Next();
            float filterEnvelope = _filterEnvelope.Next();
            _lfo2.SetRate(values[(int)SubtractiveParam.Lfo2RateHz]);
            float lfo2 = _lfo2.Next();
            float noteX = _expressionX.Next();
            float noteY = _expressionY.Next();

            ModOffsets mod = default;
            bool modulated = false;
            for (int k = 0; k < SubtractiveParameters.ModSlots; k++)
            {
                int p = (int)SubtractiveParam.Mod1Source + 3 * k;
                var source = (ModSource)(int)values[p];
                var destination = (ModDestination)(int)values[p + 1];
                if (source == ModSource.None || destination == ModDestination.None) continue;
                mod.Add(destination, values[p + 2] * SourceValue(source, values, basePitch, ampEnvelope, filterEnvelope, lfo, lfo2, noteX, noteY));
                modulated = true;
            }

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
            if (modulated)
            {
                pitch += 24f * mod.pitch;
                osc2Semitones = Clamped(SubtractiveParam.Osc2Semitones, osc2Semitones + 24f * mod.osc2Pitch);
                width = Clamped(SubtractiveParam.PulseWidth, width + 0.49f * mod.pulseWidth);
                _level1 = Clamped(SubtractiveParam.Osc1Level, _level1 + mod.osc1Level);
                _level2 = Clamped(SubtractiveParam.Osc2Level, _level2 + mod.osc2Level);
                _levelNoise = Clamped(SubtractiveParam.NoiseLevel, _levelNoise + mod.noiseLevel);
                cutoffBase = Clamped(SubtractiveParam.CutoffHz, cutoffBase * math.exp2(8f * mod.cutoff));
                resonance = Clamped(SubtractiveParam.Resonance, resonance + mod.resonance);
                _ampTo = ampEnvelope * math.max(0f, 1f + mod.level);
                _pan = math.clamp(mod.pan, -1f, 1f);
            }

            var shape1 = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc1Shape];
            var shape2 = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc2Shape];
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
                    u.osc1.shape = shape1;
                    u.osc2.shape = shape2;
                    u.osc1.SetPulseWidth(width);
                    u.osc2.SetPulseWidth(width);
                    u.osc1.SetFrequency(MidiToHz(partPitch));
                    u.osc2.SetFrequency(MidiToHz(partPitch + osc2Semitones + 0.01f * values[(int)SubtractiveParam.Osc2DetuneCents]));
                    u.leftFrom = u.leftTo;
                    u.rightFrom = u.rightTo;
                    PanGains(_pan + spread * factor, out u.leftTo, out u.rightTo);
                }
            }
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
            fixed (UnisonPart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    ref UnisonPart u = ref parts[k];
                    if (typeChanged)
                    {
                        if (type == SynthFilterType.LadderLowPass) u.ladder.Reset();
                        else if (previousType == SynthFilterType.LadderLowPass) u.svf.Reset();
                    }
                    if (type == SynthFilterType.LadderLowPass)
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
            }
        }

        /// <summary>
        /// Adds <paramref name="count"/> frames to <paramref name="left"/> and <paramref name="right"/>:
        /// each unison voice's sample times its own channel gains (interpolated over the control
        /// block like the amplitude); writes the note's signal, the sum of its unison voices before
        /// pan, to <paramref name="tap"/> when not null.
        /// </summary>
        internal void Render(float* left, float* right, float* tap, int count, float* values, float lfo, float updateRate)
        {
            fixed (UnisonPart* parts = &_part0)
            {
                for (int i = 0; i < count; i++)
                {
                    if (_untilUpdate == 0)
                    {
                        Update(values, lfo);
                        if (!_active) return;
                        _untilUpdate = SubtractiveSynth.ControlBlockFrames;
                    }
                    int step = SubtractiveSynth.ControlBlockFrames - _untilUpdate;
                    _untilUpdate--;
                    float ramp = (step + 1) * InvControlBlock;
                    // Divided by the square root of the unison count; times 1 exactly at one voice.
                    float amp = (_ampFrom + (_ampTo - _ampFrom) * ramp) * _unisonGain;
                    float fade = 1f;
                    if (_fading)
                    {
                        _fadeRemaining--;
                        fade = _fadeRemaining / (float)_fadeFrames;
                    }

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

                    if (_fading && _fadeRemaining == 0)
                    {
                        _fading = false;
                        if (_hasPending)
                            Start(_pendingId, _pendingPitch, _pendingVelocity, _pendingAge, _pendingGlideFrom, values, updateRate, _pendingX, _pendingY);
                        else
                            _active = false;
                    }
                    if (!_active) return;
                }
            }
        }
    }
}
