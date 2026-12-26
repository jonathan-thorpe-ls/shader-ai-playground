// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Global parameters of the subtractive synthesizer (plan §6.4).</summary>
    public enum SubtractiveParam
    {
        /// <summary><see cref="Sonosthesia.Sound.Dsp.OscillatorShape"/>: 0 saw, 1 pulse, 2 triangle, 3 sine.</summary>
        Osc1Shape,
        Osc1Level,
        Osc2Shape,
        Osc2Level,
        Osc2Semitones,
        Osc2DetuneCents,
        /// <summary>Fraction of the period high, for both oscillators' pulse shape.</summary>
        PulseWidth,
        NoiseLevel,
        /// <summary><see cref="SynthFilterType"/>.</summary>
        FilterType,
        CutoffHz,
        /// <summary>0..1: SVF Q from 0.707 to 25 (exponential), ladder feedback from 0 to 4.2 (linear; self-oscillation from 0.952).</summary>
        Resonance,
        /// <summary>Cutoff shift in octaves at filter envelope 1.</summary>
        FilterEnvOctaves,
        /// <summary>0..1: cutoff follows the note by this fraction of an octave per octave, centred on note 60.</summary>
        FilterKeyTrack,
        AmpAttack,
        AmpDecay,
        AmpSustain,
        AmpRelease,
        FilterAttack,
        FilterDecay,
        FilterSustain,
        FilterRelease,
        LfoRateHz,
        LfoToPitchSemitones,
        LfoToCutoffOctaves,
        /// <summary>Time for a new note to move from the previous note's pitch; 0 for none.</summary>
        GlideSeconds,
        /// <summary>Current pitch bend, in semitones.</summary>
        PitchBendSemitones,
        MasterGainDb,
        // Effects (phase 2, stage C): notes -> chorus -> delay -> reverb -> master gain.
        /// <summary>Toggle: 0 off (the effect is skipped and cleared after a 20 ms fade of its wet part), 1 on.</summary>
        ChorusOn,
        ChorusRateHz,
        /// <summary>0..1 of the chorus sweep (±5 ms around 8 ms).</summary>
        ChorusDepth,
        ChorusMix,
        DelayOn,
        DelayTimeSeconds,
        /// <summary>Gain of the delay loop per repeat.</summary>
        DelayFeedback,
        DelayMix,
        ReverbOn,
        /// <summary>Time for the reverb to fall by 60 dB.</summary>
        ReverbDecaySeconds,
        /// <summary>0..1: no high-frequency damping to strong damping (a low-pass in the loop from 20 kHz to 625 Hz).</summary>
        ReverbDamping,
        ReverbMix,
        // Modulation (phase 2, stage D).
        /// <summary>The modulation wheel, 0..1: a modulation source. A performance value, not stored in patches.</summary>
        ModWheel,
        Macro1,
        Macro2,
        Macro3,
        Macro4,
        /// <summary>Rate of the per-note LFO, which restarts at each note start.</summary>
        Lfo2RateHz,
        // Eight slots of three parameters, in this order: <see cref="ModSource"/>, <see cref="ModDestination"/>, amount -1..1.
        Mod1Source, Mod1Destination, Mod1Amount,
        Mod2Source, Mod2Destination, Mod2Amount,
        Mod3Source, Mod3Destination, Mod3Amount,
        Mod4Source, Mod4Destination, Mod4Amount,
        Mod5Source, Mod5Destination, Mod5Amount,
        Mod6Source, Mod6Destination, Mod6Amount,
        Mod7Source, Mod7Destination, Mod7Amount,
        Mod8Source, Mod8Destination, Mod8Amount,
        // Unison (phase 2, stage E).
        /// <summary>Unison voices per note, 1..4, read when a note starts.</summary>
        UnisonVoices,
        /// <summary>Detune of the outermost unison voices, in cents either side; the others are spaced evenly between.</summary>
        UnisonDetuneCents,
        /// <summary>0..1: how far the outermost unison voices are panned, to ±1 at 1.</summary>
        UnisonSpread,
        // Modulation (phase 3, M16): a second source per slot that scales its contribution,
        // amount x source x scale; <see cref="ModSource.None"/> scales by 1.
        Mod1Scale, Mod2Scale, Mod3Scale, Mod4Scale, Mod5Scale, Mod6Scale, Mod7Scale, Mod8Scale,
    }

    /// <summary>What a modulation slot reads (phase 2 plan §7.8). Unipolar sources are 0..1, bipolar -1..1.</summary>
    public enum ModSource
    {
        None,
        /// <summary>The note's velocity, 0..1.</summary>
        Velocity,
        /// <summary>(pitch - 60) / 60, from the note's pitch after glide.</summary>
        Key,
        AmpEnvelope,
        FilterEnvelope,
        /// <summary>The global LFO (<see cref="SubtractiveParam.LfoRateHz"/>), -1..1.</summary>
        Lfo1,
        /// <summary>The note's own LFO (<see cref="SubtractiveParam.Lfo2RateHz"/>), restarted at note start, -1..1.</summary>
        Lfo2,
        /// <summary>The note's X expression, -1..1, smoothed over 20 ms.</summary>
        NoteX,
        NoteY,
        ModWheel,
        Macro1,
        Macro2,
        Macro3,
        Macro4,
    }

    /// <summary>
    /// What a modulation slot moves (phase 2 plan §7.8), with what one unit of amount covers:
    /// pitches 24 semitones, pulse width 0.49, levels and resonance 1, cutoff 8 octaves, pan 1;
    /// level multiplies the note's gain by 1 + m, not below 0.
    /// </summary>
    public enum ModDestination
    {
        None,
        Pitch,
        Osc2Pitch,
        PulseWidth,
        Osc1Level,
        Osc2Level,
        NoiseLevel,
        Cutoff,
        Resonance,
        Level,
        Pan,
        // Stage factors (sound phase 6, M4, D8): each envelope's attack, decay and release times in
        // octaves and its peak level. The envelopes have no curve to bend.
        AmpAttack,
        AmpDecay,
        AmpRelease,
        AmpPeak,
        FilterAttack,
        FilterDecay,
        FilterRelease,
        FilterPeak,
    }

    /// <summary>An expression a note carries (phase 2 plan §7.8): -1..1, set per note by its identifier.</summary>
    public enum NoteExpression
    {
        X,
        Y,
    }

    public enum SynthFilterType
    {
        SvfLowPass,
        SvfBandPass,
        SvfHighPass,
        LadderLowPass,
    }

    public struct ParamSpec
    {
        public float min;
        public float max;
        public float defaultValue;
        /// <summary>Linear smoothing time on the audio thread; 0 for parameters applied at once.</summary>
        public float smoothingSeconds;

        public ParamSpec(float min, float max, float defaultValue, float smoothingSeconds)
        {
            this.min = min;
            this.max = max;
            this.defaultValue = defaultValue;
            this.smoothingSeconds = smoothingSeconds;
        }

        public float Clamp(float value) => math.clamp(value, min, max);
    }

    [NoAutoStaticsCleanup]
    public static class SubtractiveParameters
    {
        /// <summary>
        /// Number of parameters. A constant because native state sizes depend on it; a test checks
        /// that it equals the number of <see cref="SubtractiveParam"/> values, which are numbered
        /// from 0 without gaps. New parameters are appended to the enum.
        /// </summary>
        public const int Count = 80;

        /// <summary>
        /// Number of modulation slots; slot k (0-based) is the three parameters from
        /// <see cref="SlotSource"/>(k), and its scale source <see cref="SlotScale"/>(k) (phase 3, M16).
        /// </summary>
        public const int ModSlots = 8;
        public const int Macros = 4;
        public const int ModSourceCount = 14;
        public const int ModDestinationCount = 19;

        public static SubtractiveParam SlotSource(int slot) => SubtractiveParam.Mod1Source + 3 * slot;

        /// <summary>Whether a slot with a source sends it to a stage factor (sound phase 6).</summary>
        public static unsafe bool AnySlotReachesAFactor(float* values)
        {
            for (int k = 0; k < ModSlots; k++)
            {
                int p = (int)SubtractiveParam.Mod1Source + 3 * k;
                var d = (ModDestination)(int)values[p + 1];
                if ((int)values[p] != (int)ModSource.None && d >= ModDestination.AmpAttack && d <= ModDestination.FilterPeak) return true;
            }
            return false;
        }
        public static SubtractiveParam SlotDestination(int slot) => SubtractiveParam.Mod1Destination + 3 * slot;
        public static SubtractiveParam SlotAmount(int slot) => SubtractiveParam.Mod1Amount + 3 * slot;
        /// <summary>The slot's scale source (phase 3, M16): appended after the unison parameters, one per slot.</summary>
        public static SubtractiveParam SlotScale(int slot) => SubtractiveParam.Mod1Scale + slot;

        /// <summary>The slot (0-based) a parameter belongs to (source, destination, amount or scale), or -1.</summary>
        public static int SlotOf(SubtractiveParam parameter)
        {
            int d = parameter - SubtractiveParam.Mod1Source;
            if (d >= 0 && d < 3 * ModSlots) return d / 3;
            int s = parameter - SubtractiveParam.Mod1Scale;
            return s >= 0 && s < ModSlots ? s : -1;
        }

        static bool IsScale(SubtractiveParam parameter) =>
            parameter >= SubtractiveParam.Mod1Scale && parameter < SubtractiveParam.Mod1Scale + ModSlots;

        /// <summary>
        /// The parameter a note's absolute value of <paramref name="destination"/> replaces (sound
        /// phase 6, M5, D9). False for <c>Pitch</c> (its base is the note's pitch), <c>Level</c> (a
        /// gain whose base is 1), <c>Pan</c> (base 0) and the stage factors (base 0).
        /// </summary>
        public static bool BaseParameter(ModDestination destination, out SubtractiveParam parameter)
        {
            switch (destination)
            {
                case ModDestination.Osc2Pitch: parameter = SubtractiveParam.Osc2Semitones; return true;
                case ModDestination.PulseWidth: parameter = SubtractiveParam.PulseWidth; return true;
                case ModDestination.Osc1Level: parameter = SubtractiveParam.Osc1Level; return true;
                case ModDestination.Osc2Level: parameter = SubtractiveParam.Osc2Level; return true;
                case ModDestination.NoiseLevel: parameter = SubtractiveParam.NoiseLevel; return true;
                case ModDestination.Cutoff: parameter = SubtractiveParam.CutoffHz; return true;
                case ModDestination.Resonance: parameter = SubtractiveParam.Resonance; return true;
                default: parameter = SubtractiveParam.MasterGainDb; return false;
            }
        }

        /// <summary>The base a destination without a parameter has (sound phase 6, M5): a gain of 1 for <c>Level</c>, 0 otherwise.</summary>
        public static float ConstantBase(ModDestination destination) => destination == ModDestination.Level ? 1f : 0f;

        /// <summary>
        /// An absolute value clamped to what it may be (sound phase 6, M5): its parameter's range, a
        /// pitch 0 to 135, a level (a gain) 0 to 2, a pan ±1, a stage time ±6 octaves, a peak ±1.
        /// </summary>
        public static float ClampAbsolute(ModDestination destination, float value)
        {
            if (BaseParameter(destination, out SubtractiveParam p)) return Spec(p).Clamp(value);
            switch (destination)
            {
                case ModDestination.Pitch: return math.clamp(value, 0f, 135f);
                case ModDestination.Level: return math.clamp(value, 0f, 2f);
                case ModDestination.Pan: return math.clamp(value, -1f, 1f);
                case ModDestination.AmpPeak:
                case ModDestination.FilterPeak: return math.clamp(value, -1f, 1f);
                case ModDestination.None: return value;
                default: return math.clamp(value, -BreakpointEnvelope.MaxTimeOctaves, BreakpointEnvelope.MaxTimeOctaves);
            }
        }

        /// <summary>What one unit of a slot's amount moves its destination by, and in what unit.</summary>
        public static float DestinationScale(ModDestination destination, out ParamUnit unit)
        {
            switch (destination)
            {
                case ModDestination.Pitch:
                case ModDestination.Osc2Pitch:
                    unit = ParamUnit.Semitones;
                    return 24f;
                case ModDestination.PulseWidth:
                    unit = ParamUnit.Percent;
                    return 0.49f;
                case ModDestination.Cutoff:
                    unit = ParamUnit.Octaves;
                    return 8f;
                case ModDestination.Osc1Level:
                case ModDestination.Osc2Level:
                case ModDestination.NoiseLevel:
                case ModDestination.Resonance:
                case ModDestination.Level:
                    unit = ParamUnit.Percent;
                    return 1f;
                case ModDestination.Pan:
                    unit = ParamUnit.None;
                    return 1f;
                case ModDestination.AmpAttack:
                case ModDestination.AmpDecay:
                case ModDestination.AmpRelease:
                case ModDestination.FilterAttack:
                case ModDestination.FilterDecay:
                case ModDestination.FilterRelease:
                    // A stage time (phase 6): a whole amount is the whole range, 6 octaves.
                    unit = ParamUnit.Octaves;
                    return BreakpointEnvelope.MaxTimeOctaves;
                case ModDestination.AmpPeak:
                case ModDestination.FilterPeak:
                    unit = ParamUnit.Percent;
                    return 1f;
                default:
                    unit = ParamUnit.None;
                    return 0f;
            }
        }


        static ParamTable s_table;

        /// <summary>Every parameter's description, made at the first use and kept. Control side only.</summary>
        public static ParamTable Table => s_table ??= new ParamTable(Count, p => Describe((SubtractiveParam)p));

        /// <summary>Display and storage metadata, from <see cref="Table"/>. Control side only.</summary>
        public static ParamInfo Info(SubtractiveParam parameter) => Table[(int)parameter];

        static ParamInfo Describe(SubtractiveParam parameter)
        {
            ParamInfo Make(string label, ParamGroup group, ParamUnit unit, ParamTaper taper = ParamTaper.Linear) =>
                new ParamInfo
                {
                    id = parameter.ToString(), label = label, group = group, unit = unit, taper = taper,
                    kind = ParamKind.Continuous, persist = true, spec = Spec(parameter)
                };
            ParamInfo Choice(string label, ParamGroup group, params string[] choices)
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

            string[] shapes = { "Saw", "Pulse", "Triangle", "Sine" };
            const ParamGroup osc = ParamGroup.Oscillators, filter = ParamGroup.Filter;
            const ParamGroup amp = ParamGroup.AmpEnvelope, fenv = ParamGroup.FilterEnvelope, fx = ParamGroup.Effects;
            switch (parameter)
            {
                case SubtractiveParam.Osc1Shape: return Choice("Shape 1", osc, shapes);
                case SubtractiveParam.Osc1Level: return Make("Level 1", osc, ParamUnit.Percent);
                case SubtractiveParam.Osc2Shape: return Choice("Shape 2", osc, shapes);
                case SubtractiveParam.Osc2Level: return Make("Level 2", osc, ParamUnit.Percent);
                case SubtractiveParam.Osc2Semitones: return Stepped(Make("Semi 2", osc, ParamUnit.Semitones), 48);
                case SubtractiveParam.Osc2DetuneCents: return Make("Detune 2", osc, ParamUnit.Cents);
                case SubtractiveParam.PulseWidth: return Make("Width", osc, ParamUnit.Percent);
                case SubtractiveParam.NoiseLevel: return Make("Noise", osc, ParamUnit.Percent);
                case SubtractiveParam.FilterType: return Choice("Type", filter, "SVF LP", "SVF BP", "SVF HP", "Ladder");
                case SubtractiveParam.CutoffHz: return Make("Cutoff", filter, ParamUnit.Hz, ParamTaper.Exponential);
                case SubtractiveParam.Resonance: return Make("Resonance", filter, ParamUnit.Percent);
                case SubtractiveParam.FilterEnvOctaves: return Make("Env Amount", filter, ParamUnit.Octaves);
                case SubtractiveParam.FilterKeyTrack: return Make("Key Track", filter, ParamUnit.Percent);
                case SubtractiveParam.AmpAttack: return Make("Attack", amp, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.AmpDecay: return Make("Decay", amp, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.AmpSustain: return Make("Sustain", amp, ParamUnit.Percent);
                case SubtractiveParam.AmpRelease: return Make("Release", amp, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.FilterAttack: return Make("Attack", fenv, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.FilterDecay: return Make("Decay", fenv, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.FilterSustain: return Make("Sustain", fenv, ParamUnit.Percent);
                case SubtractiveParam.FilterRelease: return Make("Release", fenv, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.LfoRateHz: return Make("Rate", ParamGroup.Lfo, ParamUnit.Hz, ParamTaper.Exponential);
                case SubtractiveParam.LfoToPitchSemitones: return Make("To Pitch", ParamGroup.Lfo, ParamUnit.Semitones);
                case SubtractiveParam.LfoToCutoffOctaves: return Make("To Cutoff", ParamGroup.Lfo, ParamUnit.Octaves);
                case SubtractiveParam.GlideSeconds: return Make("Glide", ParamGroup.Performance, ParamUnit.Seconds, ParamTaper.Power);
                case SubtractiveParam.PitchBendSemitones:
                {
                    ParamInfo i = Make("Bend", ParamGroup.Performance, ParamUnit.Semitones);
                    i.persist = false;
                    return i;
                }
                case SubtractiveParam.MasterGainDb: return Make("Master", ParamGroup.Output, ParamUnit.Decibels);
                case SubtractiveParam.ChorusOn: return Toggle("Chorus", fx);
                case SubtractiveParam.ChorusRateHz: return Make("Rate", fx, ParamUnit.Hz, ParamTaper.Exponential);
                case SubtractiveParam.ChorusDepth: return Make("Depth", fx, ParamUnit.Percent);
                case SubtractiveParam.ChorusMix: return Make("Mix", fx, ParamUnit.Percent);
                case SubtractiveParam.DelayOn: return Toggle("Delay", fx);
                case SubtractiveParam.DelayTimeSeconds: return Make("Time", fx, ParamUnit.Seconds, ParamTaper.Exponential);
                case SubtractiveParam.DelayFeedback: return Make("Feedback", fx, ParamUnit.Percent);
                case SubtractiveParam.DelayMix: return Make("Mix", fx, ParamUnit.Percent);
                case SubtractiveParam.ReverbOn: return Toggle("Reverb", fx);
                case SubtractiveParam.ReverbDecaySeconds: return Make("Decay", fx, ParamUnit.Seconds, ParamTaper.Exponential);
                case SubtractiveParam.ReverbDamping: return Make("Damping", fx, ParamUnit.Percent);
                case SubtractiveParam.ReverbMix: return Make("Mix", fx, ParamUnit.Percent);
                case SubtractiveParam.ModWheel:
                {
                    ParamInfo i = Make("Mod Wheel", ParamGroup.Performance, ParamUnit.Percent);
                    i.persist = false;
                    return i;
                }
                case SubtractiveParam.Macro1: return Make("Macro 1", ParamGroup.Modulation, ParamUnit.Percent);
                case SubtractiveParam.Macro2: return Make("Macro 2", ParamGroup.Modulation, ParamUnit.Percent);
                case SubtractiveParam.Macro3: return Make("Macro 3", ParamGroup.Modulation, ParamUnit.Percent);
                case SubtractiveParam.Macro4: return Make("Macro 4", ParamGroup.Modulation, ParamUnit.Percent);
                case SubtractiveParam.Lfo2RateHz: return Make("LFO 2 Rate", ParamGroup.Modulation, ParamUnit.Hz, ParamTaper.Exponential);
                case SubtractiveParam.UnisonVoices: return Stepped(Make("Voices", ParamGroup.Unison, ParamUnit.None), 3);
                case SubtractiveParam.UnisonDetuneCents: return Make("Detune", ParamGroup.Unison, ParamUnit.Cents);
                case SubtractiveParam.UnisonSpread: return Make("Spread", ParamGroup.Unison, ParamUnit.Percent);
            }
            int slot = SlotOf(parameter);
            if (slot >= 0)
            {
                string n = (slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (IsScale(parameter)) return Choice("Scale " + n, ParamGroup.Modulation, ModulationText.SourceLabels());
                switch ((parameter - SubtractiveParam.Mod1Source) % 3)
                {
                    case 0: return Choice("Source " + n, ParamGroup.Modulation, ModulationText.SourceLabels());
                    case 1: return Choice("Destination " + n, ParamGroup.Modulation, ModulationText.DestinationLabels());
                    default: return Make("Amount " + n, ParamGroup.Modulation, ParamUnit.None);
                }
            }
            switch (parameter)
            {
                default: return Make(parameter.ToString(), ParamGroup.Output, ParamUnit.None);
            }
        }

        /// <summary>The parameter whose <see cref="ParamInfo.id"/> is <paramref name="id"/> (ordinal, case-sensitive).</summary>
        public static bool TryParse(string id, out SubtractiveParam parameter)
        {
            bool found = Table.TryFind(id, out int p);
            parameter = found ? (SubtractiveParam)p : default;
            return found;
        }

        /// <summary>Range, default and smoothing time of each parameter. Shapes, filter type, times and glide are not smoothed.</summary>
        public static ParamSpec Spec(SubtractiveParam parameter)
        {
            const float level = 0.01f;
            switch (parameter)
            {
                case SubtractiveParam.Osc1Shape: return new ParamSpec(0f, 3f, 0f, 0f);
                case SubtractiveParam.Osc1Level: return new ParamSpec(0f, 1f, 1f, level);
                case SubtractiveParam.Osc2Shape: return new ParamSpec(0f, 3f, 0f, 0f);
                case SubtractiveParam.Osc2Level: return new ParamSpec(0f, 1f, 0f, level);
                case SubtractiveParam.Osc2Semitones: return new ParamSpec(-24f, 24f, 0f, level);
                case SubtractiveParam.Osc2DetuneCents: return new ParamSpec(-100f, 100f, 0f, level);
                case SubtractiveParam.PulseWidth: return new ParamSpec(0.01f, 0.99f, 0.5f, level);
                case SubtractiveParam.NoiseLevel: return new ParamSpec(0f, 1f, 0f, level);
                case SubtractiveParam.FilterType: return new ParamSpec(0f, 3f, 0f, 0f);
                case SubtractiveParam.CutoffHz: return new ParamSpec(20f, 20000f, 4000f, level);
                case SubtractiveParam.Resonance: return new ParamSpec(0f, 1f, 0f, level);
                case SubtractiveParam.FilterEnvOctaves: return new ParamSpec(-8f, 8f, 0f, level);
                case SubtractiveParam.FilterKeyTrack: return new ParamSpec(0f, 1f, 0f, level);
                case SubtractiveParam.AmpAttack: return new ParamSpec(0f, 10f, 0.005f, 0f);
                case SubtractiveParam.AmpDecay: return new ParamSpec(0f, 10f, 0.2f, 0f);
                case SubtractiveParam.AmpSustain: return new ParamSpec(0f, 1f, 0.8f, level);
                case SubtractiveParam.AmpRelease: return new ParamSpec(0f, 10f, 0.2f, 0f);
                case SubtractiveParam.FilterAttack: return new ParamSpec(0f, 10f, 0.005f, 0f);
                case SubtractiveParam.FilterDecay: return new ParamSpec(0f, 10f, 0.3f, 0f);
                case SubtractiveParam.FilterSustain: return new ParamSpec(0f, 1f, 0f, level);
                case SubtractiveParam.FilterRelease: return new ParamSpec(0f, 10f, 0.2f, 0f);
                case SubtractiveParam.LfoRateHz: return new ParamSpec(0.01f, 50f, 5f, level);
                case SubtractiveParam.LfoToPitchSemitones: return new ParamSpec(0f, 12f, 0f, level);
                case SubtractiveParam.LfoToCutoffOctaves: return new ParamSpec(0f, 8f, 0f, level);
                case SubtractiveParam.GlideSeconds: return new ParamSpec(0f, 5f, 0f, 0f);
                case SubtractiveParam.PitchBendSemitones: return new ParamSpec(-24f, 24f, 0f, 0.005f);
                case SubtractiveParam.MasterGainDb: return new ParamSpec(-96f, 0f, -12f, 0.02f);
                case SubtractiveParam.ChorusOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case SubtractiveParam.ChorusRateHz: return new ParamSpec(0.05f, 5f, 0.8f, level);
                case SubtractiveParam.ChorusDepth: return new ParamSpec(0f, 1f, 0.5f, level);
                case SubtractiveParam.ChorusMix: return new ParamSpec(0f, 1f, 0.5f, level);
                case SubtractiveParam.DelayOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case SubtractiveParam.DelayTimeSeconds: return new ParamSpec(0.01f, 2f, 0.35f, 0.05f);
                case SubtractiveParam.DelayFeedback: return new ParamSpec(0f, 0.95f, 0.35f, level);
                case SubtractiveParam.DelayMix: return new ParamSpec(0f, 1f, 0.3f, level);
                case SubtractiveParam.ReverbOn: return new ParamSpec(0f, 1f, 0f, 0f);
                case SubtractiveParam.ReverbDecaySeconds: return new ParamSpec(0.2f, 10f, 2f, 0.05f);
                case SubtractiveParam.ReverbDamping: return new ParamSpec(0f, 1f, 0.3f, level);
                case SubtractiveParam.ReverbMix: return new ParamSpec(0f, 1f, 0.25f, level);
                case SubtractiveParam.ModWheel: return new ParamSpec(0f, 1f, 0f, level);
                // Signed: the patch's own sound is at 0 (Virtual Instrument phase 4, M3).
                case SubtractiveParam.Macro1:
                case SubtractiveParam.Macro2:
                case SubtractiveParam.Macro3:
                case SubtractiveParam.Macro4: return new ParamSpec(-1f, 1f, 0f, level);
                case SubtractiveParam.Lfo2RateHz: return new ParamSpec(0.01f, 50f, 2f, level);
                case SubtractiveParam.UnisonVoices: return new ParamSpec(1f, 4f, 1f, 0f);
                case SubtractiveParam.UnisonDetuneCents: return new ParamSpec(0f, 50f, 12f, level);
                case SubtractiveParam.UnisonSpread: return new ParamSpec(0f, 1f, 0.5f, level);
            }
            int slot = SlotOf(parameter);
            if (slot >= 0)
            {
                if (IsScale(parameter)) return new ParamSpec(0f, ModSourceCount - 1, 0f, 0f);
                switch ((parameter - SubtractiveParam.Mod1Source) % 3)
                {
                    case 0: return new ParamSpec(0f, ModSourceCount - 1, 0f, 0f);
                    case 1: return new ParamSpec(0f, ModDestinationCount - 1, 0f, 0f);
                    default: return new ParamSpec(-1f, 1f, 0f, level);
                }
            }
            switch (parameter)
            {
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }
    }
}
