using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// A JSON object that keeps the order of its members, so that a graph read and written again
    /// keeps the order it had (Graphs.md §2: what a reader does not know it keeps).
    /// </summary>
    public sealed class LinkJsonObject
    {
        private readonly List<string> _keys = new();
        private readonly Dictionary<string, object> _values = new();

        public int Count => _keys.Count;
        public IReadOnlyList<string> Keys => _keys;

        public object this[string key]
        {
            get => _values.TryGetValue(key, out object v) ? v : null;
            set
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = value;
            }
        }

        public bool Has(string key) => _values.ContainsKey(key);

        public bool TryGet(string key, out object value) => _values.TryGetValue(key, out value);

        public bool Remove(string key)
        {
            if (!_values.Remove(key)) return false;
            _keys.Remove(key);
            return true;
        }

        public LinkJsonObject Clone()
        {
            LinkJsonObject o = new();
            foreach (string k in _keys) o[k] = LinkJson.Clone(_values[k]);
            return o;
        }
    }

    /// <summary>
    /// JSON for graphs and their files: objects (<see cref="LinkJsonObject"/>), arrays
    /// (<c>List&lt;object&gt;</c>), text, numbers (always <c>double</c>), true, false and null.
    /// Read and written with no Unity type.
    /// </summary>
    public static class LinkJson
    {
        public static object Parse(string text)
        {
            int at = 0;
            object v = Value(text, ref at);
            Space(text, ref at);
            if (at != text.Length) throw new FormatException($"JSON: text after the value at {at}");
            return v;
        }

        public static bool TryParse(string text, out object value, out string problem)
        {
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
            LinkJsonObject o => o.Clone(),
            List<object> a => a.ConvertAll(Clone),
            _ => v
        };

        /// <summary>Whether two JSON values are the same, members in any order.</summary>
        public static bool Same(object a, object b)
        {
            switch (a)
            {
                case LinkJsonObject x when b is LinkJsonObject y:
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

        private static object Value(string s, ref int at)
        {
            Space(s, ref at);
            if (at >= s.Length) throw new FormatException("JSON: the text ends where a value was expected");
            char c = s[at];
            switch (c)
            {
                case '{':
                {
                    at++;
                    LinkJsonObject o = new();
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
                        o[key] = Value(s, ref at);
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
                        a.Add(Value(s, ref at));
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
            at++;
            StringBuilder sb = new();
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
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (at + 4 > s.Length) throw new FormatException("JSON: an escape cut short");
                        sb.Append((char)int.Parse(s.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        at += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("JSON: a text with no end");
        }

        // ------------------------------------------------------------------ writing

        /// <summary>The value as JSON text; with <paramref name="indent"/>, two spaces a level, as the hub writes files.</summary>
        public static string Write(object v, bool indent = false)
        {
            StringBuilder sb = new();
            Write(v, sb, indent, 0);
            return sb.ToString();
        }

        private static void Line(StringBuilder sb, bool indent, int level)
        {
            if (!indent) return;
            sb.Append('\n').Append(' ', 2 * level);
        }

        private static void Write(object v, StringBuilder sb, bool indent, int level)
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
                case LinkJsonObject o:
                    if (o.Count == 0)
                    {
                        sb.Append("{}");
                        return;
                    }
                    sb.Append('{');
                    for (int k = 0; k < o.Count; k++)
                    {
                        if (k > 0) sb.Append(',');
                        Line(sb, indent, level + 1);
                        Quote(o.Keys[k], sb);
                        sb.Append(indent ? ": " : ":");
                        Write(o[o.Keys[k]], sb, indent, level + 1);
                    }
                    Line(sb, indent, level);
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
                        if (k > 0) sb.Append(',');
                        Line(sb, indent, level + 1);
                        Write(a[k], sb, indent, level + 1);
                    }
                    Line(sb, indent, level);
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
