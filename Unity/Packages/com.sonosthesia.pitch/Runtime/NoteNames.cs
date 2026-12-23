using System.Collections.Generic;
using System.Globalization;

// No engine references, so the attribute that says a static may outlive a Play cannot be named:
// these are tables that never change.
#pragma warning disable UAL0010, UAL0013

namespace Sonosthesia.Pitch
{
    /// <summary>The names of the notes, written with sharps; middle C (60) is C4.</summary>
    public static class NoteNames
    {
        private static readonly string[] Classes = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private static readonly string[] Notes = MidiNotes();

        /// <summary>The twelve names, from C to B.</summary>
        public static IReadOnlyList<string> PitchClasses => Classes;

        /// <summary>The name of a pitch class, or of a note without its octave: 0, 12 and −12 are C.</summary>
        public static string OfPitchClass(long pitchClass) => Classes[(pitchClass % 12 + 12) % 12];

        /// <summary>A note with its octave: 60 is C4, 61 C#4, −1 B-2. Allocates only outside 0 to 127.</summary>
        public static string Of(long note) => note >= 0 && note < Notes.Length ? Notes[note] : Name(note);

        private static string Name(long note)
        {
            long pitchClass = (note % 12 + 12) % 12;
            return Classes[pitchClass] + ((note - pitchClass) / 12 - 1).ToString(CultureInfo.InvariantCulture);
        }

        private static string[] MidiNotes()
        {
            var notes = new string[128];
            for (int note = 0; note < notes.Length; note++) notes[note] = Name(note);
            return notes;
        }
    }
}
