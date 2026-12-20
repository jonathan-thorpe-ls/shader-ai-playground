using System;
using System.Collections.Generic;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// A choice of degrees of a tuning (plan §5.4, D7): a list of indexes into a tuning of a
    /// stated size, rising, with a name for each degree and a default tuning. It plays on any
    /// tuning of that size: the ten thaats are written for 12 and play on 12 equal steps, on a
    /// Pythagorean 12 or a just 12. Immutable.
    /// <para>
    /// The first degree is 0 for every scale of the library but pelog barang, which starts on
    /// the gamelan's tone 2: step 0 is the scale's first degree, and the root is where the tuning
    /// starts.
    /// </para>
    /// </summary>
    public sealed class Scale
    {
        private readonly int[] _degrees;
        private readonly string[] _names;

        public string Id { get; }
        public string Name { get; }
        public string Family { get; }
        public string Description { get; }
        public string Source { get; }
        /// <summary>The size of the tuning the scale is written for.</summary>
        public int TuningSize { get; }
        /// <summary>The identifier of the tuning it plays on unless told otherwise.</summary>
        public string DefaultTuning { get; }
        public int Count => _degrees.Length;

        private Scale(string id, string name, string family, string description, string source, int tuningSize, string defaultTuning,
            int[] degrees, string[] names)
        {
            Id = id ?? "";
            Name = string.IsNullOrEmpty(name) ? Id : name;
            Family = family ?? "";
            Description = description ?? "";
            Source = source ?? "";
            TuningSize = tuningSize;
            DefaultTuning = defaultTuning ?? "";
            _degrees = degrees;
            _names = names;
        }

        /// <summary>The index into the tuning of a degree of the scale (0 ≤ degree &lt; Count).</summary>
        public int Degree(int degree) => _degrees[degree];

        public IReadOnlyList<int> Degrees => _degrees;

        /// <summary>The name of a degree: the scale's own, or a Roman numeral where it names none.</summary>
        public string DegreeName(int degree) => _names != null && degree < _names.Length && !string.IsNullOrEmpty(_names[degree])
            ? _names[degree]
            : Roman(degree + 1);

        public bool HasNames => _names != null && _names.Length > 0;

        public static bool TryCreate(string id, string name, string family, string description, string source, int tuningSize,
            string defaultTuning, IReadOnlyList<int> degrees, IReadOnlyList<string> names, out Scale scale, out string error)
        {
            scale = null;
            error = null;
            if (tuningSize < 1)
            {
                error = $"the size of the tuning ({tuningSize}) must be at least 1";
                return false;
            }
            if (degrees == null || degrees.Count == 0)
            {
                error = "no degrees";
                return false;
            }
            int[] d = new int[degrees.Count];
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = degrees[i];
                if (d[i] < 0 || d[i] >= tuningSize)
                {
                    error = $"degree {i + 1} ({d[i]}) is not an index of a tuning of {tuningSize}";
                    return false;
                }
                if (i > 0 && d[i] <= d[i - 1])
                {
                    error = $"degree {i + 1} ({d[i]}) does not rise above {d[i - 1]}";
                    return false;
                }
            }
            string[] n = null;
            if (names != null && names.Count > 0)
            {
                if (names.Count != d.Length)
                {
                    error = $"{names.Count} names for {d.Length} degrees";
                    return false;
                }
                n = new string[names.Count];
                HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < n.Length; i++)
                {
                    n[i] = names[i]?.Trim() ?? "";
                    if (n[i].Length == 0) continue;
                    if (n[i].IndexOf('\'') >= 0 || n[i].IndexOf(',') >= 0)
                    {
                        error = $"the name '{n[i]}' holds a mark of period (' or ,)";
                        return false;
                    }
                    if (!seen.Add(PitchNotation.Normalise(n[i])))
                    {
                        error = $"the name '{n[i]}' is given twice";
                        return false;
                    }
                }
            }
            scale = new Scale(id, name, family, description, source, tuningSize, defaultTuning, d, n);
            return true;
        }

        /// <summary>A Roman numeral, for degrees with no name.</summary>
        public static string Roman(int number)
        {
            if (number <= 0 || number > 3999) return number.ToString();
            (int value, string text)[] parts =
            {
                (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"),
                (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
            };
            System.Text.StringBuilder made = new();
            foreach (var (value, text) in parts)
                while (number >= value)
                {
                    made.Append(text);
                    number -= value;
                }
            return made.ToString();
        }

        public override string ToString() => $"{Name} ({Count} of {TuningSize})";
    }
}
