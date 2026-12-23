using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Json;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Graph.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>What a graph asset is to the route of the hub it was taken from or exported for.</summary>
    public enum LinkRouteGraphState
    {
        /// <summary>No asset for the route.</summary>
        None,
        /// <summary>The hub's graph is being asked for, to compare.</summary>
        Asking,
        Same,
        HubDiffers,
        ChangedHere,
        /// <summary>Changed here and written for the hub, which has not taken it.</summary>
        Exported,
        BothChanged
    }

    /// <summary>
    /// What a graph asset remembers of its route, in its importer's user data, so that it follows
    /// the asset: the route, the revision of the hub's graph when the two were last compared by a
    /// click, and marks of the graph as it was taken and as it was exported.
    /// </summary>
    public sealed class LinkRouteMemory
    {
        public string Hub = "", Route = "", Taken = "", Exported = "";
        public long Revision;

        public static LinkRouteMemory Of(string assetPath)
        {
            string text = AssetImporter.GetAtPath(assetPath) is { } importer ? importer.userData : null;
            if (string.IsNullOrEmpty(text) || !JsonText.TryParse(text, out object json, out _) || json is not JsonObject o || o["link"] is not JsonObject m) return null;
            return new LinkRouteMemory
            {
                Hub = m["hub"] as string ?? "",
                Route = m["route"] as string ?? "",
                Taken = m["taken"] as string ?? "",
                Exported = m["exported"] as string ?? "",
                Revision = m["revision"] is double r ? (long)r : 0
            };
        }

        public void Keep(string assetPath)
        {
            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            importer.userData = JsonText.Write(new JsonObject
            {
                ["link"] = new JsonObject { ["hub"] = Hub, ["route"] = Route, ["revision"] = (double)Revision, ["taken"] = Taken, ["exported"] = Exported }
            });
            importer.SaveAndReimport();
        }
    }

    /// <summary>
    /// A route's graph between the hub and this project (Docs/Link/Design.md §26): taken from the hub into a
    /// <c>.linkgraph</c> beside the scene, and written as the file the hub's window offers to the
    /// route, or sent to the route when the hub's user allows it. The calls are <c>graph</c> and
    /// <c>set-graph</c> (Channels.md §4.1).
    /// </summary>
    public sealed class LinkRouteGraphs
    {
        private sealed class Told
        {
            public long Revision;
            public string Mark;
        }

        private readonly LinkHubWatch _hub;
        private readonly Dictionary<string, Told> _told = new();

        public LinkRouteGraphs(LinkHubWatch hub) => _hub = hub;

        // ------------------------------------------------------------------ the hub's graph

        /// <summary>Asks the hub for a route's graph; answers with the graph, or with why there is none.</summary>
        public void Ask(LinkRouteInfo route, Action<LinkGraphFile, string> done)
        {
            _hub.View.Feed.Call("routes/" + route.Name.Replace('/', '-'), "graph", result =>
            {
                if (result.Status != LinkCommandStatus.Done) done(null, $"The hub did not give the graph of '{route.Name}': {(string.IsNullOrEmpty(result.Text) ? result.Reason.ToString() : result.Text)}.");
                else if (!LinkGraphFile.TryParse(result.Value.AsText ?? "", LinkGraphChannelSchemas.Known, out LinkGraphFile file, out string problem)) done(null, $"The graph of '{route.Name}' cannot be read: {problem}.");
                else
                {
                    _told[route.Name] = new Told { Revision = route.Revision, Mark = MarkOf(file.Graph) };
                    done(file, null);
                }
            });
        }

        /// <summary>The most bytes of a text in a frame (Protocol.md §4).</summary>
        private const int LongestText = 65535;

        /// <summary>
        /// Saves an asset's graph and sends it to a route, in place of the graph the hub has at the
        /// revision <paramref name="route"/> tells; answers with null once the hub works it, or with
        /// why it does not.
        /// </summary>
        public void Send(string assetPath, LinkRouteInfo route, Action<string> done)
        {
            LinkGraphFile file = Saved(assetPath, route.Name);
            string text = file.ToText();
            if (System.Text.Encoding.UTF8.GetByteCount(text) > LongestText)
            {
                done($"The graph of '{route.Name}' is too long to be sent: export it, and import it in the hub's window.");
                return;
            }
            string mark = MarkOfAsset(assetPath);
            _hub.View.Feed.Call("routes/" + route.Name.Replace('/', '-'), "set-graph", result =>
            {
                if (result.Status != LinkCommandStatus.Done)
                {
                    done($"The hub did not take the graph of '{route.Name}': {(string.IsNullOrEmpty(result.Text) ? result.Reason.ToString() : result.Text)}.");
                    return;
                }
                LinkRouteMemory m = LinkRouteMemory.Of(assetPath) ?? new LinkRouteMemory();
                (m.Hub, m.Route, m.Revision, m.Taken, m.Exported) = (_hub.Client?.HubName ?? "", route.Name, result.Value.AsLong, mark, "");
                m.Keep(assetPath);
                done(null);
            }, LinkValue.Of(text), LinkValue.Of(route.Revision));
        }

        /// <summary>Saves an asset's graph; the graph as the file of a route.</summary>
        private static LinkGraphFile Saved(string assetPath, string route)
        {
            LinkMappingGraphs.Save(assetPath);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(assetPath);
            if (asset == null || !asset.TryRead(out _, out LinkGraphFile graph, out _) || graph == null) throw new InvalidOperationException($"'{assetPath}' holds no graph for the hub.");
            graph.Name = route;
            return graph;
        }

        /// <summary>The mark of the hub's graph of a route, asked for once a revision; null until it is told.</summary>
        private string HubMark(LinkRouteInfo route)
        {
            if (_told.TryGetValue(route.Name, out Told t) && t.Revision == route.Revision) return t.Mark;
            _told[route.Name] = new Told { Revision = route.Revision };
            Ask(route, (_, _) => { });
            return null;
        }

        /// <summary>Forgets what the hub told; when it is another hub, or gone.</summary>
        public void Forget() => _told.Clear();

        // ------------------------------------------------------------------ the asset

        /// <summary>
        /// The asset of a route: one that remembers it, among the graphs of the scene's maps and
        /// those beside the scene. Not looked for elsewhere: another scene's route may have its name.
        /// </summary>
        public static string AssetOf(LinkSceneModel m, string route, string folder)
        {
            foreach (LinkGraphMap map in m.Maps)
                if (map.GraphAsset != null && AssetDatabase.GetAssetPath(map.GraphAsset) is { Length: > 0 } used && LinkRouteMemory.Of(used)?.Route == route)
                    return used;
            if (!Directory.Exists(folder)) return null;
            foreach (string file in Directory.GetFiles(folder, "*." + LinkMappingGraph.Extension))
            {
                string path = file.Replace('\\', '/');
                if (LinkRouteMemory.Of(path)?.Route == route) return path;
            }
            return null;
        }

        private static readonly Dictionary<string, (string text, string mark)> s_marks = new();

        /// <summary>The mark of an asset's graph as it was last saved.</summary>
        public static string MarkOfAsset(string assetPath)
        {
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(assetPath);
            if (asset == null) return "";
            if (s_marks.TryGetValue(assetPath, out (string text, string mark) known) && ReferenceEquals(known.text, asset.Text)) return known.mark;
            string mark = asset.TryRead(out LinkGraph graph, out _, out _) ? MarkOf(graph) : "";
            s_marks[assetPath] = (asset.Text, mark);
            return mark;
        }

        /// <summary>A short text equal for two graphs of the same nodes, options, values and wires, wherever the nodes are and in whatever order.</summary>
        public static string MarkOf(LinkGraph graph) => Hash128.Compute(graph.Canonical()).ToString();

        public LinkRouteGraphState StateOf(LinkRouteInfo route, string assetPath)
        {
            if (assetPath == null || LinkRouteMemory.Of(assetPath) is not { } m) return LinkRouteGraphState.None;
            string mark = MarkOfAsset(assetPath);
            if (route.Revision == m.Revision)
                return mark == m.Exported ? LinkRouteGraphState.Exported : mark == m.Taken ? LinkRouteGraphState.Same : LinkRouteGraphState.ChangedHere;
            string hub = HubMark(route);
            return hub == null ? LinkRouteGraphState.Asking
                : hub == mark ? LinkRouteGraphState.Same
                : mark == m.Taken || mark == m.Exported ? LinkRouteGraphState.HubDiffers
                : LinkRouteGraphState.BothChanged;
        }

        public static string Words(LinkRouteGraphState s) => s switch
        {
            LinkRouteGraphState.Asking => "comparing…",
            LinkRouteGraphState.Same => "graph as in the hub",
            LinkRouteGraphState.HubDiffers => "hub's graph differs",
            LinkRouteGraphState.ChangedHere => "changed here",
            LinkRouteGraphState.Exported => "exported: Import it beside the route in the hub's window",
            LinkRouteGraphState.BothChanged => "changed here and in the hub",
            _ => ""
        };

        /// <summary>
        /// Puts a graph the hub gave in the route's asset, made in <paramref name="folder"/> or, when
        /// there is one, changed in place (<see cref="LinkMappingGraphs.Rewrite"/>); the asset's path.
        /// </summary>
        public static string Take(LinkRouteInfo route, LinkGraphFile file, string assetPath, string folder, string hubName)
        {
            if (assetPath == null)
            {
                string name = route.Name;
                foreach (char c in "/\\:*?\"<>|") name = name.Replace(c, '-');
                assetPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.{LinkMappingGraph.Extension}");
                LinkGraphConvert.Build(file, assetPath);
            }
            else LinkMappingGraphs.Rewrite(assetPath, file, "Get Graph");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            new LinkRouteMemory { Hub = hubName ?? "", Route = route.Name, Revision = route.Revision, Taken = MarkOfAsset(assetPath) }.Keep(assetPath);
            return assetPath;
        }

        // ------------------------------------------------------------------ the file for the hub

        /// <summary>The file of a route's name (Graphs.md §2), which the hub's window offers beside the route.</summary>
        public static string FileOf(string route, string folder = null) =>
            Path.Combine(folder ?? LinkHubProcess.GraphsFolder, route.Replace('/', '-').Replace('\\', '-').Replace(':', '-') + LinkMappingGraphs.FileExtension);

        /// <summary>True when an export would write over a graph that this asset did not write.</summary>
        public static bool ReplacesAnother(string assetPath, string file)
        {
            if (!File.Exists(file)) return false;
            if (!LinkGraphFile.TryParse(File.ReadAllText(file), LinkGraphChannelSchemas.Known, out LinkGraphFile there, out _)) return true;
            string mark = MarkOf(there.Graph);
            LinkRouteMemory m = LinkRouteMemory.Of(assetPath);
            return mark != MarkOfAsset(assetPath) && mark != m?.Exported && mark != m?.Taken;
        }

        /// <summary>Saves an asset's graph and writes it as the file of a route; <paramref name="known"/> is the route when the hub has it.</summary>
        public static void Export(string assetPath, string route, LinkRouteInfo known, string file)
        {
            LinkGraphFile graph = Saved(assetPath, route);
            Directory.CreateDirectory(Path.GetDirectoryName(file) ?? ".");
            File.WriteAllText(file, graph.ToText() + "\n");
            LinkRouteMemory m = LinkRouteMemory.Of(assetPath) ?? new LinkRouteMemory();
            m.Route = route;
            m.Exported = MarkOfAsset(assetPath);
            if (known != null) m.Revision = known.Revision;
            m.Keep(assetPath);
        }
    }
}
