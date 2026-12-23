// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M12).
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>The scraped resonator's parameters (phase 4 plan §5.6). Numbered from 0 without gaps; new ones are appended.</summary>
    public enum ResonatorParam
    {
        /// <summary>The pitch of the lowest mode, in MIDI note units.</summary>
        Tune,
        /// <summary>The body: 0 a string, 1 a free bar, 2 a plate; between whole values the ratios move in log frequency.</summary>
        Shape,
        /// <summary>How many modes sound, 4 to 32, whole.</summary>
        Modes,
        /// <summary>The lowest mode's time to fall by 60 dB.</summary>
        DecaySeconds,
        /// <summary>How much faster the higher modes die: each mode's decay is DecaySeconds × (f / f0)^(−2 Damping).</summary>
        Damping,
        /// <summary>A tilt of the modes' gains, (f / f0)^Brightness: ±6 dB per octave at ±1, the total kept constant.</summary>
        Brightness,
        /// <summary>The grain of the scraping: 0 raw noise, a smooth hiss; 1 held noise, coarse.</summary>
        Roughness,
        /// <summary>A strike's pulse: 5 ms long at 0, 0.2 ms at 1 (exponentially between).</summary>
        Hardness,
        /// <summary>How far the modes spread across the stereo field, alternately left and right.</summary>
        Width,
        ReverbMix,
        ReverbDecaySeconds,
        MasterGainDb,
    }

    /// <summary>What a contact's <see cref="SynthEventKind.VoiceParameter"/> moves (phase 4 plan §5.6).</summary>
    public enum ContactParam
    {
        /// <summary>0..1; the source maps its own speed (metres or pad widths per second) onto it.</summary>
        Speed,
        /// <summary>0..1.</summary>
        Pressure,
        /// <summary>0..1 along the body.</summary>
        Position,
    }

    [NoAutoStaticsCleanup]
    public static class ResonatorParameters
    {
        /// <summary>Number of parameters; a test checks that it equals the number of <see cref="ResonatorParam"/> values.</summary>
        public const int Count = 12;
        public const int ContactParamCount = 3;
        public const float MinTune = 24f, MaxTune = 96f;
        public const int MinModes = 4, MaxModes = 32;
        public const float LongestPulseSeconds = 0.005f, ShortestPulseSeconds = 0.0002f;

        /// <summary>Range, default and smoothing time of each parameter. <c>Modes</c> and <c>Hardness</c> are not smoothed.</summary>
        public static ParamSpec Spec(ResonatorParam parameter)
        {
            switch (parameter)
            {
                case ResonatorParam.Tune: return new ParamSpec(MinTune, MaxTune, 45f, 0.02f);
                case ResonatorParam.Shape: return new ParamSpec(0f, 2f, 0f, 0.05f);
                case ResonatorParam.Modes: return new ParamSpec(MinModes, MaxModes, 24f, 0f);
                case ResonatorParam.DecaySeconds: return new ParamSpec(0.1f, 20f, 3f, 0.05f);
                case ResonatorParam.Damping: return new ParamSpec(0f, 1f, 0.4f, 0.05f);
                case ResonatorParam.Brightness: return new ParamSpec(-1f, 1f, 0f, 0.05f);
                case ResonatorParam.Roughness: return new ParamSpec(0f, 1f, 0.5f, 0.02f);
                case ResonatorParam.Hardness: return new ParamSpec(0f, 1f, 0.6f, 0f);
                case ResonatorParam.Width: return new ParamSpec(0f, 1f, 0.5f, 0.02f);
                case ResonatorParam.ReverbMix: return new ParamSpec(0f, 1f, 0.2f, 0.01f);
                case ResonatorParam.ReverbDecaySeconds: return new ParamSpec(0.2f, 10f, 2.5f, 0.05f);
                case ResonatorParam.MasterGainDb: return new ParamSpec(-60f, 0f, -12f, 0.02f);
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }

        static ParamTable s_table;

        /// <summary>Every parameter's description, made at the first use and kept. Control side only.</summary>
        public static ParamTable Table => s_table ??= new ParamTable(Count, p => Describe((ResonatorParam)p));

        /// <summary>Display and storage metadata, from <see cref="Table"/>. Control side only.</summary>
        public static ParamInfo Info(ResonatorParam parameter) => Table[(int)parameter];

        static ParamInfo Describe(ResonatorParam parameter)
        {
            ParamInfo Make(string label, ParamGroup group, ParamUnit unit, ParamTaper taper = ParamTaper.Linear) =>
                new ParamInfo
                {
                    id = parameter.ToString(), label = label, group = group, unit = unit, taper = taper,
                    kind = ParamKind.Continuous, persist = true, spec = Spec(parameter)
                };
            switch (parameter)
            {
                case ResonatorParam.Tune: return Make("Tune", ParamGroup.Body, ParamUnit.Semitones);
                case ResonatorParam.Shape: return Make("Shape", ParamGroup.Body, ParamUnit.None);
                case ResonatorParam.Modes:
                {
                    ParamInfo i = Make("Modes", ParamGroup.Body, ParamUnit.None);
                    i.steps = MaxModes - MinModes;
                    return i;
                }
                case ResonatorParam.DecaySeconds: return Make("Decay", ParamGroup.Body, ParamUnit.Seconds, ParamTaper.Exponential);
                case ResonatorParam.Damping: return Make("Damping", ParamGroup.Body, ParamUnit.Percent);
                case ResonatorParam.Brightness: return Make("Brightness", ParamGroup.Body, ParamUnit.None);
                case ResonatorParam.Roughness: return Make("Roughness", ParamGroup.Excitation, ParamUnit.Percent);
                case ResonatorParam.Hardness: return Make("Hardness", ParamGroup.Excitation, ParamUnit.Percent);
                case ResonatorParam.Width: return Make("Width", ParamGroup.Output, ParamUnit.Percent);
                case ResonatorParam.ReverbMix: return Make("Reverb", ParamGroup.Effects, ParamUnit.Percent);
                case ResonatorParam.ReverbDecaySeconds: return Make("Reverb Decay", ParamGroup.Effects, ParamUnit.Seconds, ParamTaper.Exponential);
                case ResonatorParam.MasterGainDb: return Make("Master", ParamGroup.Output, ParamUnit.Decibels);
                default: return Make(parameter.ToString(), ParamGroup.Output, ParamUnit.None);
            }
        }

        /// <summary>The parameter whose <see cref="ParamInfo.id"/> is <paramref name="id"/> (ordinal, case-sensitive).</summary>
        public static bool TryParse(string id, out ResonatorParam parameter)
        {
            bool found = Table.TryFind(id, out int p);
            parameter = found ? (ResonatorParam)p : default;
            return found;
        }
    }
}
