using System.Collections.Generic;

// Kept at Play. The attribute that says so is Unity's, and this assembly has no engine references.
#pragma warning disable UAL0010, UAL0013
namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// The ranges of the fields of the schemas Link knows (Channels.md §2.1), by schema and field
    /// name: the table the hub keeps (<c>known_ranges</c> in <c>link-channels</c>), held to it
    /// by a test. A pitched schema has its plain schema's ranges and <c>pitch</c> 0 to 127. A
    /// scene adds the ranges of a schema of its own with <see cref="Register"/>. The client's
    /// bridge reads it when it declares a channel (plan O2, by the table).
    /// </summary>
    public static class LinkSchemaRanges
    {
        private static readonly Dictionary<string, Dictionary<string, LinkRange>> s_known = new()
        {
            ["pointer"] = Table(("startPosition", 0, 1), ("position", 0, 1), ("speed", 0, 4), ("pressure", 0, 1)),
            ["collision"] = Table(
                ("normal", -1, 1), ("tangent", -1, 1), ("impulse", 0, 2), ("speed", 0, 6), ("approachSpeed", 0, 6), ("grazeSpeed", 0, 6),
                ("relativeVelocity", -6, 6), ("force", 0, 20), ("incidence", 0, 1), ("mass", 0, 2), ("momentum", 0, 1.5f),
                ("sourceSharpness", 0, 1), ("sourceHardness", 0, 1), ("actorSharpness", 0, 1), ("actorHardness", 0, 1),
                ("contacts", 0, 8), ("slideSpeed", 0, 1), ("slide", 0, 1), ("twistRate", -360, 360), ("twist", -90, 90), ("partSpeed", 0, 2)),
            ["touch"] = Table(
                ("startPosition", -0.5f, 0.5f), ("position", -0.5f, 0.5f), ("velocity", -2, 2), ("speed", 0, 2), ("distance", 0, 1),
                ("twist", -90, 90), ("pinch", 0, 1), ("curl", 0, 1), ("grip", 0, 1), ("incidence", 0, 1), ("approachSpeed", 0, 2),
                ("grazeSpeed", 0, 2), ("mass", 0, 2), ("momentum", 0, 1.5f), ("sourceSharpness", 0, 1), ("sourceHardness", 0, 1),
                ("actorSharpness", 0, 1), ("actorHardness", 0, 1), ("depth", 0, 0.05f), ("normal", -1, 1), ("slideSpeed", 0, 1),
                ("slide", 0, 1), ("twistRate", -360, 360), ("partSpeed", 0, 2)),
            ["note"] = Table(("pitch", 0, 127), ("velocity", 0, 1), ("bend", -48, 48), ("pressure", 0, 1), ("slide", 0, 1), ("releaseVelocity", 0, 1)),
        };

        // Kept at Play: whoever registers a schema's ranges does it again, to the same values, or takes them back.
        private static readonly Dictionary<string, Dictionary<string, LinkRange>> s_added = new();

        private static Dictionary<string, LinkRange> Table(params (string name, float least, float most)[] rows)
        {
            Dictionary<string, LinkRange> d = new();
            foreach ((string n, float a, float b) in rows) d[n] = new LinkRange(a, b);
            return d;
        }

        /// <summary>Rises each time a range is registered, changed or taken back: what copied ranges compares it.</summary>
        public static int Version { get; private set; }

        private static string Plain(string schema) => schema switch
        {
            "pitchedPointer" => "pointer",
            "pitchedCollision" => "collision",
            "pitchedTouch" => "touch",
            _ => schema
        };

        /// <summary>The schemas the table knows from the specification.</summary>
        public static IEnumerable<string> Known => s_known.Keys;

        /// <summary>True for a schema of the specification (Channels.md §2), the pitched ones included.</summary>
        public static bool IsKnown(string schema) => schema != null && s_known.ContainsKey(Plain(schema));

        /// <summary>The range of a field of a schema, when the table has one.</summary>
        public static bool TryGet(string schema, string field, out LinkRange range)
        {
            range = default;
            if (schema == null || field == null) return false;
            if (s_added.TryGetValue(schema, out Dictionary<string, LinkRange> own) && own.TryGetValue(field, out range)) return true;
            // A schema with added fields, "pointer+hue", keeps the ranges of the one it extends (Channels.md §6.1).
            int plus = schema.IndexOf('+');
            if (plus > 0) return TryGet(schema.Substring(0, plus), field, out range);
            string plain = Plain(schema);
            if (plain != schema && field == "pitch")
            {
                range = new LinkRange(0, 127);
                return true;
            }
            return s_known.TryGetValue(plain, out Dictionary<string, LinkRange> t) && t.TryGetValue(field, out range);
        }

        /// <summary>Adds or changes the range of a field of a schema (a scene's own schema, say). It comes before the table's.</summary>
        public static void Register(string schema, string field, float least, float most)
        {
            if (!s_added.TryGetValue(schema, out Dictionary<string, LinkRange> own)) s_added[schema] = own = new Dictionary<string, LinkRange>();
            LinkRange range = new(least, most);
            if (own.TryGetValue(field, out LinkRange had) && had.Equals(range)) return;
            own[field] = range;
            Version++;
        }

        /// <summary>The range <see cref="Register"/> gave a field, when it gave one.</summary>
        public static bool TryGetRegistered(string schema, string field, out LinkRange range)
        {
            range = default;
            return schema != null && field != null && s_added.TryGetValue(schema, out Dictionary<string, LinkRange> own) && own.TryGetValue(field, out range);
        }

        /// <summary>Takes back what <see cref="Register"/> added for a schema.</summary>
        public static void Unregister(string schema)
        {
            if (s_added.Remove(schema)) Version++;
        }

        /// <summary>Takes back the range of one field.</summary>
        public static void Unregister(string schema, string field)
        {
            if (!s_added.TryGetValue(schema, out Dictionary<string, LinkRange> own) || !own.Remove(field)) return;
            if (own.Count == 0) s_added.Remove(schema);
            Version++;
        }

        /// <summary>Gives each field of a schema that has none the table's range.</summary>
        public static LinkGraphSchema Apply(LinkGraphSchema schema)
        {
            foreach (LinkGraphField f in schema.Fields)
                if (f.Range == null && TryGet(schema.Name, f.Name, out LinkRange r))
                    f.Range = r;
            return schema;
        }
    }
}
