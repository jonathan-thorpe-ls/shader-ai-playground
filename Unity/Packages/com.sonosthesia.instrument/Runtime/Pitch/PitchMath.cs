using System;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// The arithmetic every notation resolves through (plan D2): a pitch is a note number with a
    /// fraction, 69 is A4 at 440 Hz, and one unit is a twelfth of an octave, as the pitched
    /// schemas and the sound engine take it.
    /// </summary>
    public static class PitchMath
    {
        public const double StandardA4 = 440.0;
        public const double A4Note = 69.0;
        public const double OctaveCents = 1200.0;
        public const double MinimumNote = 0.0;
        public const double MaximumNote = 127.0;

        public static double NoteOfFrequency(double hertz) => A4Note + 12.0 * Math.Log(hertz / StandardA4, 2.0);

        public static double FrequencyOfNote(double note) => StandardA4 * Math.Pow(2.0, (note - A4Note) / 12.0);

        public static double CentsOfRatio(double ratio) => OctaveCents * Math.Log(ratio, 2.0);

        public static double RatioOfCents(double cents) => Math.Pow(2.0, cents / OctaveCents);

        /// <summary>How far a reference for A4 moves everything written as a note name, in note numbers.</summary>
        public static double ReferenceShift(double referenceA4) =>
            referenceA4 > 0.0 ? 12.0 * Math.Log(referenceA4 / StandardA4, 2.0) : 0.0;

        /// <summary>Division that rounds towards minus infinity, so that step −1 is in period −1.</summary>
        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
            return q;
        }

        /// <summary>The remainder that is never negative.</summary>
        public static int Mod(int a, int b)
        {
            int r = a % b;
            return r < 0 ? r + Math.Abs(b) : r;
        }

        public static bool InRange(double note) => note >= MinimumNote && note <= MaximumNote;
    }
}
