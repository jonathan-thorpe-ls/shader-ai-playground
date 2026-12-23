using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Sonosthesia.Json;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>The value of a port of type id (Graphs.md §3.1): a whole number held in a float.</summary>
    [Serializable]
    public struct LinkGraphId : IEquatable<LinkGraphId>
    {
        public float Value;

        public LinkGraphId(float value) => Value = value;
        public bool Equals(LinkGraphId other) => Value.Equals(other.Value);
        public override bool Equals(object obj) => obj is LinkGraphId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The types of the graph's ports as the CLR types Graph Toolkit draws (plan §5.10), and the
    /// values of ports and options read and written whatever their type.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkGraphValues
    {
        public static Type DataTypeOf(string type) => type switch
        {
            "float" => typeof(float),
            "vector2" => typeof(Vector2),
            "vector3" => typeof(Vector3),
            "colour" or "color" => typeof(Color),
            "quaternion" => typeof(Quaternion),
            "id" => typeof(LinkGraphId),
            _ => null
        };

        public static string TypeOf(Type dataType) =>
            dataType == typeof(float) ? "float"
            : dataType == typeof(Vector2) ? "vector2"
            : dataType == typeof(Vector3) ? "vector3"
            : dataType == typeof(Color) ? "colour"
            : dataType == typeof(Quaternion) ? "quaternion"
            : dataType == typeof(LinkGraphId) ? "id"
            : null;

        /// <summary>A value of a type from floats, one a component (a single float serves every one).</summary>
        public static object Box(string type, float[] v)
        {
            float C(int i) => v == null || v.Length == 0 ? 0f : v.Length == 1 ? v[0] : i < v.Length ? v[i] : 0f;
            return type switch
            {
                "float" => C(0),
                "vector2" => new Vector2(C(0), C(1)),
                "vector3" => new Vector3(C(0), C(1), C(2)),
                "colour" or "color" => new Color(C(0), C(1), C(2), C(3)),
                "quaternion" => new Quaternion(C(0), C(1), C(2), C(3)),
                "id" => new LinkGraphId(C(0)),
                _ => null
            };
        }

        public static float[] Unbox(object value) => value switch
        {
            float f => new[] { f },
            Vector2 v => new[] { v.x, v.y },
            Vector3 v => new[] { v.x, v.y, v.z },
            Color c => new[] { c.r, c.g, c.b, c.a },
            Quaternion q => new[] { q.x, q.y, q.z, q.w },
            LinkGraphId id => new[] { id.Value },
            _ => null
        };

        /// <summary>A port's value with no wire, by the catalogue (Graphs.md §3.2): its default, else the type's.</summary>
        public static float[] DefaultOf(LinkGraphCatalogue catalogue, string type, object portDefault)
        {
            int width = catalogue.Width(type);
            float[] typeDefault = catalogue.Type(type)?.Default ?? new float[Math.Max(1, width)];
            float[] v = new float[width];
            switch (portDefault)
            {
                case double d:
                    for (int i = 0; i < width; i++) v[i] = (float)d;
                    return v;
                case List<object> list:
                    for (int i = 0; i < width; i++) v[i] = i < list.Count && list[i] is double e ? (float)e : 0f;
                    return v;
                default:
                    Array.Copy(typeDefault, v, Math.Min(width, typeDefault.Length));
                    return v;
            }
        }

        /// <summary>Floats as JSON: one number for a width of one, else an array.</summary>
        public static object Json(float[] v)
        {
            if (v.Length == 1) return JsonText.Decimal(v[0]);
            List<object> list = new();
            foreach (float f in v) list.Add(JsonText.Decimal(f));
            return list;
        }

        public static bool SameFloats(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static readonly MethodInfo s_optionGet = typeof(INodeOption).GetMethod(nameof(INodeOption.TryGetValue));
        private static readonly MethodInfo s_optionSet = typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));
        private static readonly MethodInfo s_portGet = typeof(IPort).GetMethod(nameof(IPort.TryGetValue));
        private static readonly MethodInfo s_portSet = typeof(IPort).GetMethod(nameof(IPort.TrySetValue));

        /// <summary>An option's value, whatever its type (an enum among them).</summary>
        public static bool TryGet(INodeOption option, out object value) => Call(s_optionGet, option, option.DataType, out value);

        public static bool TrySet(INodeOption option, object value) => Set(s_optionSet, option, option.DataType, value);

        public static bool TryGet(IPort port, out object value) => Call(s_portGet, port, port.DataType, out value);

        public static bool TrySet(IPort port, object value) => Set(s_portSet, port, port.DataType, value);

        private static bool Call(MethodInfo method, object target, Type type, out object value)
        {
            value = null;
            if (target == null || type == null) return false;
            object[] args = { null };
            bool ok = (bool)method.MakeGenericMethod(type).Invoke(target, args);
            value = args[0];
            return ok;
        }

        private static bool Set(MethodInfo method, object target, Type type, object value)
        {
            if (target == null || type == null || value == null) return false;
            if (type.IsEnum && value is string name)
            {
                if (!Enum.IsDefined(type, name)) return false;
                value = Enum.Parse(type, name);
            }
            if (!type.IsInstanceOfType(value)) return false;
            return (bool)method.MakeGenericMethod(type).Invoke(target, new[] { value });
        }

        /// <summary>A name in words for a person: <c>releaseTime</c> gives <c>Release Time</c>.</summary>
        public static string Words(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            StringBuilder s = new();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (i == 0) s.Append(char.ToUpperInvariant(c));
                else if (char.IsUpper(c) && !char.IsUpper(name[i - 1])) s.Append(' ').Append(c);
                else s.Append(c);
            }
            return s.ToString();
        }
    }

    /// <summary>
    /// A node of the catalogue in the editor (plan §5.10): its ports and options are those its
    /// catalogue entry gives (Graphs.md §4), for the type its option <c>type</c> holds when it is
    /// typed. Each node also keeps, in options shown in the Inspector only, its id in the graph
    /// file and what the editor does not show (members and wires a file had that the editor
    /// cannot hold), so that a file imported and exported is the same graph.
    /// </summary>
    [Serializable]
    public abstract class LinkCatalogueNode : Node
    {
        public const string IdOption = "id";
        public const string KeptOption = "kept";
        public const string TypeOption = "type";
        public const string DeclaredSuffix = " declared";

        public abstract string NodeType { get; }

        public LinkGraphNodeDef Def => LinkGraphCatalogue.Default.Node(NodeType);

        /// <summary>The enum of a choice or an ease option, and of the option <c>type</c> of a typed node.</summary>
        protected virtual Type ChoiceOf(string option) => null;

        public Type ChoiceTypeOf(string option) => ChoiceOf(option);

        /// <summary>The node's type when it is typed, else null.</summary>
        public string Typed
        {
            get
            {
                LinkGraphNodeDef d = Def;
                if (d == null || !d.IsTyped) return null;
                return GetNodeOptionByName(TypeOption) is INodeOption o && LinkGraphValues.TryGet(o, out object v) && v != null ? v.ToString() : d.TypedDefault;
            }
        }

        public string Id => Text(IdOption);

        public string Kept => Text(KeptOption);

        protected string Text(string option) =>
            GetNodeOptionByName(option) is INodeOption o && o.TryGetValue(out string text) ? text ?? "" : "";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            LinkGraphNodeDef d = Def;
            if (d != null)
            {
                if (d.IsTyped && ChoiceOf(TypeOption) is Type typeEnum)
                    context.AddOption(TypeOption, typeEnum).WithDisplayName("Type").WithDefaultValue(Enum.Parse(typeEnum, d.TypedDefault))
                        .WithTooltip("The type of the ports marked T (Graphs.md §3.1).").Build();
                foreach (LinkGraphOptionDef o in d.Options)
                    DefineOption(context, o);
            }
            context.AddOption(IdOption, typeof(string)).WithDefaultValue("").Delayed().ShowInInspectorOnly()
                .WithTooltip("The node's id in the graph file: unique, with no '.'. Given at export when empty.").Build();
            context.AddOption(KeptOption, typeof(string)).WithDefaultValue("").Delayed().ShowInInspectorOnly()
                .WithTooltip("What a graph file had that the editor does not show, written back at export.").Build();
        }

        private void DefineOption(IOptionDefinitionContext context, LinkGraphOptionDef o)
        {
            string display = LinkGraphValues.Words(o.Name);
            string tip = o.When != null && o.When.Count > 0 ? $"{o.Kind}; used when {o.When.Keys[0]} is {o.When[o.When.Keys[0]]}" : o.Kind;
            switch (o.Kind)
            {
                case "number":
                    context.AddOption(o.Name, typeof(float)).WithDisplayName(display).WithTooltip(tip)
                        .WithDefaultValue(o.Default is double n ? (float)n : 0f).Build();
                    break;
                case "bool":
                    context.AddOption(o.Name, typeof(bool)).WithDisplayName(display).WithTooltip(tip)
                        .WithDefaultValue(o.Default is bool b && b).Build();
                    break;
                case "choice":
                case "ease":
                    Type e = ChoiceOf(o.Name);
                    if (e != null)
                        context.AddOption(o.Name, e).WithDisplayName(display).WithTooltip(tip)
                            .WithDefaultValue(Enum.Parse(e, o.Default as string ?? Enum.GetNames(e)[0])).Build();
                    break;
                case "range":
                    if (o.Declared)
                        context.AddOption(o.Name + DeclaredSuffix, typeof(bool)).WithDisplayName(display + " Declared")
                            .WithTooltip("Take the range declared by the field (Graphs.md §3.3)").WithDefaultValue(o.Default is string).Build();
                    Vector2 r = o.Default is List<object> l && l.Count == 2 && l[0] is double a && l[1] is double z ? new Vector2((float)a, (float)z) : new Vector2(0f, 1f);
                    context.AddOption(o.Name, typeof(Vector2)).WithDisplayName(display).WithTooltip(tip + ": least, most").WithDefaultValue(r).Build();
                    break;
                case "numbers":
                    context.AddOption(o.Name, typeof(string)).WithDisplayName(display).WithTooltip(tip + ": numbers between commas")
                        .WithDefaultValue(LinkGraphOptionText.Numbers(o.Default)).Delayed().Build();
                    break;
                case "values":
                    context.AddOption(o.Name, typeof(Vector4)).WithDisplayName(display).WithTooltip(tip + ": the components of the node's type")
                        .WithDefaultValue(new Vector4(0f, 0f, 0f, 1f)).Build();
                    break;
                default:
                    // keys, stops and kinds a later catalogue adds: the option's JSON, edited as text
                    // (and, for keys and stops, by the node's own view).
                    context.AddOption(o.Name, typeof(string)).WithDisplayName(display).WithTooltip(tip + " (JSON)")
                        .WithDefaultValue(o.Default == null ? "" : JsonText.Write(o.Default)).Delayed().ShowInInspectorOnly().Build();
                    break;
            }
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            LinkGraphNodeDef d = Def;
            if (d == null) return;
            string typed = Typed;
            LinkGraphCatalogue catalogue = LinkGraphCatalogue.Default;
            foreach (LinkGraphPortDef p in d.Inputs)
            {
                if (!p.ExistsFor(typed)) continue;
                string type = p.ResolvedType(typed);
                Type data = LinkGraphValues.DataTypeOf(type);
                if (data == null) continue;
                context.AddInputPort(p.Name).WithDataType(data).WithDisplayName(LinkGraphValues.Words(p.Name))
                    .WithDefaultValue(LinkGraphValues.Box(type, LinkGraphValues.DefaultOf(catalogue, type, p.Default))).Build();
            }
            foreach (LinkGraphPortDef p in d.Outputs)
            {
                if (!p.ExistsFor(typed)) continue;
                Type data = LinkGraphValues.DataTypeOf(p.ResolvedType(typed));
                if (data == null) continue;
                context.AddOutputPort(p.Name).WithDataType(data).WithDisplayName(LinkGraphValues.Words(p.Name))
                    .WithCapacity(PortCapacity.Multi).Build();
            }
        }
    }

    /// <summary>
    /// Source and Destination: their ports are the fields of a schema, kept in the node as text
    /// (the schema's name, and its fields one a line, <c>name:type:mode</c> and a range
    /// <c>least..most</c> when there is one), so a graph opens and is read when its schema is
    /// not registered in this project.
    /// </summary>
    [Serializable]
    public abstract class LinkSchemaNode : LinkCatalogueNode
    {
        public const string SchemaOption = "schema";
        public const string FieldsOption = "fields";
        /// <summary>The Destination's values of fields with no wire (Graphs.md §3.2), as the JSON of its <c>inputs</c>.</summary>
        public const string ValuesOption = "values";

        public bool IsSource => Def?.Schema == "from";

        public string SchemaName => Text(SchemaOption);

        public string FieldsText => Text(FieldsOption);

        public string ValuesText => Text(ValuesOption);

        public bool TryGetSchema(out LinkGraphSchema schema, out string error) =>
            LinkSchemaText.TryRead(SchemaName, FieldsText, out schema, out error);

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption(SchemaOption, typeof(string)).WithDisplayName("Schema").WithDefaultValue("").Delayed()
                .WithTooltip("The name of the channel schema the graph was made for.").Build();
            context.AddOption(FieldsOption, typeof(string)).WithDisplayName("Fields").WithDefaultValue("").Delayed().AsTextArea(3, 12).ShowInInspectorOnly()
                .WithTooltip("The schema's fields, one a line: name:type:mode, and least..most for a declared range.").Build();
            if (!IsSource)
                context.AddOption(ValuesOption, typeof(string)).WithDisplayName("Values").WithDefaultValue("").Delayed().ShowInInspectorOnly()
                    .WithTooltip("Values for fields with no wire, as JSON: {\"field\": number or [numbers]}. A field with neither writes nothing.").Build();
            base.OnDefineOptions(context);
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            if (!TryGetSchema(out LinkGraphSchema schema, out _)) return;
            foreach (LinkGraphField f in schema.Fields)
            {
                Type data = LinkGraphValues.DataTypeOf(LinkGraphTypes.Name(f.Type));
                string tip = $"{LinkGraphTypes.Name(f.Type)}, {LinkGraphTypes.ModeName(f.Mode)}" + (f.Range is LinkRange r ? $", {LinkSchemaText.Number(r.Least)}..{LinkSchemaText.Number(r.Most)}" : "");
                if (IsSource)
                    context.AddOutputPort(f.Name).WithDataType(data).WithTooltip(tip).WithCapacity(PortCapacity.Multi).Build();
                else
                    context.AddInputPort(f.Name).WithDataType(data).WithTooltip(tip).Build();
            }
        }
    }

    /// <summary>
    /// A node whose type the catalogue does not have (Graphs.md §5, <c>unknown-node</c>): kept as
    /// the JSON it was read with, wires included, and written back so. It has no ports.
    /// </summary>
    [Serializable]
    [Node("Unknown", null, "Unknown Node")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkUnknownNode : Node
    {
        public const string JsonOption = "json";

        public string Json => GetNodeOptionByName(JsonOption) is INodeOption o && o.TryGetValue(out string t) ? t ?? "" : "";

        protected override void OnDefineOptions(IOptionDefinitionContext context) =>
            context.AddOption(JsonOption, typeof(string)).WithDisplayName("JSON").WithDefaultValue("{}").Delayed().AsTextArea(3, 12)
                .WithTooltip("The node as the file gave it, and the wires to and from it.").Build();

        protected override void OnDefinePorts(IPortDefinitionContext context) { }
    }

    /// <summary>A schema's fields as the text of a Source or Destination node.</summary>
    public static class LinkSchemaText
    {
        public static string Number(float f) => JsonText.NumberText(JsonText.Decimal(f));

        public static string Write(LinkGraphSchema schema)
        {
            StringBuilder s = new();
            foreach (LinkGraphField f in schema.Fields)
            {
                if (s.Length > 0) s.Append('\n');
                s.Append(f.Name).Append(':').Append(LinkGraphTypes.Name(f.Type)).Append(':').Append(LinkGraphTypes.ModeName(f.Mode));
                if (f.Range is LinkRange r) s.Append(':').Append(Number(r.Least)).Append("..").Append(Number(r.Most));
            }
            return s.ToString();
        }

        /// <summary>Reads fields one a line or between ';': a type defaults to float and a mode to changing.</summary>
        public static bool TryRead(string name, string text, out LinkGraphSchema schema, out string error)
        {
            schema = null;
            error = null;
            List<(string, LinkGraphType, LinkGraphMode)> fields = new();
            List<LinkRange?> ranges = new();
            HashSet<string> names = new();
            foreach (string raw in (text ?? "").Split('\n', ';'))
            {
                string entry = raw.Trim();
                if (entry.Length == 0) continue;
                string[] parts = entry.Split(':');
                string field = parts[0].Trim();
                string type = parts.Length > 1 ? parts[1].Trim() : "float";
                string mode = parts.Length > 2 ? parts[2].Trim() : "changing";
                if (field.Length == 0 || field.Contains('.') || !names.Add(field))
                {
                    error = $"a field needs a name of its own, with no '.': '{entry}'";
                    return false;
                }
                if (!LinkGraphTypes.TryParse(type, out LinkGraphType t))
                {
                    error = $"'{type}' is not a type: float, vector2, vector3, colour, quaternion or id ('{entry}')";
                    return false;
                }
                if (!LinkGraphTypes.TryParseMode(mode, out LinkGraphMode m))
                {
                    error = $"'{mode}' is not a mode: fixed, changing or final ('{entry}')";
                    return false;
                }
                LinkRange? range = null;
                if (parts.Length > 3)
                {
                    string[] ends = parts[3].Split(new[] { ".." }, StringSplitOptions.None);
                    if (ends.Length != 2 || !float.TryParse(ends[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float least)
                        || !float.TryParse(ends[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float most) || least > most)
                    {
                        error = $"a range is least..most, the least first: '{entry}'";
                        return false;
                    }
                    range = new LinkRange(least, most);
                }
                fields.Add((field, t, m));
                ranges.Add(range);
            }
            schema = new LinkGraphSchema(name ?? "", fields);
            for (int i = 0; i < ranges.Count; i++) schema.Fields[i].Range = ranges[i];
            return true;
        }
    }

    /// <summary>Options whose value is text: numbers between commas.</summary>
    public static class LinkGraphOptionText
    {
        public static string Numbers(object json)
        {
            if (json is not List<object> list) return "";
            StringBuilder s = new();
            foreach (object v in list)
            {
                if (s.Length > 0) s.Append(", ");
                if (v is double d) s.Append(JsonText.NumberText(d));
            }
            return s.ToString();
        }

        public static bool TryReadNumbers(string text, out List<object> numbers)
        {
            numbers = new List<object>();
            foreach (string raw in (text ?? "").Split(','))
            {
                string t = raw.Trim();
                if (t.Length == 0) continue;
                if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return false;
                numbers.Add(d);
            }
            return true;
        }
    }
}
