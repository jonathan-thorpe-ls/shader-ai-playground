using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>The form a text was read as (plan §5.3).</summary>
    public enum PitchForm
    {
        None,
        /// <summary><c>@5</c>, <c>@-2</c>: a step of the pitch set.</summary>
        Step,
        /// <summary><c>440Hz</c>, <c>261.63 hz</c>.</summary>
        Frequency,
        /// <summary><c>+702c</c>, <c>-50c</c>: cents above or below the root.</summary>
        Cents,
        /// <summary><c>3/2</c>: a ratio above the root.</summary>
        Ratio,
        /// <summary><c>61.5</c>.</summary>
        NoteNumber,
        /// <summary><c>A#3</c>, <c>Bb3</c>, <c>C4 +14c</c>.</summary>
        NoteName,
        /// <summary><c>Sa</c>, <c>komal Re</c>, <c>Ga'</c>, <c>Ni,</c>: a named degree of the scale in use.</summary>
        DegreeName,
        /// <summary><c>Snare</c>: a name of a name table.</summary>
        TableName,
    }

    /// <summary>
    /// What a text needs besides itself to become a note number (plan §5.3): the octave of middle
    /// C (D4), the reference for A4 (D5), the root, the pitch set and a name table. A part that is
    /// missing makes the forms that need it a problem.
    /// </summary>
    public struct PitchContext
    {
        /// <summary>The octave number of note 60: 4 (C4, the default) or 3 (C3, as Ableton Live shows it).</summary>
        public int MiddleCOctave;
        /// <summary>The frequency of A4 in hertz; 440 by default. It moves note names, and through them the root.</summary>
        public double ReferenceA4;
        public bool HasRoot;
        public double Root;
        public PitchSet Set;
        public NameTable Table;

        public static PitchContext Default => new() { MiddleCOctave = 4, ReferenceA4 = PitchMath.StandardA4, Table = NameTable.GeneralMidiPercussion() };

        /// <summary>A context for pitches relative to a pitch set: its root, the set, and the defaults.</summary>
        public static PitchContext Of(PitchSet set, int middleCOctave = 4, double referenceA4 = PitchMath.StandardA4) => new()
        {
            MiddleCOctave = middleCOctave,
            ReferenceA4 = referenceA4,
            HasRoot = set != null,
            Root = set?.Root ?? 0.0,
            Set = set,
            Table = NameTable.GeneralMidiPercussion(),
        };

        public int Octave => MiddleCOctave == 0 ? 4 : MiddleCOctave;
        public double Reference => ReferenceA4 > 0.0 ? ReferenceA4 : PitchMath.StandardA4;
    }

    /// <summary>A text read as a pitch: its note number and form, or a problem.</summary>
    public readonly struct ResolvedPitch
    {
        public readonly double Note;
        public readonly PitchForm Form;
        /// <summary>The step, for <see cref="PitchForm.Step"/> and <see cref="PitchForm.DegreeName"/>.</summary>
        public readonly int Step;
        public readonly string Problem;

        public ResolvedPitch(double note, PitchForm form, int step = 0, string problem = null)
        {
            Note = note;
            Form = form;
            Step = step;
            Problem = problem;
        }

        public static ResolvedPitch Fail(string problem) => new(0.0, PitchForm.None, 0, problem);

        public bool IsValid => Form != PitchForm.None && Problem == null;

        public override string ToString() => IsValid ? $"{Note:0.###} ({Form})" : $"problem: {Problem}";
    }

    /// <summary>
    /// Reads a pitch typed in any notation (plan §5.3, D2, D3) and writes one. A function of the
    /// text and a context, with no state, so it is tested by a table of texts and answers.
    /// <para>
    /// A text is tried against the forms in this order, and the first that matches decides, even
    /// if it then fails: a step (<c>@5</c>); a frequency (<c>440Hz</c>); cents above the root
    /// (<c>+702c</c>); a ratio above the root (<c>3/2</c>); a note number (<c>61.5</c>); a note
    /// name with its octave and cents if given (<c>A#3</c>, <c>C4 +14c</c>); a degree name of the
    /// scale in use, with <c>'</c> for one period up and <c>,</c> for one down (<c>Ga'</c>); a
    /// name of the name table (<c>Snare</c>). So <c>D5</c> is a note name and <c>Re</c> a degree.
    /// A note number outside 0 to 127 is a problem.
    /// </para>
    /// </summary>
    public static class PitchNotation
    {
        private static readonly Regex StepForm = new(@"^@\s*([+-]?\d+)$", RegexOptions.CultureInvariant);
        private static readonly Regex FrequencyForm = new(@"^(\d+(?:\.\d+)?)\s*hz$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex CentsForm = new(@"^([+-]?\d+(?:\.\d+)?)\s*c$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex RatioForm = new(@"^(\d+(?:\.\d+)?)\s*/\s*(\d+(?:\.\d+)?)$", RegexOptions.CultureInvariant);
        private static readonly Regex NumberForm = new(@"^[+-]?\d+(?:\.\d+)?$", RegexOptions.CultureInvariant);
        private static readonly Regex NameForm = new(@"^([A-Ga-g])((?:#|♯|b|♭|x|𝄪)*)(-?\d+)(?:\s*([+-]\d+(?:\.\d+)?)\s*c)?$", RegexOptions.CultureInvariant);

        private static readonly int[] PitchClasses = { 9, 11, 0, 2, 4, 5, 7 }; // A B C D E F G
        private static readonly string[] SharpNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        /// <summary>The order in which forms are tried; for the Inspector's help and the tests.</summary>
        public static readonly PitchForm[] Order =
        {
            PitchForm.Step, PitchForm.Frequency, PitchForm.Cents, PitchForm.Ratio, PitchForm.NoteNumber, PitchForm.NoteName,
            PitchForm.DegreeName, PitchForm.TableName,
        };

        public static ResolvedPitch Resolve(string text, in PitchContext context)
        {
            string t = text?.Trim() ?? "";
            if (t.Length == 0) return ResolvedPitch.Fail("nothing typed");
            Match m;

            if ((m = StepForm.Match(t)).Success)
            {
                if (context.Set == null) return ResolvedPitch.Fail($"'{t}' is a step, and there is no pitch set here");
                int step = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                return Checked(context.Set.Pitch(step), PitchForm.Step, step, t);
            }
            if ((m = FrequencyForm.Match(t)).Success)
            {
                double hertz = Number(m.Groups[1].Value);
                if (hertz <= 0.0) return ResolvedPitch.Fail($"'{t}': a frequency must be above 0 Hz");
                return Checked(PitchMath.NoteOfFrequency(hertz), PitchForm.Frequency, 0, t);
            }
            if ((m = CentsForm.Match(t)).Success)
            {
                if (!context.HasRoot) return ResolvedPitch.Fail($"'{t}' is in cents above the root, and there is no root here");
                return Checked(context.Root + Number(m.Groups[1].Value) / 100.0, PitchForm.Cents, 0, t);
            }
            if ((m = RatioForm.Match(t)).Success)
            {
                if (!context.HasRoot) return ResolvedPitch.Fail($"'{t}' is a ratio above the root, and there is no root here");
                double a = Number(m.Groups[1].Value), b = Number(m.Groups[2].Value);
                if (a <= 0.0 || b <= 0.0) return ResolvedPitch.Fail($"'{t}': a ratio's terms must be above 0");
                return Checked(context.Root + PitchMath.CentsOfRatio(a / b) / 100.0, PitchForm.Ratio, 0, t);
            }
            if (NumberForm.IsMatch(t)) return Checked(Number(t), PitchForm.NoteNumber, 0, t);
            if ((m = NameForm.Match(t)).Success)
            {
                int pitchClass = PitchClasses[char.ToUpperInvariant(m.Groups[1].Value[0]) - 'A'];
                int accidental = 0;
                foreach (char c in m.Groups[2].Value)
                    accidental += c switch { '#' or '♯' => 1, 'b' or '♭' => -1, 'x' => 2, _ => 0 };
                // '𝄪' is two UTF-16 units; count it once.
                accidental += 2 * CountOf(m.Groups[2].Value, "𝄪");
                int octave = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                double cents = m.Groups[4].Success ? Number(m.Groups[4].Value) : 0.0;
                double note = 60 + (octave - context.Octave) * 12 + pitchClass + accidental + cents / 100.0 + PitchMath.ReferenceShift(context.Reference);
                return Checked(note, PitchForm.NoteName, 0, t);
            }
            if (context.Set != null && context.Set.TryStepOfName(t, out int named))
                return Checked(context.Set.Pitch(named), PitchForm.DegreeName, named, t);
            if (context.Table != null && context.Table.TryGet(t, out double tabled))
                return Checked(tabled, PitchForm.TableName, 0, t);
            return context.Set == null
                ? ResolvedPitch.Fail($"'{t}' is not a note number, a note name (A#3), a frequency (440Hz), a ratio (3/2), cents (+702c), a step (@5) or a drum name")
                : ResolvedPitch.Fail($"'{t}' is not a pitch, nor a degree of '{(context.Set.Scale != null ? context.Set.Scale.Name : context.Set.Tuning.Name)}'");
        }

        private static ResolvedPitch Checked(double note, PitchForm form, int step, string text) =>
            PitchMath.InRange(note)
                ? new ResolvedPitch(note, form, step)
                : new ResolvedPitch(note, PitchForm.None, step, $"'{text}' is note {note:0.##}, outside 0 to 127");

        private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        private static int CountOf(string text, string part)
        {
            int count = 0;
            for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        /// <summary>A name with its case, spaces, hyphens and underscores taken out, for matching.</summary>
        public static string Normalise(string name)
        {
            StringBuilder made = new(name.Length);
            foreach (char c in name)
                if (!char.IsWhiteSpace(c) && c != '-' && c != '_') made.Append(char.ToLowerInvariant(c));
            return made.ToString();
        }

        // ------------------------------------------------------------------ writing

        /// <summary>
        /// The nearest note name of a note number, sharps only, with its cents when they are not
        /// 0 to a tenth: "C#4", "A4 +14c", "Bb" is written "A#". The reference for A4 moves the
        /// names, as it moves the names typed.
        /// </summary>
        public static string NoteName(double note, int middleCOctave = 4, double referenceA4 = PitchMath.StandardA4, bool withCents = true)
        {
            double shifted = note - PitchMath.ReferenceShift(referenceA4);
            int nearest = (int)Math.Round(shifted);
            double cents = (shifted - nearest) * 100.0;
            int octave = PitchMath.FloorDiv(nearest - 60, 12) + (middleCOctave == 0 ? 4 : middleCOctave);
            string name = SharpNames[PitchMath.Mod(nearest, 12)] + octave.ToString(CultureInfo.InvariantCulture);
            if (!withCents || Math.Abs(cents) < 0.05) return name;
            return name + " " + (cents >= 0 ? "+" : "") + cents.ToString("0.#", CultureInfo.InvariantCulture) + "c";
        }

        /// <summary>The second line of a pitch field: "61.50 · C#4 +50c · 284.4 Hz".</summary>
        public static string Describe(double note, int middleCOctave = 4, double referenceA4 = PitchMath.StandardA4) =>
            note.ToString("0.00", CultureInfo.InvariantCulture) + " · " + NoteName(note, middleCOctave, referenceA4) + " · " +
            FormatFrequency(PitchMath.FrequencyOfNote(note));

        public static string FormatFrequency(double hertz) =>
            hertz.ToString(hertz < 100 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + " Hz";

        /// <summary>A note number as typed text that reads back to it: "61.5".</summary>
        public static string FormatNumber(double note) => note.ToString("0.####", CultureInfo.InvariantCulture);

        /// <summary>Cents away from the nearest step of 12 equal steps: +2.0 for a just fifth.</summary>
        public static double CentsFromEqual(double note) => (note - Math.Round(note)) * 100.0;
    }
}
