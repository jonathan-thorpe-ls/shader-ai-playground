using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// A mapping graph of Graph Toolkit to a graph file and back (plan §5.10): what the importer,
    /// the export, the import, the errors on nodes and the live values all read. A file imported
    /// and exported again is the same graph: the options and inputs left at their defaults are not
    /// written, and what the editor cannot show (an unknown node, an option or member it does not
    /// know, a wire it cannot draw) is kept in the node and written back.
    /// </summary>
    public static class LinkGraphConvert
    {
        /// <summary>
        /// Graph Toolkit's places are the file's (Graphs.md §2: the hub's window's units) with the
        /// heights doubled: its nodes show their options inline and stand about twice as tall as
        /// the window's. An export halves them again, so a file keeps the window's units.
        /// </summary>
        public const float ScaleX = 1f, ScaleY = 2f;

        private const string KeptNode = "node", KeptOptions = "options", KeptInputs = "inputs", KeptWires = "wires", KeptGraph = "graph";

        // ------------------------------------------------------------------ ids

        /// <summary>
        /// The id of every node in the file: its own when it has one that is unique and has no
        /// '.', else its type (<c>source</c>, <c>stream</c>, <c>destination</c>), numbered when taken.
        /// The same graph gives the same ids.
        /// </summary>
        public static Dictionary<INode, string> Ids(GtGraph graph)
        {
            Dictionary<INode, string> ids = new();
            HashSet<string> used = new(StringComparer.Ordinal);
            List<INode> nodes = new(graph.GetNodes());
            foreach (INode n in nodes)
            {
                string own = n switch
                {
                    LinkCatalogueNode c => c.Id,
                    LinkUnknownNode u => UnknownOf(u).node?.Id,
                    _ => null
                };
                if (!string.IsNullOrEmpty(own) && !own.Contains('.') && used.Add(own)) ids[n] = own;
            }
            foreach (INode n in nodes)
            {
                if (ids.ContainsKey(n)) continue;
                string stem = n switch
                {
                    LinkCatalogueNode c => c.NodeType,
                    LinkUnknownNode => "unknown",
                    _ => null
                };
                if (stem == null) continue;
                string id = stem;
                for (int k = 2; !used.Add(id); k++) id = stem + k;
                ids[n] = id;
            }
            return ids;
        }

        // ------------------------------------------------------------------ to a file

        /// <summary>The graph as a file; <paramref name="byId"/> gives each id's node, and <paramref name="problems"/> what could not be read (a Source's fields).</summary>
        public static LinkGraphFile ToFile(GtGraph graph, out Dictionary<string, INode> byId, List<(INode, string)> problems = null)
        {
            Dictionary<INode, string> ids = Ids(graph);
            byId = new Dictionary<string, INode>(StringComparer.Ordinal);
            foreach (KeyValuePair<INode, string> kv in ids) byId[kv.Value] = kv.Key;

            LinkGraphFile file = new() { Name = graph.Name ?? "", From = Empty(), To = Empty() };
            LinkGraph g = file.Graph;
            List<LinkGraphWire> kept = new();
            bool haveFrom = false, haveTo = false;

            foreach (INode n in graph.GetNodes())
            {
                if (!ids.TryGetValue(n, out string id)) continue;
                if (n is LinkUnknownNode u)
                {
                    (LinkGraphNode node, List<LinkGraphWire> wires) = UnknownOf(u);
                    node ??= new LinkGraphNode(id, "unknown");
                    node.Id = id;
                    node.At = At(n.Position);
                    g.Nodes.Add(node);
                    kept.AddRange(wires);
                    continue;
                }
                if (n is not LinkCatalogueNode c) continue;
                LinkGraphNode m = new(id, c.NodeType) { At = At(n.Position) };
                LinkJsonObject k = KeptOf(c);
                if (c is LinkSchemaNode s)
                {
                    if (s.TryGetSchema(out LinkGraphSchema schema, out string error))
                    {
                        if (s.IsSource && !haveFrom) { file.From = schema; haveFrom = true; }
                        if (!s.IsSource && !haveTo) { file.To = schema; haveTo = true; }
                    }
                    else problems?.Add((n, $"invalid: {id}: {error}"));
                    if (!s.IsSource && !string.IsNullOrWhiteSpace(s.ValuesText))
                    {
                        if (LinkJson.TryParse(s.ValuesText, out object values, out _) && values is LinkJsonObject vo) m.Inputs = vo;
                        else problems?.Add((n, $"invalid: {id}: its values are not a JSON object"));
                    }
                }
                else
                {
                    WriteOptions(c, m);
                    WriteInputs(c, m);
                }
                Merge(m.Options, k[KeptOptions] as LinkJsonObject);
                Merge(m.Inputs, k[KeptInputs] as LinkJsonObject);
                if (k[KeptNode] is LinkJsonObject extra) m.Extra = extra.Clone();
                if (k[KeptGraph] is LinkJsonObject ge) Merge(g.Extra, ge);
                if (k[KeptWires] is List<object> kw)
                    foreach (object w in kw)
                        if (w is LinkJsonObject wo && wo["from"] is string from && wo["to"] is string to)
                            kept.Add(new LinkGraphWire(from, to));
                g.Nodes.Add(m);
            }

            List<IPort> connected = new();
            foreach (INode n in graph.GetNodes())
            {
                if (!ids.TryGetValue(n, out string id)) continue;
                foreach (IPort input in n.GetInputPorts())
                {
                    if (!input.IsConnected) continue;
                    connected.Clear();
                    input.GetConnectedPorts(connected);
                    foreach (IPort output in connected)
                    {
                        INode from = output.GetNode();
                        if (from == null || !ids.TryGetValue(from, out string fromId)) continue;
                        g.Wires.Add(new LinkGraphWire($"{fromId}.{output.Name}", $"{id}.{input.Name}"));
                    }
                }
            }
            g.Wires.AddRange(kept);
            return file;
        }

        private static LinkGraphSchema Empty() => new("", Array.Empty<(string, LinkGraphType, LinkGraphMode)>());

        private static float[] At(Vector2 p) => new[] { Mathf.Round(p.x / ScaleX), Mathf.Round(p.y / ScaleY) };

        private static Vector2 PlaceOf(float x, float y) => new(x * ScaleX, y * ScaleY);

        private static void Merge(LinkJsonObject into, LinkJsonObject from)
        {
            if (from == null) return;
            foreach (string key in from.Keys)
                if (!into.Has(key)) into[key] = LinkJson.Clone(from[key]);
        }

        private static LinkJsonObject KeptOf(LinkCatalogueNode c) =>
            !string.IsNullOrWhiteSpace(c.Kept) && LinkJson.TryParse(c.Kept, out object v, out _) && v is LinkJsonObject o ? o : new LinkJsonObject();

        private static (LinkGraphNode node, List<LinkGraphWire> wires) UnknownOf(LinkUnknownNode u)
        {
            List<LinkGraphWire> wires = new();
            if (!LinkJson.TryParse(u.Json, out object v, out _) || v is not LinkJsonObject o) return (null, wires);
            LinkJsonObject g = new() { ["nodes"] = new List<object> { o[KeptNode] ?? new LinkJsonObject() }, ["wires"] = o[KeptWires] ?? new List<object>() };
            LinkGraph parsed = LinkGraph.FromJson(g);
            if (parsed == null || parsed.Nodes.Count == 0) return (null, wires);
            return (parsed.Nodes[0], parsed.Wires);
        }

        private static void WriteOptions(LinkCatalogueNode c, LinkGraphNode m)
        {
            LinkGraphNodeDef d = c.Def;
            if (d == null) return;
            string typed = c.Typed;
            if (d.IsTyped && typed != d.TypedDefault) m.Options[LinkCatalogueNode.TypeOption] = typed;
            foreach (LinkGraphOptionDef o in d.Options)
            {
                if (!TryReadOption(c, o, typed, out object value)) continue;
                object dflt = o.Kind == "values" ? LinkGraphValues.Json(LinkGraphValues.DefaultOf(LinkGraphCatalogue.Default, typed ?? "float", null)) : o.Default;
                if (dflt != null && LinkJson.Same(value, dflt)) continue;
                m.Options[o.Name] = value;
            }
        }

        /// <summary>An option's value as the file writes it.</summary>
        public static bool TryReadOption(LinkCatalogueNode c, LinkGraphOptionDef o, string typed, out object value)
        {
            value = null;
            INodeOption option = c.GetNodeOptionByName(o.Name);
            if (option == null || !LinkGraphValues.TryGet(option, out object raw)) return false;
            switch (o.Kind)
            {
                case "number":
                    value = raw is float f ? LinkJson.Decimal(f) : null;
                    break;
                case "bool":
                    value = raw is bool b ? b : null;
                    break;
                case "choice":
                case "ease":
                    value = raw?.ToString();
                    break;
                case "range":
                    if (o.Declared && c.GetNodeOptionByName(o.Name + LinkCatalogueNode.DeclaredSuffix) is INodeOption dec
                        && dec.TryGetValue(out bool declared) && declared)
                        value = "declared";
                    else if (raw is Vector2 r)
                        value = new List<object> { LinkJson.Decimal(r.x), LinkJson.Decimal(r.y) };
                    break;
                case "numbers":
                    value = LinkGraphOptionText.TryReadNumbers(raw as string, out List<object> numbers) ? numbers : raw as string;
                    break;
                case "values":
                    if (raw is Vector4 v)
                    {
                        int width = Math.Max(1, LinkGraphCatalogue.Default.Width(typed ?? "float"));
                        float[] comps = new float[width];
                        for (int i = 0; i < width; i++) comps[i] = v[i];
                        value = LinkGraphValues.Json(comps);
                    }
                    break;
                default:
                    if (raw is string text && text.Trim().Length > 0)
                        value = LinkJson.TryParse(text, out object parsed, out _) ? parsed : text;
                    break;
            }
            return value != null;
        }

        private static void WriteInputs(LinkCatalogueNode c, LinkGraphNode m)
        {
            LinkGraphNodeDef d = c.Def;
            if (d == null) return;
            string typed = c.Typed;
            foreach (LinkGraphPortDef p in d.Inputs)
            {
                if (!p.ExistsFor(typed)) continue;
                IPort port = c.GetInputPortByName(p.Name);
                if (port == null || port.IsConnected || !LinkGraphValues.TryGet(port, out object raw)) continue;
                float[] v = LinkGraphValues.Unbox(raw);
                if (v == null) continue;
                float[] dflt = LinkGraphValues.DefaultOf(LinkGraphCatalogue.Default, p.ResolvedType(typed), p.Default);
                if (LinkGraphValues.SameFloats(v, dflt)) continue;
                m.Inputs[p.Name] = LinkGraphValues.Json(v);
            }
        }

        // ------------------------------------------------------------------ from a file

        /// <summary>Makes a <c>.linkgraph</c> asset at <paramref name="path"/> holding the file's graph, and saves it.</summary>
        public static LinkMappingGraph Build(LinkGraphFile file, string path)
        {
            LinkMappingGraph graph = GraphDatabase.CreateGraph<LinkMappingGraph>(path);
            Fill(graph, file);
            GraphDatabase.SaveGraph(graph);
            return graph;
        }

        /// <summary>Adds the file's nodes and wires to a graph.</summary>
        public static void Fill(GtGraph graph, LinkGraphFile file)
        {
            LinkGraph g = file.Graph;
            Dictionary<string, Vector2> places = Places(g);
            Dictionary<string, INode> made = new(StringComparer.Ordinal);
            Dictionary<INode, LinkJsonObject> kept = new();
            HashSet<string> unknown = new(StringComparer.Ordinal);
            foreach (LinkGraphNode m in g.Nodes)
                if (!LinkGraphNodeClasses.ByType.ContainsKey(m.Type)) unknown.Add(m.Id);

            LinkSchemaNode firstSource = null;
            foreach (LinkGraphNode m in g.Nodes)
            {
                Vector2 at = m.At is { Length: 2 } ? PlaceOf(m.At[0], m.At[1]) : places.TryGetValue(m.Id, out Vector2 place) ? PlaceOf(place.x, place.y) : Vector2.zero;
                if (!LinkGraphNodeClasses.ByType.TryGetValue(m.Type, out Type cls))
                {
                    LinkUnknownNode u = new();
                    graph.AddNode(u);
                    LinkJsonObject nodeJson = NodeJson(m);
                    List<object> wires = new();
                    foreach (LinkGraphWire w in g.Wires)
                        if (NodeOf(w.From) == m.Id || NodeOf(w.To) == m.Id)
                            wires.Add(new LinkJsonObject { ["from"] = w.From, ["to"] = w.To });
                    u.GetNodeOptionByName(LinkUnknownNode.JsonOption).TrySetValue(LinkJson.Write(new LinkJsonObject { [KeptNode] = nodeJson, [KeptWires] = wires }));
                    u.Position = at;
                    made[m.Id] = u;
                    continue;
                }

                LinkCatalogueNode c = (LinkCatalogueNode)Activator.CreateInstance(cls);
                graph.AddNode(c);
                LinkJsonObject k = new();
                kept[c] = k;
                c.GetNodeOptionByName(LinkCatalogueNode.IdOption).TrySetValue(m.Id);
                if (c is LinkSchemaNode s)
                {
                    LinkGraphSchema schema = s.IsSource ? file.From : file.To;
                    if (schema != null)
                    {
                        s.GetNodeOptionByName(LinkSchemaNode.SchemaOption).TrySetValue(schema.Name);
                        s.GetNodeOptionByName(LinkSchemaNode.FieldsOption).TrySetValue(LinkSchemaText.Write(schema));
                    }
                    if (!s.IsSource && m.Inputs.Count > 0)
                        s.GetNodeOptionByName(LinkSchemaNode.ValuesOption).TrySetValue(LinkJson.Write(m.Inputs));
                    if (s.IsSource) firstSource ??= s;
                    Copy(m.Options, k, KeptOptions);
                }
                else
                {
                    LinkGraphNodeDef d = c.Def;
                    if (d.IsTyped && m.Options[LinkCatalogueNode.TypeOption] is string type
                        && !LinkGraphValues.TrySet(c.GetNodeOptionByName(LinkCatalogueNode.TypeOption), type))
                        Keep(k, KeptOptions, LinkCatalogueNode.TypeOption, type);
                    foreach (string key in m.Options.Keys)
                    {
                        if (key == LinkCatalogueNode.TypeOption) continue;
                        LinkGraphOptionDef o = d.Option(key);
                        if (o == null || !TryWriteOption(c, o, m.Options[key])) Keep(k, KeptOptions, key, m.Options[key]);
                    }
                }
                c.DefineNode();
                if (c is not LinkSchemaNode)
                {
                    string typed = c.Typed;
                    foreach (string key in m.Inputs.Keys)
                    {
                        LinkGraphPortDef p = c.Def.Input(key);
                        IPort port = p != null && p.ExistsFor(typed) ? c.GetInputPortByName(key) : null;
                        float[] v = Floats(m.Inputs[key]);
                        if (port == null || v == null || !LinkGraphValues.TrySet(port, LinkGraphValues.Box(p.ResolvedType(typed), v)))
                            Keep(k, KeptInputs, key, m.Inputs[key]);
                    }
                }
                if (m.Extra.Count > 0) k[KeptNode] = m.Extra.Clone();
                c.Position = at;
                made[m.Id] = c;
            }

            foreach (LinkGraphWire w in g.Wires)
            {
                string fromId = NodeOf(w.From), toId = NodeOf(w.To);
                if (unknown.Contains(fromId) || unknown.Contains(toId)) continue;
                made.TryGetValue(fromId, out INode from);
                made.TryGetValue(toId, out INode to);
                IPort output = from?.GetOutputPortByName(PortOf(w.From));
                IPort input = to?.GetInputPortByName(PortOf(w.To));
                if (output != null && input != null && TryConnect(graph, output, input)) continue;
                // A wire the editor cannot draw (a port missing, two types, a second wire into an input) is kept as written.
                INode holder = from is LinkCatalogueNode ? from : to is LinkCatalogueNode ? to : firstSource;
                if (holder is LinkCatalogueNode h && kept.TryGetValue(h, out LinkJsonObject hk))
                {
                    if (hk[KeptWires] is not List<object> list) hk[KeptWires] = list = new List<object>();
                    list.Add(new LinkJsonObject { ["from"] = w.From, ["to"] = w.To });
                }
            }
            if (g.Extra.Count > 0 && firstSource != null && kept.TryGetValue(firstSource, out LinkJsonObject sk)) sk[KeptGraph] = g.Extra.Clone();

            foreach (KeyValuePair<INode, LinkJsonObject> kv in kept)
                if (kv.Value.Count > 0)
                    ((Node)kv.Key).GetNodeOptionByName(LinkCatalogueNode.KeptOption).TrySetValue(LinkJson.Write(kv.Value));
        }

        /// <summary>Joins two ports when Graph Toolkit allows it: it throws on ports of two types rather than refuse.</summary>
        private static bool TryConnect(GtGraph graph, IPort output, IPort input)
        {
            if (!graph.IsConnectionAllowed(output, input)) return false;
            try
            {
                return graph.Connect(output, input);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static void Copy(LinkJsonObject from, LinkJsonObject k, string member)
        {
            foreach (string key in from.Keys) Keep(k, member, key, from[key]);
        }

        private static void Keep(LinkJsonObject k, string member, string key, object value)
        {
            if (k[member] is not LinkJsonObject o) k[member] = o = new LinkJsonObject();
            o[key] = LinkJson.Clone(value);
        }

        private static LinkJsonObject NodeJson(LinkGraphNode m)
        {
            LinkGraph one = new();
            one.Nodes.Add(m);
            return ((List<object>)one.ToJson()["nodes"])[0] as LinkJsonObject;
        }

        private static string NodeOf(string end)
        {
            int dot = end?.IndexOf('.') ?? -1;
            return dot < 0 ? end ?? "" : end.Substring(0, dot);
        }

        private static string PortOf(string end)
        {
            int dot = end?.IndexOf('.') ?? -1;
            return dot < 0 ? "" : end.Substring(dot + 1);
        }

        private static float[] Floats(object json)
        {
            switch (json)
            {
                case double d:
                    return new[] { (float)d };
                case List<object> list:
                    float[] v = new float[list.Count];
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] is not double e) return null;
                        v[i] = (float)e;
                    }
                    return v;
                default:
                    return null;
            }
        }

        /// <summary>Sets an option from the file's value; false when the value cannot be held (it is then kept as written).</summary>
        public static bool TryWriteOption(LinkCatalogueNode c, LinkGraphOptionDef o, object value)
        {
            INodeOption option = c.GetNodeOptionByName(o.Name);
            if (option == null) return false;
            switch (o.Kind)
            {
                case "number":
                    return value is double d && LinkGraphValues.TrySet(option, (float)d);
                case "bool":
                    return value is bool b && LinkGraphValues.TrySet(option, b);
                case "choice":
                case "ease":
                    return value is string s && LinkGraphValues.TrySet(option, s);
                case "range":
                    INodeOption declared = o.Declared ? c.GetNodeOptionByName(o.Name + LinkCatalogueNode.DeclaredSuffix) : null;
                    if (value is string text && text == "declared")
                        return declared != null && declared.TrySetValue(true);
                    if (value is List<object> { Count: 2 } r && r[0] is double least && r[1] is double most)
                    {
                        declared?.TrySetValue(false);
                        return option.TrySetValue(new Vector2((float)least, (float)most));
                    }
                    return false;
                case "numbers":
                    if (value is not List<object> list) return false;
                    foreach (object n in list)
                        if (n is not double) return false;
                    return option.TrySetValue(LinkGraphOptionText.Numbers(list));
                case "values":
                    float[] v = Floats(value);
                    if (v == null) return false;
                    Vector4 x = new(0f, 0f, 0f, 1f);
                    for (int i = 0; i < 4; i++) x[i] = v.Length == 1 ? (i < LinkGraphCatalogue.Default.Width(c.Typed ?? "float") ? v[0] : x[i]) : i < v.Length ? v[i] : x[i];
                    return option.TrySetValue(x);
                default:
                    return option.TrySetValue(LinkJson.Write(value));
            }
        }

        /// <summary>Places for nodes the file does not place (Graphs.md §2): a column by depth from the Source.</summary>
        private static Dictionary<string, Vector2> Places(LinkGraph g)
        {
            Dictionary<string, int> depth = new(StringComparer.Ordinal);
            foreach (LinkGraphNode n in g.Nodes) depth[n.Id] = 0;
            for (int pass = 0; pass < g.Nodes.Count; pass++)
            {
                bool changed = false;
                foreach (LinkGraphWire w in g.Wires)
                {
                    string a = NodeOf(w.From), b = NodeOf(w.To);
                    if (a == b || !depth.TryGetValue(a, out int da) || !depth.TryGetValue(b, out int db) || db > da) continue;
                    depth[b] = da + 1;
                    changed = true;
                }
                if (!changed) break;
            }
            Dictionary<int, int> rows = new();
            Dictionary<string, Vector2> places = new(StringComparer.Ordinal);
            foreach (LinkGraphNode n in g.Nodes)
            {
                int d = depth[n.Id];
                rows.TryGetValue(d, out int row);
                rows[d] = row + 1;
                places[n.Id] = new Vector2(d * 280f, row * 160f);
            }
            return places;
        }
    }
}
