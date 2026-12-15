using System;
using System.Collections.Generic;
using System.Text;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// A graph input name that is a request to an
    /// <see cref="IControlRequestSource"/>:
    /// <code>&lt;namespace&gt;:&lt;signal&gt;[;&lt;key&gt;=&lt;value&gt;]...</code>
    /// for example <c>xas:drums.hits;label=kick;op=until;unit=beat</c>.
    /// This type parses and formats the namespace, the signal and the pairs;
    /// what keys and values mean is the source's business. In a signal, key
    /// or value the characters <c>% ; = |</c> are written as <c>%25 %3B %3D
    /// %7C</c>. A value may be a list, its items separated by <c>|</c>.
    /// Names are text that nodes write and sources read at setup; nothing
    /// parses them per frame.
    /// </summary>
    public sealed class ControlRequestName
    {
        public const char NamespaceSeparator = ':';
        public const char PairSeparator = ';';
        public const char ValueSeparator = '=';
        public const char ListSeparator = '|';

        private readonly List<KeyValuePair<string, string[]>> _pairs = new();

        public ControlRequestName(string @namespace, string signal)
        {
            Namespace = @namespace ?? string.Empty;
            Signal = signal ?? string.Empty;
        }

        public string Namespace { get; }
        public string Signal { get; }
        public int Count => _pairs.Count;
        public string KeyAt(int index) => _pairs[index].Key;
        /// <summary>The value of a pair; the first item when it is a list.</summary>
        public string ValueAt(int index) => _pairs[index].Value[0];
        public IReadOnlyList<string> ListAt(int index) => _pairs[index].Value;

        /// <summary>Appends a pair. A null or empty value is left out, so defaults do not lengthen names.</summary>
        public ControlRequestName With(string key, string value)
        {
            if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(value))
                _pairs.Add(new KeyValuePair<string, string[]>(key, new[] { value }));
            return this;
        }

        /// <summary>Appends a pair whose value is a list, written with <c>|</c> between items. Empty lists are left out.</summary>
        public ControlRequestName With(string key, IReadOnlyList<string> items)
        {
            if (string.IsNullOrEmpty(key) || items == null)
                return this;
            var kept = new List<string>();
            foreach (string item in items)
                if (!string.IsNullOrEmpty(item))
                    kept.Add(item);
            if (kept.Count > 0)
                _pairs.Add(new KeyValuePair<string, string[]>(key, kept.ToArray()));
            return this;
        }

        public bool TryGet(string key, out string value)
        {
            for (int index = 0; index < _pairs.Count; index++)
            {
                if (_pairs[index].Key == key)
                {
                    value = _pairs[index].Value[0];
                    return true;
                }
            }
            value = null;
            return false;
        }

        public string Get(string key, string fallback = null) => TryGet(key, out string value) ? value : fallback;

        /// <summary>The items of a list value; empty when the key is absent.</summary>
        public IReadOnlyList<string> GetList(string key)
        {
            for (int index = 0; index < _pairs.Count; index++)
                if (_pairs[index].Key == key)
                    return _pairs[index].Value;
            return Array.Empty<string>();
        }

        public bool Has(string key) => TryGet(key, out _);

        /// <summary>True when a name starts with <c>&lt;namespace&gt;:</c>. Cheap: no parsing.</summary>
        public static bool IsIn(string name, string @namespace)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(@namespace))
                return false;
            return name.Length > @namespace.Length
                   && name[@namespace.Length] == NamespaceSeparator
                   && string.CompareOrdinal(name, 0, @namespace, 0, @namespace.Length) == 0;
        }

        /// <summary>
        /// Reads a name. False when it is not a request (no namespace) or is
        /// malformed; <paramref name="error"/> then says why.
        /// </summary>
        public static bool TryParse(string name, out ControlRequestName request, out string error)
        {
            request = null;
            error = null;
            if (string.IsNullOrEmpty(name))
            {
                error = "The name is empty.";
                return false;
            }
            int colon = name.IndexOf(NamespaceSeparator);
            if (colon <= 0)
            {
                error = $"'{name}' has no namespace (expected '<namespace>:<signal>').";
                return false;
            }
            string[] parts = name.Substring(colon + 1).Split(PairSeparator);
            if (parts[0].Length == 0)
            {
                error = $"'{name}' names no signal.";
                return false;
            }
            var result = new ControlRequestName(name.Substring(0, colon), Unescape(parts[0]));
            for (int index = 1; index < parts.Length; index++)
            {
                string part = parts[index];
                int equals = part.IndexOf(ValueSeparator);
                if (equals <= 0 || equals == part.Length - 1)
                {
                    error = $"'{name}': '{part}' is not '<key>=<value>'.";
                    return false;
                }
                string key = Unescape(part.Substring(0, equals));
                if (result.Has(key))
                {
                    error = $"'{name}': the key '{key}' is given twice.";
                    return false;
                }
                string[] items = part.Substring(equals + 1).Split(ListSeparator);
                for (int item = 0; item < items.Length; item++)
                {
                    if (items[item].Length == 0)
                    {
                        error = $"'{name}': the key '{key}' has an empty value.";
                        return false;
                    }
                    items[item] = Unescape(items[item]);
                }
                result._pairs.Add(new KeyValuePair<string, string[]>(key, items));
            }
            request = result;
            return true;
        }

        public override string ToString()
        {
            var builder = new StringBuilder();
            builder.Append(Namespace).Append(NamespaceSeparator).Append(Escape(Signal));
            foreach (KeyValuePair<string, string[]> pair in _pairs)
            {
                builder.Append(PairSeparator).Append(Escape(pair.Key)).Append(ValueSeparator);
                for (int item = 0; item < pair.Value.Length; item++)
                {
                    if (item > 0)
                        builder.Append(ListSeparator);
                    builder.Append(Escape(pair.Value[item]));
                }
            }
            return builder.ToString();
        }

        public static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            if (text.IndexOfAny(Reserved) < 0)
                return text;
            var builder = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                switch (c)
                {
                    case '%': builder.Append("%25"); break;
                    case ';': builder.Append("%3B"); break;
                    case '=': builder.Append("%3D"); break;
                    case '|': builder.Append("%7C"); break;
                    default: builder.Append(c); break;
                }
            }
            return builder.ToString();
        }

        public static string Unescape(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('%') < 0)
                return text ?? string.Empty;
            var builder = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length; index++)
            {
                char c = text[index];
                if (c == '%' && index + 2 < text.Length && TryHex(text[index + 1], text[index + 2], out char decoded))
                {
                    builder.Append(decoded);
                    index += 2;
                }
                else
                {
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        private static readonly char[] Reserved = { '%', ';', '=', '|' };

        private static bool TryHex(char high, char low, out char decoded)
        {
            int h = HexValue(high), l = HexValue(low);
            decoded = (char)((h << 4) | l);
            return h >= 0 && l >= 0;
        }

        private static int HexValue(char c) =>
            c >= '0' && c <= '9' ? c - '0'
            : c >= 'A' && c <= 'F' ? c - 'A' + 10
            : c >= 'a' && c <= 'f' ? c - 'a' + 10
            : -1;
    }
}
