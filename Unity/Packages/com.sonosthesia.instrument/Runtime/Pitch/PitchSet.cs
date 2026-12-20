using System;
using System.Collections.Generic;
using System.Text;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// Which pitches a layout plays (plan §5.4, D11): a tuning, a scale or none, and a root.
    /// It is a function from a whole number, the step, to a pitch. Step 0 is the scale's first
    /// degree on the root; with 7 degrees, step 7 is one period up and step −1 the last degree
    /// one period down. With no scale every degree of the tuning is a step. Immutable.
    /// </summary>
    public sealed class PitchSet
    {
        public Tuning Tuning { get; }
        /// <summary>The scale, or null for every degree of the tuning.</summary>
        public Scale Scale { get; }
        /// <summary>The root as a note number: where the tuning's degree 0 lies.</summary>
        public double Root { get; }
        /// <summary>Why the scale was set aside, or null.</summary>
        public string Problem { get; }

        /// <summary>Degrees in one period: the scale's, or the tuning's.</summary>
        public int DegreeCount => Scale?.Count ?? Tuning.Size;

        public PitchSet(Tuning tuning, Scale scale, double root)
        {
            Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
            Root = root;
            if (scale != null && scale.TuningSize != tuning.Size)
            {
                Problem = $"The scale '{scale.Name}' is written for a tuning of {scale.TuningSize} and the tuning '{tuning.Name}' has {tuning.Size}: every degree of the tuning is used.";
                scale = null;
            }
            Scale = scale;
        }

        /// <summary>The degree of a step within its period, 0 to DegreeCount − 1.</summary>
        public int Degree(int step) => PitchMath.Mod(step, DegreeCount);

        /// <summary>The period of a step: 0 for the first, −1 below it.</summary>
        public int Period(int step) => PitchMath.FloorDiv(step, DegreeCount);

        /// <summary>The index into the tuning, across periods, of a step.</summary>
        public int TuningIndex(int step)
        {
            int degree = Degree(step);
            int index = Scale != null ? Scale.Degree(degree) : degree;
            return Period(step) * Tuning.Size + index;
        }

        /// <summary>The cents of a step above the root.</summary>
        public double Cents(int step) => Tuning.Cents(TuningIndex(step));

        /// <summary>The note number of a step.</summary>
        public double Pitch(int step) => Root + Cents(step) / 100.0;

        /// <summary>The note number of an index of the tuning, in the scale or not (a keyboard's ghost keys).</summary>
        public double PitchOfIndex(int tuningIndex) => Root + Tuning.Cents(tuningIndex) / 100.0;

        /// <summary>The step whose tuning index this is, if the scale has it.</summary>
        public bool TryStepOfIndex(int tuningIndex, out int step)
        {
            int size = Tuning.Size;
            int period = PitchMath.FloorDiv(tuningIndex, size);
            int within = PitchMath.Mod(tuningIndex, size);
            if (Scale == null)
            {
                step = tuningIndex;
                return true;
            }
            for (int d = 0; d < Scale.Count; d++)
            {
                if (Scale.Degree(d) != within) continue;
                step = period * Scale.Count + d;
                return true;
            }
            step = 0;
            return false;
        }

        /// <summary>The name of a step's degree: the scale's name, or the tuning's text where there is no scale.</summary>
        public string DegreeName(int step)
        {
            int degree = Degree(step);
            return Scale != null ? Scale.DegreeName(degree) : Shown(Tuning.DegreeText(degree));
        }

        /// <summary>A tuning's text as a label: decimal cents without their trailing zeros ("100.00000" is "100").</summary>
        private static string Shown(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('.') < 0) return text;
            for (int i = 0; i < text.Length; i++)
                if (!char.IsDigit(text[i]) && text[i] != '.' && text[i] != '-') return text;
            string shown = text.TrimEnd('0').TrimEnd('.');
            return shown.Length > 0 && shown != "-" ? shown : "0";
        }

        /// <summary>The degree's name with a mark per period away from the root's: Ga' one up, Ni, one down.</summary>
        public string Label(int step)
        {
            int period = Period(step);
            string name = DegreeName(step);
            if (period == 0) return name;
            StringBuilder made = new(name);
            made.Append(period > 0 ? '\'' : ',', Math.Abs(period));
            return made.ToString();
        }

        /// <summary>The step a degree name names, with its marks of period ("Ga'", "Ni,", "Sa").</summary>
        public bool TryStepOfName(string text, out int step)
        {
            step = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string name = text.Trim();
            int period = 0;
            while (name.Length > 0 && (name[name.Length - 1] == '\'' || name[name.Length - 1] == ','))
            {
                period += name[name.Length - 1] == '\'' ? 1 : -1;
                name = name.Substring(0, name.Length - 1).TrimEnd();
            }
            if (name.Length == 0) return false;
            string wanted = PitchNotation.Normalise(name);
            for (int d = 0; d < DegreeCount; d++)
            {
                string own = Scale != null ? Scale.DegreeName(d) : Tuning.DegreeText(d);
                if (PitchNotation.Normalise(own) != wanted && (Scale != null || PitchNotation.Normalise(Shown(own)) != wanted)) continue;
                step = period * DegreeCount + d;
                return true;
            }
            return false;
        }

        /// <summary>The steps of a range given as a first step and a count, in rising order.</summary>
        public void Steps(int first, int count, List<int> steps)
        {
            steps.Clear();
            for (int i = 0; i < Math.Max(0, count); i++) steps.Add(first + i);
        }

        /// <summary>
        /// The steps whose pitches lie from a lowest to a highest note number, both included
        /// (within a hundredth of a cent), in rising order; at most <paramref name="maximum"/>.
        /// </summary>
        public void StepsBetween(double lowest, double highest, List<int> steps, int maximum = 1024)
        {
            steps.Clear();
            if (highest < lowest) (lowest, highest) = (highest, lowest);
            const double epsilon = 1e-4;
            double periodNotes = Tuning.PeriodCents / 100.0;
            int start = (int)Math.Floor((lowest - Root) / periodNotes) * DegreeCount - DegreeCount;
            while (Pitch(start) > lowest - epsilon) start -= DegreeCount;
            for (int s = start; steps.Count < maximum; s++)
            {
                double p = Pitch(s);
                if (p > highest + epsilon) break;
                if (p >= lowest - epsilon) steps.Add(s);
            }
        }

        public override string ToString() => Scale != null ? $"{Scale.Name} on {Tuning.Name}, root {Root:0.##}" : $"{Tuning.Name}, root {Root:0.##}";
    }
}
