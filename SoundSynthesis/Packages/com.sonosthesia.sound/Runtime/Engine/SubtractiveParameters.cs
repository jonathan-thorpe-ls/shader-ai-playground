// SPDX-License-Identifier: MIT

using Unity.Mathematics;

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

    public static class SubtractiveParameters
    {
        /// <summary>
        /// Number of parameters. A constant because native state sizes depend on it; a test checks
        /// that it equals the number of <see cref="SubtractiveParam"/> values, which are numbered
        /// from 0 without gaps. New parameters are appended to the enum.
        /// </summary>
        public const int Count = 39;

        /// <summary>Display and storage metadata (phase 2 plan §7.1). Allocates; main thread only.</summary>
        public static ParamInfo Info(SubtractiveParam parameter)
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
                default: return Make(parameter.ToString(), ParamGroup.Output, ParamUnit.None);
            }
        }

        /// <summary>The parameter whose <see cref="ParamInfo.id"/> is <paramref name="id"/> (ordinal, case-sensitive).</summary>
        public static bool TryParse(string id, out SubtractiveParam parameter)
        {
            for (int p = 0; p < Count; p++)
            {
                if (((SubtractiveParam)p).ToString() != id) continue;
                parameter = (SubtractiveParam)p;
                return true;
            }
            parameter = default;
            return false;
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
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }
    }
}
