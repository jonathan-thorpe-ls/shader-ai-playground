using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>One thing that is wrong, or was assumed: the words, the object a click selects, and the remedy when one is known.</summary>
    public sealed class LinkProblem
    {
        public string Text;
        public bool IsWarning;
        public Object What;
        /// <summary>The words on the remedy's button, and what it does; null when there is none.</summary>
        public string Remedy;
        public Action Apply;

        public override string ToString() => Remedy != null ? $"{Text} [{Remedy}]" : Text;
    }

    /// <summary>
    /// What is wrong in one list (plan of Phase 5, §5.4): the channel hubs', the shares', the maps',
    /// the sources', the ranges' and the connection's problems, and the hub's routes that name this scene.
    /// </summary>
    public static class LinkProblems
    {
        // The words of ControlChannelHub: a row by its number, a name asked for and not there.
        private static readonly Regex s_row = new(@"^Row (\d+): '(.*)' is not a valid channel name", RegexOptions.CultureInvariant);
        private static readonly Regex s_asked = new(@"^Channel '(.*)' asked for by '", RegexOptions.CultureInvariant);

        private static readonly Regex s_unbound = new(@"^Channel '(.*)'(: no hub on this object| is not declared by )", RegexOptions.CultureInvariant);

        /// <summary>
        /// True when a component says that its channel is not there and it is: in Edit Mode a component that woke
        /// before its channel hub (after the scripts are reloaded, say) keeps what it found until the scene changes.
        /// </summary>
        private static bool IsOld(Component c, string problem) =>
            s_unbound.Match(problem) is { Success: true } asked && ControlChannelHub.TryFind(c.transform, asked.Groups[1].Value, out _, out _);

        public static List<LinkProblem> Of(LinkSceneModel m, LinkHubWatch hub)
        {
            List<LinkProblem> found = new();
            foreach (ControlChannelHub h in m.Hubs) OfHub(m, h, found);
            foreach (LinkChannelShares s in m.Shares) OfShares(m, s, found);
            foreach (LinkFieldRanges r in m.Ranges)
                foreach (string p in r.Problems)
                    found.Add(new LinkProblem { Text = $"{r.name}, ranges: {p}", What = r });
            foreach (LinkGraphMap map in m.Maps) OfMap(m, map, found);
            foreach (ChannelOperation op in m.Operations)
                if (op is not LinkGraphMap)
                    foreach (string p in op.Problems)
                        if (!IsOld(op, p)) found.Add(new LinkProblem { Text = $"{op.name}: {p}", What = op });
            foreach (ChannelSource s in m.Sources)
                if (s.Problem is { Length: > 0 } p && !IsOld(s, p))
                    found.Add(new LinkProblem { Text = $"{s.name}: {p}", What = s });
            foreach (StreamPool pool in m.Pools)
                if (pool.Problem is { Length: > 0 } p && !IsOld(pool, p))
                    found.Add(new LinkProblem { Text = $"{pool.name}: {p}", What = pool });
            OfConnection(m, hub, found);
            if (hub != null && hub.IsConnected) OfRoutes(m, hub.View, found);
            return found;
        }

        private static void OfHub(LinkSceneModel m, ControlChannelHub h, List<LinkProblem> found)
        {
            foreach (string p in h.Problems)
            {
                LinkProblem problem = new() { Text = $"{h.name}: {p}", What = h };
                if (s_row.Match(p) is { Success: true } row && string.IsNullOrWhiteSpace(row.Groups[2].Value))
                {
                    int at = int.Parse(row.Groups[1].Value) - 1;
                    string name = LinkSceneActions.FreeChannelName(h, "channel");
                    problem.Text = $"{h.name}: row {at + 1} has no name.";
                    problem.Remedy = $"Name it '{name}'";
                    problem.Apply = () => LinkSceneActions.RenameRow(h, at, name);
                }
                else if (s_asked.Match(p) is { Success: true } asked && !StillAsked(m, asked.Groups[1].Value))
                {
                    // The channel hub keeps what it was asked for until it is built again.
                    problem.Text += " Nothing the window knows in the scene asks for it now, so this may be old.";
                    problem.IsWarning = true;
                    problem.Remedy = "Look again";
                    problem.Apply = h.MarkChanged;
                }
                found.Add(problem);
            }
        }

        private static bool StillAsked(LinkSceneModel m, string name)
        {
            bool Missing(Component c, string asked) => asked == name && !ControlChannelHub.TryFind(c.transform, asked, out _, out _);
            foreach (ChannelSource s in m.Sources) if (Missing(s, s.ChannelName)) return true;
            foreach (StreamPool p in m.Pools) if (Missing(p, p.ChannelName)) return true;
            foreach (LinkChannelShares s in m.Shares)
                foreach (LinkChannelShares.Row r in s.Rows)
                    if (Missing(s, r.channel)) return true;
            foreach (ChannelOperation op in m.Operations)
            {
                foreach (string n in op.InputNames) if (Missing(op, n)) return true;
                foreach (string n in op.OutputNames) if (Missing(op, n)) return true;
            }
            return false;
        }

        private static void OfShares(LinkSceneModel m, LinkChannelShares s, List<LinkProblem> found)
        {
            foreach ((string text, int row) in LinkShareProblems.Of(s))
            {
                LinkProblem p = new() { Text = $"{s.name}, shares: {text}", What = s };
                if (row < 0)
                {
                    p.Remedy = "Add a connection";
                    p.Apply = () => LinkSceneActions.AddConnection(s.gameObject);
                }
                else if (string.IsNullOrWhiteSpace(s.Rows[row].channel))
                {
                    string next = s.NewRow().channel;
                    if (next.Length > 0)
                    {
                        p.Remedy = $"Share '{next}'";
                        p.Apply = () => LinkSceneActions.SetShareChannel(s, row, next);
                    }
                    else
                    {
                        p.Remedy = "Remove the row";
                        p.Apply = () => LinkSceneActions.RemoveShare(s, row);
                    }
                }
                else if (s.Rows[row].access == 0)
                {
                    p.Remedy = "Readable";
                    p.Apply = () => LinkSceneActions.SetAccess(s, row, LinkShareAccess.Readable);
                }
                found.Add(p);
            }
        }

        private static void OfMap(LinkSceneModel m, LinkGraphMap map, List<LinkProblem> found)
        {
            bool noGraph = map.GraphAsset == null && map.GraphFile == null && map.Compiled == null;
            foreach (string p in map.Problems)
            {
                if (p.StartsWith("The graph has", StringComparison.Ordinal)) continue;
                LinkProblem problem = new() { Text = $"{map.name}: {p}", What = map };
                if (noGraph && map.IsBound && p.StartsWith("No graph", StringComparison.Ordinal))
                {
                    problem.Remedy = "New graph";
                    problem.Apply = () => LinkSceneActions.NewGraph(map, null, true);
                }
                found.Add(problem);
            }
            if (map.Compiled == null) return;
            foreach (LinkGraphError e in map.GraphErrors)
                found.Add(new LinkProblem { Text = $"{map.name}, graph: {e.Line}", IsWarning = e.IsWarning, What = map });
        }

        private static void OfConnection(LinkSceneModel m, LinkHubWatch hub, List<LinkProblem> found)
        {
            LinkConnection c = m.Connection;
            if (c == null) return; // the shares say so when they need one
            if (m.Connections.Count > 1)
                found.Add(new LinkProblem { Text = $"The scene has {m.Connections.Count} Link connections; this window follows '{c.name}'.", IsWarning = true, What = c });
            if (Application.isPlaying && !c.Client.IsConnected)
                found.Add(new LinkProblem { Text = $"{c.name}: the scene is not connected to a hub. {c.Client.LastProblem}".TrimEnd(), What = c });
            if (hub == null || !hub.IsConnected || c.Hub == LinkConnection.HubChoice.ByName) return;
            // Where the scene goes, and where the hub this window reads is.
            string here = hub.Address;
            bool first = c.Hub == LinkConnection.HubChoice.FirstFound;
            bool same = first
                ? hub.Client.Found is LinkHubFound.OnThisMachine or LinkHubFound.OnTheNetwork || here == "127.0.0.1:" + LinkProtocol.DefaultPort
                : LinkHubAddress.TryParse(c.Address, out LinkHubAddress a) && $"{a.Host}:{a.Port}" == here;
            if (here.StartsWith("memory", StringComparison.Ordinal) || same) return;
            found.Add(new LinkProblem
            {
                Text = first
                    ? $"{c.name}: the scene takes the first hub found, and looks on this machine at port {LinkProtocol.DefaultPort} only; this hub is at {here}."
                    : $"{c.name}: the scene connects to {c.Address}, and this hub is at {here}.",
                What = c,
                Remedy = $"Use {here}",
                Apply = () => LinkSceneActions.SetAddress(c, here)
            });
        }

        private static void OfRoutes(LinkSceneModel m, LinkHubView view, List<LinkProblem> found)
        {
            foreach (LinkRouteInfo r in view.Routes)
            {
                if (!r.On || !m.IsThisScene(r.FromOwner) && !m.IsThisScene(r.ToOwner)) continue;
                // A route that waits for the scene while it does not play is as it should be.
                if (!r.IsWaiting || Application.isPlaying)
                    foreach (string line in Lines(r.Errors)) found.Add(new LinkProblem { Text = $"Route '{r.Name}': {line}" });
                foreach (string line in Lines(r.Warnings)) found.Add(new LinkProblem { Text = $"Route '{r.Name}': {line}", IsWarning = true });
                foreach (LinkProblem p in OfEnd(m, r.Name, r.FromOwner, r.FromChannel, true)) found.Add(p);
                foreach (LinkProblem p in OfEnd(m, r.Name, r.ToOwner, r.ToChannel, false)) found.Add(p);
            }
        }

        public static string[] Lines(string text) => string.IsNullOrEmpty(text) ? Array.Empty<string>() : text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        /// <summary>
        /// What the open scene lacks for an end of a route that is its own: the channel not there, not
        /// shared, or shared without the access the end needs. The same for the hub's routes and
        /// for those of a session read from its file (D14).
        /// </summary>
        public static IEnumerable<LinkProblem> OfEnd(LinkSceneModel m, string route, string owner, string channel, bool from)
        {
            if (!m.IsThisScene(owner) || m.FindShared(channel) is { } shared && (from ? shared.HubReads : shared.HubWrites)) yield break;
            LinkShareAccess needs = from ? LinkShareAccess.Readable : LinkShareAccess.Writable;
            string word = from ? "readable" : "writable";
            if (m.FindShared(channel) is { } c)
            {
                LinkShareAccess with = c.Access | needs;
                yield return new LinkProblem
                {
                    Text = $"Route '{route}': the scene's '{channel}' is not {word}, which the route's {(from ? "source" : "destination")} needs.",
                    What = c.Shares,
                    Remedy = with == needs ? (from ? "Readable" : "Writable") : "Both",
                    Apply = () => LinkSceneActions.SetAccess(c.Shares, c.ShareRow, with)
                };
            }
            else if (m.Find(channel) is { IsShared: false } there)
                yield return new LinkProblem
                {
                    Text = $"Route '{route}': the scene's '{channel}' is not shared with the hub.",
                    What = there.Hub,
                    Remedy = $"Share, {word}",
                    Apply = () => LinkSceneActions.Share(m, there, needs)
                };
            else yield return new LinkProblem { Text = $"Route '{route}': the scene has no channel '{channel}'." };
        }
    }
}
