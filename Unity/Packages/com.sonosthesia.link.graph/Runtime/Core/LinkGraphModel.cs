using System.Collections.Generic;
using Sonosthesia.Json;

namespace Sonosthesia.Link.Graph
{
    /// <summary>A node of a graph (Graphs.md §2): what is not known to this reader is kept in <see cref="Extra"/>.</summary>
    public sealed class LinkGraphNode
    {
        public string Id = "";
        public string Type = "";
        public float[] At;
        public JsonObject Options = new();
        public JsonObject Inputs = new();
        public JsonObject Extra = new();

        public LinkGraphNode() { }

        public LinkGraphNode(string id, string type, float x = 0, float y = 0)
        {
            Id = id;
            Type = type;
            At = new[] { x, y };
        }

        public LinkGraphNode Clone() => new()
        {
            Id = Id,
            Type = Type,
            At = At == null ? null : (float[])At.Clone(),
            Options = Options.Clone(),
            Inputs = Inputs.Clone(),
            Extra = Extra.Clone()
        };
    }

    /// <summary>A wire from an output to an input, each written <c>node.port</c>.</summary>
    public sealed class LinkGraphWire
    {
        public string From = "";
        public string To = "";
        public JsonObject Extra = new();

        public LinkGraphWire() { }

        public LinkGraphWire(string from, string to)
        {
            From = from;
            To = to;
        }

        public LinkGraphWire Clone() => new() { From = From, To = To, Extra = Extra.Clone() };
    }

    /// <summary>
    /// A mapping graph as JSON gives it (Graphs.md §2): nodes and wires, and what this reader
    /// does not know, kept to be written back. As a file (<c>.linkgraph.json</c>) it also carries
    /// a format, a version, a name and the two schemas: <see cref="LinkGraphFile"/>.
    /// </summary>
    public sealed class LinkGraph
    {
        public List<LinkGraphNode> Nodes = new();
        public List<LinkGraphWire> Wires = new();
        public JsonObject Extra = new();

        public LinkGraphNode Node(string id) => Nodes.Find(n => n.Id == id);

        public LinkGraph Clone()
        {
            LinkGraph g = new() { Extra = Extra.Clone() };
            foreach (LinkGraphNode n in Nodes) g.Nodes.Add(n.Clone());
            foreach (LinkGraphWire w in Wires) g.Wires.Add(w.Clone());
            return g;
        }

        /// <summary>A new graph for a route (Graphs.md §4): a Source, a Stream and a Destination, and a wire from each source field to the destination field of the same name and type.</summary>
        public static LinkGraph NewFor(LinkGraphSchema from, LinkGraphSchema to)
        {
            LinkGraph g = new();
            g.Nodes.Add(new LinkGraphNode("source", "source"));
            g.Nodes.Add(new LinkGraphNode("stream", "stream", 0, 40 + 24 * from.Fields.Count));
            g.Nodes.Add(new LinkGraphNode("destination", "destination", 480));
            foreach (LinkGraphField f in from.Fields)
            {
                LinkGraphField t = to.Field(f.Name);
                if (t != null && t.Type == f.Type) g.Wires.Add(new LinkGraphWire($"source.{f.Name}", $"destination.{f.Name}"));
            }
            return g;
        }

        // ------------------------------------------------------------------ JSON

        /// <summary>A graph from its JSON object; null when it is not one.</summary>
        public static LinkGraph FromJson(object json)
        {
            if (json is not JsonObject o) return null;
            LinkGraph g = new();
            foreach (string k in o.Keys)
            {
                object v = o[k];
                switch (k)
                {
                    case "nodes":
                        if (v is not List<object> nodes) return null;
                        foreach (object n in nodes)
                        {
                            LinkGraphNode node = NodeFromJson(n);
                            if (node == null) return null;
                            g.Nodes.Add(node);
                        }
                        break;
                    case "wires":
                        if (v is not List<object> wires) return null;
                        foreach (object w in wires)
                        {
                            if (w is not JsonObject wo || wo["from"] is not string f || wo["to"] is not string t) return null;
                            LinkGraphWire wire = new(f, t);
                            foreach (string wk in wo.Keys)
                                if (wk != "from" && wk != "to")
                                    wire.Extra[wk] = JsonText.Clone(wo[wk]);
                            g.Wires.Add(wire);
                        }
                        break;
                    default:
                        g.Extra[k] = JsonText.Clone(v);
                        break;
                }
            }
            return g;
        }

        private static LinkGraphNode NodeFromJson(object json)
        {
            if (json is not JsonObject o || o["id"] is not string id || o["type"] is not string type) return null;
            LinkGraphNode n = new() { Id = id, Type = type };
            foreach (string k in o.Keys)
            {
                object v = o[k];
                switch (k)
                {
                    case "id":
                    case "type":
                        break;
                    case "at":
                        if (v is List<object> a && a.Count == 2 && a[0] is double x && a[1] is double y) n.At = new[] { (float)x, (float)y };
                        else if (v != null) return null;
                        break;
                    case "options":
                        if (v is JsonObject opts) n.Options = opts.Clone();
                        else if (v != null) return null;
                        break;
                    case "inputs":
                        if (v is JsonObject ins) n.Inputs = ins.Clone();
                        else if (v != null) return null;
                        break;
                    default:
                        n.Extra[k] = JsonText.Clone(v);
                        break;
                }
            }
            return n;
        }

        public static LinkGraph Parse(string text) => FromJson(JsonText.Parse(text));

        public JsonObject ToJson()
        {
            JsonObject o = new();
            List<object> nodes = new();
            foreach (LinkGraphNode n in Nodes)
            {
                JsonObject no = new() { ["id"] = n.Id, ["type"] = n.Type };
                if (n.At != null) no["at"] = new List<object> { JsonText.Decimal(n.At[0]), JsonText.Decimal(n.At[1]) };
                if (n.Options.Count > 0) no["options"] = n.Options.Clone();
                if (n.Inputs.Count > 0) no["inputs"] = n.Inputs.Clone();
                foreach (string k in n.Extra.Keys) no[k] = JsonText.Clone(n.Extra[k]);
                nodes.Add(no);
            }
            List<object> wires = new();
            foreach (LinkGraphWire w in Wires)
            {
                JsonObject wo = new() { ["from"] = w.From, ["to"] = w.To };
                foreach (string k in w.Extra.Keys) wo[k] = JsonText.Clone(w.Extra[k]);
                wires.Add(wo);
            }
            o["nodes"] = nodes;
            o["wires"] = wires;
            foreach (string k in Extra.Keys) o[k] = JsonText.Clone(Extra[k]);
            return o;
        }

        /// <summary>
        /// The graph as a text that is equal for two graphs of the same nodes, options, values and
        /// wires: without the places of the nodes, in one order, its numbers as the engines hold them.
        /// </summary>
        public string Canonical()
        {
            LinkGraph g = Clone();
            foreach (LinkGraphNode n in g.Nodes) n.At = null;
            g.Nodes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            g.Wires.Sort((a, b) => string.CompareOrdinal(a.From, b.From) is var c && c != 0 ? c : string.CompareOrdinal(a.To, b.To));
            return JsonText.Write(Ordered(g.ToJson()));

            static object Ordered(object v)
            {
                switch (v)
                {
                    case double d:
                        return JsonText.Decimal((float)d);
                    case List<object> list:
                        return list.ConvertAll(Ordered);
                    case JsonObject o:
                        List<string> keys = new(o.Keys);
                        keys.Sort(string.CompareOrdinal);
                        JsonObject sorted = new();
                        foreach (string k in keys) sorted[k] = Ordered(o[k]);
                        return sorted;
                    default:
                        return v;
                }
            }
        }

        public string ToText(bool indent = true) => JsonText.Write(ToJson(), indent ? JsonStyle.Indented : JsonStyle.Compact);
    }

    /// <summary>A graph standing alone, as a <c>.linkgraph.json</c> file (Graphs.md §2).</summary>
    public sealed class LinkGraphFile
    {
        public const string Format = "sonosthesia-link-graph";

        public int Version = 1;
        public string Name = "";
        public LinkGraphSchema From;
        public LinkGraphSchema To;
        public LinkGraph Graph = new();

        public static bool TryParse(string text, out LinkGraphFile file, out string problem) => TryParse(text, null, out file, out problem);

        /// <summary>Reads a graph file; <paramref name="known"/> gives the schemas it may name (Channels.md §6.1).</summary>
        public static bool TryParse(string text, System.Func<string, LinkGraphSchema> known, out LinkGraphFile file, out string problem)
        {
            file = null;
            if (!JsonText.TryParse(text, out object json, out problem)) return false;
            if (json is not JsonObject o || o["format"] as string != Format)
            {
                problem = "not a graph: no format 'sonosthesia-link-graph'";
                return false;
            }
            JsonObject rest = new();
            foreach (string k in o.Keys)
                // `revision` is what a hub says of the graph it gives (Channels.md §4.1), and no part of it.
                if (k != "format" && k != "version" && k != "name" && k != "from" && k != "to" && k != "revision")
                    rest[k] = o[k];
            LinkGraph g = LinkGraph.FromJson(rest);
            LinkGraphSchema from = LinkGraphSchema.FromJson(o["from"], known);
            LinkGraphSchema to = LinkGraphSchema.FromJson(o["to"], known);
            if (g == null || from == null || to == null)
            {
                problem = "a graph file whose graph or schemas cannot be read";
                return false;
            }
            file = new LinkGraphFile { Version = o["version"] is double v ? (int)v : 1, Name = o["name"] as string ?? "", From = from, To = to, Graph = g };
            return true;
        }

        public string ToText()
        {
            JsonObject o = new() { ["format"] = Format, ["version"] = (double)Version, ["name"] = Name, ["from"] = From.ToJson(), ["to"] = To.ToJson() };
            JsonObject g = Graph.ToJson();
            foreach (string k in g.Keys) o[k] = g[k];
            return JsonText.Write(o, JsonStyle.Indented);
        }
    }
}
