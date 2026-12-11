using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// The text forms of an event filter and a label map, as the XAS 2 nodes
    /// and the XAS text components take them: names separated by commas
    /// (<c>kick, snare</c>), minimums (<c>velocity=0.5, weight=0.2</c>) and
    /// label maps (<c>intro=0, main=1, *=-1</c>). Setup only: it allocates.
    /// </summary>
    public static class Xas2FilterText
    {
        /// <summary>The key of a label map entry that gives every other label its number.</summary>
        public const string Otherwise = "*";

        /// <summary>Names separated by commas, trimmed, without empties or repeats.</summary>
        public static string[] List(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Array.Empty<string>();
            var items = new List<string>();
            foreach (string item in text.Split(','))
            {
                string trimmed = item.Trim();
                if (trimmed.Length > 0 && !items.Contains(trimmed))
                    items.Add(trimmed);
            }
            return items.ToArray();
        }

        /// <summary>
        /// <c>attribute=number</c> pairs separated by commas (a space also
        /// separates the two). False with a reason for the first item that is
        /// not one.
        /// </summary>
        public static bool TryMinimums(string text, out KeyValuePair<string, float>[] minimums, ref string error)
        {
            var pairs = new List<KeyValuePair<string, float>>();
            minimums = Array.Empty<KeyValuePair<string, float>>();
            foreach (string item in List(text))
            {
                int split = item.IndexOf('=');
                if (split < 0)
                    split = item.IndexOf(' ');
                if (split <= 0
                    || !float.TryParse(item.Substring(split + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || !float.IsFinite(value))
                {
                    error = $"Minimums '{item}' is not 'attribute=number' (for example velocity=0.5).";
                    return false;
                }
                pairs.Add(new KeyValuePair<string, float>(item.Substring(0, split).Trim(), value));
            }
            minimums = pairs.ToArray();
            return true;
        }

        /// <summary>
        /// A label map: <c>label=number</c> pairs separated by commas, and
        /// optionally <c>*=number</c> for every other label (default −1). The
        /// last <c>=</c> of an item separates the label from its number, so a
        /// label may hold spaces and other signs (<c>C# minor=3</c>). A label
        /// given twice keeps its last number.
        /// </summary>
        public static bool TryLabelMap(string text, out KeyValuePair<string, float>[] map, out float otherwise,
            ref string error)
        {
            map = Array.Empty<KeyValuePair<string, float>>();
            otherwise = Xas2Request.DefaultMapElse;
            var entries = new List<KeyValuePair<string, float>>();
            if (string.IsNullOrWhiteSpace(text))
                return true;
            foreach (string raw in text.Split(','))
            {
                string item = raw.Trim();
                if (item.Length == 0)
                    continue;
                int split = item.LastIndexOf('=');
                string label = split > 0 ? item.Substring(0, split).Trim() : string.Empty;
                if (split <= 0 || label.Length == 0
                    || !float.TryParse(item.Substring(split + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || !float.IsFinite(value))
                {
                    error = $"Label Map '{item}' is not 'label=number' (for example intro=0, peak=2, *=-1).";
                    return false;
                }
                if (label == Otherwise)
                {
                    otherwise = value;
                    continue;
                }
                entries.RemoveAll(entry => entry.Key == label);
                entries.Add(new KeyValuePair<string, float>(label, value));
            }
            map = entries.ToArray();
            return true;
        }
    }
}
