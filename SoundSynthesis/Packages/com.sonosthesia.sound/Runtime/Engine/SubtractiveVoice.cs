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
    /// One voice of <see cref="SubtractiveSynth"/>: osc1 + osc2 + noise into the filter, times the
    /// amplitude envelope and velocity. The voice updates its control values every
    /// <see cref="SubtractiveSynth.ControlBlockFrames"/> frames counted from its own note start,
    /// so a note starts on its exact frame whatever the host block.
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

        PolyBlepOscillator _osc1;
        PolyBlepOscillator _osc2;
        WhiteNoise _noise;
        StateVariableFilter _svf;
        LadderFilter _ladder;
        SynthFilterType _filterType;
        AdsrEnvelope _amp;
        AdsrEnvelope _filterEnvelope;

        float _level1, _level2, _levelNoise;
        int _untilUpdate;
        float _ampFrom, _ampTo;
        /// <summary>Pan in -1..1 (0 for now; stage D modulates it, stage E spreads unison voices).</summary>
        float _pan;
        float _leftFrom, _leftTo, _rightFrom, _rightTo;

        bool _fading;
        int _fadeRemaining;
        int _fadeFrames;

        bool _hasPending;
        int _pendingId;
        long _pendingAge;
        float _pendingPitch, _pendingVelocity, _pendingGlideFrom;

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
            _osc1.Init(sampleRate);
            _osc2.Init(sampleRate);
            _noise.Init(noiseSeed);
            _svf.Init(sampleRate);
            _ladder.Init(sampleRate);
            _amp.Init(updateRate);
            _filterEnvelope.Init(updateRate);
            _glide.Init(updateRate, 0f, 60f);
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
            _svf.Reset();
            _ladder.Reset();
            _amp.Reset();
            _filterEnvelope.Reset();
            _ampFrom = _ampTo = 0f;
        }

        internal void Start(int id, float pitch, float velocity, long age, float glideFrom, float* values, float updateRate)
        {
            _active = true;
            _fading = false;
            _hasPending = false;
            _id = id;
            _age = age;
            _velocity = math.saturate(velocity);
            _osc1.Reset();
            _osc2.Reset();
            _svf.Reset();
            _ladder.Reset();
            ReadEnvelopeParameters(values);
            _amp.Reset();
            _amp.GateOn();
            _filterEnvelope.Reset();
            _filterEnvelope.GateOn();
            _glide.Init(updateRate, values[(int)SubtractiveParam.GlideSeconds], glideFrom);
            _glide.SetTarget(pitch);
            _ampFrom = _ampTo = 0f;
            _pan = 0f;
            PanGains(_pan, out _leftTo, out _rightTo);
            _leftFrom = _leftTo;
            _rightFrom = _rightTo;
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

        /// <summary>Control-rate update: pitch, shapes, levels, envelopes, filter coefficients.</summary>
        void Update(float* values, float lfo)
        {
            float basePitch = _glide.Next();
            float pitch = basePitch + values[(int)SubtractiveParam.PitchBendSemitones]
                                    + lfo * values[(int)SubtractiveParam.LfoToPitchSemitones];
            _osc1.shape = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc1Shape];
            _osc2.shape = (OscillatorShape)(int)values[(int)SubtractiveParam.Osc2Shape];
            float width = values[(int)SubtractiveParam.PulseWidth];
            _osc1.SetPulseWidth(width);
            _osc2.SetPulseWidth(width);
            _osc1.SetFrequency(MidiToHz(pitch));
            _osc2.SetFrequency(MidiToHz(pitch + values[(int)SubtractiveParam.Osc2Semitones]
                                              + 0.01f * values[(int)SubtractiveParam.Osc2DetuneCents]));
            _level1 = values[(int)SubtractiveParam.Osc1Level];
            _level2 = values[(int)SubtractiveParam.Osc2Level];
            _levelNoise = values[(int)SubtractiveParam.NoiseLevel];

            ReadEnvelopeParameters(values);
            _ampFrom = _ampTo;
            _ampTo = _amp.Next();
            _leftFrom = _leftTo;
            _rightFrom = _rightTo;
            PanGains(_pan, out _leftTo, out _rightTo);
            float filterEnvelope = _filterEnvelope.Next();
            if (!_amp.IsActive && _ampFrom == 0f && !_fading)
            {
                _active = false;
                return;
            }

            var type = (SynthFilterType)(int)values[(int)SubtractiveParam.FilterType];
            if (type != _filterType)
            {
                if (type == SynthFilterType.LadderLowPass) _ladder.Reset();
                else if (_filterType == SynthFilterType.LadderLowPass) _svf.Reset();
                _filterType = type;
            }
            float octaves = filterEnvelope * values[(int)SubtractiveParam.FilterEnvOctaves]
                          + lfo * values[(int)SubtractiveParam.LfoToCutoffOctaves]
                          + values[(int)SubtractiveParam.FilterKeyTrack] * (basePitch - 60f) * (1f / 12f);
            float cutoff = values[(int)SubtractiveParam.CutoffHz] * math.exp2(octaves);
            float resonance = values[(int)SubtractiveParam.Resonance];
            if (type == SynthFilterType.LadderLowPass)
            {
                _ladder.SetCoefficients(cutoff, resonance * LadderFilter.MaxFeedback);
            }
            else
            {
                _svf.mode = type == SynthFilterType.SvfBandPass ? SvfMode.BandPass
                          : type == SynthFilterType.SvfHighPass ? SvfMode.HighPass : SvfMode.LowPass;
                _svf.SetCoefficients(cutoff, MinQ * math.exp2(resonance * QOctaves));
            }
        }

        /// <summary>
        /// Adds <paramref name="count"/> frames to <paramref name="left"/> and <paramref name="right"/>,
        /// each sample times its channel's pan gain (interpolated over the control block like the
        /// amplitude); writes the voice's own signal, before pan, to <paramref name="tap"/> when not null.
        /// </summary>
        internal void Render(float* left, float* right, float* tap, int count, float* values, float lfo, float updateRate)
        {
            for (int i = 0; i < count; i++)
            {
                if (_untilUpdate == 0)
                {
                    Update(values, lfo);
                    if (!_active) return;
                    _untilUpdate = SubtractiveSynth.ControlBlockFrames;
                }
                int k = SubtractiveSynth.ControlBlockFrames - _untilUpdate;
                _untilUpdate--;
                float ramp = (k + 1) * InvControlBlock;
                float amp = _ampFrom + (_ampTo - _ampFrom) * ramp;
                float gainLeft = _leftFrom + (_leftTo - _leftFrom) * ramp;
                float gainRight = _rightFrom + (_rightTo - _rightFrom) * ramp;

                float x = _osc1.Next() * _level1 + _osc2.Next() * _level2 + _noise.Next() * _levelNoise + AntiDenormal;
                float y = _filterType == SynthFilterType.LadderLowPass ? _ladder.Next(x) : _svf.Next(x);
                float s = y * amp * _velocity;

                if (_fading)
                {
                    _fadeRemaining--;
                    s *= _fadeRemaining / (float)_fadeFrames;
                    if (_fadeRemaining == 0)
                    {
                        _fading = false;
                        if (_hasPending)
                            Start(_pendingId, _pendingPitch, _pendingVelocity, _pendingAge, _pendingGlideFrom, values, updateRate);
                        else
                            _active = false;
                    }
                }

                left[i] += s * gainLeft;
                right[i] += s * gainRight;
                if (tap != null) tap[i] = s;
                if (!_active) return;
            }
        }
    }
}
