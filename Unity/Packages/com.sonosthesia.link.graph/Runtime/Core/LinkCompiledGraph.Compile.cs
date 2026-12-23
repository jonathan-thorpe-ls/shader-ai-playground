using System;
using System.Collections.Generic;
using Sonosthesia.Json;

namespace Sonosthesia.Link.Graph
{
    public sealed partial class LinkCompiledGraph
    {
        private sealed class OptionException : Exception
        {
            public readonly string Code;

            public OptionException(string code, string text) : base(text)
            {
                Code = code;
            }
        }

        private readonly struct InPort
        {
            public readonly string Name, Type;
            public readonly int Width;

            public InPort(string name, string type, int width)
            {
                Name = name;
                Type = type;
                Width = width;
            }
        }

        private readonly struct OutPort
        {
            public readonly string Name, Type;
            public readonly int Width;

            public OutPort(string name, string type, int width)
            {
                Name = name;
                Type = type;
                Width = width;
            }
        }

        private sealed class NodeInfo
        {
            public LinkGraphNode Json;
            public LinkGraphNodeDef Def;
            public string Typed;
            public readonly List<InPort> Inputs = new();
            public readonly List<OutPort> Outputs = new();
            public bool Bad;
            /// <summary>For each input name: the wire (node, output index) feeding it, in the order wired.</summary>
            public readonly Dictionary<string, (int node, int output)> Wired = new();
        }

        private readonly struct Place
        {
            public readonly int Offset;
            public readonly LinkRange? Range;

            public Place(int offset, LinkRange? range)
            {
                Offset = offset;
                Range = range;
            }
        }

        private static bool SplitPort(string s, out string node, out string port)
        {
            int dot = s.IndexOf('.');
            if (dot < 0)
            {
                node = port = null;
                return false;
            }
            node = s.Substring(0, dot);
            port = s.Substring(dot + 1);
            return true;
        }

        private static float? Num(object j) => j is double d ? (float)d : null;

        /// <summary>A value for <paramref name="width"/> components from JSON: one number for all, or one a component.</summary>
        private static float[] ValuesOf(object j, int width)
        {
            if (Num(j) is float x) return Fill(x, width);
            if (j is not List<object> a) return null;
            if (a.Count == 1) return Num(a[0]) is float y ? Fill(y, width) : null;
            if (a.Count != width) return null;
            float[] v = new float[width];
            for (int i = 0; i < width; i++)
            {
                if (Num(a[i]) is not float z) return null;
                v[i] = z;
            }
            return v;
        }

        private static float[] Fill(float x, int width)
        {
            float[] v = new float[width];
            Array.Fill(v, x);
            return v;
        }

        private static float[] TypeDefault(LinkGraphCatalogue c, string type) => c.Type(type)?.Default is float[] d ? (float[])d.Clone() : new[] { 0f };

        private static float OptNum(object j, string name) => Num(j) ?? throw new OptionException(LinkGraphError.Invalid, $"'{name}' is not a number");

        private static bool OptBool(object j, string name) => j is bool b ? b : throw new OptionException(LinkGraphError.Invalid, $"'{name}' is not true or false");

        private static (float, float)? OptPair(object j)
        {
            if (j is not List<object> a || a.Count != 2 || Num(a[0]) is not float x || Num(a[1]) is not float y) return null;
            return (x, y);
        }

        /// <summary>What <c>declared</c> takes when no range is declared (Graphs.md §3.3).</summary>
        public static readonly LinkRange NoneDeclared = new(0f, 1f);

        /// <summary>
        /// The text of the warning <c>no-range</c> (Graphs.md §5), as the hub's engine words it: the
        /// option, the field and its schema when the port is a field's (else <paramref name="schema"/>
        /// says what has no range), what was taken, and the remedies.
        /// </summary>
        private static string AssumedText(string option, string field, string schema) => field != null
            ? $"'{option}' is declared, and the field '{field}' of '{schema}' declares no range: taken as 0 to 1. Type the range, or declare one for the field"
            : $"'{option}' is declared, and {schema} has no range: taken as 0 to 1. Type the range";

        private static (float, float) OptRange(object j, string name, LinkRange? declared)
        {
            // With nothing declared: 0 to 1, with a warning when something is wired (Graphs.md §3.3).
            if (j as string == "declared")
                return declared is LinkRange r ? (r.Least, r.Most) : (NoneDeclared.Least, NoneDeclared.Most);
            return OptPair(j) ?? throw new OptionException(LinkGraphError.Invalid, $"'{name}' is not two numbers");
        }

        private static string OptChoice(object j, string name, params string[] values) =>
            j is string s && Array.IndexOf(values, s) >= 0 ? s : throw new OptionException(LinkGraphError.Invalid, $"'{name}' is not one of {string.Join(", ", values)}");

        private static LinkEase OptEase(object j, string name) =>
            j is string s && LinkGraphMath.TryEase(s, out LinkEase e) ? e : throw new OptionException(LinkGraphError.Invalid, $"'{name}' is no ease");

        /// <summary>Keys from JSON: one to sixteen, in rising time; null when they cannot be read.</summary>
        public static LinkKey[] ReadKeys(object j)
        {
            if (j is not List<object> a || a.Count == 0 || a.Count > 16) return null;
            LinkKey[] keys = new LinkKey[a.Count];
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] is not JsonObject k) return null;
                LinkKeyJoin to;
                switch (k.Has("to") ? k["to"] as string : "smooth")
                {
                    case "linear": to = LinkKeyJoin.Linear; break;
                    case "step": to = LinkKeyJoin.Step; break;
                    case "smooth": to = LinkKeyJoin.Smooth; break;
                    default: return null;
                }
                if (Num(k["t"]) is not float t || Num(k["v"]) is not float v) return null;
                float slopeIn = 0f, slopeOut = 0f;
                if (k.Has("in"))
                {
                    if (Num(k["in"]) is not float si) return null;
                    slopeIn = si;
                }
                if (k.Has("out"))
                {
                    if (Num(k["out"]) is not float so) return null;
                    slopeOut = so;
                }
                if (i > 0 && t < keys[i - 1].T) return null;
                keys[i] = new LinkKey { T = t, V = v, SlopeIn = slopeIn, SlopeOut = slopeOut, To = to };
            }
            return keys;
        }

        private static LinkKey[] OptKeys(object j, string name) => ReadKeys(j) ?? throw new OptionException(LinkGraphError.Invalid, $"'{name}' is not one to sixteen keys in rising time");

        private static float[] OptStops(object j)
        {
            OptionException Bad() => new(LinkGraphError.Invalid, "'stops' is not two to eight stops, each [t, r, g, b, a], t rising");
            if (j is not List<object> a || a.Count < 2 || a.Count > 8) throw Bad();
            float[] stops = new float[a.Count * 5];
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] is not List<object> v || v.Count != 5) throw Bad();
                for (int k = 0; k < 5; k++) stops[i * 5 + k] = Num(v[k]) ?? throw Bad();
                if (i > 0 && stops[i * 5] < stops[(i - 1) * 5]) throw Bad();
            }
            return stops;
        }

        private static object Option(NodeInfo n, string name)
        {
            if (n.Json.Options.TryGet(name, out object v)) return v;
            return n.Def?.Option(name)?.Default;
        }

        /// <summary>Checks a graph against the schemas of the two channels it works between (Graphs.md §5), with the catalogue of the specification.</summary>
        public static LinkCompiledGraph Compile(LinkGraph g, LinkGraphSchema from, LinkGraphSchema to) => Compile(g, from, to, LinkGraphCatalogue.Default);

        public static LinkCompiledGraph Compile(LinkGraph g, LinkGraphSchema from, LinkGraphSchema to, LinkGraphCatalogue c)
        {
            LinkCompiledGraph out_ = new() { From = from, To = to, SourceWidth = from.Width, _streamAt = from.Width };
            List<LinkGraphError> errors = out_.Errors;
            void Err(string node, string port, string code, string text) => errors.Add(new LinkGraphError(node, port, code, text));

            // Nodes, their definitions and their ports.
            List<NodeInfo> nodes = new();
            Dictionary<string, int> byId = new();
            List<int> sources = new(), dests = new();
            foreach (LinkGraphNode n in g.Nodes)
            {
                LinkGraphNodeDef d = c.Node(n.Type);
                NodeInfo info = new() { Json = n, Def = d };
                int idx = nodes.Count;
                if (string.IsNullOrEmpty(n.Id) || n.Id.Contains('.') || byId.ContainsKey(n.Id))
                {
                    info.Bad = true;
                    nodes.Add(info);
                    Err(n.Id, null, LinkGraphError.Invalid, "a node's id must be unique and hold no '.'");
                    continue;
                }
                byId[n.Id] = idx;
                if (d == null)
                {
                    info.Bad = true;
                    nodes.Add(info);
                    Err(n.Id, null, LinkGraphError.UnknownNode, $"no node type '{n.Type}'");
                    continue;
                }
                if (d.IsTyped)
                {
                    string chosen = n.Options.TryGet("type", out object t) ? t as string ?? "" : d.TypedDefault;
                    if (Array.IndexOf(d.TypedTypes, chosen) < 0)
                    {
                        info.Bad = true;
                        Err(n.Id, null, LinkGraphError.Invalid, $"'type' is not one of {string.Join(", ", d.TypedTypes)}");
                    }
                    info.Typed = chosen;
                }
                switch (d.Schema)
                {
                    case "from":
                        sources.Add(idx);
                        foreach (LinkGraphField f in from.Fields) info.Outputs.Add(new OutPort(f.Name, LinkGraphTypes.Name(f.Type), f.Width));
                        break;
                    case "to":
                        dests.Add(idx);
                        foreach (LinkGraphField f in to.Fields) info.Inputs.Add(new InPort(f.Name, LinkGraphTypes.Name(f.Type), f.Width));
                        break;
                    default:
                        foreach (LinkGraphPortDef p in d.Inputs)
                            if (p.ExistsFor(info.Typed))
                            {
                                string t = p.ResolvedType(info.Typed);
                                info.Inputs.Add(new InPort(p.Name, t, c.Width(t)));
                            }
                        foreach (LinkGraphPortDef p in d.Outputs)
                            if (p.ExistsFor(info.Typed))
                            {
                                string t = p.ResolvedType(info.Typed);
                                info.Outputs.Add(new OutPort(p.Name, t, c.Width(t)));
                            }
                        break;
                }
                nodes.Add(info);
            }
            for (int s = 1; s < sources.Count; s++)
            {
                nodes[sources[s]].Bad = true;
                Err(nodes[sources[s]].Json.Id, null, LinkGraphError.Invalid, "a graph has one Source");
            }
            for (int s = 1; s < dests.Count; s++)
            {
                nodes[dests[s]].Bad = true;
                Err(nodes[dests[s]].Json.Id, null, LinkGraphError.Invalid, "a graph has one Destination");
            }
            if (sources.Count == 0) Err(null, null, LinkGraphError.Invalid, "the graph has no Source");
            if (dests.Count == 0) Err(null, null, LinkGraphError.Invalid, "the graph has no Destination");
            int destNode = dests.Count > 0 && !nodes[dests[0]].Bad ? dests[0] : -1;

            // Wires.
            foreach (LinkGraphWire wj in g.Wires)
            {
                if (!SplitPort(wj.From, out string fnode, out string fport) || !SplitPort(wj.To, out string tnode, out string tport))
                {
                    Err(null, null, LinkGraphError.Invalid, $"a wire from '{wj.From}' to '{wj.To}' does not name two ports");
                    continue;
                }
                if (!byId.TryGetValue(fnode, out int fi) || !byId.TryGetValue(tnode, out int ti))
                {
                    Err(null, null, LinkGraphError.Invalid, $"a wire from '{wj.From}' to '{wj.To}' names no node");
                    continue;
                }
                if (nodes[fi].Def == null || nodes[ti].Def == null) continue;
                int oi = nodes[fi].Outputs.FindIndex(p => p.Name == fport);
                if (oi < 0)
                {
                    Err(fnode, fport, LinkGraphError.MissingPort, $"'{fnode}' has no output '{fport}'");
                    continue;
                }
                int ii = nodes[ti].Inputs.FindIndex(p => p.Name == tport);
                if (ii < 0)
                {
                    Err(tnode, tport, LinkGraphError.MissingPort, $"'{tnode}' has no input '{tport}'");
                    continue;
                }
                string ot = nodes[fi].Outputs[oi].Type, it = nodes[ti].Inputs[ii].Type;
                if (ot != it)
                {
                    Err(tnode, tport, LinkGraphError.TypeMismatch, $"a wire from {ot} '{wj.From}' to {it}");
                    continue;
                }
                if (nodes[ti].Wired.ContainsKey(tport))
                {
                    Err(tnode, tport, LinkGraphError.Invalid, $"a second wire into '{wj.To}'");
                    continue;
                }
                nodes[ti].Wired[tport] = (fi, oi);
            }

            int count = nodes.Count;
            List<int> Feeders(int i, bool[] skip)
            {
                List<int> f = new();
                foreach ((int node, int _) in nodes[i].Wired.Values)
                    if ((skip == null || !skip[node]) && !f.Contains(node))
                        f.Add(node);
                f.Sort();
                return f;
            }

            // Loops: the nodes of each are in error.
            byte[] mark = new byte[count]; // 0 new, 1 on the path, 2 done
            bool[] inCycle = new bool[count];
            List<int> stack = new();
            void Visit(int i)
            {
                mark[i] = 1;
                stack.Add(i);
                foreach (int f in Feeders(i, null))
                {
                    if (mark[f] == 1)
                    {
                        int p = stack.IndexOf(f);
                        if (p >= 0)
                            for (int q = p; q < stack.Count; q++)
                                inCycle[stack[q]] = true;
                    }
                    else if (mark[f] == 0) Visit(f);
                }
                stack.RemoveAt(stack.Count - 1);
                mark[i] = 2;
            }
            for (int i = 0; i < count; i++)
                if (mark[i] == 0)
                {
                    stack.Clear();
                    Visit(i);
                }
            for (int i = 0; i < count; i++)
                if (inCycle[i])
                {
                    nodes[i].Bad = true;
                    Err(nodes[i].Json.Id, null, LinkGraphError.Cycle, "the node is on a loop of wires");
                }

            // The nodes from which the Destination is reached.
            bool[] reaches = new bool[count];
            if (destNode >= 0)
            {
                Stack<int> work = new();
                work.Push(destNode);
                reaches[destNode] = true;
                while (work.Count > 0)
                {
                    int i = work.Pop();
                    foreach ((int f, int _) in nodes[i].Wired.Values)
                        if (!reaches[f])
                        {
                            reaches[f] = true;
                            work.Push(f);
                        }
                }
            }

            // An order where each node follows those that feed it (Kahn), cycles left out.
            int[] indegree = new int[count];
            List<int>[] users = new List<int>[count];
            for (int i = 0; i < count; i++) users[i] = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (inCycle[i]) continue;
                List<int> feeders = Feeders(i, inCycle);
                indegree[i] = feeders.Count;
                foreach (int f in feeders) users[f].Add(i);
            }
            List<int> ready = new();
            for (int i = 0; i < count; i++)
                if (!inCycle[i] && indegree[i] == 0)
                    ready.Add(i);
            ready.Reverse();
            List<int> order = new();
            while (ready.Count > 0)
            {
                int i = ready[ready.Count - 1];
                ready.RemoveAt(ready.Count - 1);
                order.Add(i);
                List<int> next = new();
                foreach (int u in users[i])
                    if (--indegree[u] == 0)
                        next.Add(u);
                next.Sort();
                next.Reverse();
                ready.AddRange(next);
            }

            // The values row: the source's fields, the Stream's three, then constants and outputs.
            int width = from.Width + 3;
            List<(int offset, float[] values)> consts = new();
            Dictionary<(int node, int output), Place> at = new();
            int Alloc(int w)
            {
                int o = width;
                width += w;
                return o;
            }
            int stateWidth = 0;

            foreach (int i in order)
            {
                NodeInfo ni = nodes[i];
                LinkGraphNodeDef def = ni.Def;
                if (def == null) continue;
                // A node fed by a node in error is in error too, without an error of its own.
                bool fedBad = false;
                foreach ((int f, int _) in ni.Wired.Values) fedBad |= nodes[f].Bad;
                if (ni.Bad || fedBad || !reaches[i])
                {
                    if (fedBad) ni.Bad = true;
                    continue;
                }
                string id = ni.Json.Id;
                string ty = def.Type;
                if (ty == "destination") continue;
                if (ty == "source")
                {
                    for (int oi = 0; oi < from.Fields.Count; oi++) at[(i, oi)] = new Place(from.Fields[oi].Offset, from.Fields[oi].Range);
                    continue;
                }
                if (ty == "stream")
                {
                    for (int oi = 0; oi < 3; oi++) at[(i, oi)] = new Place(out_._streamAt + oi, oi == 0 ? new LinkRange(0, 1) : null);
                    continue;
                }
                // Inputs: the offset of what is wired, or a constant.
                Dictionary<string, Place> ins = new();
                OptionException problem = null;
                foreach (InPort p in ni.Inputs)
                {
                    if (ni.Wired.TryGetValue(p.Name, out (int node, int output) src))
                    {
                        ins[p.Name] = at[src];
                        continue;
                    }
                    float[] v;
                    if (ni.Json.Inputs.TryGet(p.Name, out object given))
                    {
                        v = ValuesOf(given, p.Width);
                        if (v == null)
                        {
                            problem = new OptionException(LinkGraphError.Invalid, $"the value of '{p.Name}' is not {p.Width} number(s)");
                            v = new float[p.Width];
                        }
                    }
                    else
                    {
                        object d = def.Input(p.Name)?.Default;
                        v = (d != null ? ValuesOf(d, p.Width) : null) ?? TypeDefault(c, p.Type);
                    }
                    int o = Alloc(p.Width);
                    consts.Add((o, v));
                    ins[p.Name] = new Place(o, null);
                }
                int Inp(string n) => ins.TryGetValue(n, out Place pl) ? pl.Offset : 0;
                LinkRange? RangeIn(string n) => ins.TryGetValue(n, out Place pl) ? pl.Range : null;
                int w = ni.Typed != null ? c.Width(ni.Typed) : 1;
                object Opt(string name) => Option(ni, name);
                // The first Destination port the node's output is wired to: for `out: declared`.
                string DestPort()
                {
                    if (destNode < 0) return null;
                    foreach (LinkGraphWire wj in g.Wires)
                    {
                        if (!SplitPort(wj.From, out string fnode, out _) || !SplitPort(wj.To, out string tnode, out string tport)) continue;
                        if (fnode == id && byId.TryGetValue(tnode, out int ti) && ti == destNode) return tport;
                    }
                    return null;
                }
                LinkRange? DestRange() => DestPort() is string port ? to.Field(port)?.Range : null;
                // What a `declared` option of the node had to assume (Graphs.md §3.3, §5).
                List<string> assumed = null;
                if (ty == "remap" || ty == "curve")
                {
                    if (Opt("in") as string == "declared" && ni.Wired.TryGetValue("value", out (int node, int output) fed) && RangeIn("value") == null)
                    {
                        NodeInfo feeds = nodes[fed.node];
                        (assumed ??= new List<string>()).Add(feeds.Json.Type == "source"
                            ? AssumedText("in", from.Fields[fed.output].Name, from.Name)
                            : AssumedText("in", null, $"what feeds it, '{feeds.Json.Id}',"));
                    }
                    if (Opt("out") as string == "declared" && DestRange() == null)
                    {
                        string port = DestPort();
                        (assumed ??= new List<string>()).Add(port != null ? AssumedText("out", port, to.Name) : AssumedText("out", null, "what it feeds"));
                    }
                }
                List<int> outs = new();
                List<LinkRange?> outRanges = new();
                int NewOut(int ww, LinkRange? r)
                {
                    int o = Alloc(ww);
                    outs.Add(o);
                    outRanges.Add(r);
                    return o;
                }
                int NewState(int len)
                {
                    int s = stateWidth;
                    stateWidth += len;
                    return s;
                }
                Op op = null;
                try
                {
                    switch (ty)
                    {
                        case "constant":
                        {
                            object j = Opt("value");
                            float[] v = j as string == "type"
                                ? TypeDefault(c, ni.Typed ?? "float")
                                : ValuesOf(j, w) ?? throw new OptionException(LinkGraphError.Invalid, $"'value' is not {w} number(s)");
                            int o = Alloc(w);
                            consts.Add((o, v));
                            outs.Add(o);
                            outRanges.Add(null);
                            break;
                        }
                        case "add":
                        case "subtract":
                        case "multiply":
                        case "divide":
                        case "min":
                        case "max":
                        {
                            OpKind k = ty switch
                            {
                                "add" => OpKind.Add,
                                "subtract" => OpKind.Sub,
                                "multiply" => OpKind.Mul,
                                "divide" => OpKind.Div,
                                "min" => OpKind.Min,
                                _ => OpKind.Max
                            };
                            int o = NewOut(w, null);
                            op = new Op { Kind = k, A = Inp("a"), B = Inp("b"), Out = o, W = w };
                            break;
                        }
                        case "negate":
                            op = new Op { Kind = OpKind.Negate, A = Inp("value"), Out = NewOut(w, null), W = w };
                            break;
                        case "abs":
                            op = new Op { Kind = OpKind.Abs, A = Inp("value"), Out = NewOut(w, null), W = w };
                            break;
                        case "power":
                            op = new Op { Kind = OpKind.Power, A = Inp("value"), B = Inp("exponent"), Out = NewOut(1, null) };
                            break;
                        case "clamp":
                            op = new Op { Kind = OpKind.Clamp, A = Inp("value"), B = Inp("min"), C = Inp("max"), Out = NewOut(1, RangeIn("value")) };
                            break;
                        case "mix":
                            op = new Op { Kind = OpKind.Mix, A = Inp("a"), B = Inp("b"), C = Inp("t"), Out = NewOut(w, null), W = w };
                            break;
                        case "select":
                            op = new Op { Kind = OpKind.Select, A = Inp("value"), B = Inp("threshold"), C = Inp("a"), D = Inp("b"), Out = NewOut(w, null), W = w };
                            break;
                        case "scale":
                            op = new Op { Kind = OpKind.Scale, A = Inp("value"), B = Inp("by"), Out = NewOut(w, null), W = w };
                            break;
                        case "remap":
                        case "curve":
                        {
                            (float i0, float i1) = OptRange(Opt("in"), "in", RangeIn("value"));
                            (float o0, float o1) = OptRange(Opt("out"), "out", DestRange());
                            bool clamp = OptBool(Opt("clamp"), "clamp");
                            LinkCurve curve;
                            if (ty == "remap") curve = LinkCurve.Linear;
                            else
                                switch (OptChoice(Opt("shape"), "shape", "keys", "linear", "power", "smoothstep", "steps"))
                                {
                                    case "linear":
                                        curve = LinkCurve.Linear;
                                        break;
                                    case "power":
                                    {
                                        float e = OptNum(Opt("exponent"), "exponent");
                                        if (e <= 0f) throw new OptionException(LinkGraphError.Invalid, "'exponent' must be above 0");
                                        curve = new LinkCurve { Kind = LinkCurveKind.Power, Parameter = e };
                                        break;
                                    }
                                    case "smoothstep":
                                        curve = new LinkCurve { Kind = LinkCurveKind.Smooth };
                                        break;
                                    case "steps":
                                        curve = new LinkCurve { Kind = LinkCurveKind.Steps, Parameter = MathF.Max(MathF.Floor(OptNum(Opt("count"), "count")), 1f) };
                                        break;
                                    default:
                                        curve = new LinkCurve { Kind = LinkCurveKind.Keys, Keys = OptKeys(Opt("keys"), "keys") };
                                        break;
                                }
                            LinkRange r = new(MathF.Min(o0, o1), MathF.Max(o0, o1));
                            op = new Op { Kind = OpKind.Shape, A = Inp("value"), Out = NewOut(1, r), F0 = i0, F1 = i1, F2 = o0, F3 = o1, Flag = clamp, Curve = curve };
                            break;
                        }
                        case "quantise":
                        {
                            LinkStep step;
                            if (OptChoice(Opt("mode"), "mode", "size", "scale") == "size") step = new LinkStep { Size = OptNum(Opt("size"), "size") };
                            else
                            {
                                if (Opt("degrees") is not List<object> list) throw new OptionException(LinkGraphError.Invalid, "'degrees' is not numbers");
                                List<float> degrees = new();
                                foreach (object d in list)
                                    if (Num(d) is float f)
                                        degrees.Add(f);
                                step = new LinkStep { Root = OptNum(Opt("root"), "root"), Degrees = degrees.ToArray() };
                            }
                            op = new Op { Kind = OpKind.Quantise, A = Inp("value"), Out = NewOut(1, RangeIn("value")), Step = step };
                            break;
                        }
                        case "modulate":
                        {
                            LinkGraphMath.TryModulation(OptChoice(Opt("op"), "op", "multiply", "add", "max", "min"), out LinkModulation m);
                            float amount = OptNum(Opt("amount"), "amount");
                            op = new Op { Kind = OpKind.Modulate, A = Inp("base"), B = Inp("modulator"), Out = NewOut(1, RangeIn("base")), Mod = m, F0 = amount };
                            break;
                        }
                        case "gradient":
                        {
                            float[] stops = OptStops(Opt("stops"));
                            op = new Op { Kind = OpKind.Gradient, A = Inp("value"), Out = NewOut(4, new LinkRange(0, 1)), Stops = stops };
                            break;
                        }
                        case "split":
                        case "toFloat":
                        case "toId":
                        {
                            // The components are the input's floats: no work, no place of their own.
                            int b = Inp("value");
                            LinkRange? r = RangeIn("value");
                            for (int oi = 0; oi < ni.Outputs.Count; oi++)
                            {
                                outs.Add(b + oi);
                                outRanges.Add(r);
                            }
                            break;
                        }
                        case "combine":
                        {
                            int n = Math.Min(ni.Inputs.Count, 4);
                            int[] srcs = new int[4];
                            for (int q = 0; q < n; q++) srcs[q] = Inp(ni.Inputs[q].Name);
                            // Gather copies its n sources; W carries n.
                            op = new Op { Kind = OpKind.Gather, Sources = srcs, W = n, Out = NewOut(w, null) };
                            break;
                        }
                        case "length":
                            op = new Op { Kind = OpKind.Length, A = Inp("value"), Out = NewOut(1, null), W = w };
                            break;
                        case "hsv":
                            op = new Op { Kind = OpKind.Hsv, A = Inp("h"), B = Inp("s"), C = Inp("v"), D = Inp("a"), Out = NewOut(4, new LinkRange(0, 1)) };
                            break;
                        case "latch":
                        {
                            bool atEnd = OptChoice(Opt("at"), "at", "begin", "end") == "end";
                            op = new Op { Kind = OpKind.Latch, A = Inp("value"), Out = NewOut(w, RangeIn("value")), W = w, Flag = atEnd, St = NewState(1 + w) };
                            break;
                        }
                        case "change":
                        {
                            bool ratio = OptChoice(Opt("mode"), "mode", "difference", "ratio") == "ratio";
                            op = new Op { Kind = OpKind.Change, A = Inp("value"), Out = NewOut(w, null), W = w, Flag = ratio, St = NewState(1 + w) };
                            break;
                        }
                        case "smooth":
                        {
                            float rise = OptNum(Opt("rise"), "rise"), fall = OptNum(Opt("fall"), "fall");
                            op = new Op { Kind = OpKind.Smooth, A = Inp("value"), Out = NewOut(w, RangeIn("value")), W = w, F0 = rise, F1 = fall, St = NewState(1 + w) };
                            break;
                        }
                        case "oneEuro":
                        {
                            float minCutoff = OptNum(Opt("minCutoff"), "minCutoff"), beta = OptNum(Opt("beta"), "beta"), dCutoff = OptNum(Opt("dCutoff"), "dCutoff");
                            op = new Op { Kind = OpKind.OneEuro, A = Inp("value"), Out = NewOut(w, RangeIn("value")), W = w, F0 = minCutoff, F1 = beta, F2 = dCutoff, St = NewState(1 + 2 * w) };
                            break;
                        }
                        case "slew":
                        {
                            float rise = OptNum(Opt("rise"), "rise"), fall = OptNum(Opt("fall"), "fall");
                            op = new Op { Kind = OpKind.Slew, A = Inp("value"), Out = NewOut(1, RangeIn("value")), F0 = rise, F1 = fall, St = NewState(2) };
                            break;
                        }
                        case "speed":
                        {
                            float smooth = OptNum(Opt("smooth"), "smooth");
                            op = new Op { Kind = OpKind.Speed, A = Inp("value"), Out = NewOut(1, null), F0 = smooth, St = NewState(3) };
                            break;
                        }
                        case "envelope":
                        case "trackedEnvelope":
                        {
                            LinkGraphMath.TryModulation(OptChoice(Opt("op"), "op", "multiply", "add", "max", "min"), out LinkModulation m);
                            float amount = OptNum(Opt("amount"), "amount");
                            bool holds = OptBool(Opt("holds"), "holds");
                            bool tracked = ty == "trackedEnvelope";
                            LinkStages Stages(bool okHold) => new()
                            {
                                Attack = OptNum(Opt("attack"), "attack"),
                                AttackEase = OptEase(Opt("attackEase"), "attackEase"),
                                Decay = OptNum(Opt("decay"), "decay"),
                                DecayEase = OptEase(Opt("decayEase"), "decayEase"),
                                Sustain = OptNum(Opt("sustain"), "sustain"),
                                Hold = okHold ? OptNum(Opt("hold"), "hold") : 0f,
                                Release = OptNum(Opt("release"), "release"),
                                ReleaseEase = OptEase(Opt("releaseEase"), "releaseEase")
                            };
                            LinkRange? rv = RangeIn("amplitude") is LinkRange ra ? new LinkRange(MathF.Min(ra.Least, 0f), MathF.Max(ra.Most, 0f)) : null;
                            int outV = NewOut(1, rv);
                            int outW = NewOut(1, new LinkRange(0, 1));
                            if (tracked)
                            {
                                LinkStages stages = Stages(false);
                                bool track = OptBool(Opt("track"), "track");
                                op = new Op
                                {
                                    Kind = OpKind.Tracked, A = Inp("amplitude"), B = Inp("time"), C = Inp("releaseTime"), D = Inp("modulation"),
                                    Out = outV, Out2 = outW, Stages = stages, Flag2 = track, Mod = m, F0 = amount, Flag = holds, St = NewState(6)
                                };
                            }
                            else
                            {
                                LinkStages stages = null;
                                LinkKey[] keys = null;
                                if (OptChoice(Opt("mode"), "mode", "stages", "keys") == "keys") keys = OptKeys(Opt("keys"), "keys");
                                else stages = Stages(true);
                                op = new Op
                                {
                                    Kind = OpKind.Envelope, A = Inp("amplitude"), B = Inp("time"), C = Inp("modulation"),
                                    Out = outV, Out2 = outW, Stages = stages, Keys = keys, Mod = m, F0 = amount, Flag = holds, St = NewState(3)
                                };
                            }
                            break;
                        }
                        default:
                            throw new OptionException(LinkGraphError.Invalid, $"the engine does not work out '{ty}'");
                    }
                    if (problem != null) throw problem;
                }
                catch (OptionException e)
                {
                    // Nothing of the node is kept; its state and places are simply unused.
                    ni.Bad = true;
                    Err(id, null, problem?.Code ?? e.Code, problem?.Message ?? e.Message);
                    continue;
                }
                int stateBefore = 0;
                foreach (NodeState s in out_._states) stateBefore = Math.Max(stateBefore, s.Offset + s.Length);
                if (op != null)
                {
                    int stLen = stateWidth - stateBefore;
                    if (stLen > 0) out_._states.Add(new NodeState { Id = id, Key = $"{ty}:{ni.Typed ?? ""}", Offset = stateBefore, Length = stLen });
                    out_._ops.Add(op);
                }
                for (int oi = 0; oi < outs.Count; oi++) at[(i, oi)] = new Place(outs[oi], outRanges[oi]);
                if (assumed != null)
                    foreach (string text in assumed)
                        out_.Warnings.Add(new LinkGraphError(id, null, LinkGraphError.NoRange, text, LinkGraphSeverity.Warning));
                out_.Order.Add(id);
            }

            // The Source's and the Stream's ports, then every output worked out, for the probe.
            if (sources.Count > 0)
                foreach (LinkGraphField f in from.Fields)
                    out_.Ports.Add(new LinkGraphPortSlot { Name = $"{nodes[sources[0]].Json.Id}.{f.Name}", Offset = f.Offset, Width = f.Width, Type = LinkGraphTypes.Name(f.Type), Range = f.Range });
            for (int i = 0; i < count; i++)
            {
                NodeInfo ni = nodes[i];
                if (ni.Def == null || ni.Def.Type == "source") continue;
                for (int oi = 0; oi < ni.Outputs.Count; oi++)
                    if (at.TryGetValue((i, oi), out Place pl))
                        out_.Ports.Add(new LinkGraphPortSlot { Name = $"{ni.Json.Id}.{ni.Outputs[oi].Name}", Offset = pl.Offset, Width = ni.Outputs[oi].Width, Type = ni.Outputs[oi].Type, Range = pl.Range });
            }

            // The Destination's fields.
            if (destNode >= 0)
            {
                NodeInfo dn = nodes[destNode];
                for (int fi = 0; fi < to.Fields.Count; fi++)
                {
                    LinkGraphField f = to.Fields[fi];
                    int value = -1;
                    if (dn.Wired.TryGetValue(f.Name, out (int node, int output) src))
                    {
                        if (!nodes[src.node].Bad && at.TryGetValue(src, out Place pl)) value = pl.Offset;
                    }
                    else if (dn.Json.Inputs.TryGet(f.Name, out object j))
                    {
                        float[] v = ValuesOf(j, f.Width);
                        if (v != null)
                        {
                            value = Alloc(f.Width);
                            consts.Add((value, v));
                        }
                        else Err(dn.Json.Id, f.Name, LinkGraphError.Invalid, $"the value of '{f.Name}' is not {f.Width} number(s)");
                    }
                    if (value >= 0)
                    {
                        out_.Dest.Add(new LinkGraphDestField(fi, f.Mode, f.Offset, f.Width, value));
                        out_.Writes.Add(fi);
                    }
                }
            }

            // What is read, and whether the graph is one of time and one that holds.
            for (int i = 0; i < count; i++)
            {
                if (!reaches[i] || nodes[i].Bad) continue;
                foreach ((int f, int o) in nodes[i].Wired.Values)
                {
                    LinkGraphNodeDef d = nodes[f].Def;
                    if (d == null) continue;
                    if (d.Type == "source" && !nodes[f].Bad) out_.Reads.Add(o);
                    if (d.Type == "stream" && o > 0) out_.Time = true;
                }
                LinkGraphNodeDef def = nodes[i].Def;
                if (def != null)
                {
                    if (def.Time) out_.Time = true;
                    if (def.Holds && (Option(nodes[i], "holds") is bool h ? h : true)) out_.Holds = true;
                }
            }

            float[] template = new float[width];
            foreach ((int o, float[] v) in consts) Array.Copy(v, 0, template, o, v.Length);
            // A quaternion field of the source starts at its identity.
            foreach (LinkGraphField f in from.Fields)
                if (f.Type == LinkGraphType.Quaternion)
                    template[f.Offset + 3] = 1f;
            out_.Template = template;
            out_.StateWidth = stateWidth;
            return out_;
        }
    }
}
