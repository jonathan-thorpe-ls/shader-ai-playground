using System;
using System.Collections.Generic;
using Sonosthesia.Json;

// Kept at Play. The attribute that says so is Unity's, and this assembly has no engine references.
#pragma warning disable UAL0010, UAL0013
namespace Sonosthesia.Link.Graph
{
    public sealed class LinkGraphTypeDef
    {
        public string Name;
        public int Width;
        public string Colour;
        public float[] Default;
    }

    public sealed class LinkGraphPortDef
    {
        public string Name;
        /// <summary>A type's name, or <c>T</c> for the node's type option.</summary>
        public string Type;
        public object Default;
        public object Range;
        /// <summary>The type options the port exists for; null for all.</summary>
        public string[] Types;

        public bool ExistsFor(string typed) => Types == null || typed != null && Array.IndexOf(Types, typed) >= 0;

        public string ResolvedType(string typed) => Type == "T" ? typed ?? "float" : Type;
    }

    public sealed class LinkGraphOptionDef
    {
        public string Name;
        public string Kind;
        public object Default;
        public string[] Values;
        public bool Declared;
        /// <summary>The values of other options for which this one shows; null when it always shows.</summary>
        public JsonObject When;
    }

    public sealed class LinkGraphNodeDef
    {
        public string Type;
        public string Role;
        public string Category;
        public string Title;
        public string[] TypedTypes;
        public string TypedDefault;
        /// <summary><c>from</c> for the Source, <c>to</c> for the Destination; null for the others.</summary>
        public string Schema;
        public LinkGraphPortDef[] Inputs;
        public LinkGraphPortDef[] Outputs;
        public LinkGraphOptionDef[] Options;
        /// <summary>The node is one of time.</summary>
        public bool Time;
        /// <summary>The outputs whose being wired makes the node one of time (the Stream's).</summary>
        public string[] TimeOutputs;
        public bool Holds;

        public bool IsTyped => TypedTypes != null;

        public LinkGraphPortDef Input(string name) => Array.Find(Inputs, p => p.Name == name);
        public LinkGraphPortDef Output(string name) => Array.Find(Outputs, p => p.Name == name);
        public LinkGraphOptionDef Option(string name) => Array.Find(Options, o => o.Name == name);
    }

    /// <summary>
    /// The catalogue of node types (<c>Link/Specs/GraphNodes.json</c>, Graphs.md §4): the one list
    /// of nodes, of which this assembly holds a copy (<see cref="LinkGraphCatalogueText"/>), held
    /// to the file by a test.
    /// </summary>
    public sealed class LinkGraphCatalogue
    {
        public int Version;
        public IReadOnlyList<LinkGraphTypeDef> Types;
        public IReadOnlyList<string> Eases;
        public IReadOnlyList<string> Categories;
        public IReadOnlyList<LinkGraphNodeDef> Nodes;
        private Dictionary<string, LinkGraphNodeDef> _byType;

        private static LinkGraphCatalogue s_default;

        /// <summary>The catalogue of the specification, read once.</summary>
        public static LinkGraphCatalogue Default => s_default ??= Parse(LinkGraphCatalogueText.Text);

        public LinkGraphNodeDef Node(string type) => type != null && _byType.TryGetValue(type, out LinkGraphNodeDef d) ? d : null;

        public LinkGraphTypeDef Type(string name)
        {
            foreach (LinkGraphTypeDef t in Types)
                if (t.Name == name)
                    return t;
            return null;
        }

        /// <summary>A type's width; 0 for a type the catalogue does not know.</summary>
        public int Width(string type) => Type(type)?.Width ?? 0;

        public static LinkGraphCatalogue Parse(string text)
        {
            JsonObject o = JsonText.Parse(text) as JsonObject ?? throw new FormatException("the catalogue is not an object");
            if (o["format"] as string != "sonosthesia-link-graph-nodes") throw new FormatException($"not a catalogue: '{o["format"]}'");
            List<LinkGraphTypeDef> types = new();
            foreach (JsonObject t in Objects(o["types"]))
                types.Add(new LinkGraphTypeDef { Name = (string)t["name"], Width = (int)(double)t["width"], Colour = t["colour"] as string, Default = Floats(t["default"]) });
            List<LinkGraphNodeDef> nodes = new();
            foreach (JsonObject n in Objects(o["nodes"]))
            {
                LinkGraphNodeDef d = new()
                {
                    Type = (string)n["type"],
                    Role = n["role"] as string,
                    Category = n["category"] as string,
                    Title = n["title"] as string,
                    Schema = n["schema"] as string,
                    Inputs = Ports(n["inputs"]),
                    Outputs = Ports(n["outputs"]),
                    Options = Options(n["options"]),
                    Holds = n["holds"] is true
                };
                if (n["typed"] is JsonObject typed)
                {
                    d.TypedTypes = Strings(typed["types"]);
                    d.TypedDefault = typed["default"] as string;
                }
                if (n["time"] is bool b) d.Time = b;
                else if (n["time"] is List<object>) d.TimeOutputs = Strings(n["time"]);
                nodes.Add(d);
            }
            LinkGraphCatalogue c = new()
            {
                Version = o["version"] is double v ? (int)v : 0,
                Types = types,
                Eases = Strings(o["eases"]),
                Categories = Strings(o["categories"]),
                Nodes = nodes,
                _byType = new Dictionary<string, LinkGraphNodeDef>()
            };
            foreach (LinkGraphNodeDef d in nodes) c._byType[d.Type] = d;
            return c;
        }

        private static IEnumerable<JsonObject> Objects(object v)
        {
            if (v is List<object> a)
                foreach (object x in a)
                    if (x is JsonObject o)
                        yield return o;
        }

        private static string[] Strings(object v) => v is List<object> a ? a.ConvertAll(x => x as string ?? "").ToArray() : Array.Empty<string>();

        private static float[] Floats(object v) => v is List<object> a ? a.ConvertAll(x => x is double d ? (float)d : 0f).ToArray() : new[] { 0f };

        private static LinkGraphPortDef[] Ports(object v)
        {
            List<LinkGraphPortDef> list = new();
            foreach (JsonObject p in Objects(v))
                list.Add(new LinkGraphPortDef { Name = (string)p["name"], Type = (string)p["type"], Default = p["default"], Range = p["range"], Types = p["types"] is List<object> ? Strings(p["types"]) : null });
            return list.ToArray();
        }

        private static LinkGraphOptionDef[] Options(object v)
        {
            List<LinkGraphOptionDef> list = new();
            foreach (JsonObject p in Objects(v))
                list.Add(new LinkGraphOptionDef { Name = (string)p["name"], Kind = p["kind"] as string, Default = p["default"], Values = p["values"] is List<object> ? Strings(p["values"]) : null, Declared = p["declared"] is true, When = p["when"] as JsonObject });
            return list.ToArray();
        }
    }
}
