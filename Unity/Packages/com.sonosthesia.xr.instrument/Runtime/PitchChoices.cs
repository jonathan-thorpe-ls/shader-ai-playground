using System.Collections.Generic;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.UI;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// What a library offers for an instrument, as lines of a list: tunings by family, and of the
    /// scales those written for the size of the tuning in use, by family (Phase 1, D14).
    /// </summary>
    public static class PitchChoices
    {
        /// <summary>The choice of no scale. An identifier is never empty, so none is mistaken for it.</summary>
        public const string EveryDegree = "";

        public static List<Choice> Tunings(PitchLibrary library)
        {
            List<LibraryEntry> entries = new();
            if (library != null) library.TuningEntries(entries);
            return ByFamily(entries, null);
        }

        public static List<Choice> Scales(PitchLibrary library, int tuningSize)
        {
            List<LibraryEntry> entries = new();
            if (library != null) library.ScaleEntries(entries);
            entries.RemoveAll(entry => entry.Size != tuningSize);
            return ByFamily(entries, new Choice(EveryDegree, "Every degree of the tuning", tuningSize.ToString()), library);
        }

        /// <summary>The name of a tuning or a scale, or its identifier when the library has none such.</summary>
        public static string NameOfTuning(PitchLibrary library, string id) =>
            library != null && library.TryGetTuning(id, out var tuning, out _) ? tuning.Name : id;

        public static string NameOfScale(PitchLibrary library, string id) =>
            string.IsNullOrWhiteSpace(id) ? "Every degree" : library != null && library.TryGetScale(id, out var scale, out _) ? scale.Name : id;

        /// <summary>Whether a scale is written for a tuning, which is a matter of its size.</summary>
        public static bool Fits(PitchLibrary library, string scale, string tuning) =>
            string.IsNullOrWhiteSpace(scale) || library != null && library.TryGetScale(scale, out var s, out _) &&
            library.TryGetTuning(tuning, out var t, out _) && s.TuningSize == t.Size;

        /// <summary>
        /// Families in the order in which the library first names them, and the entries of each in the
        /// library's order. The detail of a tuning is its size, of a scale how many degrees it has.
        /// </summary>
        private static List<Choice> ByFamily(List<LibraryEntry> entries, Choice? first, PitchLibrary degrees = null)
        {
            List<Choice> lines = new();
            if (first != null) lines.Add(first.Value);
            List<string> families = new();
            foreach (LibraryEntry entry in entries)
                if (!families.Contains(FamilyOf(entry))) families.Add(FamilyOf(entry));
            foreach (string family in families)
            {
                lines.Add(Choice.Heading(family));
                foreach (LibraryEntry entry in entries)
                {
                    if (FamilyOf(entry) != family) continue;
                    int size = degrees != null && degrees.TryGetScale(entry.Id, out var scale, out _) ? scale.Count : entry.Size;
                    lines.Add(new Choice(entry.Id, entry.Name, size.ToString()));
                }
            }
            return lines;
        }

        private static string FamilyOf(LibraryEntry entry) => string.IsNullOrEmpty(entry.Family) ? "Other" : entry.Family;
    }
}
