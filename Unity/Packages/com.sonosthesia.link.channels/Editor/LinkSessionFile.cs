using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Json;
using Sonosthesia.Link.Graph;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// A hub session read from its file and told against the open scene (plan of Phase 5, D14), with no
    /// hub running: a client's name that is not the scene's, a channel that is not shared, an access
    /// that is not enough, a schema that has changed, and what Unity's engine says of the graph.
    /// </summary>
    public sealed class LinkSessionFile
    {
        public const string Format = "sonosthesia-link-hub-session", Extension = ".hubsession.json";

        public sealed class End
        {
            public string Owner = "", Channel = "";
            public LinkGraphSchema Schema;
            /// <summary>Why the schema's text cannot be read (Channels.md §6.1), or null.</summary>
            public string Problem;
            public override string ToString() => $"{Owner}/{Channel}";
        }

        public sealed class Route
        {
            public string Name = "";
            public bool On = true;
            public readonly End From = new(), To = new();
            /// <summary>Null for a route of the earlier form, a mapping, which the hub turns into a graph.</summary>
            public LinkGraph Graph;
        }

        public string Path { get; private set; } = "";
        public string Name { get; private set; } = "";
        public readonly List<Route> Routes = new();

        public static bool TryRead(string path, out LinkSessionFile session, out string problem)
        {
            session = null;
            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problem = e.Message;
                return false;
            }
            if (!TryParse(text, out session, out problem)) return false;
            session.Path = path;
            return true;
        }

        public static bool TryParse(string text, out LinkSessionFile session, out string problem)
        {
            session = null;
            if (!JsonText.TryParse(text, out object json, out problem)) return false;
            if (json is not JsonObject o || o["format"] as string != Format)
            {
                problem = $"not a hub session: no format '{Format}'";
                return false;
            }
            LinkSessionFile s = new() { Name = o["name"] as string ?? "" };
            if (o["routes"] is List<object> routes)
                foreach (object r in routes)
                {
                    if (r is not JsonObject ro) continue;
                    Route route = new() { Name = ro["name"] as string ?? "", On = ro["on"] is not false };
                    ReadEnd(ro["from"], route.From);
                    ReadEnd(ro["to"], route.To);
                    if (ro.Has("graph")) route.Graph = LinkGraph.FromJson(ro["graph"]);
                    s.Routes.Add(route);
                }
            session = s;
            return true;
        }

        private static void ReadEnd(object json, End end)
        {
            if (json is not JsonObject o) return;
            end.Owner = o["owner"] as string ?? "";
            end.Channel = o["channel"] as string ?? "";
            if (o["schema"] is string text)
            {
                if (LinkGraphSchema.TryParse(text, LinkGraphChannelSchemas.Known, out LinkGraphSchema named, out string why)) end.Schema = named;
                else end.Problem = why;
            }
            else if (o.Has("schema")) end.Schema = LinkGraphSchema.FromJson(o["schema"]);
        }

        /// <summary>True when an end of the route is the scene's.</summary>
        public static bool IsOfScene(LinkSceneModel m, Route r) => m.IsThisScene(r.From.Owner) || m.IsThisScene(r.To.Owner);

        /// <summary>What is wrong between a route and the scene; empty when it will bind there and its graph has no error.</summary>
        public static List<LinkProblem> Check(LinkSceneModel m, Route r)
        {
            List<LinkProblem> found = new();
            void Say(string text, bool warning = false) => found.Add(new LinkProblem { Text = $"Route '{r.Name}': {text}", IsWarning = warning });
            if (!IsOfScene(m, r))
            {
                string names = r.From.Owner == r.To.Owner ? $"'{r.From.Owner}'" : $"'{r.From.Owner}' and '{r.To.Owner}'";
                Say(m.ClientName.Length == 0
                    ? $"it is between {names}, and the scene has no Link connection, so no name."
                    : $"it is between {names}, and this scene's client name is '{m.ClientName}'.", true);
            }
            found.AddRange(LinkProblems.OfEnd(m, r.Name, r.From.Owner, r.From.Channel, true));
            found.AddRange(LinkProblems.OfEnd(m, r.Name, r.To.Owner, r.To.Channel, false));
            foreach (End e in new[] { r.From, r.To })
            {
                if (e.Problem != null) Say($"the schema of {e} cannot be read: {e.Problem}.");
                if (Shared(m, e) is { } c && e.Schema != null && Difference(e.Schema, c.Schema) is { } d) Say($"{e} was saved with other fields: {d}. The hub checks the graph against the scene's.", true);
            }
            LinkGraphSchema from = Shared(m, r.From)?.Schema ?? r.From.Schema, to = Shared(m, r.To)?.Schema ?? r.To.Schema;
            if (r.Graph == null) Say("it has a mapping of the earlier form, which the hub checks.", true);
            else if (from == null || to == null) Say("the schemas of its ends are not known, so its graph is not checked.", true);
            else
            {
                LinkCompiledGraph g = LinkCompiledGraph.Compile(r.Graph, from, to);
                foreach (LinkGraphError e in g.Errors) Say($"{e.Code}: {e.Line}");
                foreach (LinkGraphError e in g.Warnings) Say($"{e.Code}: {e.Line}", true);
            }
            return found;
        }

        private static LinkSceneModel.Channel Shared(LinkSceneModel m, End e) => m.IsThisScene(e.Owner) ? m.FindShared(e.Channel) : null;

        private static string Difference(LinkGraphSchema saved, LinkGraphSchema now)
        {
            List<string> d = new();
            foreach (LinkGraphField f in saved.Fields)
                if (now.Field(f.Name) is not { } n) d.Add($"the scene has no '{f.Name}'");
                else if (n.Type != f.Type || n.Mode != f.Mode) d.Add($"'{f.Name}' is {LinkGraphTypes.Name(n.Type)} {LinkGraphTypes.ModeName(n.Mode)} in the scene");
            foreach (LinkGraphField f in now.Fields)
                if (saved.Field(f.Name) == null) d.Add($"the scene has '{f.Name}' too");
            return d.Count == 0 ? null : string.Join(", ", d);
        }
    }
}
