// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.8, M6). The groups and their order follow the
// plan's table; indices are fixed once and new parameters are appended.

using System.Globalization;
using Sonosthesia.Sound.Dsp;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The wavetable synthesizer's parameters (phase 5 plan §5.8), numbered from 0 without gaps.
    /// Every group is declared from the first milestone (M6); a parameter of a later milestone
    /// exists and does nothing until then (the modulation oscillator, feedback and inserts at M7,
    /// envelopes 1 to 3, the modulators, macros and routes at M8, the effects at M9). New ones are
    /// appended. Envelope points are numbered from 1: point 1 is the level at the note's start.
    /// </summary>
    public enum WavetableParam
    {
        // Oscillators 1 to 3 (3 x 8): a bank slot, a position along its frames, a warp and its
        // amount, a pitch from the note in semitones, a level, a balance between filter 1 (0) and
        // filter 2 (1), and whether the phase restarts with the note.
        Osc1Table, Osc1Position, Osc1Warp, Osc1WarpAmount, Osc1Pitch, Osc1Level, Osc1Balance, Osc1PhaseRestart,
        Osc2Table, Osc2Position, Osc2Warp, Osc2WarpAmount, Osc2Pitch, Osc2Level, Osc2Balance, Osc2PhaseRestart,
        Osc3Table, Osc3Position, Osc3Warp, Osc3WarpAmount, Osc3Pitch, Osc3Level, Osc3Balance, Osc3PhaseRestart,
        // Modulation oscillator (11; M7).
        ModOscPitch, ModOscFixed, ModOscFixedHz,
        RingTarget, PhaseTarget, PositionTarget, FilterFmTarget,
        RingAmount, PhaseAmount, PositionAmount, FilterFmAmount,
        // Noise and feedback (5; feedback M7).
        NoiseLevel, NoiseColour, NoiseBalance, FeedbackAmount, FeedbackBalance,
        // Filters (12).
        Filter1Type, Filter1Cutoff, Filter1Resonance, Filter1KeyTrack, Filter1Level,
        Filter2Type, Filter2Cutoff, Filter2Resonance, Filter2KeyTrack, Filter2Level,
        FilterSerial, FilterMix,
        // Inserts (8; M7).
        Insert1Type, Insert1Place, Insert1Amount, Insert1Mix,
        Insert2Type, Insert2Place, Insert2Amount, Insert2Mix,
        // Amplitude (3).
        AmpLevel, Pan, VelocitySensitivity,
        // Envelopes 1 to 4 (4 x 28; envelope 4 is the amplitude; 1 to 3 are sources from M8).
        Env1Points, Env1Sustain, Env1LoopStart, Env1LoopEnd,
        Env1Point1Time, Env1Point1Level, Env1Point1Curve,
        Env1Point2Time, Env1Point2Level, Env1Point2Curve,
        Env1Point3Time, Env1Point3Level, Env1Point3Curve,
        Env1Point4Time, Env1Point4Level, Env1Point4Curve,
        Env1Point5Time, Env1Point5Level, Env1Point5Curve,
        Env1Point6Time, Env1Point6Level, Env1Point6Curve,
        Env1Point7Time, Env1Point7Level, Env1Point7Curve,
        Env1Point8Time, Env1Point8Level, Env1Point8Curve,
        Env2Points, Env2Sustain, Env2LoopStart, Env2LoopEnd,
        Env2Point1Time, Env2Point1Level, Env2Point1Curve,
        Env2Point2Time, Env2Point2Level, Env2Point2Curve,
        Env2Point3Time, Env2Point3Level, Env2Point3Curve,
        Env2Point4Time, Env2Point4Level, Env2Point4Curve,
        Env2Point5Time, Env2Point5Level, Env2Point5Curve,
        Env2Point6Time, Env2Point6Level, Env2Point6Curve,
        Env2Point7Time, Env2Point7Level, Env2Point7Curve,
        Env2Point8Time, Env2Point8Level, Env2Point8Curve,
        Env3Points, Env3Sustain, Env3LoopStart, Env3LoopEnd,
        Env3Point1Time, Env3Point1Level, Env3Point1Curve,
        Env3Point2Time, Env3Point2Level, Env3Point2Curve,
        Env3Point3Time, Env3Point3Level, Env3Point3Curve,
        Env3Point4Time, Env3Point4Level, Env3Point4Curve,
        Env3Point5Time, Env3Point5Level, Env3Point5Curve,
        Env3Point6Time, Env3Point6Level, Env3Point6Curve,
        Env3Point7Time, Env3Point7Level, Env3Point7Curve,
        Env3Point8Time, Env3Point8Level, Env3Point8Curve,
        Env4Points, Env4Sustain, Env4LoopStart, Env4LoopEnd,
        Env4Point1Time, Env4Point1Level, Env4Point1Curve,
        Env4Point2Time, Env4Point2Level, Env4Point2Curve,
        Env4Point3Time, Env4Point3Level, Env4Point3Curve,
        Env4Point4Time, Env4Point4Level, Env4Point4Curve,
        Env4Point5Time, Env4Point5Level, Env4Point5Curve,
        Env4Point6Time, Env4Point6Level, Env4Point6Curve,
        Env4Point7Time, Env4Point7Level, Env4Point7Curve,
        Env4Point8Time, Env4Point8Level, Env4Point8Curve,
        // Modulators 1 to 4 (4 x 24; M8).
        Modulator1Kind, Modulator1Shape, Modulator1Rate, Modulator1Sync, Modulator1Division, Modulator1Trigger, Modulator1Steps, Modulator1Glide,
        Modulator1Step1, Modulator1Step2, Modulator1Step3, Modulator1Step4, Modulator1Step5, Modulator1Step6, Modulator1Step7, Modulator1Step8, Modulator1Step9, Modulator1Step10, Modulator1Step11, Modulator1Step12, Modulator1Step13, Modulator1Step14, Modulator1Step15, Modulator1Step16,
        Modulator2Kind, Modulator2Shape, Modulator2Rate, Modulator2Sync, Modulator2Division, Modulator2Trigger, Modulator2Steps, Modulator2Glide,
        Modulator2Step1, Modulator2Step2, Modulator2Step3, Modulator2Step4, Modulator2Step5, Modulator2Step6, Modulator2Step7, Modulator2Step8, Modulator2Step9, Modulator2Step10, Modulator2Step11, Modulator2Step12, Modulator2Step13, Modulator2Step14, Modulator2Step15, Modulator2Step16,
        Modulator3Kind, Modulator3Shape, Modulator3Rate, Modulator3Sync, Modulator3Division, Modulator3Trigger, Modulator3Steps, Modulator3Glide,
        Modulator3Step1, Modulator3Step2, Modulator3Step3, Modulator3Step4, Modulator3Step5, Modulator3Step6, Modulator3Step7, Modulator3Step8, Modulator3Step9, Modulator3Step10, Modulator3Step11, Modulator3Step12, Modulator3Step13, Modulator3Step14, Modulator3Step15, Modulator3Step16,
        Modulator4Kind, Modulator4Shape, Modulator4Rate, Modulator4Sync, Modulator4Division, Modulator4Trigger, Modulator4Steps, Modulator4Glide,
        Modulator4Step1, Modulator4Step2, Modulator4Step3, Modulator4Step4, Modulator4Step5, Modulator4Step6, Modulator4Step7, Modulator4Step8, Modulator4Step9, Modulator4Step10, Modulator4Step11, Modulator4Step12, Modulator4Step13, Modulator4Step14, Modulator4Step15, Modulator4Step16,
        // Macros (8; M8).
        Macro1, Macro2, Macro3, Macro4, Macro5, Macro6, Macro7, Macro8,
        // Routes 1 to 16 (16 x 4; M8).
        Route1Source, Route1Scale, Route1Destination, Route1Amount,
        Route2Source, Route2Scale, Route2Destination, Route2Amount,
        Route3Source, Route3Scale, Route3Destination, Route3Amount,
        Route4Source, Route4Scale, Route4Destination, Route4Amount,
        Route5Source, Route5Scale, Route5Destination, Route5Amount,
        Route6Source, Route6Scale, Route6Destination, Route6Amount,
        Route7Source, Route7Scale, Route7Destination, Route7Amount,
        Route8Source, Route8Scale, Route8Destination, Route8Amount,
        Route9Source, Route9Scale, Route9Destination, Route9Amount,
        Route10Source, Route10Scale, Route10Destination, Route10Amount,
        Route11Source, Route11Scale, Route11Destination, Route11Amount,
        Route12Source, Route12Scale, Route12Destination, Route12Amount,
        Route13Source, Route13Scale, Route13Destination, Route13Amount,
        Route14Source, Route14Scale, Route14Destination, Route14Amount,
        Route15Source, Route15Scale, Route15Destination, Route15Amount,
        Route16Source, Route16Scale, Route16Destination, Route16Amount,
        // Unison and voicing (10).
        UnisonVoices, UnisonDetuneCents, UnisonSpread, UnisonPositionSpread,
        VoiceMode, GlideSeconds, BendRange, Tempo,
        PitchBend, ModWheel,
        // Effects and output (18; M9).
        ChorusOn, ChorusRateHz, ChorusDepth, ChorusMix,
        DelayOn, DelayTimeSeconds, DelayFeedback, DelayMix,
        ReverbOn, ReverbDecaySeconds, ReverbDamping, ReverbMix,
        EqOn, EqLowGainDb, EqMidHz, EqMidGainDb, EqHighGainDb,
        MasterGainDb
    }

    /// <summary>A filter's type (phase 5 plan D9). New ones are appended.</summary>
    public enum WavetableFilterType
    {
        /// <summary>Passes its input.</summary>
        Off,
        /// <summary>The state variable filter's low-pass, 12 dB an octave.</summary>
        LowPass12,
        /// <summary>The ladder, 24 dB an octave.</summary>
        LowPass24,
        BandPass,
        HighPass,
        /// <summary>The state variable filter's low-pass plus high-pass.</summary>
        Notch,
        /// <summary>A feedback comb tuned to the cutoff; the resonance is its feedback.</summary>
        Comb,
        /// <summary>The low-pass with a saturator in its loop; the resonance sets both its Q and its input drive.</summary>
        Drive,
    }

    /// <summary>An insert's type (phase 5 plan D9, M7). New ones are appended.</summary>
    public enum InsertType
    {
        Off,
        Drive,
        Fold,
        Crush,
    }

    /// <summary>Where an insert sits in the voice (phase 5 plan D9, M7).</summary>
    public enum InsertPlace
    {
        BeforeFilters,
        AfterFilter1,
        AfterFilters,
        /// <summary>In the feedback path: it shapes only what returns.</summary>
        Feedback,
    }

    /// <summary>How notes share the voice (phase 5 plan §5.6).</summary>
    public enum WavetableVoiceMode
    {
        Poly,
        /// <summary>One note at a time; each new note restarts the envelopes.</summary>
        Mono,
        /// <summary>One note at a time; a note played while another is held glides to its pitch and keeps the envelopes.</summary>
        Legato,
    }

    /// <summary>What a modulator is (phase 5 plan §5.4, M8).</summary>
    public enum ModulatorKind
    {
        Lfo,
        Steps,
    }

    /// <summary>Whether a modulator is shared by every note or restarted by each (phase 5 plan §5.4, M8).</summary>
    public enum ModulatorTrigger
    {
        Free,
        Note,
    }

    /// <summary>What a route reads (phase 5 plan §5.7, M8). Unipolar sources are 0..1, bipolar -1..1.</summary>
    public enum WavetableSource
    {
        None,
        Velocity,
        /// <summary>(pitch - 60) / 60, from the note's pitch after glide.</summary>
        Key,
        /// <summary>A value in -1..1 drawn when the note starts.</summary>
        Random,
        Envelope1,
        Envelope2,
        Envelope3,
        Envelope4,
        Modulator1,
        Modulator2,
        Modulator3,
        Modulator4,
        NoteX,
        NoteY,
        ModWheel,
        Macro1,
        Macro2,
        Macro3,
        Macro4,
        Macro5,
        Macro6,
        Macro7,
        Macro8,
    }

    /// <summary>
    /// What a route or a per-voice offset moves (phase 5 plan §5.7, M8), with the unit of one whole
    /// amount: pitches 24 semitones, positions the whole table, cutoffs 8 octaves, modulator rates
    /// 4 octaves, the unison detune its parameter's range in cents, the others their parameter's own
    /// range; level multiplies the note's gain by 1 + m, not below 0.
    /// </summary>
    public enum WavetableDestination
    {
        None,
        Pitch,
        Osc1Pitch,
        Osc2Pitch,
        Osc3Pitch,
        ModOscPitch,
        Position,
        Osc1Position,
        Osc2Position,
        Osc3Position,
        Osc1Warp,
        Osc2Warp,
        Osc3Warp,
        Osc1Level,
        Osc2Level,
        Osc3Level,
        NoiseLevel,
        NoiseColour,
        RingAmount,
        PhaseAmount,
        PositionAmount,
        FilterFmAmount,
        Cutoff,
        Filter1Cutoff,
        Filter2Cutoff,
        Filter1Resonance,
        Filter2Resonance,
        FilterSerial,
        FilterMix,
        FeedbackAmount,
        Insert1Amount,
        Insert2Amount,
        Level,
        Pan,
        UnisonDetune,
        Modulator1Rate,
        Modulator2Rate,
        Modulator3Rate,
        Modulator4Rate,
        // Stage factors (sound phase 6, M3), six per envelope: the attack, decay and release times in
        // octaves, the bends of the attack's and the release's curves, and the peak level.
        Env1Attack,
        Env1Decay,
        Env1Release,
        Env1AttackCurve,
        Env1ReleaseCurve,
        Env1Peak,
        Env2Attack,
        Env2Decay,
        Env2Release,
        Env2AttackCurve,
        Env2ReleaseCurve,
        Env2Peak,
        Env3Attack,
        Env3Decay,
        Env3Release,
        Env3AttackCurve,
        Env3ReleaseCurve,
        Env3Peak,
        Env4Attack,
        Env4Decay,
        Env4Release,
        Env4AttackCurve,
        Env4ReleaseCurve,
        Env4Peak,
    }

    /// <summary>The factories of the wavetable synthesizer's events (phase 5 plan §5.8), as <see cref="ResonatorEvents"/>.</summary>
    public static class WavetableEvents
    {
        public static SynthEvent Set(long time, WavetableParam parameter, float value) =>
            new SynthEvent { time = time, kind = SynthEventKind.SetParameter, parameter = (int)parameter, value0 = value };

        public static SynthEvent Ramp(long time, WavetableParam parameter, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.RampParameter, parameter = (int)parameter, value0 = value, value1 = rampFrames };

        /// <summary>One note's offset on a destination ramps to <paramref name="value"/> over <paramref name="rampFrames"/> (M8).</summary>
        public static SynthEvent Voice(long time, int voiceId, WavetableDestination destination, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = voiceId, parameter = (int)destination, value0 = value, value1 = rampFrames };
    }

    [NoAutoStaticsCleanup]
    public static class WavetableParameters
    {
        /// <summary>Number of parameters; a test checks that it equals the number of <see cref="WavetableParam"/> values.</summary>
        public const int Count = 371;
        public const int Oscillators = 3;
        public const int OscillatorStride = WavetableParam.Osc2Table - WavetableParam.Osc1Table;
        public const int Filters = 2;
        public const int FilterStride = WavetableParam.Filter2Type - WavetableParam.Filter1Type;
        public const int Inserts = 2;
        public const int InsertStride = WavetableParam.Insert2Type - WavetableParam.Insert1Type;
        public const int Envelopes = 4;
        public const int EnvelopeStride = WavetableParam.Env2Points - WavetableParam.Env1Points;
        /// <summary>Parameters of an envelope before its points: count, sustain, loop start, loop end.</summary>
        public const int EnvelopeHeader = 4;
        public const int Modulators = 4;
        public const int ModulatorStride = WavetableParam.Modulator2Kind - WavetableParam.Modulator1Kind;
        /// <summary>Parameters of a modulator before its steps.</summary>
        public const int ModulatorHeader = 8;
        public const int Macros = 8;
        public const int Routes = 16;
        public const int RouteStride = 4;
        public const int TableSlots = 16;
        public const int SourceCount = 23;
        public const int DestinationCount = 63;
        /// <summary>The first stage factor destination (sound phase 6): six per envelope from here, in <see cref="StageFactor"/> order.</summary>
        public const WavetableDestination FirstStageFactor = WavetableDestination.Env1Attack;
        /// <summary>The stage factors of one envelope.</summary>
        public const int StageFactors = 6;

        /// <summary>The destination of a stage factor of envelope <paramref name="envelope"/> (0-based).</summary>
        public static WavetableDestination StageDestination(int envelope, StageFactor factor) =>
            FirstStageFactor + StageFactors * envelope + (int)factor;

        /// <summary>Whether a destination is a stage factor; <paramref name="envelope"/> (0-based) and <paramref name="factor"/> say which.</summary>
        public static bool IsStageFactor(WavetableDestination d, out int envelope, out StageFactor factor)
        {
            int k = d - FirstStageFactor;
            envelope = k / StageFactors;
            factor = (StageFactor)(k % StageFactors);
            return k >= 0 && k < Envelopes * StageFactors;
        }
        public const int FilterTypeCount = 8;
        public const int MinTempo = 20, MaxTempo = 300;

        // ------------------------------------------------------------------ addresses

        /// <summary>Oscillator <paramref name="osc"/> (0-based)'s parameter: <paramref name="first"/> is the oscillator 1 one.</summary>
        public static WavetableParam Osc(int osc, WavetableParam first) => first + OscillatorStride * osc;
        public static WavetableParam Filter(int filter, WavetableParam first) => first + FilterStride * filter;
        public static WavetableParam Insert(int insert, WavetableParam first) => first + InsertStride * insert;
        public static WavetableParam EnvelopeBase(int envelope) => WavetableParam.Env1Points + EnvelopeStride * envelope;
        /// <summary>The time of point <paramref name="point"/> (0-based) of an envelope; its level and curve follow.</summary>
        public static WavetableParam PointTime(int envelope, int point) => EnvelopeBase(envelope) + EnvelopeHeader + 3 * point;
        public static WavetableParam ModulatorBase(int modulator) => WavetableParam.Modulator1Kind + ModulatorStride * modulator;
        public static WavetableParam Step(int modulator, int step) => ModulatorBase(modulator) + ModulatorHeader + step;
        public static WavetableParam RouteSource(int route) => WavetableParam.Route1Source + RouteStride * route;
        public static WavetableParam RouteScale(int route) => RouteSource(route) + 1;
        public static WavetableParam RouteDestination(int route) => RouteSource(route) + 2;
        public static WavetableParam RouteAmount(int route) => RouteSource(route) + 3;

        static bool In(WavetableParam p, WavetableParam first, int count, out int offset)
        {
            offset = p - first;
            return offset >= 0 && offset < count;
        }

        /// <summary>Whether a parameter is an envelope's (count, sustain, loop or a point): the voice rereads the envelopes when one changes.</summary>
        public static bool IsEnvelope(WavetableParam p) => In(p, WavetableParam.Env1Points, Envelopes * EnvelopeStride, out _);

        /// <summary>Whether a parameter is a modulator's (M8).</summary>
        public static bool IsModulator(WavetableParam p) => In(p, WavetableParam.Modulator1Kind, Modulators * ModulatorStride, out _);

        // ------------------------------------------------------------------ specs

        /// <summary>
        /// Range, default and smoothing time of each parameter. Only continuous values the audio path
        /// reads are smoothed; choices, toggles, counts, times, envelope points and steps are read
        /// when they change.
        /// </summary>
        public static ParamSpec Spec(WavetableParam parameter)
        {
            const float level = 0.01f;
            int o;
            if (In(parameter, WavetableParam.Osc1Table, Oscillators * OscillatorStride, out o))
            {
                int osc = o / OscillatorStride;
                switch (o % OscillatorStride)
                {
                    case 0: return new ParamSpec(0f, TableSlots - 1, 0f, 0f);
                    case 1: return new ParamSpec(0f, 1f, 0f, level);
                    case 2: return new ParamSpec(0f, (int)WarpMode.Spectrum, 0f, 0f);
                    case 3: return new ParamSpec(-1f, 1f, 0f, level);
                    case 4: return new ParamSpec(-36f, 36f, 0f, level);
                    case 5: return new ParamSpec(0f, 1f, osc == 0 ? 1f : 0f, level);
                    case 6: return new ParamSpec(0f, 1f, 0f, level);
                    default: return new ParamSpec(0f, 1f, 1f, 0f);
                }
            }
            if (In(parameter, WavetableParam.Env1Points, Envelopes * EnvelopeStride, out o))
            {
                int e = o % EnvelopeStride;
                switch (e)
                {
                    case 0: return new ParamSpec(2f, BreakpointEnvelope.MaxPoints, 4f, 0f);
                    case 1: return new ParamSpec(0f, BreakpointEnvelope.MaxPoints, 3f, 0f);
                    case 2:
                    case 3: return new ParamSpec(0f, BreakpointEnvelope.MaxPoints, 0f, 0f);
                }
                int point = (e - EnvelopeHeader) / 3;
                switch ((e - EnvelopeHeader) % 3)
                {
                    case 0: return new ParamSpec(0f, BreakpointEnvelope.MaxSeconds, DefaultPointTime(point), 0f);
                    case 1: return new ParamSpec(0f, 1f, DefaultPointLevel(point), 0f);
                    default: return new ParamSpec(-1f, 1f, 0f, 0f);
                }
            }
            if (In(parameter, WavetableParam.Modulator1Kind, Modulators * ModulatorStride, out o))
            {
                int m = o % ModulatorStride;
                switch (m)
                {
                    case 0: return new ParamSpec(0f, 1f, 0f, 0f);
                    case 1: return new ParamSpec(0f, (int)LfoShape.SmoothRandom, 0f, 0f);
                    case 2: return new ParamSpec(0.01f, 50f, 2f, level);
                    case 3: return new ParamSpec(0f, 1f, 0f, 0f);
                    case 4: return new ParamSpec(0f, SyncDivisions.Count - 1, (int)SyncDivision.Quarter, 0f);
                    case 5: return new ParamSpec(0f, 1f, 0f, 0f);
                    case 6: return new ParamSpec(1f, StepModulator.MaxSteps, 8f, 0f);
                    case 7: return new ParamSpec(0f, 1f, 0f, 0f);
                    default: return new ParamSpec(-1f, 1f, 0f, 0f);
                }
            }
            if (In(parameter, WavetableParam.Route1Source, Routes * RouteStride, out o))
            {
                switch (o % RouteStride)
                {
                    case 0:
                    case 1: return new ParamSpec(0f, SourceCount - 1, 0f, 0f);
                    case 2: return new ParamSpec(0f, DestinationCount - 1, 0f, 0f);
                    default: return new ParamSpec(-1f, 1f, 0f, level);
                }
            }
            // Signed: the patch's own sound is at 0 (Virtual Instrument phase 4, M3).
            if (In(parameter, WavetableParam.Macro1, Macros, out _)) return new ParamSpec(-1f, 1f, 0f, level);

            switch (parameter)
            {
                case WavetableParam.ModOscPitch: return new ParamSpec(-48f, 48f, 0f, level);
                case WavetableParam.ModOscFixed: return new ParamSpec(0f, 1f, 0f, 0f);
                case WavetableParam.ModOscFixedHz: return new ParamSpec(0.1f, 8000f, 100f, level);
                case WavetableParam.RingTarget:
                case WavetableParam.PhaseTarget:
                case WavetableParam.PositionTarget: return new ParamSpec(0f, Oscillators - 1, 0f, 0f);
                case WavetableParam.FilterFmTarget: return new ParamSpec(0f, Filters - 1, 0f, 0f);
                case WavetableParam.RingAmount:
                case WavetableParam.PhaseAmount:
                case WavetableParam.PositionAmount:
                case WavetableParam.FilterFmAmount: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.NoiseLevel: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.NoiseColour: return new ParamSpec(-1f, 1f, 0f, level);
                case WavetableParam.NoiseBalance: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.FeedbackAmount: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.FeedbackBalance: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.Filter1Type: return new ParamSpec(0f, FilterTypeCount - 1, (int)WavetableFilterType.LowPass12, 0f);
                case WavetableParam.Filter2Type: return new ParamSpec(0f, FilterTypeCount - 1, (int)WavetableFilterType.Off, 0f);
                case WavetableParam.Filter1Cutoff: return new ParamSpec(20f, 20000f, 8000f, level);
                case WavetableParam.Filter2Cutoff: return new ParamSpec(20f, 20000f, 1000f, level);
                case WavetableParam.Filter1Resonance:
                case WavetableParam.Filter2Resonance:
                case WavetableParam.Filter1KeyTrack:
                case WavetableParam.Filter2KeyTrack: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.Filter1Level:
                case WavetableParam.Filter2Level: return new ParamSpec(0f, 1f, 1f, level);
                case WavetableParam.FilterSerial: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.FilterMix: return new ParamSpec(0f, 1f, 0.5f, level);
                case WavetableParam.Insert1Type:
                case WavetableParam.Insert2Type: return new ParamSpec(0f, (int)InsertType.Crush, 0f, 0f);
                case WavetableParam.Insert1Place:
                case WavetableParam.Insert2Place: return new ParamSpec(0f, (int)InsertPlace.Feedback, 0f, 0f);
                case WavetableParam.Insert1Amount:
                case WavetableParam.Insert2Amount: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.Insert1Mix:
                case WavetableParam.Insert2Mix: return new ParamSpec(0f, 1f, 1f, level);
                case WavetableParam.AmpLevel: return new ParamSpec(0f, 1f, 1f, level);
                case WavetableParam.Pan: return new ParamSpec(-1f, 1f, 0f, level);
                case WavetableParam.VelocitySensitivity: return new ParamSpec(0f, 1f, 1f, level);
                case WavetableParam.UnisonVoices: return new ParamSpec(1f, 4f, 1f, 0f);
                case WavetableParam.UnisonDetuneCents: return new ParamSpec(0f, 50f, 12f, level);
                case WavetableParam.UnisonSpread: return new ParamSpec(0f, 1f, 0.5f, level);
                case WavetableParam.UnisonPositionSpread: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.VoiceMode: return new ParamSpec(0f, (int)WavetableVoiceMode.Legato, 0f, 0f);
                case WavetableParam.GlideSeconds: return new ParamSpec(0f, 5f, 0f, 0f);
                case WavetableParam.BendRange: return new ParamSpec(0f, 24f, 2f, 0f);
                case WavetableParam.Tempo: return new ParamSpec(MinTempo, MaxTempo, 120f, 0f);
                case WavetableParam.PitchBend: return new ParamSpec(-1f, 1f, 0f, 0.005f);
                case WavetableParam.ModWheel: return new ParamSpec(0f, 1f, 0f, level);
                case WavetableParam.ChorusOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case WavetableParam.ChorusRateHz: return new ParamSpec(0.05f, 5f, 0.8f, level);
                case WavetableParam.ChorusDepth: return new ParamSpec(0f, 1f, 0.5f, level);
                case WavetableParam.ChorusMix: return new ParamSpec(0f, 1f, 0.5f, level);
                case WavetableParam.DelayOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case WavetableParam.DelayTimeSeconds: return new ParamSpec(0.01f, 2f, 0.35f, 0.05f);
                case WavetableParam.DelayFeedback: return new ParamSpec(0f, 0.95f, 0.35f, level);
                case WavetableParam.DelayMix: return new ParamSpec(0f, 1f, 0.3f, level);
                case WavetableParam.ReverbOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case WavetableParam.ReverbDecaySeconds: return new ParamSpec(0.2f, 10f, 2f, 0.05f);
                case WavetableParam.ReverbDamping: return new ParamSpec(0f, 1f, 0.3f, level);
                case WavetableParam.ReverbMix: return new ParamSpec(0f, 1f, 0.25f, level);
                case WavetableParam.EqOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case WavetableParam.EqLowGainDb:
                case WavetableParam.EqMidGainDb:
                case WavetableParam.EqHighGainDb: return new ParamSpec(-18f, 18f, 0f, 0.02f);
                case WavetableParam.EqMidHz: return new ParamSpec(100f, 10000f, 1000f, 0.02f);
                case WavetableParam.MasterGainDb: return new ParamSpec(-96f, 0f, -12f, 0.02f);
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }

        /// <summary>
        /// The default shape of every envelope: from 0, up to 1 in 5 ms, down to 0.8 in 200 ms and
        /// held there (point 3 is the sustain), then to 0 in 200 ms. Points 5 to 8 are unused at a
        /// count of 4.
        /// </summary>
        static float DefaultPointTime(int point) => point == 0 ? 0f : point == 1 ? 0.005f : point <= 3 ? 0.2f : 0.1f;
        static float DefaultPointLevel(int point) => point == 1 ? 1f : point == 2 ? 0.8f : 0f;

        // ------------------------------------------------------------------ display

        static readonly string[] FilterTypeLabels = { "Off", "LP 12", "LP 24", "Band", "High", "Notch", "Comb", "Drive" };
        static readonly string[] WarpLabels = { "None", "Bend", "Sync", "Mirror", "Squeeze", "Spectrum" };
        static readonly string[] InsertLabels = { "Off", "Drive", "Fold", "Crush" };
        static readonly string[] PlaceLabels = { "Before Filters", "After Filter 1", "After Filters", "Feedback" };
        static readonly string[] ModeLabels = { "Poly", "Mono", "Legato" };
        static readonly string[] OscLabels = { "Osc 1", "Osc 2", "Osc 3" };
        static readonly string[] FilterLabels = { "Filter 1", "Filter 2" };
        static readonly string[] ShapeLabels = { "Sine", "Triangle", "Ramp Up", "Ramp Down", "Square", "S&H", "Smooth Random" };
        static readonly string[] DivisionLabels =
        {
            "4 bars", "2 bars", "1 bar", "1/2", "1/4", "1/8", "1/16", "1/32",
            "1/2 dot", "1/4 dot", "1/8 dot", "1/16 dot", "1/2 trip", "1/4 trip", "1/8 trip", "1/16 trip",
        };

        /// <summary>The route sources' labels, in <see cref="WavetableSource"/> order. Allocates.</summary>
        public static string[] SourceLabels() => new[]
        {
            "None", "Velocity", "Key", "Random", "Env 1", "Env 2", "Env 3", "Env 4",
            "Mod 1", "Mod 2", "Mod 3", "Mod 4", "Note X", "Note Y", "Mod Wheel",
            "Macro 1", "Macro 2", "Macro 3", "Macro 4", "Macro 5", "Macro 6", "Macro 7", "Macro 8",
        };

        /// <summary>The destinations' labels, in <see cref="WavetableDestination"/> order. Allocates.</summary>
        public static string[] DestinationLabels() => new[]
        {
            "None", "Pitch", "Osc 1 Pitch", "Osc 2 Pitch", "Osc 3 Pitch", "Mod Osc Pitch",
            "Position", "Osc 1 Position", "Osc 2 Position", "Osc 3 Position",
            "Osc 1 Warp", "Osc 2 Warp", "Osc 3 Warp", "Osc 1 Level", "Osc 2 Level", "Osc 3 Level",
            "Noise Level", "Noise Colour", "Ring", "Phase Mod", "Position Mod", "Filter FM",
            "Cutoff", "Filter 1 Cutoff", "Filter 2 Cutoff", "Filter 1 Resonance", "Filter 2 Resonance",
            "Serial", "Filter Mix", "Feedback", "Insert 1 Amount", "Insert 2 Amount",
            "Level", "Pan", "Unison Detune", "Mod 1 Rate", "Mod 2 Rate", "Mod 3 Rate", "Mod 4 Rate",
            "Env 1 Attack", "Env 1 Decay", "Env 1 Release", "Env 1 Attack Curve", "Env 1 Release Curve", "Env 1 Peak",
            "Env 2 Attack", "Env 2 Decay", "Env 2 Release", "Env 2 Attack Curve", "Env 2 Release Curve", "Env 2 Peak",
            "Env 3 Attack", "Env 3 Decay", "Env 3 Release", "Env 3 Attack Curve", "Env 3 Release Curve", "Env 3 Peak",
            "Env 4 Attack", "Env 4 Decay", "Env 4 Release", "Env 4 Attack Curve", "Env 4 Release Curve", "Env 4 Peak",
        };

        static string[] Slots()
        {
            var s = new string[TableSlots];
            for (int i = 0; i < TableSlots; i++) s[i] = "Slot " + (i + 1).ToString(CultureInfo.InvariantCulture);
            return s;
        }

        static string[] Points(bool none)
        {
            var s = new string[BreakpointEnvelope.MaxPoints + 1];
            s[0] = none ? "None" : "0";
            for (int i = 1; i <= BreakpointEnvelope.MaxPoints; i++) s[i] = i.ToString(CultureInfo.InvariantCulture);
            return s;
        }

        static ParamTable s_table;

        /// <summary>Every parameter's description, made at the first use and kept. Control side only.</summary>
        public static ParamTable Table => s_table ??= new ParamTable(Count, p => Describe((WavetableParam)p));

        /// <summary>Display and storage metadata, from <see cref="Table"/>. Control side only.</summary>
        public static ParamInfo Info(WavetableParam parameter) => Table[(int)parameter];

        static ParamInfo Describe(WavetableParam parameter)
        {
            ParamInfo Make(string label, ParamGroup group, ParamUnit unit, ParamTaper taper = ParamTaper.Linear) =>
                new ParamInfo
                {
                    id = parameter.ToString(), label = label, group = group, unit = unit, taper = taper,
                    kind = ParamKind.Continuous, persist = true, spec = Spec(parameter)
                };
            ParamInfo Choice(string label, ParamGroup group, string[] choices)
            {
                ParamInfo i = Make(label, group, ParamUnit.None);
                i.kind = ParamKind.Choice;
                i.choices = choices;
                return i;
            }
            ParamInfo Toggle(string label, ParamGroup group)
            {
                ParamInfo i = Make(label, group, ParamUnit.None);
                i.kind = ParamKind.Toggle;
                return i;
            }
            ParamInfo Stepped(ParamInfo i, int steps)
            {
                i.steps = steps;
                return i;
            }
            string N(int n) => n.ToString(CultureInfo.InvariantCulture);

            int o;
            if (In(parameter, WavetableParam.Osc1Table, Oscillators * OscillatorStride, out o))
            {
                string n = N(o / OscillatorStride + 1);
                const ParamGroup g = ParamGroup.Oscillators;
                switch (o % OscillatorStride)
                {
                    case 0: return Choice("Table " + n, g, Slots());
                    case 1: return Make("Position " + n, g, ParamUnit.Percent);
                    case 2: return Choice("Warp " + n, g, WarpLabels);
                    case 3: return Make("Warp Amount " + n, g, ParamUnit.None);
                    case 4: return Make("Pitch " + n, g, ParamUnit.Semitones);
                    case 5: return Make("Level " + n, g, ParamUnit.Percent);
                    case 6: return Make("Balance " + n, g, ParamUnit.Percent);
                    default: return Toggle("Restart " + n, g);
                }
            }
            if (In(parameter, WavetableParam.Env1Points, Envelopes * EnvelopeStride, out o))
            {
                string n = N(o / EnvelopeStride + 1);
                const ParamGroup g = ParamGroup.Envelopes;
                int e = o % EnvelopeStride;
                switch (e)
                {
                    case 0: return Stepped(Make("Env " + n + " Points", g, ParamUnit.None), BreakpointEnvelope.MaxPoints - 2);
                    case 1: return Choice("Env " + n + " Sustain", g, Points(true));
                    case 2: return Choice("Env " + n + " Loop Start", g, Points(true));
                    case 3: return Choice("Env " + n + " Loop End", g, Points(true));
                }
                string p = N((e - EnvelopeHeader) / 3 + 1);
                switch ((e - EnvelopeHeader) % 3)
                {
                    case 0: return Make("Env " + n + " Time " + p, g, ParamUnit.Seconds, ParamTaper.Power);
                    case 1: return Make("Env " + n + " Level " + p, g, ParamUnit.Percent);
                    default: return Make("Env " + n + " Curve " + p, g, ParamUnit.None);
                }
            }
            if (In(parameter, WavetableParam.Modulator1Kind, Modulators * ModulatorStride, out o))
            {
                string n = N(o / ModulatorStride + 1);
                const ParamGroup g = ParamGroup.Modulators;
                int m = o % ModulatorStride;
                switch (m)
                {
                    case 0: return Choice("Mod " + n + " Kind", g, new[] { "LFO", "Steps" });
                    case 1: return Choice("Mod " + n + " Shape", g, ShapeLabels);
                    case 2: return Make("Mod " + n + " Rate", g, ParamUnit.Hz, ParamTaper.Exponential);
                    case 3: return Toggle("Mod " + n + " Sync", g);
                    case 4: return Choice("Mod " + n + " Division", g, DivisionLabels);
                    case 5: return Choice("Mod " + n + " Trigger", g, new[] { "Free", "Note" });
                    case 6: return Stepped(Make("Mod " + n + " Steps", g, ParamUnit.None), StepModulator.MaxSteps - 1);
                    case 7: return Make("Mod " + n + " Glide", g, ParamUnit.Percent);
                    default: return Make("Mod " + n + " Step " + N(m - ModulatorHeader + 1), g, ParamUnit.None);
                }
            }
            if (In(parameter, WavetableParam.Route1Source, Routes * RouteStride, out o))
            {
                string n = N(o / RouteStride + 1);
                const ParamGroup g = ParamGroup.Routes;
                switch (o % RouteStride)
                {
                    case 0: return Choice("Source " + n, g, SourceLabels());
                    case 1: return Choice("Scale " + n, g, SourceLabels());
                    case 2: return Choice("Destination " + n, g, DestinationLabels());
                    default: return Make("Amount " + n, g, ParamUnit.None);
                }
            }
            if (In(parameter, WavetableParam.Macro1, Macros, out o)) return Make("Macro " + N(o + 1), ParamGroup.Macros, ParamUnit.Percent);

            const ParamGroup mo = ParamGroup.ModOscillator, nf = ParamGroup.NoiseAndFeedback, fl = ParamGroup.Filters;
            const ParamGroup ins = ParamGroup.Inserts, fx = ParamGroup.Effects, vo = ParamGroup.Voicing;
            switch (parameter)
            {
                case WavetableParam.ModOscPitch: return Make("Pitch", mo, ParamUnit.Semitones);
                case WavetableParam.ModOscFixed: return Toggle("Fixed", mo);
                case WavetableParam.ModOscFixedHz: return Make("Frequency", mo, ParamUnit.Hz, ParamTaper.Exponential);
                case WavetableParam.RingTarget: return Choice("Ring Target", mo, OscLabels);
                case WavetableParam.PhaseTarget: return Choice("Phase Target", mo, OscLabels);
                case WavetableParam.PositionTarget: return Choice("Position Target", mo, OscLabels);
                case WavetableParam.FilterFmTarget: return Choice("Filter FM Target", mo, FilterLabels);
                case WavetableParam.RingAmount: return Make("Ring", mo, ParamUnit.Percent);
                case WavetableParam.PhaseAmount: return Make("Phase Mod", mo, ParamUnit.Percent);
                case WavetableParam.PositionAmount: return Make("Position Mod", mo, ParamUnit.Percent);
                case WavetableParam.FilterFmAmount: return Make("Filter FM", mo, ParamUnit.Percent);
                case WavetableParam.NoiseLevel: return Make("Noise", nf, ParamUnit.Percent);
                case WavetableParam.NoiseColour: return Make("Colour", nf, ParamUnit.None);
                case WavetableParam.NoiseBalance: return Make("Noise Balance", nf, ParamUnit.Percent);
                case WavetableParam.FeedbackAmount: return Make("Feedback", nf, ParamUnit.Percent);
                case WavetableParam.FeedbackBalance: return Make("Feedback Balance", nf, ParamUnit.Percent);
                case WavetableParam.Filter1Type: return Choice("Type 1", fl, FilterTypeLabels);
                case WavetableParam.Filter1Cutoff: return Make("Cutoff 1", fl, ParamUnit.Hz, ParamTaper.Exponential);
                case WavetableParam.Filter1Resonance: return Make("Resonance 1", fl, ParamUnit.Percent);
                case WavetableParam.Filter1KeyTrack: return Make("Key Track 1", fl, ParamUnit.Percent);
                case WavetableParam.Filter1Level: return Make("Level 1", fl, ParamUnit.Percent);
                case WavetableParam.Filter2Type: return Choice("Type 2", fl, FilterTypeLabels);
                case WavetableParam.Filter2Cutoff: return Make("Cutoff 2", fl, ParamUnit.Hz, ParamTaper.Exponential);
                case WavetableParam.Filter2Resonance: return Make("Resonance 2", fl, ParamUnit.Percent);
                case WavetableParam.Filter2KeyTrack: return Make("Key Track 2", fl, ParamUnit.Percent);
                case WavetableParam.Filter2Level: return Make("Level 2", fl, ParamUnit.Percent);
                case WavetableParam.FilterSerial: return Make("Serial", fl, ParamUnit.Percent);
                case WavetableParam.FilterMix: return Make("Mix", fl, ParamUnit.Percent);
                case WavetableParam.Insert1Type: return Choice("Insert 1", ins, InsertLabels);
                case WavetableParam.Insert1Place: return Choice("Place 1", ins, PlaceLabels);
                case WavetableParam.Insert1Amount: return Make("Amount 1", ins, ParamUnit.Percent);
                case WavetableParam.Insert1Mix: return Make("Mix 1", ins, ParamUnit.Percent);
                case WavetableParam.Insert2Type: return Choice("Insert 2", ins, InsertLabels);
                case WavetableParam.Insert2Place: return Choice("Place 2", ins, PlaceLabels);
                case WavetableParam.Insert2Amount: return Make("Amount 2", ins, ParamUnit.Percent);
                case WavetableParam.Insert2Mix: return Make("Mix 2", ins, ParamUnit.Percent);
                case WavetableParam.AmpLevel: return Make("Level", ParamGroup.Amplitude, ParamUnit.Percent);
                case WavetableParam.Pan: return Make("Pan", ParamGroup.Amplitude, ParamUnit.None);
                case WavetableParam.VelocitySensitivity: return Make("Velocity", ParamGroup.Amplitude, ParamUnit.Percent);
                case WavetableParam.UnisonVoices: return Stepped(Make("Voices", ParamGroup.Unison, ParamUnit.None), 3);
                case WavetableParam.UnisonDetuneCents: return Make("Detune", ParamGroup.Unison, ParamUnit.Cents);
                case WavetableParam.UnisonSpread: return Make("Spread", ParamGroup.Unison, ParamUnit.Percent);
                case WavetableParam.UnisonPositionSpread: return Make("Position Spread", ParamGroup.Unison, ParamUnit.Percent);
                case WavetableParam.VoiceMode: return Choice("Mode", vo, ModeLabels);
                case WavetableParam.GlideSeconds: return Make("Glide", vo, ParamUnit.Seconds, ParamTaper.Power);
                case WavetableParam.BendRange: return Stepped(Make("Bend Range", vo, ParamUnit.Semitones), 24);
                case WavetableParam.Tempo: return Make("Tempo", vo, ParamUnit.None);
                case WavetableParam.PitchBend:
                {
                    ParamInfo i = Make("Bend", ParamGroup.Performance, ParamUnit.None);
                    i.persist = false;
                    return i;
                }
                case WavetableParam.ModWheel:
                {
                    ParamInfo i = Make("Mod Wheel", ParamGroup.Performance, ParamUnit.Percent);
                    i.persist = false;
                    return i;
                }
                case WavetableParam.ChorusOn: return Toggle("Chorus", fx);
                case WavetableParam.ChorusRateHz: return Make("Rate", fx, ParamUnit.Hz, ParamTaper.Exponential);
                case WavetableParam.ChorusDepth: return Make("Depth", fx, ParamUnit.Percent);
                case WavetableParam.ChorusMix: return Make("Mix", fx, ParamUnit.Percent);
                case WavetableParam.DelayOn: return Toggle("Delay", fx);
                case WavetableParam.DelayTimeSeconds: return Make("Time", fx, ParamUnit.Seconds, ParamTaper.Exponential);
                case WavetableParam.DelayFeedback: return Make("Feedback", fx, ParamUnit.Percent);
                case WavetableParam.DelayMix: return Make("Mix", fx, ParamUnit.Percent);
                case WavetableParam.ReverbOn: return Toggle("Reverb", fx);
                case WavetableParam.ReverbDecaySeconds: return Make("Decay", fx, ParamUnit.Seconds, ParamTaper.Exponential);
                case WavetableParam.ReverbDamping: return Make("Damping", fx, ParamUnit.Percent);
                case WavetableParam.ReverbMix: return Make("Mix", fx, ParamUnit.Percent);
                case WavetableParam.EqOn: return Toggle("EQ", fx);
                case WavetableParam.EqLowGainDb: return Make("Low", fx, ParamUnit.Decibels);
                case WavetableParam.EqMidHz: return Make("Mid Frequency", fx, ParamUnit.Hz, ParamTaper.Exponential);
                case WavetableParam.EqMidGainDb: return Make("Mid", fx, ParamUnit.Decibels);
                case WavetableParam.EqHighGainDb: return Make("High", fx, ParamUnit.Decibels);
                case WavetableParam.MasterGainDb: return Make("Master", ParamGroup.Output, ParamUnit.Decibels);
                default: return Make(parameter.ToString(), ParamGroup.Output, ParamUnit.None);
            }
        }

        /// <summary>The parameter whose <see cref="ParamInfo.id"/> is <paramref name="id"/> (ordinal, case-sensitive).</summary>
        public static bool TryParse(string id, out WavetableParam parameter)
        {
            bool found = Table.TryFind(id, out int p);
            parameter = found ? (WavetableParam)p : default;
            return found;
        }
    }
}
