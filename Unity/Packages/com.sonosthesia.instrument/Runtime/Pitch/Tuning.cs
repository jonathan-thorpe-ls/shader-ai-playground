using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// Which pitches exist in one period above a root (plan §5.4, D6): equal steps of a period,
    /// or a list written as ratios or as cents. The first degree is 0 cents; the period is 2/1
    /// unless said otherwise. Each degree keeps the text it was written with, so that 3/2 is
    /// shown as 3/2. Immutable.
    /// </summary>
    public sealed class Tuning
    {
        private readonly double[] _cents;
        private readonly string[] _texts;

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public string Source { get; }
        /// <summary>The period in cents: 1200 for 2/1, about 1902 for 3/1.</summary>
        public double PeriodCents { get; }
        public string PeriodText { get; }
        /// <summary>Degrees in one period, the first (0 cents) among them.</summary>
        public int Size => _cents.Length;

        private Tuning(string id, string name, string description, string source, double[] cents, string[] texts, double period, string periodText)
        {
            Id = id ?? "";
            Name = string.IsNullOrEmpty(name) ? Id : name;
            Description = description ?? "";
            Source = source ?? "";
            _cents = cents;
            _texts = texts;
            PeriodCents = period;
            PeriodText = periodText;
        }

        /// <summary>The cents of a degree within the period (0 ≤ index &lt; Size).</summary>
        public double DegreeCents(int degree) => _cents[degree];

        /// <summary>A degree as it was written: "3/2", "701.955", "1/1".</summary>
        public string DegreeText(int degree) => _texts[degree];

        /// <summary>The cents above the root of any index of the tuning, across periods: index Size is the period.</summary>
        public double Cents(int index)
        {
            int period = PitchMath.FloorDiv(index, Size);
            return period * PeriodCents + _cents[PitchMath.Mod(index, Size)];
        }

        /// <summary>Equal steps of a period (in cents).</summary>
        public static Tuning Equal(int steps, double periodCents = PitchMath.OctaveCents, string id = null, string name = null, string source = null)
        {
            if (steps < 1) throw new ArgumentOutOfRangeException(nameof(steps));
            if (periodCents <= 0) throw new ArgumentOutOfRangeException(nameof(periodCents));
            double[] cents = new double[steps];
            string[] texts = new string[steps];
            for (int i = 0; i < steps; i++)
            {
                cents[i] = periodCents * i / steps;
                texts[i] = Format(cents[i]);
            }
            string periodText = Math.Abs(periodCents - PitchMath.OctaveCents) < 1e-9 ? "2/1" : Format(periodCents);
            return new Tuning(id ?? $"{steps}-edo", name ?? $"{steps} equal steps of {periodText}", "", source ?? "Definition: equal division of the period.",
                cents, texts, periodCents, periodText);
        }

        /// <summary>
        /// A tuning from the texts of its degrees above the root, as a Scala file lists them: the
        /// first degree (1/1) is implied, and the last text is the period. A text with a '.' is in
        /// cents; otherwise it is a ratio "a/b" or a whole number "a" (a/1).
        /// </summary>
        public static bool TryCreate(string id, string name, string description, string source, IReadOnlyList<string> pitchTexts,
            out Tuning tuning, out string error)
        {
            tuning = null;
            error = null;
            if (pitchTexts == null || pitchTexts.Count == 0)
            {
                error = "no pitches: a tuning needs at least its period";
                return false;
            }
            double[] cents = new double[pitchTexts.Count];
            string[] texts = new string[pitchTexts.Count];
            cents[0] = 0.0;
            texts[0] = "1/1";
            double period = 0.0;
            string periodText = "";
            for (int i = 0; i < pitchTexts.Count; i++)
            {
                string text = pitchTexts[i]?.Trim() ?? "";
                if (!TryParsePitch(text, out double value, out string why))
                {
                    error = $"pitch {i + 1} '{text}': {why}";
                    return false;
                }
                if (i == pitchTexts.Count - 1)
                {
                    period = value;
                    periodText = text;
                }
                else
                {
                    cents[i + 1] = value;
                    texts[i + 1] = text;
                }
            }
            if (period <= 0.0)
            {
                error = $"the period '{periodText}' is not above the root";
                return false;
            }
            for (int i = 1; i < cents.Length; i++)
            {
                if (cents[i] <= cents[i - 1])
                {
                    error = $"pitch {i} '{texts[i]}' does not rise above '{texts[i - 1]}'";
                    return false;
                }
                if (cents[i] >= period)
                {
                    error = $"pitch {i} '{texts[i]}' is not below the period '{periodText}'";
                    return false;
                }
            }
            tuning = new Tuning(id, name, description, source, cents, texts, period, periodText);
            return true;
        }

        /// <summary>A pitch as a Scala file writes it: cents if it has a '.', else a ratio or a whole number.</summary>
        public static bool TryParsePitch(string text, out double cents, out string error)
        {
            cents = 0.0;
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                error = "empty";
                return false;
            }
            if (text.IndexOf('.') >= 0)
            {
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out cents)) return true;
                error = "not a number of cents";
                return false;
            }
            int slash = text.IndexOf('/');
            string a = slash >= 0 ? text.Substring(0, slash) : text;
            string b = slash >= 0 ? text.Substring(slash + 1) : "1";
            if (!long.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out long numerator) ||
                !long.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out long denominator))
            {
                error = "not a ratio";
                return false;
            }
            if (numerator <= 0 || denominator <= 0)
            {
                error = "a ratio's terms must be above 0";
                return false;
            }
            cents = PitchMath.CentsOfRatio((double)numerator / denominator);
            return true;
        }

        public static string Format(double cents) => cents.ToString("0.###", CultureInfo.InvariantCulture);

        public override string ToString() => $"{Name} ({Size} in {PeriodText})";
    }
}
