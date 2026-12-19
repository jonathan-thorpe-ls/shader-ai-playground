// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M6). The slot's life (start, steal fade,
// waiting note, voice events, published state) is written again on the model of SubtractiveVoice,
// which is left as it was (plan §3, rule 3); the per-sample loop, the balance, the two filters and
// their serial and parallel mix are new. M7 adds the modulation oscillator (a sine kept as a
// rotating unit vector, the "coupled form" quadrature oscillator, renormalised once a block, as in
// C. Turner, "Recursive discrete-time sinusoidal oscillators", IEEE Signal Processing Magazine,
// 2003 [memory]), ring, phase, position and filter frequency modulation, feedback through a tanh
// and the two inserts; the [5/4] Padé approximant of tan is standard.

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What every slot of one <see cref="WavetableSynth"/> reads; written by the synthesizer.</summary>
    unsafe struct WavetableShared
    {
        public float* values;
        /// <summary><see cref="WavetableParameters.TableSlots"/> descriptors, or null: an oscillator then reads nothing.</summary>
        public WavetableDescriptor* bank;
        public float sampleRate;
        public float updateRate;
        /// <summary>Counts changes to envelope parameters: a voice rereads its envelopes when it differs from its own.</summary>
        public int envelopeVersion;
        /// <summary>
        /// <see cref="WavetableParameters.SourceCount"/> values of the sources every note shares, by
        /// <see cref="WavetableSource"/>: the mod wheel, the macros and the free-running modulators
        /// (M8), written at each global update. The others are 0 here.
        /// </summary>
        public float* globalSources;
    }

    /// <summary>One filter of a note, as its control update set it: the parts share it.</summary>
    struct FilterControl
    {
        public WavetableFilterType type;
        /// <summary>The type changed at this update, or the note just started: the parts clear its state and nothing ramps.</summary>
        public bool cleared;
        /// <summary>The coefficients differ between the block's ends: the parts interpolate them per sample.</summary>
        public bool moving;
        public float4 from, to;
        public float driveFrom, driveTo;
        public float cutoffHz, resonance;
        /// <summary>The cutoff the block starts from: filter FM (M7) computes coefficients per sample from it.</summary>
        public float cutoffFrom;
    }

    /// <summary>Filters that only compute coefficients for a note's filter controls; their states are never used.</summary>
    struct CoefficientScratch
    {
        public StateVariableFilter svf;
        public LadderFilter ladder;
        public DriveFilter drive;
    }

    /// <summary>One filter's state in one unison part: one of each type, the one in use chosen by <see cref="FilterControl.type"/>.</summary>
    unsafe struct FilterState
    {
        const float AntiDenormal = 1e-18f;

        public StateVariableFilter svf;
        public LadderFilter ladder;
        public DriveFilter drive;
        public CombFilter comb;

        public void Init(float sampleRate, float* combBuffer)
        {
            svf.Init(sampleRate);
            ladder.Init(sampleRate);
            drive.Init(sampleRate);
            drive.mode = SvfMode.LowPass;
            comb.Init(combBuffer, sampleRate);
        }

        /// <summary>Clears the state of the type in use (a comb's line only when the comb is used: it is 16 KB).</summary>
        public void Clear(WavetableFilterType type)
        {
            switch (type)
            {
                case WavetableFilterType.LowPass24: ladder.Reset(); break;
                case WavetableFilterType.Drive: drive.Reset(); break;
                case WavetableFilterType.Comb: comb.Reset(); break;
                case WavetableFilterType.Off: break;
                default: svf.Reset(); break;
            }
        }

        /// <summary>At each control update: the coefficients the block ends at (a moving block overwrites them per sample), and the comb's block.</summary>
        public void Begin(ref FilterControl c)
        {
            switch (c.type)
            {
                case WavetableFilterType.Off: break;
                case WavetableFilterType.LowPass24: ladder.Coefficients = c.to; break;
                case WavetableFilterType.Drive:
                    drive.Coefficients = c.to;
                    drive.SetDrive(c.driveTo);
                    break;
                case WavetableFilterType.Comb:
                    comb.SetBlock(c.cutoffHz, c.resonance, WavetableVoice.CombDampHz, c.cleared);
                    break;
                default: svf.Coefficients = c.to; break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(ref FilterControl c, float x, float ramp)
        {
            switch (c.type)
            {
                case WavetableFilterType.Off:
                    return x;
                case WavetableFilterType.LowPass24:
                    if (c.moving) ladder.Coefficients = c.from + (c.to - c.from) * ramp;
                    return ladder.Next(x + AntiDenormal);
                case WavetableFilterType.Drive:
                    if (c.moving) drive.Coefficients = c.from + (c.to - c.from) * ramp;
                    if (c.driveFrom != c.driveTo) drive.SetDrive(c.driveFrom + (c.driveTo - c.driveFrom) * ramp);
                    return drive.Next(x);
                case WavetableFilterType.Comb:
                    return comb.Next(x, ramp);
                default:
                {
                    if (c.moving) svf.Coefficients = c.from + (c.to - c.from) * ramp;
                    svf.Next(x + AntiDenormal, out float low, out float band, out float high);
                    switch (c.type)
                    {
                        case WavetableFilterType.LowPass12: return low;
                        case WavetableFilterType.BandPass: return band;
                        case WavetableFilterType.HighPass: return high;
                        default: return low + high;
                    }
                }
            }
        }

        /// <summary>
        /// tan x for 0 ≤ x ≤ π · 20 kHz / 44.1 kHz: the [5/4] Padé approximant,
        /// x (945 - 105 x² + x⁴) / (945 - 420 x² + 15 x⁴), within 0.02 % up to 1.31 (20 kHz at
        /// 48 kHz) and 0.1 % up to 1.43. The "cheap tangent" of filter FM (plan §5.6, M7).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Tan(float x)
        {
            float x2 = x * x;
            return x * (945f + x2 * (x2 - 105f)) / (945f + x2 * (15f * x2 - 420f));
        }

        /// <summary>
        /// One sample with the cutoff multiplied by <paramref name="scale"/> (filter FM, M7): the
        /// coefficients are computed for this sample from the block's ramped cutoff and resonance.
        /// <paramref name="piOverRate"/> is π / the sample rate.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float NextModulated(ref FilterControl c, float x, float ramp, float scale, float piOverRate)
        {
            if (c.type == WavetableFilterType.Off) return x;
            if (c.type == WavetableFilterType.Comb) return comb.Next(x, ramp, 1f / scale);
            float cutoff = math.clamp((c.cutoffFrom + (c.cutoffHz - c.cutoffFrom) * ramp) * scale, 20f, 20000f);
            float g = Tan(cutoff * piOverRate);
            switch (c.type)
            {
                case WavetableFilterType.LowPass24:
                {
                    float G = g / (1f + g);
                    float k = c.from.z + (c.to.z - c.from.z) * ramp;
                    float G2 = G * G;
                    ladder.Coefficients = new float4(G, 1f - G, k, 1f / (1f + k * G2 * G2));
                    return ladder.Next(x + AntiDenormal);
                }
                case WavetableFilterType.Drive:
                {
                    float k = c.from.x + (c.to.x - c.from.x) * ramp;
                    float a1 = 1f / (1f + g * (g + k));
                    drive.Coefficients = new float4(k, a1, g * a1, g * g * a1);
                    if (c.driveFrom != c.driveTo) drive.SetDrive(c.driveFrom + (c.driveTo - c.driveFrom) * ramp);
                    return drive.Next(x);
                }
                default:
                {
                    float k = c.from.x + (c.to.x - c.from.x) * ramp;
                    float a1 = 1f / (1f + g * (g + k));
                    svf.Coefficients = new float4(k, a1, g * a1, g * g * a1);
                    svf.Next(x + AntiDenormal, out float low, out float band, out float high);
                    switch (c.type)
                    {
                        case WavetableFilterType.LowPass12: return low;
                        case WavetableFilterType.BandPass: return band;
                        case WavetableFilterType.HighPass: return high;
                        default: return low + high;
                    }
                }
            }
        }
    }

    /// <summary>One unison voice of a note: its own oscillators, noise and filter states, and its pan gains.</summary>
    struct WavetablePart
    {
        public WavetableOscillator osc1, osc2, osc3;
        public NoiseColour noise;
        public FilterState filter1, filter2;
        public float leftFrom, leftTo, rightFrom, rightTo;
        /// <summary>The modulation oscillator (M7): a sine kept as a rotating unit vector (cos, sin), and its rotation per sample.</summary>
        public float modCos, modSin, stepCos, stepSin;
        /// <summary>The filters' mix of the last sample, before the amplitude: what feedback returns (M7).</summary>
        public float feedback;
        /// <summary>Each insert's shaper: <c>a</c> on filter 1's path (and wherever one signal passes), <c>b</c> on filter 2's input before the filters.</summary>
        public Shaper insert1a, insert1b, insert2a, insert2b;
    }

    /// <summary>
    /// One note slot of <see cref="WavetableSynth"/> (phase 5 plan §5.6). Per unison part and per
    /// sample: three wavetable oscillators and the coloured noise, each split between filter 1 and
    /// filter 2 by its balance; filter 1's output joins filter 2's input by <c>FilterSerial</c>;
    /// the outputs are mixed by <c>FilterMix</c> (and by <c>FilterSerial</c>, which takes filter 1
    /// out of the mix as it feeds filter 2); then the amplitude (envelope 4, the level and the
    /// velocity) and the part's pan. The note owns the envelopes, the glide and the control
    /// update, every 32 frames from its own start; every value the loop reads ramps across the
    /// block from its last value (rule 5).
    /// </summary>
    public unsafe struct WavetableVoice
    {
        const float InvControlBlock = 1f / WavetableSynth.ControlBlockFrames;
        const float MinQ = 0.70710678f;
        /// <summary>log2(25 / 0.70710678): resonance 1 gives Q 25, as the subtractive synth's filter.</summary>
        const float QOctaves = 5.1438562f;
        /// <summary>The drive filter's input drive is 2^(this × resonance): 1 to 16.</summary>
        const float DriveOctaves = 4f;
        /// <summary>The comb's loop low-pass, fixed.</summary>
        public const float CombDampHz = 12000f;
        /// <summary>Filter FM at amount 1 moves the cutoff this many octaves either way (M7).</summary>
        public const float FilterFmOctaves = 4f;
        /// <summary>Position modulation at amount 1 moves the position this far either way: the whole table from its middle (M7).</summary>
        public const float PositionModDepth = 0.5f;
        /// <summary>An insert fades in over its first tenth of amount, so amount 0 is no insert, sample for sample (as the warps, M3).</summary>
        public const float InsertFadeIn = 0.1f;
        /// <summary>Drive and Fold inserts: the shaper's drive is 2^(this × amount), 1 to 32.</summary>
        public const float InsertDriveOctaves = 5f;
        /// <summary>A Crush insert at amount 1 keeps one sample in 2^this and 16 - <see cref="CrushBitsRange"/> bits.</summary>
        public const float CrushHoldOctaves = 5f;
        public const float CrushBitsRange = 14f;

        // The values the loop ramps per sample, from the last update's to this one's.
        const int MixLevel1 = 0, MixBalance1 = 3, MixNoiseLevel = 6, MixNoiseBalance = 7, MixNoiseColour = 8;
        const int MixFilter1 = 9, MixFilter2 = 10, MixSerial = 11, MixMix = 12, MixAmp = 13;
        // M7: the modulation oscillator's four amounts, feedback, and each insert's drive, wet share, hold and bits.
        const int MixRing = 14, MixPhase = 15, MixPosition = 16, MixFm = 17, MixFeedback = 18, MixFeedbackBalance = 19;
        const int MixInsert1 = 20, MixInsert2 = 24, InsertDrive = 0, InsertWet = 1, InsertHold = 2, InsertBits = 3;
        const int MixCount = 28;

        WavetableShared* _shared;
        int _id;
        bool _active;
        long _age;
        float _velocity;
        LinearSmoother _glide;

        // Four parts, laid out one after the other: reached as an array from _part0.
        WavetablePart _part0;
        WavetablePart _part1;
        WavetablePart _part2;
        WavetablePart _part3;
        int _unison;
        float _unisonGain;

        /// <summary>The amplitude envelope (envelope 4), and envelopes 1 to 3 (M8), laid out one after the other.</summary>
        BreakpointEnvelope _env1;
        BreakpointEnvelope _env2;
        BreakpointEnvelope _env3;
        BreakpointEnvelope _env4;
        int _envelopeVersion;

        // M8: the note's own modulators (used when a modulator is triggered by the note), its
        // expressions, its random value and its per-voice offsets, in each destination's real unit.
        const int Destinations = WavetableParameters.DestinationCount;
        WavetableModulator _modulator0;
        WavetableModulator _modulator1;
        WavetableModulator _modulator2;
        WavetableModulator _modulator3;
        fixed float _modulatorOctaves[4];
        LinearSmoother _expressionX, _expressionY;
        float _noteRandom;
        fixed float _offsetValue[Destinations];
        fixed float _offsetTarget[Destinations];
        fixed float _offsetStep[Destinations];
        fixed int _offsetLeft[Destinations];
        /// <summary>Set while any offset is non-zero or moving; clear, the voice skips them.</summary>
        bool _offsetsOn;
        fixed float _pendingOffsets[Destinations];
        bool _pendingHasOffsets;
        float _pendingX, _pendingY;
        /// <summary>This update's modulation of each destination, routes and offset together, in its real unit (0 when none).</summary>
        fixed float _mod[Destinations];
        float _position;

        // Stage factors (sound phase 6, M3): worked out at each update before the envelopes advance,
        // from the offsets and the routes that reach them, in their real units, six per envelope.
        const int FirstFactor = (int)WavetableParameters.FirstStageFactor;
        const int FactorCount = WavetableParameters.Envelopes * WavetableParameters.StageFactors;
        fixed float _factor[FactorCount];
        /// <summary>Set while any stage factor of the note is not 0; clear, the envelopes run as the patch draws them.</summary>
        bool _factorsOn;
        /// <summary>Each note-triggered modulator's last value: a source of the factors, read before the modulators advance.</summary>
        fixed float _modulatorLast[4];

        // Absolute values (sound phase 6, M5, D9): the note's own base of a destination, in the unit
        // of the parameter it replaces, ramped as an offset is. A note with any works from its own
        // copy of the parameters, the absolute values written in.
        fixed float _absValue[Destinations];
        fixed float _absTarget[Destinations];
        fixed float _absStep[Destinations];
        fixed int _absLeft[Destinations];
        /// <summary>Bit d is set while destination d has an absolute value.</summary>
        ulong _absMask;
        fixed float _ownValues[WavetableParameters.Count];
        fixed float _pendingAbs[Destinations];
        ulong _pendingAbsMask;
        const ulong FactorBits = ((1UL << FactorCount) - 1UL) << FirstFactor;

        /// <summary>Time for a note expression to reach a new value, as the subtractive synth's.</summary>
        public const float ExpressionSeconds = SubtractiveVoice.ExpressionSeconds;

        FilterControl _f1, _f2;
        CoefficientScratch _scratch;
        fixed float _mixFrom[MixCount];
        fixed float _mixTo[MixCount];
        /// <summary>Whether each oscillator (and the noise) sounds in this block: a level above 0 at either end.</summary>
        bool _osc1On, _osc2On, _osc3On, _noiseOn;
        /// <summary>M7, per block: the modulation oscillator runs (an amount above 0 at either end), and which of its amounts and inserts act.</summary>
        bool _modOn, _ringOn, _phaseOn, _positionOn, _fmOn, _feedbackOn, _insert1On, _insert2On;
        int _ringTarget, _phaseTarget, _positionTarget, _fmTarget;
        InsertType _insert1Type, _insert2Type;
        InsertPlace _insert1Place, _insert2Place;
        bool _fresh;
        int _untilUpdate;
        uint _random;

        bool _fading;
        int _fadeRemaining;
        int _fadeFrames;

        bool _hasPending;
        int _pendingId;
        long _pendingAge;
        float _pendingPitch, _pendingVelocity, _pendingGlideFrom;

        float _pan, _soundingPitch, _cutoffHz;
        long _startFrame;
        float _peak;
        long _renderFrame;
        VoiceEventSink* _sink;
        int _slot;

        public bool IsActive => _active;
        internal int SlotNoteId => _active ? _id : -1;
        public int Id => _active && !_fading ? _id : -1;
        public long Age => _age;
        public bool IsFading => _fading;
        public bool HasPending => _hasPending;
        public int PendingId => _hasPending ? _pendingId : -1;
        internal long PendingAge => _pendingAge;
        /// <summary>Released (the amplitude envelope's gate is off) or finished: the first choice when stealing.</summary>
        public bool IsReleased => !_env4.Gate || !_env4.IsActive;
        public int Unison => _unison;
        public float Pan => _pan;
        /// <summary>The amplitude envelope's value, 0..1.</summary>
        public float Envelope => _env4.Value;
        /// <summary>Current (smoothed) value of an expression of the note (M8).</summary>
        public float Expression(NoteExpression expression) => expression == NoteExpression.X ? _expressionX.Value : _expressionY.Value;
        /// <summary>Whether any per-voice offset is non-zero or moving (M8).</summary>
        public bool HasOffsets => _offsetsOn;
        /// <summary>Whether any stage factor of the note is not 0 (sound phase 6).</summary>
        public bool HasStageFactors => _factorsOn;
        /// <summary>Whether the note holds any absolute value (sound phase 6, M5).</summary>
        public bool HasAbsoluteValues => _absMask != 0;

        /// <summary>The note's absolute value of a destination (sound phase 6, M5); false when it follows the patch.</summary>
        public bool TryGetAbsolute(WavetableDestination destination, out float value)
        {
            int d = (int)destination;
            value = 0f;
            if (d <= 0 || d >= Destinations || (_absMask & (1UL << d)) == 0) return false;
            value = _absValue[d];
            return true;
        }

        /// <summary>Envelope <paramref name="k"/> (0-based; 3 is the amplitude's) as the note plays it, its stage factors in it (sound phase 6; tests and the scene's graph).</summary>
        public BreakpointEnvelope EnvelopeOf(int k)
        {
            fixed (BreakpointEnvelope* e = &_env1) return e[math.clamp(k, 0, WavetableParameters.Envelopes - 1)];
        }

        /// <summary>The note's offset on a destination, in its real unit (M8); 0 for None.</summary>
        public float Offset(WavetableDestination destination)
        {
            int d = (int)destination;
            if (d <= 0 || d >= Destinations) return 0f;
            return _offsetValue[d];
        }

        /// <summary>The last update's modulation of a destination, routes and offset together, in its real unit (M8; tests).</summary>
        public float Modulation(WavetableDestination destination)
        {
            int d = (int)destination;
            return d <= 0 || d >= Destinations ? 0f : _mod[d];
        }

        /// <summary>Oscillator <paramref name="osc"/> (0-based) of part <paramref name="part"/>, for tests.</summary>
        internal WavetableOscillator Oscillator(int part, int osc)
        {
            fixed (WavetablePart* parts = &_part0)
                return osc == 0 ? parts[part].osc1 : osc == 1 ? parts[part].osc2 : parts[part].osc3;
        }

        EnvelopeStage Stage
        {
            get
            {
                if (!_active || !_env4.IsActive) return EnvelopeStage.Idle;
                if (!_env4.Gate) return EnvelopeStage.Release;
                int target = _env4.TargetPoint;
                if (target <= 1) return EnvelopeStage.Attack;
                // Waiting at the sustain point reads as Sustain; any other segment as Decay.
                return _env4.Value == _env4.LevelOf(target) ? EnvelopeStage.Sustain : EnvelopeStage.Decay;
            }
        }

        /// <summary>What the slot is doing, for display. Reads only.</summary>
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
                    stage = Stage,
                    level = _active ? _mixTo[MixAmp] : 0f,
                    pitch = _glide.Value,
                    flags = flags,
                    soundingPitch = _soundingPitch,
                    cutoffHz = _cutoffHz,
                    pan = _pan,
                    velocity = _velocity,
                    startFrame = _startFrame,
                    outputPeak = _peak,
                    position = _active ? _position : 0f,
                };
            }
        }

        static uint PartSeed(uint seed, int k) => k == 0 ? seed : seed ^ (0x9E3779B9u * (uint)k);

        /// <param name="noise">A noise colour already measured (its <c>Init</c> runs a long loop): copied and reseeded per part.</param>
        /// <param name="combMemory"><see cref="WavetableSynth.MaxUnison"/> × 2 × <see cref="CombFilter.BufferLength"/> floats.</param>
        internal void Init(WavetableShared* shared, uint seed, in NoiseColour noise, float* combMemory, VoiceEventSink* sink, int slot)
        {
            _shared = shared;
            _sink = sink;
            _slot = slot;
            float sampleRate = shared->sampleRate, updateRate = shared->updateRate;
            int comb = CombFilter.BufferLength;
            fixed (WavetablePart* parts = &_part0)
            {
                for (int k = 0; k < WavetableSynth.MaxUnison; k++)
                {
                    ref WavetablePart p = ref parts[k];
                    p.osc1.Init(sampleRate);
                    p.osc2.Init(sampleRate);
                    p.osc3.Init(sampleRate);
                    p.noise = noise;
                    p.noise.noise.Init(PartSeed(seed, k));
                    p.filter1.Init(sampleRate, combMemory + (2 * k) * comb);
                    p.filter2.Init(sampleRate, combMemory + (2 * k + 1) * comb);
                }
            }
            _scratch.svf.Init(sampleRate);
            _scratch.ladder.Init(sampleRate);
            _scratch.drive.Init(sampleRate);
            _f1.type = _f2.type = WavetableFilterType.Off;
            _env1.Init(updateRate);
            _env2.Init(updateRate);
            _env3.Init(updateRate);
            _env4.Init(updateRate);
            _env4.endsAtZero = true;
            fixed (WavetableModulator* m = &_modulator0)
                for (int k = 0; k < WavetableParameters.Modulators; k++) m[k].Init(updateRate);
            _expressionX.Init(updateRate, ExpressionSeconds, 0f);
            _expressionY.Init(updateRate, ExpressionSeconds, 0f);
            _glide.Init(updateRate, 0f, 60f);
            _fadeFrames = math.max(1, (int)math.round(WavetableSynth.StealFadeSeconds * sampleRate));
            _random = seed * 747796405u + 2891336453u;
            if (_random == 0) _random = 1;
            _unison = 1;
            _unisonGain = 1f;
            Reset();
        }

        internal float TakePeak()
        {
            float p = _peak;
            _peak = 0f;
            return p;
        }

        internal void Emit(VoiceEventKind kind, long frame, int id, float value0 = 0f, float value1 = 0f, int other = -1)
        {
            if (_sink != null) _sink->Add(VoiceEvent.Make(kind, frame, id, _slot, value0, value1, other));
        }

        internal void MarkStart(long frame) => _startFrame = frame;

        /// <summary>Silences the voice at once and clears its filter states.</summary>
        internal void Reset()
        {
            _active = false;
            _peak = 0f;
            _fading = false;
            _hasPending = false;
            _id = -1;
            fixed (WavetablePart* parts = &_part0)
            {
                for (int k = 0; k < WavetableSynth.MaxUnison; k++)
                {
                    parts[k].filter1.Clear(_f1.type);
                    parts[k].filter2.Clear(_f2.type);
                }
            }
            _env1.Reset();
            _env2.Reset();
            _env3.Reset();
            _env4.Reset();
            for (int m = 0; m < MixCount; m++) _mixFrom[m] = _mixTo[m] = 0f;
            ResetOffsets(null);
            for (int d = 0; d < Destinations; d++) _mod[d] = 0f;
            ClearFactors();
            _absMask = 0;
            _pendingAbsMask = 0;
        }

        void ClearFactors()
        {
            for (int k = 0; k < FactorCount; k++) _factor[k] = 0f;
            for (int k = 0; k < WavetableParameters.Modulators; k++) _modulatorLast[k] = 0f;
            _factorsOn = false;
        }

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
        /// Moves the offset of <paramref name="destination"/> (a <see cref="WavetableDestination"/>)
        /// on the note with this identifier to <paramref name="value"/>, clamped to
        /// <see cref="WavetableModulation.OffsetLimits"/>, over <paramref name="updates"/> control
        /// updates (phase 4's rules, plan §5.7). A sounding note takes it on its ramp, release
        /// included; a note waiting for this slot keeps it and starts with it in force. False when
        /// neither has this identifier.
        /// </summary>
        internal bool SetOffset(int id, int destination, float value, int updates)
        {
            if (destination <= 0 || destination >= Destinations) return false;
            WavetableModulation.OffsetLimits((WavetableDestination)destination, out float min, out float max);
            value = math.clamp(value, min, max);
            bool matched = false;
            if (_active && !_fading && _id == id)
            {
                int n = math.max(1, updates);
                _offsetTarget[destination] = value;
                _offsetStep[destination] = (value - _offsetValue[destination]) / n;
                _offsetLeft[destination] = n;
                _offsetsOn = true;
                matched = true;
            }
            if (_hasPending && _pendingId == id)
            {
                _pendingOffsets[destination] = value;
                _pendingHasOffsets = true;
                matched = true;
            }
            return matched;
        }

        /// <summary>
        /// Gives the note with this identifier its own base value of <paramref name="destination"/>
        /// (sound phase 6, M5, D9), in the unit of the parameter it replaces
        /// (<see cref="WavetableModulation.BaseParameters"/>), clamped to its range, reached over
        /// <paramref name="updates"/> control updates from the value in force (the patch's, the
        /// first time); NaN returns the note to the patch at the next update. Routes and offsets
        /// still add to it. A note waiting for this slot keeps it and starts with it in force.
        /// False when neither has this identifier.
        /// </summary>
        internal bool SetValue(int id, int destination, float value, int updates)
        {
            if (destination <= 0 || destination >= Destinations) return false;
            bool clear = math.isnan(value);
            if (!clear) value = WavetableModulation.ClampAbsolute((WavetableDestination)destination, value);
            ulong bit = 1UL << destination;
            bool matched = false;
            if (_active && !_fading && _id == id)
            {
                if (clear) _absMask &= ~bit;
                else
                {
                    if ((_absMask & bit) == 0) _absValue[destination] = BaseValue(destination);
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

        /// <summary>What a destination's base is now without an absolute value: the patch's parameter (the first, for one that reaches several), the note's pitch, or 0 for a stage factor.</summary>
        float BaseValue(int destination)
        {
            var d = (WavetableDestination)destination;
            if (d == WavetableDestination.Pitch) return _glide.Value;
            if (WavetableModulation.BaseParameters(d, out WavetableParam first, out _, out _)) return _shared->values[(int)first];
            return 0f;
        }

        /// <summary>The absolute values advance one update, as the offsets do.</summary>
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

        /// <summary>The note's own parameters: the patch's, with its absolute values written over the parameters they replace.</summary>
        void WriteOwnValues(float* own)
        {
            float* shared = _shared->values;
            for (int p = 0; p < WavetableParameters.Count; p++) own[p] = shared[p];
            for (int d = 1; d < FirstFactor; d++)
            {
                if ((_absMask & (1UL << d)) == 0) continue;
                if (!WavetableModulation.BaseParameters((WavetableDestination)d, out WavetableParam first, out int count, out int stride)) continue;
                for (int k = 0; k < count; k++) own[(int)first + k * stride] = _absValue[d];
            }
        }

        /// <summary>Sets an expression of the note with this identifier, sounding or waiting for this slot.</summary>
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

        /// <summary>What a new note starts from: no offset, no expression, its own random value and note-triggered modulators.</summary>
        void StartModulation()
        {
            ResetOffsets(null);
            ClearFactors();
            _absMask = 0;
            _expressionX.Reset(0f);
            _expressionY.Reset(0f);
            _noteRandom = NoteRandom(_id);
            uint seed = (uint)(_random | 1u);
            fixed (WavetableModulator* m = &_modulator0)
                for (int k = 0; k < WavetableParameters.Modulators; k++)
                {
                    m[k].Restart(seed * (uint)(2 * k + 3));
                    _modulatorOctaves[k] = 0f;
                }
        }

        /// <summary>Envelopes 1 to 4 from their parameters, each started from where it is.</summary>
        void GateOnEnvelopes(float* values)
        {
            fixed (BreakpointEnvelope* e = &_env1)
                for (int k = 0; k < WavetableParameters.Envelopes; k++)
                {
                    ReadEnvelope(k, ref e[k], values);
                    e[k].GateOn();
                }
            _envelopeVersion = _shared->envelopeVersion;
        }

        void GateOffEnvelopes()
        {
            fixed (BreakpointEnvelope* e = &_env1)
                for (int k = 0; k < WavetableParameters.Envelopes; k++) e[k].GateOff();
        }

        /// <summary>xorshift32 (G. Marsaglia, 2003): a free-running oscillator's start phase, 0..1.</summary>
        float Random01()
        {
            uint x = _random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _random = x;
            return (x >> 8) * (1f / 16777216f);
        }

        /// <summary>
        /// The note's random source, -1..1, hashed from the start-phase stream without advancing it
        /// (the PCG output permutation, M. O'Neill, 2014 [memory]), so that a patch with no route
        /// draws the same start phases as before M8.
        /// </summary>
        float NoteRandom(int id)
        {
            uint x = (_random ^ ((uint)id * 2654435769u)) * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x >> 8) * (2f / 16777216f) - 1f;
        }

        /// <summary>Reads envelope <paramref name="e"/> (0-based) from the parameters into <paramref name="env"/>.</summary>
        static void ReadEnvelope(int e, ref BreakpointEnvelope env, float* values)
        {
            int b = (int)WavetableParameters.EnvelopeBase(e);
            env.SetCount((int)values[b]);
            // The parameters number points from 1 and use 0 for none; the envelope numbers them from 0.
            env.SetSustain((int)values[b + 1] - 1);
            env.SetLoop((int)values[b + 2] - 1, (int)values[b + 3] - 1);
            for (int p = 0; p < BreakpointEnvelope.MaxPoints; p++)
            {
                int t = b + WavetableParameters.EnvelopeHeader + 3 * p;
                env.SetPoint(p, values[t], values[t + 1], values[t + 2]);
            }
        }

        /// <summary>Starts a note in this slot, from silence.</summary>
        internal void Start(int id, float pitch, float velocity, long age, float glideFrom)
        {
            float* values = _shared->values;
            _active = true;
            _fading = false;
            _hasPending = false;
            _id = id;
            _age = age;
            _velocity = math.saturate(velocity);
            // The unison count is read when the note starts; detune, spread and position spread follow their parameters.
            _unison = math.clamp((int)math.round(values[(int)WavetableParam.UnisonVoices]), 1, WavetableSynth.MaxUnison);
            _unisonGain = _unison == 1 ? 1f : math.rsqrt(_unison);
            _env1.Reset();
            _env2.Reset();
            _env3.Reset();
            _env4.Reset();
            GateOnEnvelopes(values);
            _glide.Init(_shared->updateRate, values[(int)WavetableParam.GlideSeconds], glideFrom);
            _glide.SetTarget(pitch);
            _soundingPitch = glideFrom;
            _fresh = true;
            // The first block's amplitude ramps from 0; the other values start at their first update's.
            for (int m = 0; m < MixCount; m++) _mixTo[m] = 0f;
            fixed (WavetablePart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    // Part k of a restarting oscillator starts k / n of a cycle along, so the sum is
                    // deterministic; a free one starts where a seeded draw puts it.
                    float phase = k / (float)_unison;
                    parts[k].osc1.Reset(Restarts(values, 0) ? phase : Random01());
                    parts[k].osc2.Reset(Restarts(values, 1) ? phase : Random01());
                    parts[k].osc3.Reset(Restarts(values, 2) ? phase : Random01());
                    // The modulation oscillator starts at phase 0 with each note; feedback from silence.
                    parts[k].modCos = 1f;
                    parts[k].modSin = 0f;
                    parts[k].feedback = 0f;
                }
            }
            StartModulation();
            _untilUpdate = 0;
        }

        static bool Restarts(float* values, int osc) => values[(int)WavetableParameters.Osc(osc, WavetableParam.Osc1PhaseRestart)] >= 0.5f;

        /// <summary>
        /// Mono and legato (phase 5 plan §5.6): the sounding note becomes <paramref name="id"/>, its
        /// pitch glides there over <c>GlideSeconds</c>, and with <paramref name="restart"/> the
        /// envelopes start again from where they are (no jump). Oscillators keep their phases.
        /// </summary>
        internal void Retarget(int id, float pitch, float velocity, long age, bool restart)
        {
            float* values = _shared->values;
            // Another note in the slot starts with no offset or expression, as any note does (M8);
            // its note-triggered modulators restart with the envelopes.
            if (id != _id)
            {
                ResetOffsets(null);
                _absMask = 0;
                _expressionX.Reset(0f);
                _expressionY.Reset(0f);
                _noteRandom = NoteRandom(id);
            }
            _id = id;
            _age = age;
            _velocity = math.saturate(velocity);
            _glide.SetTime(values[(int)WavetableParam.GlideSeconds]);
            _glide.SetTarget(pitch);
            if (restart)
            {
                GateOnEnvelopes(values);
                uint seed = (uint)(_random | 1u);
                fixed (WavetableModulator* m = &_modulator0)
                    for (int k = 0; k < WavetableParameters.Modulators; k++) m[k].Restart(seed * (uint)(2 * k + 3));
            }
        }

        internal void Steal(int id, float pitch, float velocity, long age, float glideFrom)
        {
            Fade();
            SetPending(id, pitch, velocity, age, glideFrom);
        }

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
            for (int d = 0; d < Destinations; d++) _pendingOffsets[d] = 0f;
            _pendingHasOffsets = false;
            _pendingAbsMask = 0;
        }

        /// <summary>Releases the note with this identifier; cancels it if it waits for this slot. True when a sounding note went into release.</summary>
        internal bool NoteOff(int id)
        {
            if (_hasPending && _pendingId == id) _hasPending = false;
            if (!_active || _fading || _id != id) return false;
            bool released = !IsReleased;
            GateOffEnvelopes();
            return released;
        }

        internal bool AllNotesOff()
        {
            _hasPending = false;
            if (!_active || _fading) return false;
            bool released = !IsReleased;
            GateOffEnvelopes();
            return released;
        }

        static float MidiToHz(float pitch) => 440f * math.exp2((pitch - 69f) * (1f / 12f));

        /// <summary>
        /// The control update: the envelope, the glide, then per part the oscillators' blocks and pan
        /// gains, the two filters' coefficients and the values the loop ramps.
        /// </summary>
        /// <summary>
        /// The modulation of this update (plan §5.7, M8): the offsets advance; the note's sources
        /// (velocity, key, its random value, envelopes 1 to 4, its own modulators, expressions) join
        /// the shared ones (the mod wheel, the macros, the free-running modulators); the sixteen
        /// routes sum amount × source × scale per destination; each sum is put in the destination's
        /// real unit and the note's offset added (<see cref="_mod"/>). A note-triggered modulator
        /// takes its rate's modulation at the next update.
        /// </summary>
        /// <summary>The offsets advance one update (before anything reads them: the stage factors are worked out before the envelopes advance).</summary>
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

        /// <summary>
        /// A source's value before this update advances anything (sound phase 6): what a route to a
        /// stage factor reads. Velocity, key, the random value and the shared sources are this
        /// update's; the envelopes, the note's modulators and the expressions are the last update's.
        /// </summary>
        float SourceBefore(int s, float* shared, float basePitch)
        {
            switch ((WavetableSource)s)
            {
                case WavetableSource.None: return 0f;
                case WavetableSource.Velocity: return _velocity;
                case WavetableSource.Key: return (basePitch - 60f) * (1f / 60f);
                case WavetableSource.Random: return _noteRandom;
                case WavetableSource.Envelope1: return _env1.Value;
                case WavetableSource.Envelope2: return _env2.Value;
                case WavetableSource.Envelope3: return _env3.Value;
                case WavetableSource.Envelope4: return _env4.Value;
                case WavetableSource.NoteX: return _expressionX.Value;
                case WavetableSource.NoteY: return _expressionY.Value;
                case WavetableSource.Modulator1:
                case WavetableSource.Modulator2:
                case WavetableSource.Modulator3:
                case WavetableSource.Modulator4:
                {
                    int k = s - (int)WavetableSource.Modulator1;
                    if (WavetableModulator.Trigger(_shared->values, k) == ModulatorTrigger.Note) return _modulatorLast[k];
                    return shared != null ? shared[s] : 0f;
                }
                default: return shared != null ? shared[s] : 0f;
            }
        }

        /// <summary>
        /// The stage factors of this update (sound phase 6, M3): each factor's offset plus the routes
        /// that reach it, in its real unit, set on the four envelopes before they advance, so a
        /// factor sent with the note is in force from its first update. With none, nothing is
        /// computed and the envelopes run as before, bit for bit.
        /// </summary>
        void UpdateStageFactors(float* values, float basePitch)
        {
            bool routed = false;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                int to = (int)values[(int)WavetableParameters.RouteDestination(r)];
                if (to >= FirstFactor && to < FirstFactor + FactorCount) { routed = true; break; }
            }
            bool offsets = (_absMask & FactorBits) != 0;
            if (_offsetsOn)
                for (int k = 0; k < FactorCount && !offsets; k++) offsets = _offsetValue[FirstFactor + k] != 0f;
            if (!routed && !offsets)
            {
                if (!_factorsOn) return;
                fixed (BreakpointEnvelope* e = &_env1)
                    for (int k = 0; k < WavetableParameters.Envelopes; k++) e[k].ClearStageFactors();
                for (int k = 0; k < FactorCount; k++) _factor[k] = 0f;
                _factorsOn = false;
                return;
            }
            for (int k = 0; k < FactorCount; k++) _factor[k] = _offsetsOn ? _offsetValue[FirstFactor + k] : 0f;
            // An absolute stage factor is the note's base in place of the patch's 0 (phase 6, M5).
            if ((_absMask & FactorBits) != 0)
                for (int k = 0; k < FactorCount; k++)
                    if ((_absMask & (1UL << (FirstFactor + k))) != 0) _factor[k] += _absValue[FirstFactor + k];
            if (routed)
            {
                float* shared = _shared->globalSources;
                for (int r = 0; r < WavetableParameters.Routes; r++)
                {
                    int b = (int)WavetableParameters.RouteSource(r);
                    int from = (int)values[b], scale = (int)values[b + 1], to = (int)values[b + 2];
                    float amount = values[b + 3];
                    if (to < FirstFactor || to >= FirstFactor + FactorCount) continue;
                    if (from <= 0 || amount == 0f || from >= WavetableParameters.SourceCount) continue;
                    float v = amount * SourceBefore(from, shared, basePitch);
                    if (scale > 0 && scale < WavetableParameters.SourceCount) v *= SourceBefore(scale, shared, basePitch);
                    _factor[to - FirstFactor] += v * WavetableModulation.Unit((WavetableDestination)to);
                }
            }
            bool any = false;
            for (int k = 0; k < FactorCount; k++) any |= _factor[k] != 0f;
            fixed (BreakpointEnvelope* e = &_env1)
                for (int k = 0; k < WavetableParameters.Envelopes; k++)
                {
                    int f = WavetableParameters.StageFactors * k;
                    e[k].SetStageFactors(_factor[f + (int)StageFactor.Attack], _factor[f + (int)StageFactor.Decay], _factor[f + (int)StageFactor.Release],
                        _factor[f + (int)StageFactor.AttackCurve], _factor[f + (int)StageFactor.ReleaseCurve]);
                }
            _factorsOn = any;
        }

        /// <summary>Envelope <paramref name="k"/>'s peak gain this update (1 when it has none).</summary>
        float PeakGain(int k) => _factorsOn ? StageFactors.PeakGain(_factor[WavetableParameters.StageFactors * k + (int)StageFactor.Peak]) : 1f;

        void Modulate(float* values, float basePitch, float envelope4)
        {
            float* source = stackalloc float[WavetableParameters.SourceCount];
            float* shared = _shared->globalSources;
            for (int s = 0; s < WavetableParameters.SourceCount; s++) source[s] = shared != null ? shared[s] : 0f;
            source[(int)WavetableSource.None] = 0f;
            source[(int)WavetableSource.Velocity] = _velocity;
            source[(int)WavetableSource.Key] = (basePitch - 60f) * (1f / 60f);
            source[(int)WavetableSource.Random] = _noteRandom;
            source[(int)WavetableSource.Envelope1] = _env1.Next();
            source[(int)WavetableSource.Envelope2] = _env2.Next();
            source[(int)WavetableSource.Envelope3] = _env3.Next();
            // The peak factor of envelopes 1 to 3 scales them wherever they go (phase 6); envelope 4's is added to Level.
            if (_factorsOn)
            {
                source[(int)WavetableSource.Envelope1] *= PeakGain(0);
                source[(int)WavetableSource.Envelope2] *= PeakGain(1);
                source[(int)WavetableSource.Envelope3] *= PeakGain(2);
            }
            source[(int)WavetableSource.Envelope4] = envelope4;
            source[(int)WavetableSource.NoteX] = _expressionX.Next();
            source[(int)WavetableSource.NoteY] = _expressionY.Next();
            fixed (WavetableModulator* m = &_modulator0)
                for (int k = 0; k < WavetableParameters.Modulators; k++)
                    if (WavetableModulator.Trigger(values, k) == ModulatorTrigger.Note)
                    {
                        float v = m[k].Next(values, k, _modulatorOctaves[k]);
                        source[(int)WavetableSource.Modulator1 + k] = v;
                        _modulatorLast[k] = v;
                    }

            for (int d = 0; d < Destinations; d++) _mod[d] = 0f;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                int b = (int)WavetableParameters.RouteSource(r);
                int from = (int)values[b], scale = (int)values[b + 1], to = (int)values[b + 2];
                float amount = values[b + 3];
                if (from <= 0 || to <= 0 || amount == 0f || from >= WavetableParameters.SourceCount || to >= Destinations) continue;
                float v = amount * source[from];
                if (scale > 0 && scale < WavetableParameters.SourceCount) v *= source[scale];
                _mod[to] += v;
            }
            for (int d = 1; d < FirstFactor; d++)
                _mod[d] = _mod[d] * WavetableModulation.Unit((WavetableDestination)d) + _offsetValue[d];
            // The stage factors were worked out before the envelopes advanced (phase 6).
            for (int k = 0; k < FactorCount; k++) _mod[FirstFactor + k] = _factor[k];
            for (int k = 0; k < WavetableParameters.Modulators; k++)
                _modulatorOctaves[k] = _mod[(int)WavetableDestination.Modulator1Rate + k];
        }

        float M(WavetableDestination d) => _mod[(int)d];

        void Update()
        {
            AdvanceAbsolutes();
            if (_absMask == 0)
            {
                Update(_shared->values);
                return;
            }
            fixed (float* own = _ownValues)
            {
                WriteOwnValues(own);
                Update(own);
            }
        }

        /// <param name="values">The parameters the note plays: the patch's, or its own with its absolute values in them (phase 6, M5).</param>
        void Update(float* values)
        {
            bool fresh = _fresh;
            _fresh = false;
            if (_envelopeVersion != _shared->envelopeVersion)
            {
                fixed (BreakpointEnvelope* e = &_env1)
                    for (int k = 0; k < WavetableParameters.Envelopes; k++) ReadEnvelope(k, ref e[k], values);
                _envelopeVersion = _shared->envelopeVersion;
            }
            AdvanceOffsets();
            float basePitch = _glide.Next();
            // An absolute pitch replaces the note's, glide included (phase 6, M5).
            if ((_absMask & (1UL << (int)WavetableDestination.Pitch)) != 0) basePitch = _absValue[(int)WavetableDestination.Pitch];
            UpdateStageFactors(values, basePitch);
            float envelope = _env4.Next();
            Modulate(values, basePitch, envelope);

            for (int m = 0; m < MixCount; m++) _mixFrom[m] = _mixTo[m];
            for (int j = 0; j < 3; j++)
            {
                _mixTo[MixLevel1 + j] = math.clamp(values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Level)] + M(WavetableDestination.Osc1Level + j), 0f, 1f);
                _mixTo[MixBalance1 + j] = values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Balance)];
            }
            _mixTo[MixNoiseLevel] = math.clamp(values[(int)WavetableParam.NoiseLevel] + M(WavetableDestination.NoiseLevel), 0f, 1f);
            _mixTo[MixNoiseBalance] = values[(int)WavetableParam.NoiseBalance];
            _mixTo[MixNoiseColour] = math.clamp(values[(int)WavetableParam.NoiseColour] + M(WavetableDestination.NoiseColour), -1f, 1f);
            _mixTo[MixFilter1] = values[(int)WavetableParam.Filter1Level];
            _mixTo[MixFilter2] = values[(int)WavetableParam.Filter2Level];
            _mixTo[MixSerial] = math.saturate(values[(int)WavetableParam.FilterSerial] + M(WavetableDestination.FilterSerial));
            _mixTo[MixMix] = math.saturate(values[(int)WavetableParam.FilterMix] + M(WavetableDestination.FilterMix));
            float sensitivity = values[(int)WavetableParam.VelocitySensitivity];
            // Envelope 4's peak factor (phase 6) is added to Level, so no factor raises a note above what Level allows.
            float level = 1f + M(WavetableDestination.Level);
            if (_factorsOn) level += math.clamp(M(WavetableDestination.Env4Peak), -1f, 1f);
            _mixTo[MixAmp] = envelope * values[(int)WavetableParam.AmpLevel] * (1f - sensitivity + sensitivity * _velocity) * math.max(0f, level);
            _mixTo[MixRing] = math.saturate(values[(int)WavetableParam.RingAmount] + M(WavetableDestination.RingAmount));
            _mixTo[MixPhase] = math.saturate(values[(int)WavetableParam.PhaseAmount] + M(WavetableDestination.PhaseAmount));
            _mixTo[MixPosition] = math.saturate(values[(int)WavetableParam.PositionAmount] + M(WavetableDestination.PositionAmount));
            _mixTo[MixFm] = math.saturate(values[(int)WavetableParam.FilterFmAmount] + M(WavetableDestination.FilterFmAmount));
            _mixTo[MixFeedback] = math.saturate(values[(int)WavetableParam.FeedbackAmount] + M(WavetableDestination.FeedbackAmount));
            _mixTo[MixFeedbackBalance] = values[(int)WavetableParam.FeedbackBalance];
            var insert1Type = InsertControl(0, values, MixInsert1, M(WavetableDestination.Insert1Amount));
            var insert2Type = InsertControl(1, values, MixInsert2, M(WavetableDestination.Insert2Amount));
            if (fresh)
                for (int m = 0; m < MixCount; m++)
                    if (m != MixAmp) _mixFrom[m] = _mixTo[m];
            _osc1On = _mixFrom[MixLevel1] != 0f || _mixTo[MixLevel1] != 0f;
            _osc2On = _mixFrom[MixLevel1 + 1] != 0f || _mixTo[MixLevel1 + 1] != 0f;
            _osc3On = _mixFrom[MixLevel1 + 2] != 0f || _mixTo[MixLevel1 + 2] != 0f;
            _noiseOn = _mixFrom[MixNoiseLevel] != 0f || _mixTo[MixNoiseLevel] != 0f;

            // M7: what acts in this block. An amount at 0 at both ends of the block does nothing,
            // and its code is skipped, so the voice is then sample for sample as without it.
            _ringOn = On(MixRing);
            _phaseOn = On(MixPhase);
            _positionOn = On(MixPosition);
            _fmOn = On(MixFm);
            _modOn = _ringOn || _phaseOn || _positionOn || _fmOn;
            _feedbackOn = On(MixFeedback);
            _ringTarget = Target(values, WavetableParam.RingTarget, 3);
            _phaseTarget = Target(values, WavetableParam.PhaseTarget, 3);
            _positionTarget = Target(values, WavetableParam.PositionTarget, 3);
            _fmTarget = Target(values, WavetableParam.FilterFmTarget, 2);
            // A changed insert type clears that insert's shapers, as a filter's type does.
            bool clear1 = fresh || insert1Type != _insert1Type, clear2 = fresh || insert2Type != _insert2Type;
            _insert1Type = insert1Type;
            _insert2Type = insert2Type;
            _insert1Place = (InsertPlace)Target(values, WavetableParam.Insert1Place, 4);
            _insert2Place = (InsertPlace)Target(values, WavetableParam.Insert2Place, 4);
            _insert1On = insert1Type != InsertType.Off && On(MixInsert1 + InsertWet);
            _insert2On = insert2Type != InsertType.Off && On(MixInsert2 + InsertWet);

            if (!_env4.IsActive && _mixFrom[MixAmp] == 0f && !_fading)
            {
                _active = false;
                return;
            }

            float pitch = basePitch + values[(int)WavetableParam.PitchBend] * values[(int)WavetableParam.BendRange] + M(WavetableDestination.Pitch);
            _soundingPitch = pitch;
            _pan = math.clamp(values[(int)WavetableParam.Pan] + M(WavetableDestination.Pan), -1f, 1f);
            float detune = math.clamp(values[(int)WavetableParam.UnisonDetuneCents] + M(WavetableDestination.UnisonDetune), 0f, 100f);
            float spread = values[(int)WavetableParam.UnisonSpread];
            float positionSpread = values[(int)WavetableParam.UnisonPositionSpread];
            WavetableDescriptor* bank = _shared->bank;

            float key = (basePitch - 60f) * (1f / 12f);
            float cutoffOctaves = M(WavetableDestination.Cutoff);
            ControlFilter(ref _f1, ref _scratch, values, WavetableParam.Filter1Type, key, fresh,
                cutoffOctaves + M(WavetableDestination.Filter1Cutoff), M(WavetableDestination.Filter1Resonance));
            ControlFilter(ref _f2, ref _scratch, values, WavetableParam.Filter2Type, key, fresh,
                cutoffOctaves + M(WavetableDestination.Filter2Cutoff), M(WavetableDestination.Filter2Resonance));
            _cutoffHz = _f1.cutoffHz;
            _position = math.saturate(values[(int)WavetableParam.Osc1Position] + M(WavetableDestination.Position) + M(WavetableDestination.Osc1Position));

            bool modFixed = values[(int)WavetableParam.ModOscFixed] >= 0.5f;
            float modFixedHz = values[(int)WavetableParam.ModOscFixedHz];
            float modPitch = values[(int)WavetableParam.ModOscPitch] + M(WavetableDestination.ModOscPitch);
            // The largest phase modulation in the block, in cycles, for the target's level.
            float phaseCycles = _phaseOn ? math.max(_mixFrom[MixPhase], _mixTo[MixPhase]) : 0f;
            ShaperMode mode1 = ModeOf(insert1Type), mode2 = ModeOf(insert2Type);

            fixed (WavetablePart* parts = &_part0)
            {
                for (int k = 0; k < _unison; k++)
                {
                    ref WavetablePart u = ref parts[k];
                    float factor = SubtractiveVoice.UnisonFactor(k, _unison);
                    float partPitch = pitch + 0.01f * detune * factor;
                    float partPosition = positionSpread * factor;
                    float modHz = 0f;
                    if (_modOn)
                    {
                        modHz = math.min(modFixed ? modFixedHz : MidiToHz(partPitch + modPitch), 0.49f * _shared->sampleRate);
                        float w = 2f * math.PI * modHz / _shared->sampleRate;
                        math.sincos(w, out u.stepSin, out u.stepCos);
                        // The rotation's rounding would let the vector's length drift: brought back to 1 once a block.
                        float r = 1.5f - 0.5f * (u.modCos * u.modCos + u.modSin * u.modSin);
                        u.modCos *= r;
                        u.modSin *= r;
                    }
                    Block(ref u.osc1, 0, values, bank, partPitch, partPosition, modHz, phaseCycles);
                    Block(ref u.osc2, 1, values, bank, partPitch, partPosition, modHz, phaseCycles);
                    Block(ref u.osc3, 2, values, bank, partPitch, partPosition, modHz, phaseCycles);
                    if (clear1)
                    {
                        u.insert1a.mode = u.insert1b.mode = mode1;
                        u.insert1a.Reset();
                        u.insert1b.Reset();
                    }
                    if (clear2)
                    {
                        u.insert2a.mode = u.insert2b.mode = mode2;
                        u.insert2a.Reset();
                        u.insert2b.Reset();
                    }
                    if (_f1.cleared) u.filter1.Clear(_f1.type);
                    if (_f2.cleared) u.filter2.Clear(_f2.type);
                    u.filter1.Begin(ref _f1);
                    u.filter2.Begin(ref _f2);
                    u.leftFrom = u.leftTo;
                    u.rightFrom = u.rightTo;
                    SubtractiveVoice.PanGains(_pan + spread * factor, out u.leftTo, out u.rightTo);
                    if (fresh)
                    {
                        u.leftFrom = u.leftTo;
                        u.rightFrom = u.rightTo;
                    }
                }
            }
        }

        bool On(int mix) => _mixFrom[mix] != 0f || _mixTo[mix] != 0f;

        static int Target(float* values, WavetableParam p, int count) => math.clamp((int)values[(int)p], 0, count - 1);

        static ShaperMode ModeOf(InsertType type) =>
            type == InsertType.Fold ? ShaperMode.Fold : type == InsertType.Crush ? ShaperMode.Crush : ShaperMode.Drive;

        /// <summary>
        /// Insert <paramref name="i"/>'s values for the block, at <paramref name="mix"/>: the drive,
        /// the wet share (its mix, faded in over the first <see cref="InsertFadeIn"/> of amount), and
        /// Crush's hold and bits. Returns its type.
        /// </summary>
        InsertType InsertControl(int i, float* values, int mix, float modAmount)
        {
            var type = (InsertType)math.clamp((int)values[(int)WavetableParameters.Insert(i, WavetableParam.Insert1Type)], 0, (int)InsertType.Crush);
            float amount = math.saturate(values[(int)WavetableParameters.Insert(i, WavetableParam.Insert1Amount)] + modAmount);
            float wet = values[(int)WavetableParameters.Insert(i, WavetableParam.Insert1Mix)] * math.min(1f, amount * (1f / InsertFadeIn));
            _mixTo[mix + InsertDrive] = math.exp2(InsertDriveOctaves * amount);
            _mixTo[mix + InsertWet] = type == InsertType.Off ? 0f : wet;
            _mixTo[mix + InsertHold] = math.exp2(-CrushHoldOctaves * amount);
            _mixTo[mix + InsertBits] = 16f - CrushBitsRange * amount;
            return type;
        }

        /// <summary>
        /// One oscillator's block: its table, warp, frequency, position and warp amount (ramped by
        /// the oscillator itself). Phase and ring modulation raise its level (fewer harmonics) so
        /// that what they add stays under the limit: phase modulation of p cycles at f_m moves the
        /// top harmonic by up to 2π p f_m / f of itself; ring modulation shifts it up by f_m.
        /// </summary>
        void Block(ref WavetableOscillator osc, int j, float* values, WavetableDescriptor* bank, float pitch, float positionOffset, float modHz, float phaseCycles)
        {
            int slot = math.clamp((int)values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Table)], 0, WavetableParameters.TableSlots - 1);
            osc.SetTable(bank != null ? bank[slot] : default);
            osc.warp = (WarpMode)(int)values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Warp)];
            float hz = MidiToHz(pitch + values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Pitch)] + M(WavetableDestination.Osc1Pitch + j));
            float position = values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Position)] + M(WavetableDestination.Position) + M(WavetableDestination.Osc1Position + j) + positionOffset;
            float extra = 0f;
            if (_phaseOn && _phaseTarget == j) extra += math.log2(1f + 2f * math.PI * phaseCycles * modHz / math.max(hz, 1f));
            if (_ringOn && _ringTarget == j)
            {
                float limit = osc.LimitRatio * _shared->sampleRate;
                extra += modHz < 0.5f * limit ? math.log2(limit / (limit - modHz)) : 1f + math.log2(2f * modHz / limit);
            }
            osc.SetBlock(hz, position, values[(int)WavetableParameters.Osc(j, WavetableParam.Osc1WarpAmount)] + M(WavetableDestination.Osc1Warp + j), extra);
        }

        /// <summary>A filter's control for the block: its type, cutoff (with key tracking) and the coefficients the parts ramp to.</summary>
        static void ControlFilter(ref FilterControl c, ref CoefficientScratch scratch, float* values, WavetableParam typeParam, float keyOctaves, bool fresh,
            float modOctaves, float modResonance)
        {
            int b = (int)typeParam;
            var type = (WavetableFilterType)math.clamp((int)values[b], 0, WavetableParameters.FilterTypeCount - 1);
            float cutoff = values[b + 1] * math.exp2(values[b + 3] * keyOctaves);
            // Modulation in octaves (M8); no multiplication when there is none, so the cutoff is as before, bit for bit.
            if (modOctaves != 0f) cutoff *= math.exp2(modOctaves);
            cutoff = math.clamp(cutoff, 20f, 20000f);
            float resonance = math.saturate(values[b + 2] + modResonance);
            bool cleared = fresh || type != c.type;
            float4 previous = c.to;
            float previousDrive = c.driveTo;
            if (!cleared && cutoff == c.cutoffHz && resonance == c.resonance)
            {
                // Nothing moved: the block holds the last one's end (no tangent to compute).
                c.cleared = false;
                c.from = previous;
                c.driveFrom = previousDrive;
                c.cutoffFrom = cutoff;
                c.moving = false;
                return;
            }
            c.cutoffFrom = cleared ? cutoff : c.cutoffHz;
            c.type = type;
            c.cleared = cleared;
            c.cutoffHz = cutoff;
            c.resonance = resonance;
            c.driveTo = 1f;
            switch (type)
            {
                case WavetableFilterType.Off:
                case WavetableFilterType.Comb:
                    c.to = float4.zero;
                    break;
                case WavetableFilterType.LowPass24:
                    scratch.ladder.SetCoefficients(cutoff, resonance * LadderFilter.MaxFeedback);
                    c.to = scratch.ladder.Coefficients;
                    break;
                case WavetableFilterType.Drive:
                    scratch.drive.SetCoefficients(cutoff, MinQ * math.exp2(resonance * QOctaves));
                    c.to = scratch.drive.Coefficients;
                    c.driveTo = math.exp2(resonance * DriveOctaves);
                    break;
                default:
                    scratch.svf.SetCoefficients(cutoff, MinQ * math.exp2(resonance * QOctaves));
                    c.to = scratch.svf.Coefficients;
                    break;
            }
            c.from = cleared ? c.to : previous;
            c.driveFrom = cleared ? c.driveTo : previousDrive;
            c.moving = math.any(c.from != c.to);
        }

        /// <summary>
        /// Adds <paramref name="count"/> frames to <paramref name="left"/> and <paramref name="right"/>;
        /// writes the note's signal (its parts summed, before pan) to <paramref name="tap"/> when not
        /// null, and keeps its peak. <paramref name="frame"/> is the engine frame of the first sample.
        /// </summary>
        internal void Render(float* left, float* right, float* tap, int count, long frame)
        {
            int i = 0;
            _renderFrame = frame;
            while (i < count && _active) i = RenderParts(left, right, tap, i, count);
        }

        /// <summary>
        /// An insert (M7): the shaper's output mixed with its input by <paramref name="wet"/>. Drive
        /// and Fold delay their output by half a sample (their anti-aliasing), which the dry part
        /// does not: a mix of the two dips by up to 2 dB at 20 kHz.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Insert(ref Shaper shaper, float x, float drive, float wet, float hold, float bits)
        {
            float y = shaper.Next(x, drive, hold, bits);
            return x + wet * (y - x);
        }

        /// <summary>After a steal fade's last sample <paramref name="i"/>: frees the slot or starts the waiting note. True when a note started.</summary>
        bool EndFade(int i)
        {
            _fading = false;
            // The stolen note's fade is over: the next sample is its first silent one.
            Emit(VoiceEventKind.Ended, _renderFrame + i + 1, _id);
            if (!_hasPending)
            {
                _active = false;
                return false;
            }
            Start(_pendingId, _pendingPitch, _pendingVelocity, _pendingAge, _pendingGlideFrom);
            // What was sent to the waiting note is in force from its first sample (offsets) or moves there (expressions).
            if (_pendingHasOffsets)
                fixed (float* pending = _pendingOffsets) ResetOffsets(pending);
            _pendingHasOffsets = false;
            if (_pendingX != 0f) _expressionX.SetTarget(_pendingX);
            if (_pendingY != 0f) _expressionY.SetTarget(_pendingY);
            // Absolute values sent to the waiting note are in force from its first sample (phase 6).
            _absMask = _pendingAbsMask;
            for (int d = 1; d < Destinations; d++)
                if ((_absMask & (1UL << d)) != 0)
                {
                    _absValue[d] = _absTarget[d] = _pendingAbs[d];
                    _absLeft[d] = 0;
                }
            _pendingAbsMask = 0;
            _startFrame = _renderFrame + i + 1;
            Emit(VoiceEventKind.Started, _startFrame, _id, _pendingPitch, _velocity);
            return true;
        }

        /// <summary>
        /// Renders from frame <paramref name="i"/> in segments that end at control updates (and at
        /// the end of a steal fade), with the block's ramps in locals. Returns the next frame to
        /// render: earlier than <paramref name="count"/> when the note ended or a waiting note started.
        /// </summary>
        int RenderParts(float* left, float* right, float* tap, int i, int count)
        {
            float peak = _peak;
            float* sums = stackalloc float[WavetableSynth.ControlBlockFrames];
            fixed (WavetablePart* parts = &_part0)
            {
                while (i < count)
                {
                    if (_untilUpdate == 0)
                    {
                        Update();
                        if (!_active)
                        {
                            // The update found the envelope finished: this frame is the first silent one.
                            Emit(VoiceEventKind.Ended, _renderFrame + i, _id);
                            _peak = peak;
                            return i;
                        }
                        _untilUpdate = WavetableSynth.ControlBlockFrames;
                    }
                    int step = WavetableSynth.ControlBlockFrames - _untilUpdate;
                    int n = math.min(count - i, _untilUpdate);
                    bool fading = _fading;
                    int fadeRemaining = _fadeRemaining;
                    if (fading) n = math.min(n, fadeRemaining);

                    // The ramps of this block: from + (to - from) × ramp, as the values reach their update's at its last sample.
                    float l1 = _mixFrom[MixLevel1], dl1 = _mixTo[MixLevel1] - l1;
                    float l2 = _mixFrom[MixLevel1 + 1], dl2 = _mixTo[MixLevel1 + 1] - l2;
                    float l3 = _mixFrom[MixLevel1 + 2], dl3 = _mixTo[MixLevel1 + 2] - l3;
                    float b1 = _mixFrom[MixBalance1], db1 = _mixTo[MixBalance1] - b1;
                    float b2 = _mixFrom[MixBalance1 + 1], db2 = _mixTo[MixBalance1 + 1] - b2;
                    float b3 = _mixFrom[MixBalance1 + 2], db3 = _mixTo[MixBalance1 + 2] - b3;
                    float nl = _mixFrom[MixNoiseLevel], dnl = _mixTo[MixNoiseLevel] - nl;
                    float nb = _mixFrom[MixNoiseBalance], dnb = _mixTo[MixNoiseBalance] - nb;
                    float nc = _mixFrom[MixNoiseColour], dnc = _mixTo[MixNoiseColour] - nc;
                    float fl1 = _mixFrom[MixFilter1], dfl1 = _mixTo[MixFilter1] - fl1;
                    float fl2 = _mixFrom[MixFilter2], dfl2 = _mixTo[MixFilter2] - fl2;
                    float se = _mixFrom[MixSerial], dse = _mixTo[MixSerial] - se;
                    float mx = _mixFrom[MixMix], dmx = _mixTo[MixMix] - mx;
                    float am = _mixFrom[MixAmp], dam = _mixTo[MixAmp] - am;
                    bool on1 = _osc1On, on2 = _osc2On, on3 = _osc3On, onNoise = _noiseOn;
                    int unison = _unison;
                    float unisonGain = _unisonGain;
                    float fadeFrames = _fadeFrames;
                    FilterControl f1 = _f1, f2 = _f2;

                    // M7. Which oscillator each modulation reaches; the amounts ramp like the rest.
                    bool modOn = _modOn, feedbackOn = _feedbackOn;
                    bool ring1 = _ringOn && _ringTarget == 0, ring2 = _ringOn && _ringTarget == 1, ring3 = _ringOn && _ringTarget == 2;
                    float phase1 = _phaseOn && _phaseTarget == 0 ? 1f : 0f, phase2 = _phaseOn && _phaseTarget == 1 ? 1f : 0f, phase3 = _phaseOn && _phaseTarget == 2 ? 1f : 0f;
                    float position1 = _positionOn && _positionTarget == 0 ? PositionModDepth : 0f;
                    float position2 = _positionOn && _positionTarget == 1 ? PositionModDepth : 0f;
                    float position3 = _positionOn && _positionTarget == 2 ? PositionModDepth : 0f;
                    bool fm1 = _fmOn && _fmTarget == 0, fm2 = _fmOn && _fmTarget == 1;
                    float rg = _mixFrom[MixRing], drg = _mixTo[MixRing] - rg;
                    float ph = _mixFrom[MixPhase], dph = _mixTo[MixPhase] - ph;
                    float ps = _mixFrom[MixPosition], dps = _mixTo[MixPosition] - ps;
                    float fm = _mixFrom[MixFm] * FilterFmOctaves, dfm = _mixTo[MixFm] * FilterFmOctaves - fm;
                    float fb = _mixFrom[MixFeedback], dfb = _mixTo[MixFeedback] - fb;
                    float fbb = _mixFrom[MixFeedbackBalance], dfbb = _mixTo[MixFeedbackBalance] - fbb;
                    float piOverRate = math.PI / _shared->sampleRate;
                    // Each insert: where it acts (or nowhere), and its four ramps.
                    InsertPlace place1 = _insert1On ? _insert1Place : (InsertPlace)(-1);
                    InsertPlace place2 = _insert2On ? _insert2Place : (InsertPlace)(-1);
                    float id1 = _mixFrom[MixInsert1 + InsertDrive], did1 = _mixTo[MixInsert1 + InsertDrive] - id1;
                    float iw1 = _mixFrom[MixInsert1 + InsertWet], diw1 = _mixTo[MixInsert1 + InsertWet] - iw1;
                    float ih1 = _mixFrom[MixInsert1 + InsertHold], dih1 = _mixTo[MixInsert1 + InsertHold] - ih1;
                    float ib1 = _mixFrom[MixInsert1 + InsertBits], dib1 = _mixTo[MixInsert1 + InsertBits] - ib1;
                    float id2 = _mixFrom[MixInsert2 + InsertDrive], did2 = _mixTo[MixInsert2 + InsertDrive] - id2;
                    float iw2 = _mixFrom[MixInsert2 + InsertWet], diw2 = _mixTo[MixInsert2 + InsertWet] - iw2;
                    float ih2 = _mixFrom[MixInsert2 + InsertHold], dih2 = _mixTo[MixInsert2 + InsertHold] - ih2;
                    float ib2 = _mixFrom[MixInsert2 + InsertBits], dib2 = _mixTo[MixInsert2 + InsertBits] - ib2;

                    // Part by part over the segment, each from a local copy, so that the writes to the
                    // output cannot alias its state; per sample the parts still add in their order.
                    for (int s = 0; s < n; s++) sums[s] = 0f;
                    for (int k = 0; k < unison; k++)
                    {
                        WavetablePart u = parts[k];
                        float* l = left + i, r = right + i;
                        for (int s = 0; s < n; s++)
                        {
                            float ramp = (step + s + 1) * InvControlBlock;
                            // The modulation oscillator: this sample's sine, then one step of rotation.
                            float m = 0f, ringGain = 1f, phaseOffset = 0f, positionOffset = 0f;
                            if (modOn)
                            {
                                m = u.modSin;
                                float c = u.modCos * u.stepCos - u.modSin * u.stepSin;
                                u.modSin = u.modSin * u.stepCos + u.modCos * u.stepSin;
                                u.modCos = c;
                                ringGain = 1f + (rg + drg * ramp) * (m - 1f);
                                phaseOffset = (ph + dph * ramp) * m;
                                positionOffset = (ps + dps * ramp) * m;
                            }
                            float in1 = 0f, in2 = 0f;
                            if (on1)
                            {
                                float x = u.osc1.Next(ramp, phase1 * phaseOffset, position1 * positionOffset) * (l1 + dl1 * ramp);
                                if (ring1) x *= ringGain;
                                float balance = b1 + db1 * ramp;
                                in1 += x - x * balance;
                                in2 += x * balance;
                            }
                            if (on2)
                            {
                                float x = u.osc2.Next(ramp, phase2 * phaseOffset, position2 * positionOffset) * (l2 + dl2 * ramp);
                                if (ring2) x *= ringGain;
                                float balance = b2 + db2 * ramp;
                                in1 += x - x * balance;
                                in2 += x * balance;
                            }
                            if (on3)
                            {
                                float x = u.osc3.Next(ramp, phase3 * phaseOffset, position3 * positionOffset) * (l3 + dl3 * ramp);
                                if (ring3) x *= ringGain;
                                float balance = b3 + db3 * ramp;
                                in1 += x - x * balance;
                                in2 += x * balance;
                            }
                            if (onNoise)
                            {
                                float x = u.noise.Next(nc + dnc * ramp) * (nl + dnl * ramp);
                                float balance = nb + dnb * ramp;
                                in1 += x - x * balance;
                                in2 += x * balance;
                            }
                            if (feedbackOn)
                            {
                                // The last sample's mix, through the feedback inserts, scaled and saturated: the
                                // tanh bounds what the loop adds to 1 a sample.
                                float back = u.feedback;
                                if (place1 == InsertPlace.Feedback) back = Insert(ref u.insert1a, back, id1 + did1 * ramp, iw1 + diw1 * ramp, ih1 + dih1 * ramp, ib1 + dib1 * ramp);
                                if (place2 == InsertPlace.Feedback) back = Insert(ref u.insert2a, back, id2 + did2 * ramp, iw2 + diw2 * ramp, ih2 + dih2 * ramp, ib2 + dib2 * ramp);
                                float x = LadderFilter.Tanh((fb + dfb * ramp) * back);
                                float balance = fbb + dfbb * ramp;
                                in1 += x - x * balance;
                                in2 += x * balance;
                            }
                            if (place1 == InsertPlace.BeforeFilters)
                            {
                                float d = id1 + did1 * ramp, w = iw1 + diw1 * ramp, h = ih1 + dih1 * ramp, b = ib1 + dib1 * ramp;
                                in1 = Insert(ref u.insert1a, in1, d, w, h, b);
                                in2 = Insert(ref u.insert1b, in2, d, w, h, b);
                            }
                            if (place2 == InsertPlace.BeforeFilters)
                            {
                                float d = id2 + did2 * ramp, w = iw2 + diw2 * ramp, h = ih2 + dih2 * ramp, b = ib2 + dib2 * ramp;
                                in1 = Insert(ref u.insert2a, in1, d, w, h, b);
                                in2 = Insert(ref u.insert2b, in2, d, w, h, b);
                            }
                            float serial = se + dse * ramp, mix = mx + dmx * ramp;
                            // FilterMix: both filters at full level in the middle, one alone at each end;
                            // FilterSerial takes filter 1 out of the mix as it feeds filter 2.
                            float g1 = (1f - serial) * math.min(1f, 2f - 2f * mix);
                            float g2 = (1f - serial) * math.min(1f, 2f * mix) + serial;
                            float amp = (am + dam * ramp) * unisonGain;
                            if (fading) amp *= (fadeRemaining - s - 1) / fadeFrames;
                            // Filter FM: the cutoff times 2^(octaves × m), coefficients computed per sample.
                            float fmScale = modOn ? math.exp2((fm + dfm * ramp) * m) : 1f;
                            float y1 = (fm1 ? u.filter1.NextModulated(ref f1, in1, ramp, fmScale, piOverRate) : u.filter1.Next(ref f1, in1, ramp)) * (fl1 + dfl1 * ramp);
                            if (place1 == InsertPlace.AfterFilter1) y1 = Insert(ref u.insert1a, y1, id1 + did1 * ramp, iw1 + diw1 * ramp, ih1 + dih1 * ramp, ib1 + dib1 * ramp);
                            if (place2 == InsertPlace.AfterFilter1) y1 = Insert(ref u.insert2a, y1, id2 + did2 * ramp, iw2 + diw2 * ramp, ih2 + dih2 * ramp, ib2 + dib2 * ramp);
                            float x2 = in2 + serial * y1;
                            float y2 = (fm2 ? u.filter2.NextModulated(ref f2, x2, ramp, fmScale, piOverRate) : u.filter2.Next(ref f2, x2, ramp)) * (fl2 + dfl2 * ramp);
                            float filtered = g1 * y1 + g2 * y2;
                            if (place1 == InsertPlace.AfterFilters) filtered = Insert(ref u.insert1a, filtered, id1 + did1 * ramp, iw1 + diw1 * ramp, ih1 + dih1 * ramp, ib1 + dib1 * ramp);
                            if (place2 == InsertPlace.AfterFilters) filtered = Insert(ref u.insert2a, filtered, id2 + did2 * ramp, iw2 + diw2 * ramp, ih2 + dih2 * ramp, ib2 + dib2 * ramp);
                            u.feedback = filtered;
                            float y = filtered * amp;
                            float gainLeft = u.leftFrom + (u.leftTo - u.leftFrom) * ramp;
                            float gainRight = u.rightFrom + (u.rightTo - u.rightFrom) * ramp;
                            l[s] += y * gainLeft;
                            r[s] += y * gainRight;
                            sums[s] += y;
                        }
                        // A silent oscillator is not read but keeps time (M8: a level modulated to 0
                        // and back would otherwise come back shifted against the others).
                        if (!on1) u.osc1.Skip(step, n, InvControlBlock);
                        if (!on2) u.osc2.Skip(step, n, InvControlBlock);
                        if (!on3) u.osc3.Skip(step, n, InvControlBlock);
                        parts[k] = u;
                    }
                    for (int s = 0; s < n; s++, i++)
                    {
                        if (tap != null) tap[i] = sums[s];
                        peak = math.max(peak, math.abs(sums[s]));
                    }
                    _untilUpdate -= n;
                    if (fading)
                    {
                        _fadeRemaining -= n;
                        if (_fadeRemaining == 0)
                        {
                            bool started = EndFade(i - 1);
                            if (started || !_active)
                            {
                                _peak = peak;
                                return i;
                            }
                        }
                    }
                }
            }
            _peak = peak;
            return count;
        }
    }
}
