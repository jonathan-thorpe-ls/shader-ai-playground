using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Lane sets and the lane placeholder. A lane set is the text that names
    /// the lanes of a wire: a range (<c>0..23</c>, <c>0..22:2</c>) or a list
    /// (<c>kick, snare, hat</c>). Each lane has a key, which replaces
    /// <c>{i}</c> (or <c>{i:00}</c>, with a number format) in a name.
    /// Setup only: these methods allocate.
    /// </summary>
    public static class ControlLaneSet
    {
        public const int MaximumLanes = 64;
        public const string Placeholder = "{i}";
        private const string FormatStart = "{i:";

        /// <summary>
        /// Reads a lane set. An empty text is not a lane set: false with a
        /// null error, which callers treat as "no lanes".
        /// </summary>
        public static bool TryParse(string text, out string[] keys, out string error)
        {
            keys = null;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string trimmed = text.Trim();
            int dots = trimmed.IndexOf("..", StringComparison.Ordinal);
            if (dots >= 0)
                return TryParseRange(trimmed, dots, out keys, out error);

            string[] items = trimmed.Split(',');
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<string>(items.Length);
            for (int index = 0; index < items.Length; index++)
            {
                string item = items[index].Trim();
                if (item.Length == 0)
                {
                    error = $"Lanes '{trimmed}': item {index + 1} is empty. Write a range (0..23) or a list (kick, snare, hat).";
                    return false;
                }
                if (!seen.Add(item))
                {
                    error = $"Lanes '{trimmed}': '{item}' appears twice. Keys must differ.";
                    return false;
                }
                result.Add(item);
            }
            if (result.Count > MaximumLanes)
            {
                error = $"Lanes '{trimmed}': {result.Count} lanes; a wire carries at most {MaximumLanes}.";
                return false;
            }
            keys = result.ToArray();
            return true;
        }

        private static bool TryParseRange(string text, int dots, out string[] keys, out string error)
        {
            keys = null;
            error = $"Lanes '{text}': write a range (0..23) or a list (kick, snare, hat).";
            string first = text.Substring(0, dots).Trim();
            string rest = text.Substring(dots + 2);
            string step = "1";
            int colon = rest.IndexOf(':');
            if (colon >= 0)
            {
                step = rest.Substring(colon + 1).Trim();
                rest = rest.Substring(0, colon);
            }
            string last = rest.Trim();
            if (!int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int from)
                || !int.TryParse(last, NumberStyles.Integer, CultureInfo.InvariantCulture, out int to)
                || !int.TryParse(step, NumberStyles.Integer, CultureInfo.InvariantCulture, out int increment))
                return false;
            if (from > to)
            {
                error = $"Lanes '{text}': the first number of a range must not be above the last.";
                return false;
            }
            if (increment < 1)
            {
                error = $"Lanes '{text}': the step of a range must be 1 or more.";
                return false;
            }
            long count = ((long)to - from) / increment + 1;
            if (count > MaximumLanes)
            {
                error = $"Lanes '{text}': {count} lanes; a wire carries at most {MaximumLanes}.";
                return false;
            }
            keys = new string[count];
            for (int index = 0; index < count; index++)
                keys[index] = (from + index * increment).ToString(CultureInfo.InvariantCulture);
            error = null;
            return true;
        }

        /// <summary>The keys 0 to <paramref name="count"/>−1.</summary>
        public static string[] Range(int count)
        {
            var keys = new string[Math.Max(0, count)];
            for (int index = 0; index < keys.Length; index++)
                keys[index] = index.ToString(CultureInfo.InvariantCulture);
            return keys;
        }

        /// <summary>True when <paramref name="pattern"/> holds <c>{i}</c> or <c>{i:format}</c>.</summary>
        public static bool HasPlaceholder(string pattern) =>
            pattern != null && (pattern.Contains(Placeholder) || pattern.Contains(FormatStart));

        /// <summary>
        /// Replaces every <c>{i}</c> of <paramref name="pattern"/> by
        /// <paramref name="key"/>, and every <c>{i:format}</c> by the key as
        /// an integer in that .NET format (invariant culture).
        /// </summary>
        public static bool TryFormat(string pattern, string key, out string name, out string error)
        {
            name = null;
            error = null;
            if (pattern == null)
            {
                name = string.Empty;
                return true;
            }
            var text = new StringBuilder(pattern.Length + 8);
            int index = 0;
            while (index < pattern.Length)
            {
                if (string.CompareOrdinal(pattern, index, Placeholder, 0, Placeholder.Length) == 0)
                {
                    text.Append(key);
                    index += Placeholder.Length;
                    continue;
                }
                if (string.CompareOrdinal(pattern, index, FormatStart, 0, FormatStart.Length) == 0)
                {
                    int close = pattern.IndexOf('}', index);
                    if (close < 0)
                    {
                        error = $"'{pattern}': a {{i:...}} placeholder is not closed.";
                        return false;
                    }
                    string format = pattern.Substring(index + FormatStart.Length, close - index - FormatStart.Length);
                    if (!long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
                    {
                        error = $"'{pattern}': the key '{key}' is not a number, so {{i:{format}}} cannot format it. Use {{i}}.";
                        return false;
                    }
                    try
                    {
                        text.Append(number.ToString(format, CultureInfo.InvariantCulture));
                    }
                    catch (FormatException)
                    {
                        error = $"'{pattern}': '{format}' is not a number format.";
                        return false;
                    }
                    index = close + 1;
                    continue;
                }
                text.Append(pattern[index]);
                index++;
            }
            name = text.ToString();
            return true;
        }

        /// <summary>
        /// The reverse of <see cref="TryFormat"/> for a pattern with one
        /// placeholder: the key when <paramref name="name"/> fits the pattern.
        /// </summary>
        public static bool TryMatch(string pattern, string name, out string key)
        {
            key = null;
            if (pattern == null || name == null)
                return false;
            int start = pattern.IndexOf('{');
            while (start >= 0 && string.CompareOrdinal(pattern, start, Placeholder, 0, Placeholder.Length) != 0
                   && string.CompareOrdinal(pattern, start, FormatStart, 0, FormatStart.Length) != 0)
                start = pattern.IndexOf('{', start + 1);
            if (start < 0)
                return false;
            int close = pattern.IndexOf('}', start);
            if (close < 0)
                return false;
            string prefix = pattern.Substring(0, start);
            string suffix = pattern.Substring(close + 1);
            if (HasPlaceholder(suffix))
                return false;
            if (name.Length <= prefix.Length + suffix.Length
                || !name.StartsWith(prefix, StringComparison.Ordinal)
                || !name.EndsWith(suffix, StringComparison.Ordinal))
                return false;
            string candidate = name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
            // A formatted placeholder only matches what it would have written.
            if (!TryFormat(pattern.Substring(start, close + 1 - start), candidate, out string written, out _) || written != candidate)
                return false;
            key = candidate;
            return true;
        }
    }
}
