using System;

namespace Sonosthesia.Pitch
{
    /// <summary>The frequency of a note number, which may have a fraction, in twelve equal steps an octave.</summary>
    public static class NoteFrequency
    {
        /// <summary>The note number of A4.</summary>
        public const double A4Note = 69.0;

        /// <summary>The frequency of A4 in hertz.</summary>
        public const double StandardA4 = 440.0;

        public static double OfNote(double note) => StandardA4 * Math.Pow(2.0, (note - A4Note) / 12.0);

        public static double NoteOf(double hertz) => A4Note + 12.0 * Math.Log(hertz / StandardA4, 2.0);
    }
}
