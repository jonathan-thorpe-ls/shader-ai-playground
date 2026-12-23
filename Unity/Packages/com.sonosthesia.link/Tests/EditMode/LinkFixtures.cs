using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Sonosthesia.Json;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Reads the fixtures of <c>Link/Specs/Fixtures</c> (Protocol §14): the bytes of a
    /// <c>.hex</c>, and the frame a <c>.json</c> describes, built with the package's own types.
    /// </summary>
    public static class LinkFixtures
    {
        public static string Folder => RepositoryPaths.InRepository("Link", "Specs", "Fixtures");

        /// <summary>Every fixture, as <c>folder/name</c>.</summary>
        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(Folder)) yield break;
            List<string> names = new();
            foreach (string hex in Directory.GetFiles(Folder, "*.hex", SearchOption.AllDirectories))
            {
                string rel = hex.Substring(Folder.Length + 1).Replace('\\', '/');
                names.Add(rel.Substring(0, rel.Length - 4));
            }
            names.Sort(StringComparer.Ordinal);
            foreach (string n in names) yield return n;
        }

        public static byte[] Bytes(string name)
        {
            // Digits may be grouped as the writer liked (`0200` for a u16): whitespace is ignored.
            StringBuilder digits = new();
            foreach (string raw in File.ReadAllLines(Path.Combine(Folder, name + ".hex")))
            {
                string line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                foreach (char c in line)
                    if (!char.IsWhiteSpace(c))
                        digits.Append(c);
            }
            if (digits.Length % 2 != 0) throw new FormatException($"{name}.hex has an odd number of digits");
            byte[] bytes = new byte[digits.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(digits.ToString(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return bytes;
        }

        public static LinkFrame Frame(string name) => FromJson((JsonObject)JsonText.Parse(File.ReadAllText(Path.Combine(Folder, name + ".json"))));

        public static LinkFrame FromJson(JsonObject j)
        {
            byte kind = LinkKind.FromName((string)j["kind"]);
            JsonObject b = (JsonObject)j["body"];
            object body = kind switch
            {
                LinkKind.Hello => new LinkHello { Major = U16(b, "major"), Minor = U16(b, "minor"), Role = U8(b, "role"), Name = S(b, "name"), Application = S(b, "application"), PeerKind = b.Has("peerKind") ? (int)L(b, "peerKind") : -1 },
                LinkKind.Describe => Describe(b),
                LinkKind.Withdraw => new LinkWithdraw(),
                LinkKind.Demand => new LinkDemand { Wanted = L(b, "wanted") != 0, Rate = U8(b, "rate"), Mask = ((List<object>)b["mask"]).ConvertAll(x => (byte)Convert.ToInt64(x)).ToArray() },
                LinkKind.Streams => Streams(b),
                LinkKind.Welcome => new LinkWelcome { Major = U16(b, "major"), Minor = U16(b, "minor"), HubId = ulong.Parse(S(b, "hubId"), NumberStyles.HexNumber), PeerId = U32(b, "peerId"), HubTime = L(b, "hubTime"), HubName = S(b, "hubName") },
                LinkKind.Refuse or LinkKind.Goodbye => new LinkReason { Reason = U16(b, "reason"), Text = S(b, "text") },
                LinkKind.Ping => new LinkPing { PeerTime = L(b, "peerTime") },
                LinkKind.Pong => new LinkPong { PeerTime = L(b, "peerTime"), HubTime = L(b, "hubTime") },
                LinkKind.ClientStatistics => new LinkClientStatistics { Offset = L(b, "offset"), Gaps = U32(b, "gaps"), RoundTrip = Measure(b, "roundTrip"), Arrival = Measure(b, "arrival"), Application = Measure(b, "application") },
                LinkKind.FeedList => FeedList(b),
                LinkKind.Declare => new LinkDeclare { Kind = (LinkFeedKind)U8(b, "kind"), Flags = U8(b, "flags"), Name = S(b, "name"), Channel = b.Has("channel") ? Channel((JsonObject)b["channel"]) : null },
                LinkKind.Subscribe => Subscribe(b),
                LinkKind.Unsubscribe => new LinkUnsubscribe { Pattern = S(b, "pattern") },
                LinkKind.FeedSwitched => new LinkFeedSwitched { Flags = U8(b, "flags") },
                LinkKind.Events => Events(b),
                LinkKind.Time => Time(b),
                LinkKind.Snapshot or LinkKind.Changes => State(b),
                LinkKind.SnapshotRequest => new LinkSnapshotRequest(),
                LinkKind.Command => Command(b),
                LinkKind.CommandResult => new LinkCommandResult { Number = U32(b, "number"), Status = (LinkCommandStatus)U8(b, "status"), Reason = (LinkCommandReason)U8(b, "reason"), Text = S(b, "text"), Value = b.Has("value") ? Value((JsonObject)b["value"]) : default },
                _ => throw new ArgumentException("unknown kind " + j["kind"])
            };
            return new LinkFrame(kind, body, (ushort)L(j, "feed"), (uint)L(j, "sequence"), (byte)L(j, "flags"));
        }

        private static LinkFeedList FeedList(JsonObject b)
        {
            LinkFeedList l = new() { Mode = U8(b, "mode") };
            foreach (JsonObject e in List(b, "entries"))
                l.Entries.Add(new LinkFeedEntry { Id = U16(e, "id"), Kind = (LinkFeedKind)U8(e, "kind"), Flags = U8(e, "flags"), Publisher = U32(e, "publisher"), Name = S(e, "name") });
            return l;
        }

        private static LinkDescribe Describe(JsonObject b)
        {
            LinkDescribe d = new();
            foreach (object o in (List<object>)b["pairs"])
            {
                List<object> pair = (List<object>)o;
                d.Pairs.Add(new KeyValuePair<string, string>((string)pair[0], (string)pair[1]));
            }
            return d;
        }

        public static LinkChannelDescription Channel(JsonObject c)
        {
            LinkChannelDescription d = new() { Access = U8(c, "access"), Streams = U16(c, "streams"), Schema = S(c, "schema") };
            foreach (JsonObject f in List(c, "fields"))
                d.Fields.Add(new LinkChannelField(S(f, "name"), (LinkFieldType)U8(f, "type"), (LinkFieldMode)U8(f, "mode")));
            if (c.Has("ranges"))
                foreach (JsonObject r in List(c, "ranges"))
                    d.Ranges.Add(new LinkFieldRange(U8(r, "index"), Convert.ToSingle(r["least"], CultureInfo.InvariantCulture), Convert.ToSingle(r["most"], CultureInfo.InvariantCulture)));
            return d;
        }

        private static LinkStreams Streams(JsonObject b)
        {
            LinkStreams st = new() { BaseTime = L(b, "baseTime") };
            foreach (JsonObject r in List(b, "records"))
            {
                LinkStreamRecord rec = new()
                {
                    Kind = S(r, "record") switch { "begin" => LinkStreamKind.Begin, "set" => LinkStreamKind.Set, _ => LinkStreamKind.End },
                    Stream = U32(r, "stream"),
                    Offset = U32(r, "offset"),
                    Reason = r.Has("reason") ? U8(r, "reason") : (byte)0
                };
                foreach (JsonObject f in List(r, "fields"))
                    rec.Fields.Add(new LinkStreamField { Index = U8(f, "index"), Values = ((List<object>)f["values"]).ConvertAll(x => (float)Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray() });
                st.Records.Add(rec);
            }
            return st;
        }

        private static LinkSubscribe Subscribe(JsonObject b)
        {
            LinkSubscribe s = new() { Pattern = S(b, "pattern") };
            foreach (object p in (List<object>)b["paths"]) s.Paths.Add((string)p);
            return s;
        }

        private static LinkEvents Events(JsonObject b)
        {
            LinkEvents e = new() { BaseTime = L(b, "baseTime") };
            foreach (JsonObject r in List(b, "records"))
            {
                List<object> words = (List<object>)r["words"];
                uint W(int i) => i < words.Count ? uint.Parse((string)words[i], NumberStyles.HexNumber) : 0;
                e.Records.Add(new LinkEventRecord(U32(r, "offset"), W(0), W(1), W(2), W(3), words.Count));
            }
            return e;
        }

        private static LinkTimeFrame Time(JsonObject b)
        {
            LinkTimeFrame t = new();
            foreach (JsonObject s in List(b, "segments"))
                t.Segments.Add(new LinkSegment(L(s, "time"), D(s, "beat"), D(s, "tempo"), D(s, "barOrigin"), U8(s, "numerator"), U8(s, "denominator"), U8(s, "flags")));
            return t;
        }

        private static LinkStateFrame State(JsonObject b)
        {
            LinkStateFrame s = new() { Revision = (ulong)L(b, "revision") };
            foreach (JsonObject r in List(b, "records"))
            {
                uint id = U32(r, "id");
                s.Records.Add(S(r, "record") switch
                {
                    "declare" => LinkRecord.Declare(id, U32(r, "parent"), S(r, "name")),
                    "set" => LinkRecord.Set(id, Value((JsonObject)r["value"])),
                    "remove" => LinkRecord.Remove(id),
                    "actions" => LinkRecord.ActionsOf(id, ((List<object>)r["actions"]).ConvertAll(x => (string)x).ToArray()),
                    _ => throw new ArgumentException("unknown record")
                });
            }
            return s;
        }

        private static LinkCommand Command(JsonObject b)
        {
            LinkCommand c = new() { Number = U32(b, "number"), Node = U32(b, "node") };
            if (S(b, "op") == "set")
            {
                c.Value = Value((JsonObject)b["value"]);
            }
            else
            {
                c.IsCall = true;
                c.Action = S(b, "action");
                foreach (JsonObject a in List(b, "arguments")) c.Arguments.Add(Value(a));
            }
            return c;
        }

        public static LinkValue Value(JsonObject v)
        {
            switch (S(v, "type"))
            {
                case "nothing": return LinkValue.Nothing;
                case "bool": return LinkValue.Of((bool)v["value"]);
                case "int": return LinkValue.Of(L(v, "value"));
                case "float": return LinkValue.Of(D(v, "value"));
                case "text": return LinkValue.Of(S(v, "value"));
                case "colour":
                    List<object> c = (List<object>)v["value"];
                    return LinkValue.Colour((byte)Convert.ToInt64(c[0]), (byte)Convert.ToInt64(c[1]), (byte)Convert.ToInt64(c[2]), (byte)Convert.ToInt64(c[3]));
                case "floats":
                    return LinkValue.Of(((List<object>)v["value"]).ConvertAll(x => (float)Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray());
                default: throw new ArgumentException("unknown value type");
            }
        }

        /// <summary>A member a fixture must have.</summary>
        private static object Member(JsonObject b, string key) => b.TryGet(key, out object v) ? v : throw new KeyNotFoundException($"the fixture has no '{key}'");
        private static List<JsonObject> List(JsonObject b, string key) => ((List<object>)Member(b, key)).ConvertAll(x => (JsonObject)x);
        private static LinkMeasure Measure(JsonObject b, string key)
        {
            JsonObject m = (JsonObject)Member(b, key);
            return new LinkMeasure { Count = U32(m, "count"), Median = (int)L(m, "median"), P99 = (int)L(m, "p99"), Worst = (int)L(m, "worst") };
        }

        private static string S(JsonObject b, string key) => (string)Member(b, key);
        private static long L(JsonObject b, string key) => Convert.ToInt64(Member(b, key), CultureInfo.InvariantCulture);
        private static double D(JsonObject b, string key) => Convert.ToDouble(Member(b, key), CultureInfo.InvariantCulture);
        private static byte U8(JsonObject b, string key) => (byte)L(b, key);
        private static ushort U16(JsonObject b, string key) => (ushort)L(b, key);
        private static uint U32(JsonObject b, string key) => (uint)L(b, key);

        /// <summary>A frame as text with every field, so that two frames compare by content.</summary>
        public static string Describe(LinkFrame f)
        {
            StringBuilder sb = new();
            sb.Append(LinkKind.Name(f.Kind)).Append(" flags=").Append(f.Flags).Append(" feed=").Append(f.Feed).Append(" seq=").Append(f.Sequence).Append(' ');
            Dump(f.Body, sb);
            return sb.ToString();
        }

        private static void Dump(object o, StringBuilder sb)
        {
            switch (o)
            {
                case null:
                    sb.Append("null");
                    return;
                case string s:
                    sb.Append('"').Append(s).Append('"');
                    return;
                case LinkValue v:
                    sb.Append(v.Type).Append(':').Append(v.ToString());
                    return;
                case double d:
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case float x:
                    sb.Append(x.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case IFormattable p when o.GetType().IsPrimitive || o.GetType().IsEnum:
                    sb.Append(p.ToString(null, CultureInfo.InvariantCulture));
                    return;
                case bool b:
                    sb.Append(b);
                    return;
                case KeyValuePair<string, string> kv:
                    sb.Append(kv.Key).Append('=').Append(kv.Value);
                    return;
                case IList list:
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        Dump(list[i], sb);
                    }
                    sb.Append(']');
                    return;
            }
            Type t = o.GetType();
            sb.Append(t.Name).Append('{');
            List<FieldInfo> fields = new(t.GetFields(BindingFlags.Public | BindingFlags.Instance));
            fields.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            bool first = true;
            foreach (FieldInfo fi in fields)
            {
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(fi.Name).Append('=');
                Dump(fi.GetValue(o), sb);
            }
            sb.Append('}');
        }
    }
}
