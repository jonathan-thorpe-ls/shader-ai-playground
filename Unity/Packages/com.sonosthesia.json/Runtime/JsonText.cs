using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sonosthesia.Json
{
    /// <summary>How <see cref="JsonText.Write(object, JsonStyle)"/> lays a text out.</summary>
    public enum JsonStyle
    {
        /// <summary>No space at all.</summary>
        Compact,
        /// <summary>One line, a space after each comma and colon: to be read in a label.</summary>
        Spaced,
        /// <summary>A line per value, two spaces a level: for files.</summary>
        Indented
    }

    /// <summary>
    /// JSON read and written with no Unity type: objects (<see cref="JsonObject"/>), arrays
    /// (<c>List&lt;object&gt;</c>), text, numbers (always <c>double</c>), true, false and null.
    /// </summary>
    public static class JsonText
    {
        /// <summary>
        /// How deep objects and arrays may be nested. The reader calls itself for each level, and a
        /// text nested without end would otherwise end the process, which nothing can catch.
        /// </summary>
        public const int MaximumDepth = 64;

        /// <summary>
        /// The value a text holds; a <see cref="FormatException"/> says where it is wrong. With
        /// <paramref name="nonFinite"/>, <c>NaN</c>, <c>Infinity</c> and <c>-Infinity</c> are
        /// numbers, as Python's writer gives them. Of two members with one name the last counts.
        /// </summary>
        public static object Parse(string text, bool nonFinite = false)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            int at = 0;
            object v = Value(text, ref at, 0, nonFinite);
            Space(text, ref at);
            if (at != text.Length) throw new FormatException($"JSON: text after the value at {at}");
            return v;
        }

        public static bool TryParse(string text, out object value, out string problem)
        {
            if (text == null)
            {
                value = null;
                problem = "JSON: no text";
                return false;
            }
            try
            {
                value = Parse(text);
                problem = null;
                return true;
            }
            catch (FormatException e)
            {
                value = null;
                problem = e.Message;
                return false;
            }
        }

        /// <summary>A float as the double of its shortest decimal: 0.05f is written 0.05, as it was read, not 0.0500000007.</summary>
        public static double Decimal(float f) =>
            float.IsFinite(f) ? double.Parse(f.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) : 0.0;

        /// <summary>A number of a JSON value, or null.</summary>
        public static double? Number(object v) => v is double d ? d : null;

        public static object Clone(object v) => v switch
        {
            JsonObject o => o.Clone(),
            List<object> a => a.ConvertAll(Clone),
            _ => v
        };

        /// <summary>Whether two JSON values are the same, members in any order.</summary>
        public static bool Same(object a, object b)
        {
            switch (a)
            {
                case JsonObject x when b is JsonObject y:
                    if (x.Count != y.Count) return false;
                    foreach (string k in x.Keys)
                        if (!y.TryGet(k, out object w) || !Same(x[k], w))
                            return false;
                    return true;
                case List<object> x when b is List<object> y:
                    if (x.Count != y.Count) return false;
                    for (int i = 0; i < x.Count; i++)
                        if (!Same(x[i], y[i]))
                            return false;
                    return true;
                default:
                    return Equals(a, b);
            }
        }

        // ------------------------------------------------------------------ reading

        private static void Space(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\r' || s[at] == '\t')) at++;
        }

        private static object Value(string s, ref int at, int depth, bool nonFinite)
        {
            if (depth > MaximumDepth) throw new FormatException($"JSON: nested deeper than {MaximumDepth} at {at}");
            Space(s, ref at);
            if (at >= s.Length) throw new FormatException("JSON: the text ends where a value was expected");
            char c = s[at];
            switch (c)
            {
                case '{':
                {
                    at++;
                    JsonObject o = new();
                    Space(s, ref at);
                    if (at < s.Length && s[at] == '}')
                    {
                        at++;
                        return o;
                    }
                    while (true)
                    {
                        Space(s, ref at);
                        if (at >= s.Length || s[at] != '"') throw new FormatException($"JSON: a member's name expected at {at}");
                        string key = Text(s, ref at);
                        Space(s, ref at);
                        if (at >= s.Length || s[at] != ':') throw new FormatException($"JSON: ':' expected at {at}");
                        at++;
                        o[key] = Value(s, ref at, depth + 1, nonFinite);
                        Space(s, ref at);
                        if (at < s.Length && s[at] == ',')
                        {
                            at++;
                            continue;
                        }
                        if (at < s.Length && s[at] == '}')
                        {
                            at++;
                            return o;
                        }
                        throw new FormatException($"JSON: ',' or '}}' expected at {at}");
                    }
                }
                case '[':
                {
                    at++;
                    List<object> a = new();
                    Space(s, ref at);
                    if (at < s.Length && s[at] == ']')
                    {
                        at++;
                        return a;
                    }
                    while (true)
                    {
                        a.Add(Value(s, ref at, depth + 1, nonFinite));
                        Space(s, ref at);
                        if (at < s.Length && s[at] == ',')
                        {
                            at++;
                            continue;
                        }
                        if (at < s.Length && s[at] == ']')
                        {
                            at++;
                            return a;
                        }
                        throw new FormatException($"JSON: ',' or ']' expected at {at}");
                    }
                }
                case '"':
                    return Text(s, ref at);
                case 't':
                    Word(s, ref at, "true");
                    return true;
                case 'f':
                    Word(s, ref at, "false");
                    return false;
                case 'n':
                    Word(s, ref at, "null");
                    return null;
                case 'N' when nonFinite:
                    Word(s, ref at, "NaN");
                    return double.NaN;
                case 'I' when nonFinite:
                    Word(s, ref at, "Infinity");
                    return double.PositiveInfinity;
                case '-' when nonFinite && at + 1 < s.Length && s[at + 1] == 'I':
                    Word(s, ref at, "-Infinity");
                    return double.NegativeInfinity;
                default:
                {
                    int start = at;
                    while (at < s.Length && "+-0123456789.eE".IndexOf(s[at]) >= 0) at++;
                    if (start == at) throw new FormatException($"JSON: a value expected at {at}");
                    if (!double.TryParse(s.Substring(start, at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                        throw new FormatException($"JSON: a number that cannot be read at {start}");
                    return d;
                }
            }
        }

        private static void Word(string s, ref int at, string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) throw new FormatException($"JSON: '{word}' expected at {at}");
            at += word.Length;
        }

        private static string Text(string s, ref int at)
        {
            int start = ++at;
            // Most texts have no escape: they are cut out whole.
            while (at < s.Length && s[at] != '"' && s[at] != '\\') at++;
            if (at < s.Length && s[at] == '"') return s.Substring(start, at++ - start);
            StringBuilder sb = new(s, start, at - start, Math.Max(16, 2 * (at - start)));
            while (at < s.Length)
            {
                char c = s[at++];
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (at >= s.Length) break;
                char e = s[at++];
                switch (e)
                {
                    case '"' or '\\' or '/': sb.Append(e); break;
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (at + 4 > s.Length || !ushort.TryParse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
                            throw new FormatException($"JSON: an escape that cannot be read at {at - 2}");
                        sb.Append((char)code);
                        at += 4;
                        break;
                    default: throw new FormatException($"JSON: an escape that cannot be read at {at - 2}");
                }
            }
            throw new FormatException("JSON: a text with no end");
        }

        // ------------------------------------------------------------------ writing

        /// <summary>The value as JSON text.</summary>
        public static string Write(object v, JsonStyle style = JsonStyle.Compact)
        {
            StringBuilder sb = new();
            Write(v, sb, style, 0);
            return sb.ToString();
        }

        private static void Line(StringBuilder sb, JsonStyle style, int level)
        {
            if (style != JsonStyle.Indented) return;
            sb.Append('\n').Append(' ', 2 * level);
        }

        private static void Write(object v, StringBuilder sb, JsonStyle style, int level)
        {
            switch (v)
            {
                case null:
                    sb.Append("null");
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case string t:
                    Quote(t, sb);
                    return;
                case double d:
                    sb.Append(NumberText(d));
                    return;
                case float f:
                    sb.Append(NumberText(f));
                    return;
                case int i:
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                    return;
                case long l:
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    return;
                case JsonObject o:
                    if (o.Count == 0)
                    {
                        sb.Append("{}");
                        return;
                    }
                    sb.Append('{');
                    for (int k = 0; k < o.Count; k++)
                    {
                        if (k > 0) sb.Append(style == JsonStyle.Spaced ? ", " : ",");
                        Line(sb, style, level + 1);
                        Quote(o.Keys[k], sb);
                        sb.Append(style == JsonStyle.Compact ? ":" : ": ");
                        Write(o[o.Keys[k]], sb, style, level + 1);
                    }
                    Line(sb, style, level);
                    sb.Append('}');
                    return;
                case List<object> a:
                    if (a.Count == 0)
                    {
                        sb.Append("[]");
                        return;
                    }
                    sb.Append('[');
                    for (int k = 0; k < a.Count; k++)
                    {
                        if (k > 0) sb.Append(style == JsonStyle.Spaced ? ", " : ",");
                        Line(sb, style, level + 1);
                        Write(a[k], sb, style, level + 1);
                    }
                    Line(sb, style, level);
                    sb.Append(']');
                    return;
                default:
                    throw new ArgumentException($"JSON: no way to write a {v.GetType().Name}");
            }
        }

        /// <summary>A number as JSON writes it: whole numbers with no point, others as short as they read back.</summary>
        public static string NumberText(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "null";
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
            return d.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string NumberText(float f)
        {
            if (float.IsNaN(f) || float.IsInfinity(f)) return "null";
            if (f == MathF.Floor(f) && MathF.Abs(f) < 1e7f) return ((long)f).ToString(CultureInfo.InvariantCulture);
            return f.ToString("R", CultureInfo.InvariantCulture);
        }

        private static void Quote(string t, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in t)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
