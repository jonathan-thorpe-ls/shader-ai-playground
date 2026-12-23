using System;
using System.Collections.Generic;
using Sonosthesia.Json;

namespace Sonosthesia.Link.Graph
{
    /// <summary>The types of a field and of a port (Graphs.md §3), numbered as the protocol numbers them (Protocol §16.1).</summary>
    public enum LinkGraphType : byte
    {
        Float = 0,
        Vector2 = 1,
        Vector3 = 2,
        Quaternion = 3,
        Colour = 4,
        Id = 5
    }

    /// <summary>The modes of a field (Channels.md §2), numbered as the protocol numbers them.</summary>
    public enum LinkGraphMode : byte
    {
        Fixed = 0,
        Changing = 1,
        Final = 2
    }

    /// <summary>The range a value is expected in (Graphs.md §3.3): expected, never enforced.</summary>
    public readonly struct LinkRange : IEquatable<LinkRange>
    {
        public readonly float Least;
        public readonly float Most;

        public LinkRange(float least, float most)
        {
            Least = least;
            Most = most;
        }

        public bool Equals(LinkRange o) => Least == o.Least && Most == o.Most;
        public override bool Equals(object obj) => obj is LinkRange r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(Least, Most);
        public override string ToString() => $"[{Least}, {Most}]";
    }

    public static class LinkGraphTypes
    {
        public static int Width(LinkGraphType t) => t switch
        {
            LinkGraphType.Vector2 => 2,
            LinkGraphType.Vector3 => 3,
            LinkGraphType.Quaternion or LinkGraphType.Colour => 4,
            _ => 1
        };

        public static string Name(LinkGraphType t) => t switch
        {
            LinkGraphType.Float => "float",
            LinkGraphType.Vector2 => "vector2",
            LinkGraphType.Vector3 => "vector3",
            LinkGraphType.Quaternion => "quaternion",
            LinkGraphType.Colour => "colour",
            LinkGraphType.Id => "id",
            _ => "unknown"
        };

        public static bool TryParse(string name, out LinkGraphType t)
        {
            switch (name)
            {
                case "float": t = LinkGraphType.Float; return true;
                case "vector2": t = LinkGraphType.Vector2; return true;
                case "vector3": t = LinkGraphType.Vector3; return true;
                case "quaternion": t = LinkGraphType.Quaternion; return true;
                case "colour":
                case "color": t = LinkGraphType.Colour; return true;
                case "id": t = LinkGraphType.Id; return true;
                default: t = default; return false;
            }
        }

        public static string ModeName(LinkGraphMode m) => m switch
        {
            LinkGraphMode.Fixed => "fixed",
            LinkGraphMode.Changing => "changing",
            _ => "final"
        };

        public static bool TryParseMode(string name, out LinkGraphMode m)
        {
            switch (name)
            {
                case "fixed": m = LinkGraphMode.Fixed; return true;
                case "changing": m = LinkGraphMode.Changing; return true;
                case "final": m = LinkGraphMode.Final; return true;
                default: m = default; return false;
            }
        }
    }

    /// <summary>A field of a schema, with its place in a stream's row of floats.</summary>
    public sealed class LinkGraphField
    {
        public string Name;
        public LinkGraphType Type;
        public LinkGraphMode Mode;
        /// <summary>Its first float in a row.</summary>
        public int Offset;
        public int Width;
        public LinkRange? Range;

        public override string ToString() => $"{Name} {LinkGraphTypes.Name(Type)} {LinkGraphTypes.ModeName(Mode)}";
    }

    /// <summary>
    /// A schema as a graph sees it (Channels.md §2): a name and fields in the order of their
    /// indices, each with its place in a row and its range. The engine's own, so that this
    /// assembly refers to nothing; a bridge makes one from a channel's schema.
    /// </summary>
    public sealed class LinkGraphSchema
    {
        public readonly string Name;
        public readonly IReadOnlyList<LinkGraphField> Fields;
        /// <summary>Floats in a row.</summary>
        public readonly int Width;

        public LinkGraphSchema(string name, IEnumerable<(string name, LinkGraphType type, LinkGraphMode mode)> fields)
        {
            Name = name ?? "";
            List<LinkGraphField> list = new();
            int offset = 0;
            foreach ((string n, LinkGraphType t, LinkGraphMode m) in fields)
            {
                int w = LinkGraphTypes.Width(t);
                list.Add(new LinkGraphField { Name = n, Type = t, Mode = m, Offset = offset, Width = w });
                offset += w;
            }
            Fields = list;
            Width = offset;
        }

        public int IndexOf(string name)
        {
            for (int i = 0; i < Fields.Count; i++)
                if (Fields[i].Name == name)
                    return i;
            return -1;
        }

        public LinkGraphField Field(string name)
        {
            int i = IndexOf(name);
            return i < 0 ? null : Fields[i];
        }

        /// <summary>Sets a field's range by its name; false when there is no such field. Returns the schema, for chains.</summary>
        public LinkGraphSchema WithRange(string field, float least, float most)
        {
            LinkGraphField f = Field(field);
            if (f != null) f.Range = new LinkRange(least, most);
            return this;
        }

        /// <summary>Writes the default of each field into a row: zeros, and an identity quaternion.</summary>
        public void WriteDefaults(Span<float> row)
        {
            row.Clear();
            // A for, not a foreach: the enumerator of an IReadOnlyList is boxed, and this runs at every begin.
            for (int i = 0; i < Fields.Count; i++)
            {
                LinkGraphField f = Fields[i];
                if (f.Type == LinkGraphType.Quaternion && f.Offset + 3 < row.Length)
                    row[f.Offset + 3] = 1f;
            }
        }

        /// <summary>A schema from its JSON form (Channels.md §6): <c>{"name", "fields": [{"name", "type", "mode", "range"}]}</c>, or its name (§6.1). Null when a type or a mode is unknown, or the name cannot be read.</summary>
        public static LinkGraphSchema FromJson(object json, Func<string, LinkGraphSchema> known = null)
        {
            if (json is string text) return TryParse(text, known, out LinkGraphSchema named, out _) ? named : null;
            if (json is not JsonObject o) return null;
            string name = o["name"] as string ?? "";
            List<(string, LinkGraphType, LinkGraphMode)> fields = new();
            List<LinkRange?> ranges = new();
            if (o["fields"] is List<object> list)
            {
                foreach (object f in list)
                {
                    if (f is not JsonObject fo || fo["name"] is not string n) return null;
                    if (!LinkGraphTypes.TryParse(fo["type"] as string ?? "", out LinkGraphType t)) return null;
                    if (!LinkGraphTypes.TryParseMode(fo["mode"] as string ?? "", out LinkGraphMode m)) return null;
                    fields.Add((n, t, m));
                    ranges.Add(fo["range"] is List<object> r && r.Count == 2 && r[0] is double a && r[1] is double b && a <= b ? new LinkRange((float)a, (float)b) : null);
                }
            }
            LinkGraphSchema s = new(name, fields);
            for (int i = 0; i < ranges.Count; i++) s.Fields[i].Range = ranges[i];
            return s;
        }

        /// <summary>
        /// A schema written by its name (Channels.md §6.1): <c>empty</c>, or one that
        /// <paramref name="known"/> gives, then optionally ':' and added fields,
        /// <c>name[:type][:mode]</c>, between commas, semicolons or spaces. This assembly knows the
        /// ranges of Link's schemas and not their fields; whoever has the channels core gives them
        /// (<c>LinkGraphChannelSchemas.Known</c>).
        /// </summary>
        public static bool TryParse(string text, Func<string, LinkGraphSchema> known, out LinkGraphSchema schema, out string problem)
        {
            schema = null;
            text ??= "";
            int colon = text.IndexOf(':');
            string name = (colon < 0 ? text : text.Substring(0, colon)).Trim();
            LinkGraphSchema start = name == "empty" ? new LinkGraphSchema(name, Array.Empty<(string, LinkGraphType, LinkGraphMode)>()) : known?.Invoke(name);
            if (start == null)
            {
                problem = $"'{name}' is no schema Link knows";
                return false;
            }
            List<(string, LinkGraphType, LinkGraphMode)> fields = new();
            foreach (LinkGraphField f in start.Fields) fields.Add((f.Name, f.Type, f.Mode));
            string full = start.Name;
            foreach (string entry in colon < 0 ? Array.Empty<string>() : text.Substring(colon + 1).Split(s_between, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split(':');
                string field = parts[0];
                if (!IsFieldName(field))
                {
                    problem = $"'{field}' is no name of a field (in '{entry}')";
                    return false;
                }
                if (fields.Exists(f => f.Item1 == field))
                {
                    problem = $"the field '{field}' is given twice";
                    return false;
                }
                LinkGraphType? type = null;
                LinkGraphMode? mode = null;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (type == null && LinkGraphTypes.TryParse(parts[i], out LinkGraphType t)) type = t;
                    else if (mode == null && LinkGraphTypes.TryParseMode(parts[i], out LinkGraphMode m)) mode = m;
                    else
                    {
                        problem = $"in '{entry}', '{parts[i]}' is not a type (float, vector2, vector3, quaternion, colour, id) or a mode (fixed, changing, final), or is given twice";
                        return false;
                    }
                }
                fields.Add((field, type ?? LinkGraphType.Float, mode ?? LinkGraphMode.Changing));
                full += "+" + field;
            }
            schema = new LinkGraphSchema(full, fields);
            for (int i = 0; i < start.Fields.Count; i++) schema.Fields[i].Range = start.Fields[i].Range;
            problem = null;
            return true;
        }

        private static readonly char[] s_between = { ',', ';', ' ', '\t', '\r', '\n' };

        private static bool IsFieldName(string s)
        {
            if (string.IsNullOrEmpty(s) || !(char.IsLetter(s[0]) || s[0] == '_')) return false;
            foreach (char c in s)
                if (!char.IsLetterOrDigit(c) && c != '_')
                    return false;
            return true;
        }

        public JsonObject ToJson()
        {
            JsonObject o = new() { ["name"] = Name };
            List<object> fields = new();
            foreach (LinkGraphField f in Fields)
            {
                JsonObject fo = new() { ["name"] = f.Name, ["type"] = LinkGraphTypes.Name(f.Type), ["mode"] = LinkGraphTypes.ModeName(f.Mode) };
                if (f.Range is LinkRange r) fo["range"] = new List<object> { JsonText.Decimal(r.Least), JsonText.Decimal(r.Most) };
                fields.Add(fo);
            }
            o["fields"] = fields;
            return o;
        }
    }
}
