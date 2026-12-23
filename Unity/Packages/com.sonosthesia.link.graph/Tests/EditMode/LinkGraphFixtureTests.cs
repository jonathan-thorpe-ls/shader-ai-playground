using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Json;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// The engine on the fixtures of Graphs.md §10 (Phase 4 rule 2: the fixture is the judge):
    /// each graph fixture's records in give its records out, its errors, the values at its ports
    /// and its counts, as <c>link-channels</c>' <c>tests/graphs.rs</c> judges them.
    /// </summary>
    public sealed class LinkGraphFixtureTests
    {
        public static IEnumerable<string> GraphFixtures => LinkGraphTestFiles.FixtureNames("graph");

        /// <summary>A record as the fixtures compare them: fields by name, sorted.</summary>
        private sealed class Rec
        {
            public string Kind;
            public uint Stream;
            public long Time;
            public int Reason;
            public List<(string name, float[] values)> Fields = new();

            public override string ToString() =>
                $"{Kind} {Stream} @{Time} r{Reason} " + string.Join(" ", Fields.Select(f => $"{f.name}=[{string.Join(", ", f.values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)))}]"));
        }

        private static float[] Floats(object j) => ((List<object>)j).Select(x => (float)(double)x).ToArray();

        private static LinkGraphRouteSettings Route(JsonObject j)
        {
            LinkGraphRouteSettings s = new();
            if (j["route"] is not JsonObject r) return s;
            if (r["admit"] is JsonObject a)
            {
                s.AdmitField = a["field"] as string;
                if (a["min"] is double min) s.AdmitMin = (float)min;
                if (a["max"] is double max) s.AdmitMax = (float)max;
            }
            if (r["streams"] is double streams) s.Streams = (int)streams;
            s.StealOldest = r["whenFull"] as string == "stealOldest";
            if (r["tick"] is double tick) s.Tick = (int)tick;
            if (r["tail"] is double tail) s.Tail = (float)tail;
            if (r["rate"] is double rate) s.Rate = (int)rate;
            return s;
        }

        private sealed class FixtureRun
        {
            public List<Rec> Records = new();
            public List<LinkGraphError> Errors;
            public List<LinkGraphError> Warnings = new();
            public List<(long time, uint stream, string port, float[] value)> Ports = new();
            public LinkGraphCounters Counters;
        }

        /// <summary>Runs a fixture's records in, ticks included, as <c>link_channels::fixture::run</c> does.</summary>
        private static FixtureRun Run(JsonObject j)
        {
            LinkGraphSchema from = LinkGraphSchema.FromJson(j["from"]);
            LinkGraphSchema to = LinkGraphSchema.FromJson(j["to"]);
            Assert.That(from, Is.Not.Null, "from");
            Assert.That(to, Is.Not.Null, "to");
            LinkGraph graph = LinkGraph.FromJson(j["graph"]);
            Assert.That(graph, Is.Not.Null, "graph");
            LinkGraphRun run = new(graph, from, to, Route(j));
            float[] defaults = new float[from.Width];
            from.WriteDefaults(defaults);
            Dictionary<uint, float[]> table = new();
            LinkGraphRecords output = new();
            FixtureRun got = new();
            List<object> ports = j["ports"] as List<object> ?? new List<object>();
            foreach (JsonObject r in (List<object>)j["in"])
            {
                long time = (long)(double)r["time"];
                output.Clear();
                if (r["record"] as string == "tick") run.OnTick(time, output);
                else
                {
                    string kind = r["record"] as string;
                    uint stream = (uint)(double)r["stream"];
                    if (kind == "begin") table[stream] = (float[])defaults.Clone();
                    if (table.TryGetValue(stream, out float[] row))
                    {
                        if (r["fields"] is JsonObject fields)
                            foreach (string name in fields.Keys)
                            {
                                LinkGraphField f = from.Field(name);
                                Assert.That(f, Is.Not.Null, $"no source field '{name}'");
                                List<object> values = fields[name] as List<object> ?? new List<object>();
                                for (int k = 0; k < Math.Min(values.Count, f.Width); k++) row[f.Offset + k] = values[k] is double d ? (float)d : 0f;
                            }
                        switch (kind)
                        {
                            case "begin":
                                run.OnBegin(stream, time, row, output);
                                break;
                            case "set":
                                run.OnSet(stream, time, row, output);
                                break;
                            default:
                                run.OnEnd(stream, time, row, r["reason"] is double reason ? (byte)reason : (byte)0, output);
                                table.Remove(stream);
                                break;
                        }
                    }
                }
                foreach (LinkGraphRecord rec in output.Records)
                {
                    Rec x = new()
                    {
                        Kind = rec.Kind switch { LinkRecordKind.Begin => "begin", LinkRecordKind.Set => "set", _ => "end" },
                        Stream = rec.Stream,
                        Time = rec.Time,
                        Reason = rec.Reason
                    };
                    for (int k = 0; k < rec.FieldCount; k++)
                    {
                        LinkGraphRecordField f = output.FieldOf(rec, k);
                        float[] v = new float[f.Width];
                        for (int q = 0; q < f.Width; q++) v[q] = output.Value(f, q);
                        x.Fields.Add((to.Fields[f.Index].Name, v));
                    }
                    x.Fields.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                    got.Records.Add(x);
                }
                foreach (JsonObject p in ports.Cast<JsonObject>().Where(p => p["time"] is double t && (long)t == time))
                {
                    string port = p["port"] as string ?? "";
                    uint stream = p["stream"] is double s ? (uint)s : 0;
                    got.Ports.Add((time, stream, port, run.TryGetPort(stream, port, out ReadOnlySpan<float> v) ? v.ToArray() : null));
                }
            }
            got.Errors = run.Errors();
            got.Warnings = run.Graph.Warnings;
            got.Counters = run.Counters;
            return got;
        }

        private static List<Rec> Expected(object j)
        {
            List<Rec> list = new();
            foreach (JsonObject r in (List<object>)j)
            {
                Rec x = new()
                {
                    Kind = (string)r["record"],
                    Stream = (uint)(double)r["stream"],
                    Time = (long)(double)r["time"],
                    Reason = r["reason"] is double reason ? (int)reason : 0
                };
                JsonObject fields = (JsonObject)r["fields"];
                foreach (string k in fields.Keys) x.Fields.Add((k, Floats(fields[k])));
                x.Fields.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                list.Add(x);
            }
            return list;
        }

        private static bool Close(float[] a, float[] b, float tol) => a.Length == b.Length && a.Zip(b, (u, v) => MathF.Abs(u - v) <= tol).All(x => x);

        private static bool Same(List<Rec> a, List<Rec> b, float tol) =>
            a.Count == b.Count && a.Zip(b, (x, y) =>
                x.Kind == y.Kind && x.Stream == y.Stream && x.Time == y.Time && x.Reason == y.Reason && x.Fields.Count == y.Fields.Count &&
                x.Fields.Zip(y.Fields, (f, g) => f.name == g.name && Close(f.values, g.values, tol)).All(o => o)).All(o => o);

        private static string Show(List<Rec> recs)
        {
            StringBuilder sb = new();
            foreach (Rec r in recs) sb.Append("  ").Append(r).Append('\n');
            return sb.ToString();
        }

        [TestCaseSource(nameof(GraphFixtures))]
        public void TheEngineGivesWhatTheFixtureSays(string name)
        {
            JsonObject j = LinkGraphTestFiles.Fixture("graph", name);
            float tol = j["tolerance"] is double t ? (float)t : 1e-5f;
            FixtureRun got = Run(j);

            foreach ((long time, uint stream, string port, float[] have) in got.Ports)
            {
                JsonObject want = ((List<object>)j["ports"]).Cast<JsonObject>()
                    .First(p => (long)(double)p["time"] == time && p["port"] as string == port && (uint)(double)p["stream"] == stream);
                Assert.That(have, Is.Not.Null, $"{name}: no value at {port} of stream {stream} at {time}");
                float[] w = Floats(want["value"]);
                Assert.That(Close(have, w, tol), Is.True, $"{name}: {port} at {time}: [{string.Join(", ", have)}], want [{string.Join(", ", w)}]");
            }
            List<Rec> expected = Expected(j["out"]);
            Assert.That(Same(got.Records, expected, tol), Is.True, $"{name}\n got\n{Show(got.Records)}\n want\n{Show(expected)}");
            if (j["errors"] is List<object> errors)
            {
                List<string> have = got.Errors.Select(e => $"{e.Node}|{e.Port}|{e.Code}").OrderBy(s => s, StringComparer.Ordinal).ToList();
                List<string> want = errors.Cast<JsonObject>().Select(e => $"{e["node"] as string}|{e["port"] as string}|{e["code"]}").OrderBy(s => s, StringComparer.Ordinal).ToList();
                Assert.That(have, Is.EqualTo(want), $"{name}: errors {string.Join("; ", got.Errors)}");
            }
            if (j["warnings"] is List<object> warnings)
            {
                List<string> have = got.Warnings.Select(e => $"{e.Node}|{e.Port}|{e.Code}").OrderBy(s => s, StringComparer.Ordinal).ToList();
                List<string> want = warnings.Cast<JsonObject>().Select(e => $"{e["node"] as string}|{e["port"] as string}|{e["code"]}").OrderBy(s => s, StringComparer.Ordinal).ToList();
                Assert.That(have, Is.EqualTo(want), $"{name}: warnings {string.Join("; ", got.Warnings)}");
                Assert.That(got.Warnings.All(w => w.IsWarning) && got.Errors.All(e => !e.IsWarning), Is.True, $"{name}: severities");
            }
            if (j["counters"] is JsonObject c)
            {
                Dictionary<string, ulong> counters = new()
                {
                    ["begun"] = got.Counters.Begun,
                    ["ended"] = got.Counters.Ended,
                    ["refused"] = got.Counters.Refused,
                    ["stolen"] = got.Counters.Stolen,
                    ["notAdmitted"] = got.Counters.NotAdmitted,
                    ["held"] = got.Counters.Held,
                    ["sets"] = got.Counters.Sets,
                    ["tailCut"] = got.Counters.TailCut
                };
                foreach (string k in c.Keys)
                {
                    Assert.That(counters.ContainsKey(k), Is.True, $"{name}: no counter {k}");
                    Assert.That(counters[k], Is.EqualTo((ulong)(double)c[k]), $"{name} counter {k}");
                }
            }
            int portsWanted = j["ports"] is List<object> pw ? pw.Count : 0;
            Assert.That(got.Ports.Count, Is.EqualTo(portsWanted), $"{name}: ports");
        }

        /// <summary>Schemas by their names, as the hub reads them (<c>hubsession/named-schemas.json</c>, Channels.md §6.1).</summary>
        [Test]
        public void ASchemaIsReadByItsName()
        {
            JsonObject expect = (JsonObject)LinkGraphTestFiles.Fixture("hubsession", "named-schemas")["expect"];
            foreach (JsonObject want in ((List<object>)expect["schemas"]).Cast<JsonObject>())
            {
                string text = (string)want["text"];
                Assert.That(LinkGraphSchema.TryParse(text, LinkGraphChannelSchemas.Known, out LinkGraphSchema s, out string problem), Is.True, $"'{text}': {problem}");
                Assert.That(s.Name, Is.EqualTo(want["name"]), text);
                List<object> fields = (List<object>)want["fields"];
                Assert.That(s.Fields.Select(f => $"{f.Name} {LinkGraphTypes.Name(f.Type)} {LinkGraphTypes.ModeName(f.Mode)} {f.Range}"),
                    Is.EqualTo(fields.Cast<List<object>>().Select(f => $"{f[0]} {f[1]} {f[2]} {(f.Count > 3 ? new LinkRange(Floats(f[3])[0], Floats(f[3])[1]) : (LinkRange?)null)}")), text);
            }
            foreach (string text in ((List<object>)expect["unread"]).Cast<string>())
                Assert.That(LinkGraphSchema.TryParse(text, LinkGraphChannelSchemas.Known, out _, out string problem) || string.IsNullOrEmpty(problem), Is.False, $"'{text}' cannot be read");
        }

        /// <summary>The words of the warning, which the hub says too (Graphs.md §5): the option, the field and its schema, what was taken, the remedies.</summary>
        [Test]
        public void TheWarningNamesTheFieldAndItsSchema()
        {
            LinkGraphSchema s = new("empty+x+level", new[] { ("x", LinkGraphType.Float, LinkGraphMode.Fixed), ("level", LinkGraphType.Float, LinkGraphMode.Changing) });
            LinkCompiledGraph g = LinkCompiledGraph.Compile(LinkGraph.Parse(@"{ ""nodes"": [ { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""n"", ""type"": ""remap"", ""options"": { ""out"": [0, 2] } }, { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.level"", ""to"": ""n.value"" }, { ""from"": ""n.value"", ""to"": ""destination.level"" } ] }"), s, s);
            Assert.That(g.Errors, Is.Empty);
            Assert.That(g.Warnings.Single().Text, Is.EqualTo("'in' is declared, and the field 'level' of 'empty+x+level' declares no range: taken as 0 to 1. Type the range, or declare one for the field"));
        }

        [Test]
        public void ThereAreGraphFixtures()
        {
            Assert.That(GraphFixtures.Count(), Is.GreaterThanOrEqualTo(11));
        }

        [TestCaseSource(nameof(GraphFixtures))]
        public void AGraphReadAndWrittenIsTheSame(string name)
        {
            JsonObject j = LinkGraphTestFiles.Fixture("graph", name);
            LinkGraph g = LinkGraph.FromJson(j["graph"]);
            object back = JsonText.Parse(g.ToText());
            Assert.That(JsonText.Same(back, j["graph"]), Is.True, $"{name}:\n{g.ToText()}");
            Assert.That(JsonText.Same(LinkGraph.Parse(g.ToText(false)).ToJson(), j["graph"]), Is.True);
        }
    }
}
