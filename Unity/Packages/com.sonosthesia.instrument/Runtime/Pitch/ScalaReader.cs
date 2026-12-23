using System;
using System.Collections.Generic;
using Sonosthesia.Json;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// Reads a tuning from the text of a Scala file (<c>.scl</c>, plan D8): lines that start with
    /// '!' are comments; the first other line is the description, the next the number of pitches,
    /// then one pitch per line (cents if it has a '.', else a ratio or a whole number), the last
    /// being the period. Anything after a pitch on its line is ignored, as Scala does.
    /// <para>
    /// Two comments of this package's own are read: <c>! Name: ...</c> and <c>! Source: ...</c>
    /// (a source may run over several lines, each starting <c>! Source:</c>). A file without a
    /// name takes its description, then its identifier.
    /// </para>
    /// </summary>
    public static class ScalaReader
    {
        public static bool TryRead(string text, string id, out Tuning tuning, out string error)
        {
            tuning = null;
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                error = "the file is empty";
                return false;
            }
            string name = null, description = null;
            List<string> sources = new();
            int count = -1;
            List<string> pitches = new();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int n = 0; n < lines.Length; n++)
            {
                string line = lines[n];
                string trimmed = line.Trim();
                if (trimmed.StartsWith("!", StringComparison.Ordinal))
                {
                    string comment = trimmed.Substring(1).Trim();
                    if (comment.StartsWith("Name:", StringComparison.OrdinalIgnoreCase)) name = comment.Substring(5).Trim();
                    else if (comment.StartsWith("Source:", StringComparison.OrdinalIgnoreCase)) sources.Add(comment.Substring(7).Trim());
                    continue;
                }
                if (description == null)
                {
                    description = trimmed;
                    continue;
                }
                if (count < 0)
                {
                    if (trimmed.Length == 0) continue;
                    if (!int.TryParse(FirstToken(trimmed), out count) || count < 1)
                    {
                        error = $"line {n + 1}: '{trimmed}' is not a number of pitches";
                        return false;
                    }
                    continue;
                }
                if (trimmed.Length == 0) continue;
                if (pitches.Count < count) pitches.Add(FirstToken(trimmed));
            }
            if (description == null)
            {
                error = "no description line";
                return false;
            }
            if (count < 0)
            {
                error = "no number of pitches";
                return false;
            }
            if (pitches.Count != count)
            {
                error = $"{pitches.Count} pitches for the {count} the file announces";
                return false;
            }
            string fullName = !string.IsNullOrEmpty(name) ? name : !string.IsNullOrEmpty(description) ? description : id;
            if (!Tuning.TryCreate(id, fullName, description, string.Join(" ", sources), pitches, out tuning, out error)) return false;
            return true;
        }

        private static string FirstToken(string line)
        {
            int end = 0;
            while (end < line.Length && !char.IsWhiteSpace(line[end])) end++;
            return line.Substring(0, end);
        }
    }

    /// <summary>
    /// Reads a scale from the text of a <c>.scale</c> file (plan D8): a JSON object with its
    /// <c>name</c>, <c>family</c>, <c>description</c>, <c>source</c>, <c>tuningSize</c>,
    /// <c>defaultTuning</c>, <c>degrees</c> (indexes into the tuning) and <c>degreeNames</c>.
    /// </summary>
    public static class ScaleReader
    {
        public static bool TryRead(string text, string id, out Scale scale, out string error)
        {
            scale = null;
            if (!JsonText.TryParse(text, out object root, out error))
            {
                error = "not valid JSON: " + error;
                return false;
            }
            if (root is not JsonObject obj)
            {
                error = "the file is not a JSON object";
                return false;
            }
            string name = String(obj, "name"), family = String(obj, "family"), description = String(obj, "description");
            string source = String(obj, "source"), defaultTuning = String(obj, "defaultTuning");
            if (!obj.TryGet("tuningSize", out object sizeValue) || sizeValue is not double size || size != Math.Floor(size))
            {
                error = "'tuningSize' must be a whole number";
                return false;
            }
            if (!obj.TryGet("degrees", out object degreesValue) || degreesValue is not List<object> degreeList)
            {
                error = "'degrees' must be a list of whole numbers";
                return false;
            }
            List<int> degrees = new();
            foreach (object d in degreeList)
            {
                if (d is not double value || value != Math.Floor(value))
                {
                    error = "'degrees' must be a list of whole numbers";
                    return false;
                }
                degrees.Add((int)value);
            }
            List<string> names = null;
            if (obj.TryGet("degreeNames", out object namesValue) && namesValue is List<object> nameList)
            {
                names = new List<string>();
                foreach (object n in nameList) names.Add(n as string ?? "");
            }
            if (!Scale.TryCreate(id, name, family, description, source, (int)size, defaultTuning, degrees, names, out scale, out error)) return false;
            return true;
        }

        private static string String(JsonObject obj, string key) =>
            obj.TryGet(key, out object value) ? value as string ?? "" : "";
    }
}
