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
        public const int Count = (int)SubtractiveParam.MasterGainDb + 1;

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
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }
    }
}
