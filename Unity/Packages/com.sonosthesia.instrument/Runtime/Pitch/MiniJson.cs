using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// A small JSON reader for the files of the library, since this assembly refers to nothing:
    /// objects become dictionaries, arrays lists, numbers doubles, and strings, booleans and null
    /// themselves.
    /// </summary>
    public static class MiniJson
    {
        public static bool TryParse(string text, out object value, out string error)
        {
            value = null;
            error = null;
            if (text == null)
            {
                error = "no text";
                return false;
            }
            int i = 0;
            try
            {
                value = Value(text, ref i);
                Skip(text, ref i);
                if (i != text.Length) throw new FormatException($"unexpected '{text[i]}' at {i}");
                return true;
            }
            catch (FormatException e)
            {
                error = "not valid JSON: " + e.Message;
                return false;
            }
        }

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            switch (c)
            {
                case '{':
                {
                    i++;
                    Dictionary<string, object> obj = new();
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return obj; }
                    while (true)
                    {
                        Skip(s, ref i);
                        if (i >= s.Length || s[i] != '"') throw new FormatException($"expected a key at {i}");
                        string key = String(s, ref i);
                        Skip(s, ref i);
                        if (i >= s.Length || s[i] != ':') throw new FormatException($"expected ':' at {i}");
                        i++;
                        obj[key] = Value(s, ref i);
                        Skip(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == '}') { i++; return obj; }
                        throw new FormatException($"expected ',' or '}}' at {i}");
                    }
                }
                case '[':
                {
                    i++;
                    List<object> list = new();
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Value(s, ref i));
                        Skip(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == ']') { i++; return list; }
                        throw new FormatException($"expected ',' or ']' at {i}");
                    }
                }
                case '"':
                    return String(s, ref i);
                case 't' when Matches(s, i, "true"): i += 4; return true;
                case 'f' when Matches(s, i, "false"): i += 5; return false;
                case 'n' when Matches(s, i, "null"): i += 4; return null;
                default:
                {
                    int start = i;
                    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                    if (start == i || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                        throw new FormatException($"unexpected '{c}' at {start}");
                    return number;
                }
            }
        }

        private static bool Matches(string s, int i, string word) => string.CompareOrdinal(s, i, word, 0, word.Length) == 0;

        private static string String(string s, ref int i)
        {
            i++; // opening quote
            StringBuilder made = new();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return made.ToString();
                if (c != '\\')
                {
                    made.Append(c);
                    continue;
                }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': made.Append('\n'); break;
                    case 't': made.Append('\t'); break;
                    case 'r': made.Append('\r'); break;
                    case 'b': made.Append('\b'); break;
                    case 'f': made.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("short \\u escape");
                        made.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: made.Append(e); break;
                }
            }
            throw new FormatException("unterminated string");
        }
    }
}
