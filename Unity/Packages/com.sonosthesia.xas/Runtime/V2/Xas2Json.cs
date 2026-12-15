using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Sonosthesia.Xas
{
    public enum Xas2JsonKind : byte
    {
        Null = 0,
        Boolean = 1,
        Number = 2,
        String = 3,
        Array = 4,
        Object = 5
    }

    /// <summary>
    /// One value of a parsed JSON document. The XAS version 2 descriptor has
    /// free-form parts (metadata, recipes, analyser parameters) that typed
    /// deserialisation cannot hold, so the reader keeps the whole tree.
    /// Members keep the order of the document.
    /// </summary>
    public sealed class Xas2JsonValue
    {
        public static readonly Xas2JsonValue Null = new(Xas2JsonKind.Null);

        private readonly List<Xas2JsonValue> _items;
        private readonly List<string> _names;
        private readonly double _number;
        private readonly string _string;

        private Xas2JsonValue(Xas2JsonKind kind)
        {
            Kind = kind;
            if (kind is Xas2JsonKind.Array or Xas2JsonKind.Object)
                _items = new List<Xas2JsonValue>();
            if (kind == Xas2JsonKind.Object)
                _names = new List<string>();
        }

        private Xas2JsonValue(double number) : this(Xas2JsonKind.Number) => _number = number;
        private Xas2JsonValue(string text) : this(Xas2JsonKind.String) => _string = text;
        private Xas2JsonValue(bool flag) : this(Xas2JsonKind.Boolean) => _number = flag ? 1 : 0;

        public Xas2JsonKind Kind { get; }
        public bool IsNull => Kind == Xas2JsonKind.Null;
        public bool IsObject => Kind == Xas2JsonKind.Object;
        public bool IsArray => Kind == Xas2JsonKind.Array;
        public bool IsNumber => Kind == Xas2JsonKind.Number;
        public bool IsString => Kind == Xas2JsonKind.String;
        public bool IsBoolean => Kind == Xas2JsonKind.Boolean;

        /// <summary>Items of an array or members of an object; 0 otherwise.</summary>
        public int Count => _items?.Count ?? 0;

        /// <summary>Item of an array, or member of an object in document order.</summary>
        public Xas2JsonValue this[int index] => _items != null && (uint)index < (uint)_items.Count ? _items[index] : Null;

        /// <summary>Member of an object, or <see cref="Null"/> when absent.</summary>
        public Xas2JsonValue this[string name] => TryGet(name, out Xas2JsonValue value) ? value : Null;

        public string NameAt(int index) => _names != null && (uint)index < (uint)_names.Count ? _names[index] : null;

        public bool TryGet(string name, out Xas2JsonValue value)
        {
            if (_names != null)
            {
                for (int index = 0; index < _names.Count; index++)
                {
                    if (string.Equals(_names[index], name, StringComparison.Ordinal))
                    {
                        value = _items[index];
                        return true;
                    }
                }
            }
            value = null;
            return false;
        }

        public bool Has(string name) => TryGet(name, out _);

        public double AsDouble(double fallback = 0) => Kind switch
        {
            Xas2JsonKind.Number => _number,
            Xas2JsonKind.Boolean => _number,
            _ => fallback
        };

        public float AsFloat(float fallback = 0f) => Kind is Xas2JsonKind.Number or Xas2JsonKind.Boolean ? (float)_number : fallback;
        public int AsInt(int fallback = 0) => Kind == Xas2JsonKind.Number ? (int)_number : fallback;
        public long AsLong(long fallback = 0) => Kind == Xas2JsonKind.Number ? (long)_number : fallback;
        public bool AsBool(bool fallback = false) => Kind == Xas2JsonKind.Boolean ? _number != 0 : fallback;
        public string AsString(string fallback = null) => Kind == Xas2JsonKind.String ? _string : fallback;

        /// <summary>Strings of an array of strings; other items are skipped.</summary>
        public string[] AsStringArray()
        {
            if (Kind != Xas2JsonKind.Array)
                return Array.Empty<string>();
            var result = new List<string>(_items.Count);
            foreach (Xas2JsonValue item in _items)
                if (item.Kind == Xas2JsonKind.String)
                    result.Add(item._string);
            return result.ToArray();
        }

        /// <summary>Follows a path of member names separated by dots; array items by index.</summary>
        public Xas2JsonValue Path(string path)
        {
            Xas2JsonValue current = this;
            if (string.IsNullOrEmpty(path))
                return current;
            foreach (string part in path.Split('.'))
            {
                if (current.Kind == Xas2JsonKind.Object)
                    current = current[part];
                else if (current.Kind == Xas2JsonKind.Array
                         && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                    current = current[index];
                else
                    return Null;
            }
            return current;
        }

        // ---- Parsing ----------------------------------------------------------

        public const int MaximumDepth = 64;

        public static Xas2JsonValue Parse(byte[] utf8, int offset, int count) =>
            Parse(new UTF8Encoding(false, true).GetString(utf8, offset, count));

        public static Xas2JsonValue Parse(string text)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            int position = 0;
            SkipWhitespace(text, ref position);
            Xas2JsonValue value = ParseValue(text, ref position, 0);
            SkipWhitespace(text, ref position);
            if (position != text.Length)
                throw Error(text, position, "unexpected text after the document");
            return value;
        }

        private static Xas2JsonValue ParseValue(string text, ref int position, int depth)
        {
            if (depth > MaximumDepth)
                throw Error(text, position, "the document is nested too deeply");
            if (position >= text.Length)
                throw Error(text, position, "unexpected end");
            char c = text[position];
            switch (c)
            {
                case '{':
                    return ParseObject(text, ref position, depth);
                case '[':
                    return ParseArray(text, ref position, depth);
                case '"':
                    return new Xas2JsonValue(ParseString(text, ref position));
                case 't':
                    Expect(text, ref position, "true");
                    return new Xas2JsonValue(true);
                case 'f':
                    Expect(text, ref position, "false");
                    return new Xas2JsonValue(false);
                case 'n':
                    Expect(text, ref position, "null");
                    return Null;
                // Python's writer emits these for non-finite numbers.
                case 'N':
                    Expect(text, ref position, "NaN");
                    return new Xas2JsonValue(double.NaN);
                case 'I':
                    Expect(text, ref position, "Infinity");
                    return new Xas2JsonValue(double.PositiveInfinity);
                default:
                    return ParseNumber(text, ref position);
            }
        }

        private static Xas2JsonValue ParseObject(string text, ref int position, int depth)
        {
            var result = new Xas2JsonValue(Xas2JsonKind.Object);
            position++;
            SkipWhitespace(text, ref position);
            if (position < text.Length && text[position] == '}')
            {
                position++;
                return result;
            }
            while (true)
            {
                SkipWhitespace(text, ref position);
                if (position >= text.Length || text[position] != '"')
                    throw Error(text, position, "a member name is expected");
                string name = ParseString(text, ref position);
                SkipWhitespace(text, ref position);
                if (position >= text.Length || text[position] != ':')
                    throw Error(text, position, "':' is expected");
                position++;
                SkipWhitespace(text, ref position);
                Xas2JsonValue value = ParseValue(text, ref position, depth + 1);
                result._names.Add(name);
                result._items.Add(value);
                SkipWhitespace(text, ref position);
                if (position >= text.Length)
                    throw Error(text, position, "unexpected end in an object");
                if (text[position] == ',')
                {
                    position++;
                    continue;
                }
                if (text[position] == '}')
                {
                    position++;
                    return result;
                }
                throw Error(text, position, "',' or '}' is expected");
            }
        }

        private static Xas2JsonValue ParseArray(string text, ref int position, int depth)
        {
            var result = new Xas2JsonValue(Xas2JsonKind.Array);
            position++;
            SkipWhitespace(text, ref position);
            if (position < text.Length && text[position] == ']')
            {
                position++;
                return result;
            }
            while (true)
            {
                SkipWhitespace(text, ref position);
                result._items.Add(ParseValue(text, ref position, depth + 1));
                SkipWhitespace(text, ref position);
                if (position >= text.Length)
                    throw Error(text, position, "unexpected end in an array");
                if (text[position] == ',')
                {
                    position++;
                    continue;
                }
                if (text[position] == ']')
                {
                    position++;
                    return result;
                }
                throw Error(text, position, "',' or ']' is expected");
            }
        }

        private static string ParseString(string text, ref int position)
        {
            int start = ++position;
            // Fast path: no escapes.
            while (position < text.Length && text[position] != '"' && text[position] != '\\')
                position++;
            if (position >= text.Length)
                throw Error(text, position, "unterminated string");
            if (text[position] == '"')
                return text.Substring(start, position++ - start);

            var builder = new StringBuilder(text, start, position - start, Math.Max(16, (position - start) * 2));
            while (true)
            {
                if (position >= text.Length)
                    throw Error(text, position, "unterminated string");
                char c = text[position++];
                if (c == '"')
                    return builder.ToString();
                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }
                if (position >= text.Length)
                    throw Error(text, position, "unterminated escape");
                char escape = text[position++];
                switch (escape)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (position + 4 > text.Length
                            || !ushort.TryParse(text.Substring(position, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture, out ushort code))
                            throw Error(text, position, "invalid \\u escape");
                        builder.Append((char)code);
                        position += 4;
                        break;
                    default:
                        throw Error(text, position - 1, "invalid escape");
                }
            }
        }

        private static Xas2JsonValue ParseNumber(string text, ref int position)
        {
            int start = position;
            if (position < text.Length && text[position] == '-')
            {
                position++;
                if (position < text.Length && text[position] == 'I')
                {
                    Expect(text, ref position, "Infinity");
                    return new Xas2JsonValue(double.NegativeInfinity);
                }
            }
            while (position < text.Length)
            {
                char c = text[position];
                if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-')
                    position++;
                else
                    break;
            }
            if (position == start
                || !double.TryParse(text.Substring(start, position - start), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double number))
                throw Error(text, start, "a value is expected");
            return new Xas2JsonValue(number);
        }

        private static void Expect(string text, ref int position, string word)
        {
            if (string.CompareOrdinal(text, position, word, 0, word.Length) != 0)
                throw Error(text, position, $"'{word}' is expected");
            position += word.Length;
        }

        private static void SkipWhitespace(string text, ref int position)
        {
            while (position < text.Length)
            {
                char c = text[position];
                if (c == ' ' || c == '\n' || c == '\r' || c == '\t')
                    position++;
                else
                    break;
            }
        }

        private static InvalidDataException Error(string text, int position, string message) =>
            new($"Invalid JSON at character {Math.Min(position, text.Length)}: {message}.");

        // ---- Writing ----------------------------------------------------------

        /// <summary>Compact JSON text of this value.</summary>
        public override string ToString()
        {
            var builder = new StringBuilder();
            Write(builder);
            return builder.ToString();
        }

        private void Write(StringBuilder builder)
        {
            switch (Kind)
            {
                case Xas2JsonKind.Null:
                    builder.Append("null");
                    break;
                case Xas2JsonKind.Boolean:
                    builder.Append(_number != 0 ? "true" : "false");
                    break;
                case Xas2JsonKind.Number:
                    builder.Append(_number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case Xas2JsonKind.String:
                    WriteString(builder, _string);
                    break;
                case Xas2JsonKind.Array:
                    builder.Append('[');
                    for (int index = 0; index < _items.Count; index++)
                    {
                        if (index > 0) builder.Append(", ");
                        _items[index].Write(builder);
                    }
                    builder.Append(']');
                    break;
                default:
                    builder.Append('{');
                    for (int index = 0; index < _items.Count; index++)
                    {
                        if (index > 0) builder.Append(", ");
                        WriteString(builder, _names[index]);
                        builder.Append(": ");
                        _items[index].Write(builder);
                    }
                    builder.Append('}');
                    break;
            }
        }

        private static void WriteString(StringBuilder builder, string text)
        {
            builder.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
        }
    }
}
