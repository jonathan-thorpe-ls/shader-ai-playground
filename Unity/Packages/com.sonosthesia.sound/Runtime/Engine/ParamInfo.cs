// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace Sonosthesia.Sound.Engine
{
    public enum ParamGroup
    {
        Oscillators,
        Filter,
        AmpEnvelope,
        FilterEnvelope,
        Lfo,
        Performance,
        Output,
        Effects,
        Modulation,
        Unison,
        /// <summary>The scraped resonator's body (phase 4, M12).</summary>
        Body,
        /// <summary>The scraped resonator's excitation (phase 4, M12).</summary>
        Excitation,
        // The wavetable synthesizer's groups (phase 5 plan §5.8, M6).
        ModOscillator,
        NoiseAndFeedback,
        Filters,
        Inserts,
        Amplitude,
        Envelopes,
        Modulators,
        Macros,
        Routes,
        Voicing,
    }

    public enum ParamUnit
    {
        None,
        Hz,
        Seconds,
        Semitones,
        Cents,
        Octaves,
        Decibels,
        /// <summary>A value in 0..1 shown as a percentage.</summary>
        Percent,
    }

    /// <summary>How a parameter's range maps to the normalised 0..1 of a control.</summary>
    public enum ParamTaper
    {
        Linear,
        /// <summary>Equal ratios per equal travel; for ranges whose minimum is above zero.</summary>
        Exponential,
        /// <summary>Cubic: value = min + (max - min) t^3; for times that start at zero.</summary>
        Power,
    }

    public enum ParamKind
    {
        Continuous,
        /// <summary>Whole values 0 .. n - 1, one per entry of <see cref="ParamInfo.choices"/>.</summary>
        Choice,
        Toggle,
    }

    /// <summary>
    /// Display and storage metadata of a parameter (phase 2 plan §7.1), beside its
    /// <see cref="ParamSpec"/>. Main thread only: it holds managed strings.
    /// </summary>
    public struct ParamInfo
    {
        /// <summary>The enum name: the stable name used in patches.</summary>
        public string id;
        public string label;
        public ParamGroup group;
        public ParamUnit unit;
        public ParamTaper taper;
        public ParamKind kind;
        /// <summary>Labels of a <see cref="ParamKind.Choice"/> parameter; null otherwise.</summary>
        public string[] choices;
        /// <summary>Whole steps across the range for a stepped continuous control; 0 for none.</summary>
        public int steps;
        /// <summary>False for performance values a patch must not store.</summary>
        public bool persist;
        public ParamSpec spec;

        /// <summary>A range that spans zero: a control draws it from the centre.</summary>
        public bool Bipolar => spec.min < 0f && spec.max > 0f;

        /// <summary>Normalised position 0..1 of a value (clamped to the range).</summary>
        public float ToNormalised(float value)
        {
            float min = spec.min, max = spec.max;
            if (max <= min) return 0f;
            double v = Math.Max(min, Math.Min(max, value));
            double t;
            switch (taper)
            {
                case ParamTaper.Exponential:
                    t = Math.Log(v / min) / Math.Log((double)max / min);
                    break;
                case ParamTaper.Power:
                    t = Math.Pow((v - min) / (max - min), 1.0 / 3.0);
                    break;
                default:
                    t = (v - min) / (max - min);
                    break;
            }
            return (float)Math.Max(0.0, Math.Min(1.0, t));
        }

        /// <summary>Value at a normalised position (clamped to 0..1); choices and toggles round to a whole value.</summary>
        public float FromNormalised(float normalised)
        {
            float min = spec.min, max = spec.max;
            double t = Math.Max(0.0, Math.Min(1.0, normalised));
            double v;
            switch (taper)
            {
                case ParamTaper.Exponential:
                    v = min * Math.Pow((double)max / min, t);
                    break;
                case ParamTaper.Power:
                    v = min + (max - min) * t * t * t;
                    break;
                default:
                    v = min + (max - min) * t;
                    break;
            }
            if (kind != ParamKind.Continuous) v = Math.Round(v);
            return (float)Math.Max(min, Math.Min(max, v));
        }

        /// <summary>The value as display text, with a point as the decimal separator whatever the culture.</summary>
        public string Format(float value)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            switch (kind)
            {
                case ParamKind.Choice:
                {
                    int i = (int)Math.Round(value);
                    return choices != null && i >= 0 && i < choices.Length ? choices[i] : i.ToString(c);
                }
                case ParamKind.Toggle:
                    return value >= 0.5f ? "On" : "Off";
            }
            string sign = Bipolar && value > 0f ? "+" : "";
            switch (unit)
            {
                case ParamUnit.Hz:
                    if (value >= 1000f) return (value / 1000f).ToString(value >= 10000f ? "0.0" : "0.00", c) + " kHz";
                    return value.ToString(value >= 100f ? "0" : value >= 10f ? "0.0" : "0.00", c) + " Hz";
                case ParamUnit.Seconds:
                    if (value < 1f) return (value * 1000f).ToString(value < 0.01f ? "0.0" : "0", c) + " ms";
                    return value.ToString("0.00", c) + " s";
                case ParamUnit.Semitones:
                    return sign + value.ToString(steps > 0 ? "0" : "0.0", c) + " st";
                case ParamUnit.Cents:
                    return sign + value.ToString("0", c) + " ct";
                case ParamUnit.Octaves:
                    return sign + value.ToString("0.0", c) + " oct";
                case ParamUnit.Decibels:
                    return value.ToString("0.0", c) + " dB";
                case ParamUnit.Percent:
                    return sign + (value * 100f).ToString("0", c) + " %";
                default:
                    return sign + value.ToString(steps > 0 ? "0" : "0.00", c);
            }
        }
    }
}
