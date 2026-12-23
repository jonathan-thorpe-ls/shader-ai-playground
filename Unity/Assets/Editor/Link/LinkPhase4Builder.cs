using System.Collections.Generic;
using System.IO;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Json;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Graph.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.Link.Demos.Editor.LinkDemoUtility;
using P1 = Sonosthesia.Link.Demos.Editor.LinkPhase1Builder;
using P3 = Sonosthesia.Link.Demos.Editor.LinkPhase3Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Demos.Editor
{
    /// <summary>
    /// The scenes of Link Phase 4, mapping graphs (plan §5.12), with their graphs and hub sessions.
    /// Each scene works its graph itself with a <see cref="LinkGraphMap"/>, the graph an asset made
    /// by importing a graph file, so that it plays with no hub; and shares its channels with the
    /// hub, whose session holds a route with the same graph. Scenes 1 to 3 hand the graph to the
    /// hub when a route reads their source (<see cref="LinkGraphHandOver"/>); scene 4 works it in
    /// both places at once and draws the difference. The graph files go to <c>Link/Graphs</c>, as
    /// the editor exports them, and the sessions to <c>Link/Sessions</c>.
    /// </summary>
    public static class LinkPhase4Builder
    {
        public const string Menu = "Sonosthesia/Link/Phase 4/";
        public const string Phase = "Phase4";

        public const string StrikeEnvelopes = "1 Strike Envelopes";
        public const string TrackedTouch = "2 Tracked Touch";
        public const string CurvesAndRanges = "3 Curves And Ranges";
        public const string OneGraphTwoPlaces = "4 One Graph Two Places";

        public static readonly string[] SceneNames = { StrikeEnvelopes, TrackedTouch, CurvesAndRanges, OneGraphTwoPlaces };

        public static string ScenePath(string name) => $"{SceneRoot}/{Phase}/{name}.unity";
        public static string SessionPath(string name) => P3.SessionPath(name);
        public static string GraphAssetFolder => $"{SceneRoot}/{Phase}/Graphs";
        public static string GraphAssetPath(string graph) => $"{GraphAssetFolder}/{graph}.{LinkMappingGraph.Extension}";
        public static string GraphFilePath(string graph) => Path.Combine(LinkMappingGraphs.GraphsFolder, graph + LinkMappingGraphs.FileExtension);

        // The graphs, by name: the name of the file in Link/Graphs and of the asset in Phase4/Graphs.
        public const string StrikeGlowGraph = "strike glow";
        public const string TouchLevelGraph = "touch level";
        public const string PadGlowGraph = "pad glow";
        public const string PadCentredGraph = "pad centred";
        public const string PadEchoGraph = "pad echo";

        public static readonly string[] GraphNames = { StrikeGlowGraph, TouchLevelGraph, PadGlowGraph, PadCentredGraph, PadEchoGraph };

        // The clients, as the hub names them, and the channels and routes.
        public const string StrikeClient = "Strike Envelopes";
        public const string TouchClient = "Tracked Touch";
        public const string CurvesClient = "Curves And Ranges";
        public const string TwoPlacesClient = "One Graph Two Places";

        public const string StrikeChannel = "strike";
        public const string GlowChannel = "glow";
        public const string TouchChannel = "touch";
        public const string PadChannel = "pad";
        public const string RawPadChannel = "pad-raw";
        public const string CentredChannel = "centred";
        public const string CentredGlowChannel = "glow-b";
        public const string SceneEchoChannel = "scene-echo";
        public const string HubEchoChannel = "hub-echo";

        public const string StrikeRoute = "strike glow";
        public const string TouchRoute = "touch level";
        public const string PadRoute = "pad glow";
        public const string CentredRoute = "centred glow";
        public const string EchoRoute = "pad echo";

        /// <summary>The longest a destination stream outlives its source, in the scenes and in the sessions.</summary>
        public const float Tail = 10f;
        public const int Tick = 100;

        // ---------------------------------------------------------------- the graphs

        /// <summary>
        /// A strike drawn as a glow (scene 1): an <i>Envelope</i> of stages whose amplitude is the
        /// impulse and whose time is the mass, so that a heavy ball's glow lasts longer; the tint
        /// from the impulse through a gradient, the size from the mass by its declared range.
        /// </summary>
        public const string StrikeGlow = @"{
  ""nodes"": [
    { ""id"": ""source"", ""type"": ""source"" },
    { ""id"": ""stream"", ""type"": ""stream"" },
    { ""id"": ""impulse"", ""type"": ""remap"", ""options"": { ""in"": [0, 8], ""out"": [0, 1], ""clamp"": true } },
    { ""id"": ""tint"", ""type"": ""gradient"", ""options"": { ""stops"": [[0, 0.25, 0.45, 1, 1], [0.5, 0.85, 0.45, 0.95, 1], [1, 1, 0.8, 0.35, 1]] } },
    { ""id"": ""amplitude"", ""type"": ""remap"", ""options"": { ""in"": [0, 8], ""out"": [0.35, 1], ""clamp"": true } },
    { ""id"": ""time"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0.5, 2.5], ""clamp"": true } },
    { ""id"": ""envelope"", ""type"": ""envelope"", ""options"": { ""attack"": 0.03, ""decay"": 0.25, ""sustain"": 0.45, ""hold"": 0.15, ""release"": 1.2, ""releaseEase"": ""outQuad"" } },
    { ""id"": ""size"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0.25, 0.7], ""clamp"": true } },
    { ""id"": ""destination"", ""type"": ""destination"" }
  ],
  ""wires"": [
    { ""from"": ""source.point"", ""to"": ""destination.where"" },
    { ""from"": ""source.impulse"", ""to"": ""impulse.value"" },
    { ""from"": ""impulse.value"", ""to"": ""tint.value"" },
    { ""from"": ""tint.value"", ""to"": ""destination.tint"" },
    { ""from"": ""source.impulse"", ""to"": ""amplitude.value"" },
    { ""from"": ""amplitude.value"", ""to"": ""envelope.amplitude"" },
    { ""from"": ""source.mass"", ""to"": ""time.value"" },
    { ""from"": ""time.value"", ""to"": ""envelope.time"" },
    { ""from"": ""envelope.value"", ""to"": ""destination.level"" },
    { ""from"": ""source.mass"", ""to"": ""size.value"" },
    { ""from"": ""size.value"", ""to"": ""destination.size"" }
  ]
}";

        /// <summary>
        /// A touch drawn as a level that follows it (scene 2): a <i>Tracked Envelope</i> whose
        /// amplitude is the approach speed, modulated by the depth while the finger stays, and
        /// whose release is long for a slow parting and short for a fast one; the glow on the
        /// volume's floor under the finger (vectors multiplied and added), tinted and sized by it.
        /// </summary>
        public static string TouchLevel => @"{
  ""nodes"": [
    { ""id"": ""source"", ""type"": ""source"" },
    { ""id"": ""flat"", ""type"": ""constant"", ""options"": { ""type"": ""vector3"", ""value"": [1, 0, 1] } },
    { ""id"": ""floor"", ""type"": ""constant"", ""options"": { ""type"": ""vector3"", ""value"": " + Vector(TouchFloor) + @" } },
    { ""id"": ""under"", ""type"": ""multiply"", ""options"": { ""type"": ""vector3"" } },
    { ""id"": ""where"", ""type"": ""add"", ""options"": { ""type"": ""vector3"" } },
    { ""id"": ""approach"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0.35, 1], ""clamp"": true } },
    { ""id"": ""depth"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0.7, 1.3], ""clamp"": true } },
    { ""id"": ""parting"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [3, 0.3], ""clamp"": true } },
    { ""id"": ""envelope"", ""type"": ""trackedEnvelope"", ""options"": { ""attack"": 0.08, ""decay"": 0.3, ""sustain"": 0.65, ""release"": 0.8, ""releaseEase"": ""outQuad"" } },
    { ""id"": ""tint"", ""type"": ""gradient"", ""options"": { ""stops"": [[0, 0.1, 0.2, 0.6, 1], [0.6, 0.2, 0.85, 0.9, 1], [1, 0.95, 1, 0.9, 1]] } },
    { ""id"": ""size"", ""type"": ""remap"", ""options"": { ""in"": [0, 1.3], ""out"": [0.12, 0.5], ""clamp"": true } },
    { ""id"": ""destination"", ""type"": ""destination"" }
  ],
  ""wires"": [
    { ""from"": ""source.position"", ""to"": ""under.a"" },
    { ""from"": ""flat.value"", ""to"": ""under.b"" },
    { ""from"": ""under.value"", ""to"": ""where.a"" },
    { ""from"": ""floor.value"", ""to"": ""where.b"" },
    { ""from"": ""where.value"", ""to"": ""destination.where"" },
    { ""from"": ""source.approachSpeed"", ""to"": ""approach.value"" },
    { ""from"": ""approach.value"", ""to"": ""envelope.amplitude"" },
    { ""from"": ""source.depth"", ""to"": ""depth.value"" },
    { ""from"": ""depth.value"", ""to"": ""envelope.modulation"" },
    { ""from"": ""source.partSpeed"", ""to"": ""parting.value"" },
    { ""from"": ""parting.value"", ""to"": ""envelope.releaseTime"" },
    { ""from"": ""envelope.value"", ""to"": ""destination.level"" },
    { ""from"": ""envelope.weight"", ""to"": ""tint.value"" },
    { ""from"": ""tint.value"", ""to"": ""destination.tint"" },
    { ""from"": ""envelope.value"", ""to"": ""size.value"" },
    { ""from"": ""size.value"", ""to"": ""destination.size"" }
  ]
}";

        /// <summary>
        /// A pad drawn as a glow (scene 3): its position split, across through a curve of keys
        /// into a size, along through a gradient into a tint, each remap taking the range the
        /// schema declares; its speed through a One Euro filter into a level; its world split and
        /// joined again a little above the pad.
        /// </summary>
        public const string PadGlow = @"{
  ""nodes"": [
    { ""id"": ""source"", ""type"": ""source"" },
    { ""id"": ""position"", ""type"": ""split"", ""options"": { ""type"": ""vector2"" } },
    { ""id"": ""across"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0, 1], ""clamp"": true } },
    { ""id"": ""size"", ""type"": ""curve"", ""options"": { ""in"": [0, 1], ""out"": [0.08, 0.45], ""clamp"": true, ""shape"": ""keys"",
      ""keys"": [ { ""t"": 0, ""v"": 0, ""to"": ""smooth"" }, { ""t"": 0.5, ""v"": 1, ""to"": ""smooth"" }, { ""t"": 1, ""v"": 0.2 } ] } },
    { ""id"": ""along"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0, 1], ""clamp"": true } },
    { ""id"": ""tint"", ""type"": ""gradient"", ""options"": { ""stops"": [[0, 0.2, 0.5, 1, 1], [0.5, 0.75, 0.35, 1, 1], [1, 1, 0.6, 0.25, 1]] } },
    { ""id"": ""speed"", ""type"": ""remap"", ""options"": { ""in"": ""declared"", ""out"": [0.3, 1], ""clamp"": true } },
    { ""id"": ""level"", ""type"": ""oneEuro"", ""options"": { ""minCutoff"": 1.5, ""beta"": 0.3 } },
    { ""id"": ""world"", ""type"": ""split"", ""options"": { ""type"": ""vector3"" } },
    { ""id"": ""lift"", ""type"": ""add"", ""inputs"": { ""b"": 0.03 } },
    { ""id"": ""where"", ""type"": ""combine"", ""options"": { ""type"": ""vector3"" } },
    { ""id"": ""destination"", ""type"": ""destination"" }
  ],
  ""wires"": [
    { ""from"": ""source.position"", ""to"": ""position.value"" },
    { ""from"": ""position.x"", ""to"": ""across.value"" },
    { ""from"": ""across.value"", ""to"": ""size.value"" },
    { ""from"": ""size.value"", ""to"": ""destination.size"" },
    { ""from"": ""position.y"", ""to"": ""along.value"" },
    { ""from"": ""along.value"", ""to"": ""tint.value"" },
    { ""from"": ""tint.value"", ""to"": ""destination.tint"" },
    { ""from"": ""source.speed"", ""to"": ""speed.value"" },
    { ""from"": ""speed.value"", ""to"": ""level.value"" },
    { ""from"": ""level.value"", ""to"": ""destination.level"" },
    { ""from"": ""source.world"", ""to"": ""world.value"" },
    { ""from"": ""world.x"", ""to"": ""where.x"" },
    { ""from"": ""world.y"", ""to"": ""lift.a"" },
    { ""from"": ""lift.value"", ""to"": ""where.y"" },
    { ""from"": ""world.z"", ""to"": ""where.z"" },
    { ""from"": ""where.value"", ""to"": ""destination.where"" }
  ]
}";

        /// <summary>
        /// A pad of <c>pointer</c> turned into <c>centredPointer</c> (scene 3): positions from -1 to
        /// 1 around the middle (doubled, less 1), the speed doubled; so the second pad declares other ranges.
        /// </summary>
        public const string PadCentred = @"{
  ""nodes"": [
    { ""id"": ""source"", ""type"": ""source"" },
    { ""id"": ""startTwice"", ""type"": ""multiply"", ""options"": { ""type"": ""vector2"" }, ""inputs"": { ""b"": 2 } },
    { ""id"": ""start"", ""type"": ""add"", ""options"": { ""type"": ""vector2"" }, ""inputs"": { ""b"": -1 } },
    { ""id"": ""positionTwice"", ""type"": ""multiply"", ""options"": { ""type"": ""vector2"" }, ""inputs"": { ""b"": 2 } },
    { ""id"": ""position"", ""type"": ""add"", ""options"": { ""type"": ""vector2"" }, ""inputs"": { ""b"": -1 } },
    { ""id"": ""speed"", ""type"": ""multiply"", ""inputs"": { ""b"": 2 } },
    { ""id"": ""destination"", ""type"": ""destination"" }
  ],
  ""wires"": [
    { ""from"": ""source.source"", ""to"": ""destination.source"" },
    { ""from"": ""source.pointer"", ""to"": ""destination.pointer"" },
    { ""from"": ""source.startPosition"", ""to"": ""startTwice.a"" },
    { ""from"": ""startTwice.value"", ""to"": ""start.a"" },
    { ""from"": ""start.value"", ""to"": ""destination.startPosition"" },
    { ""from"": ""source.startWorld"", ""to"": ""destination.startWorld"" },
    { ""from"": ""source.position"", ""to"": ""positionTwice.a"" },
    { ""from"": ""positionTwice.value"", ""to"": ""position.a"" },
    { ""from"": ""position.value"", ""to"": ""destination.position"" },
    { ""from"": ""source.world"", ""to"": ""destination.world"" },
    { ""from"": ""source.speed"", ""to"": ""speed.a"" },
    { ""from"": ""speed.value"", ""to"": ""destination.speed"" },
    { ""from"": ""source.pressure"", ""to"": ""destination.pressure"" }
  ]
}";

        /// <summary>
        /// A pad echoed (scene 4): the pointer's fields copied, its speed smoothed, its pressure
        /// through a <i>Tracked Envelope</i> that follows it and is modulated by the speed, so that
        /// the echo outlives the stroke by its release.
        /// </summary>
        public const string PadEcho = @"{
  ""nodes"": [
    { ""id"": ""source"", ""type"": ""source"" },
    { ""id"": ""speed"", ""type"": ""smooth"", ""options"": { ""rise"": 0.05, ""fall"": 0.3 } },
    { ""id"": ""modulation"", ""type"": ""remap"", ""options"": { ""in"": [0, 4], ""out"": [0.7, 1.3], ""clamp"": true } },
    { ""id"": ""pressure"", ""type"": ""trackedEnvelope"", ""options"": { ""attack"": 0.15, ""decay"": 0.3, ""sustain"": 0.6, ""release"": 0.8, ""track"": true } },
    { ""id"": ""destination"", ""type"": ""destination"" }
  ],
  ""wires"": [
    { ""from"": ""source.source"", ""to"": ""destination.source"" },
    { ""from"": ""source.pointer"", ""to"": ""destination.pointer"" },
    { ""from"": ""source.startPosition"", ""to"": ""destination.startPosition"" },
    { ""from"": ""source.startWorld"", ""to"": ""destination.startWorld"" },
    { ""from"": ""source.position"", ""to"": ""destination.position"" },
    { ""from"": ""source.world"", ""to"": ""destination.world"" },
    { ""from"": ""source.speed"", ""to"": ""speed.value"" },
    { ""from"": ""speed.value"", ""to"": ""destination.speed"" },
    { ""from"": ""speed.value"", ""to"": ""modulation.value"" },
    { ""from"": ""source.pressure"", ""to"": ""pressure.amplitude"" },
    { ""from"": ""modulation.value"", ""to"": ""pressure.modulation"" },
    { ""from"": ""pressure.value"", ""to"": ""destination.pressure"" }
  ]
}";

        private static string Vector(Vector3 v) =>
            $"[{v.x.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {v.y.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {v.z.ToString(System.Globalization.CultureInfo.InvariantCulture)}]";

        /// <summary>
        /// Makes a graph: its file is imported into a <c>.linkgraph</c> asset of the scene folder
        /// (the editor lays it out), and what the asset holds, as the editor exports it, is written
        /// to <c>Link/Graphs</c>: so the scene's map and the hub's route work the same file.
        /// </summary>
        public static LinkGraphAsset MakeGraph(string name, ChannelSchema from, ChannelSchema to, string graph)
        {
            LinkGraphFile file = new()
            {
                Name = name,
                From = LinkGraphChannelSchemas.Of(from),
                To = LinkGraphChannelSchemas.Of(to),
                Graph = LinkGraph.Parse(graph)
            };
            string scratch = Path.Combine(Path.GetTempPath(), "LinkPhase4", name + LinkMappingGraphs.FileExtension);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(scratch));
            File.WriteAllText(scratch, file.ToText() + "\n");
            Folder(Phase, "Graphs");
            string assetPath = GraphAssetPath(name);
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
            if (LinkMappingGraphs.Import(scratch, assetPath, out string problem) == null)
                throw new System.InvalidOperationException($"{name}: {problem}");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(assetPath);
            if (asset == null) throw new System.InvalidOperationException($"{assetPath} made no graph asset");
            foreach (string error in asset.Errors) Debug.LogError($"{assetPath}: {error}");
            System.IO.Directory.CreateDirectory(LinkMappingGraphs.GraphsFolder);
            File.WriteAllText(GraphFilePath(name), asset.Text.TrimEnd() + "\n");
            return asset;
        }

        /// <summary>The graph of a file of <c>Link/Graphs</c>.</summary>
        public static LinkGraphFile ReadGraphFile(string name)
        {
            if (!LinkGraphFile.TryParse(File.ReadAllText(GraphFilePath(name)), out LinkGraphFile file, out string problem))
                throw new System.InvalidOperationException($"{GraphFilePath(name)}: {problem}");
            return file;
        }

        // ---------------------------------------------------------------- sessions

        public readonly struct GraphRoute
        {
            public readonly string Name, FromOwner, FromChannel, ToOwner, ToChannel, Graph;
            public readonly ChannelSchema FromSchema, ToSchema;

            public GraphRoute(string name, string fromOwner, string fromChannel, ChannelSchema fromSchema, string toOwner, string toChannel, ChannelSchema toSchema, string graph)
            {
                Name = name;
                FromOwner = fromOwner;
                FromChannel = fromChannel;
                FromSchema = fromSchema;
                ToOwner = toOwner;
                ToChannel = toChannel;
                ToSchema = toSchema;
                Graph = graph;
            }
        }

        /// <summary>
        /// Writes a hub session of version 2 (Channels.md §7), each route holding the graph of its
        /// file in <c>Link/Graphs</c>, with its tick and tail, and each end's schema with its ranges.
        /// </summary>
        public static void WriteGraphSession(string path, string name, params GraphRoute[] routes)
        {
            List<object> list = new();
            foreach (GraphRoute r in routes)
            {
                list.Add(new JsonObject
                {
                    ["name"] = r.Name,
                    ["on"] = true,
                    ["from"] = new JsonObject { ["owner"] = r.FromOwner, ["channel"] = r.FromChannel, ["schema"] = LinkGraphChannelSchemas.Of(r.FromSchema).ToJson() },
                    ["to"] = new JsonObject { ["owner"] = r.ToOwner, ["channel"] = r.ToChannel, ["schema"] = LinkGraphChannelSchemas.Of(r.ToSchema).ToJson() },
                    ["graph"] = ReadGraphFile(r.Graph).Graph.ToJson(),
                    ["tick"] = (double)Tick,
                    ["tail"] = (double)Tail
                });
            }
            JsonObject session = new()
            {
                ["format"] = "sonosthesia-link-hub-session",
                ["version"] = 2.0,
                ["name"] = name,
                ["channels"] = new List<object>(),
                ["hubChannels"] = new List<object>(),
                ["noteOutputs"] = new List<object>(),
                ["routes"] = list
            };
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonText.Write(session, JsonStyle.Indented) + "\n");
        }

        private static string LoadSession(string name) =>
            $"Load the hub session '{name}' (Link/Sessions) in the hub: Open… in its window, or Link/hub.sh --session \"{name}\"";

        // ---------------------------------------------------------------- parts

        private static LinkGraphMap Map(Transform parent, string name, string input, string output, LinkGraphAsset graph)
        {
            GameObject o = new(name);
            o.transform.SetParent(parent, false);
            LinkGraphMap map = o.AddComponent<LinkGraphMap>();
            map.Configure(input, output, graph, 0.05f, Tail);
            return map;
        }

        private static LinkChannelShares Shares(LinkConnection connection, params LinkChannelShares.Row[] rows)
        {
            GameObject o = new("Channel Shares");
            o.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = o.AddComponent<LinkChannelShares>();
            shares.Configure(connection, rows);
            return shares;
        }

        private static TextMesh FlatLabel(string text, Vector3 at, float size, float tilt, string name = null)
        {
            TextMesh label = Label(text, at, size, TextAnchor.UpperLeft);
            if (name != null) label.name = name;
            label.transform.rotation = Quaternion.Euler(tilt, 0f, 0f);
            return label;
        }

        private static GameObject GlowPrefab(string folder, Material material)
        {
            GameObject glow = Shape(PrimitiveType.Cylinder, "Glow", material);
            Object.DestroyImmediate(glow.GetComponent<Collider>());
            glow.AddComponent<LinkGlowDot>().Configure(glow.GetComponent<Renderer>(), dimInTail: false);
            return Prefab(glow, folder, "Glow");
        }

        private static LinkLevelTrace Trace(string name, Material material, Vector3 at, Vector2 size, float top, string channel, string field, Color colour)
        {
            GameObject o = new(name);
            o.transform.position = at;
            LineRenderer line = o.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.widthMultiplier = 0.012f;
            line.startColor = line.endColor = colour;
            line.useWorldSpace = false;
            line.positionCount = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            LinkLevelTrace trace = o.AddComponent<LinkLevelTrace>();
            trace.Configure(channel, field, size, top);
            return trace;
        }

        /// <summary>A dark board behind a trace, with its axis.</summary>
        private static void Board(Transform parent, Material material, Vector3 at, Vector2 size)
        {
            GameObject board = Shape(PrimitiveType.Cube, "Board", material, parent);
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.position = at + new Vector3(size.x * 0.5f, size.y * 0.5f, 0.02f);
            board.transform.localScale = new Vector3(size.x + 0.1f, size.y + 0.1f, 0.01f);
        }

        // ---------------------------------------------------------------- 1 Strike Envelopes

        public static readonly Vector3 FloorSize = P3.FloorSize;
        public const float BallRadius = 0.08f, BallBounce = 0.55f, DropPeriod = 5f;
        /// <summary>The balls' masses in kilograms: the collision schema declares 0 to 2.</summary>
        public static readonly float[] BallMasses = { 0.2f, 0.6f, 1.0f, 1.5f, 2.0f };
        /// <summary>A strike's stream lasts a step or two: the glow outlives it by its envelope.</summary>
        public const float StrikeLength = 0.02f;

        public static readonly Vector3[] DropPlaces =
        {
            new(-1.1f, 0.9f, 0.3f), new(-0.5f, 0.7f, -0.3f), new(0.1f, 1.0f, 0.4f), new(0.7f, 0.8f, -0.2f), new(1.2f, 0.9f, 0.2f),
            new(-0.8f, 1.0f, -0.1f), new(0.4f, 0.75f, 0.1f), new(-0.2f, 0.85f, 0.5f), new(1.0f, 0.95f, -0.45f), new(-1.3f, 0.8f, -0.4f)
        };

        public static ChannelDeclaration[] StrikeDeclarations() => new[]
        {
            new ChannelDeclaration(StrikeChannel, ChannelSchemas.CollisionName, initialStrands: 8, maximumStrands: 64, tail: 0f),
            new ChannelDeclaration(GlowChannel, LinkGlowSchema.Name, initialStrands: 16, maximumStrands: 64, tail: 0.2f),
        };

        [MenuItem(Menu + StrikeEnvelopes)]
        public static void CreateStrikeEnvelopes()
        {
            LinkGlowSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            LinkGraphAsset graph = MakeGraph(StrikeGlowGraph, ChannelSchemas.Collision, LinkGlowSchema.Schema, StrikeGlow);
            Camera camera = Stage(new Vector3(0.95f, 2.6f, -3.25f), new Vector3(37f, 0f, 0f), 55f);
            Material floorMaterial = Lit(folder, "Floor", new Color(0.14f, 0.15f, 0.18f), smoothness: 0.2f);
            Material ballMaterial = Lit(folder, "Ball", new Color(0.8f, 0.8f, 0.85f), smoothness: 0.7f);
            Material glowMaterial = Lit(folder, "Glow", new Color(0.05f, 0.05f, 0.06f), emissive: true, smoothness: 0.3f);
            PhysicsMaterial ballBounce = P3.Bouncy(folder, "Ball Bounce", BallBounce);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, StrikeDeclarations());

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -FloorSize.y * 0.5f, 0f);
            floor.transform.localScale = FloorSize;
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            floor.GetComponent<Collider>().sharedMaterial = ballBounce;
            floor.AddComponent<CollisionChannelSource>().Configure(StrikeChannel, 0.05f, StrikeLength);

            GameObject ballsRoot = new("Balls");
            Rigidbody[] bodies = new Rigidbody[BallMasses.Length];
            for (int i = 0; i < BallMasses.Length; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Ball {BallMasses[i]:0.0} kg";
                ball.transform.SetParent(ballsRoot.transform, false);
                ball.transform.position = DropPlaces[i] + new Vector3(0f, 8f, 0f);
                // Heavier balls a little larger, so that the eye tells them apart.
                ball.transform.localScale = Vector3.one * (2f * BallRadius * Mathf.Lerp(0.8f, 1.4f, BallMasses[i] / 2f));
                ball.GetComponent<Renderer>().sharedMaterial = ballMaterial;
                ball.GetComponent<Collider>().sharedMaterial = ballBounce;
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = BallMasses[i];
                body.useGravity = true;
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                bodies[i] = body;
            }
            ballsRoot.AddComponent<LinkBallDrop>().Configure(bodies, DropPlaces, DropPeriod);

            new GameObject("Glows").AddComponent<StreamPool>().Configure(GlowChannel, GlowPrefab(folder, glowMaterial), null, 16);

            LinkConnection connection = Connection();
            connection.ClientName = StrikeClient;
            LinkChannelShares shares = Shares(connection,
                new LinkChannelShares.Row(StrikeChannel, LinkShareAccess.Readable),
                new LinkChannelShares.Row(GlowChannel, LinkShareAccess.Writable));
            LinkGraphMap map = Map(root.transform, "Graph Map", StrikeChannel, GlowChannel, graph);
            TextMesh who = FlatLabel("", new Vector3(-FloorSize.x * 0.5f, 0.01f, -FloorSize.z * 0.5f - 0.06f), 0.014f, 36f, "Who Works");
            map.gameObject.AddComponent<LinkGraphHandOver>().Configure(map, shares, StrikeChannel, who);
            P3.Panel(P3.Directory(connection), false);

            P1.Status(camera, $"{StrikeEnvelopes}: balls of 0.2 to 2 kg fall on the floor. Each contact is a stream of strike (collision) that " +
                              $"lasts a step or two; the graph '{StrikeGlowGraph}' (Link/Graphs) draws it as a glow that swells and fades long after: " +
                              "an Envelope scaled in amplitude by the impulse and in time by the mass, so a heavy ball's glow lasts longer; warm when hard. " +
                              $"With no hub the scene works the graph; {LoadSession(StrikeEnvelopes)} and the hub works the same file. " +
                              $"Open Phase4/Graphs/{StrikeGlowGraph} to edit it.",
                connection);
            Save(scene, ScenePath(StrikeEnvelopes));
            WriteGraphSession(SessionPath(StrikeEnvelopes), StrikeClient,
                new GraphRoute(StrikeRoute, StrikeClient, StrikeChannel, ChannelSchemas.Collision, StrikeClient, GlowChannel, LinkGlowSchema.Schema, StrikeGlowGraph));
        }

        // ---------------------------------------------------------------- 2 Tracked Touch

        public static readonly Vector3 TouchCentre = new(0f, 0.15f, -0.2f);
        public static readonly Vector3 TouchSize = new(2.6f, 0.3f, 0.9f);
        /// <summary>Where a touch's glow is drawn: on the volume's floor.</summary>
        public static Vector3 TouchFloor => new(TouchCentre.x, TouchCentre.y - TouchSize.y * 0.5f + 0.015f, TouchCentre.z);
        public const float ActorRadius = 0.07f;
        public static readonly Vector3 TraceOrigin = new(-1.3f, 0.45f, 0.75f);
        public static readonly Vector2 TraceSize = new(2.6f, 0.7f);
        public const float TraceTop = 1.3f;

        /// <summary>Two scripted fingers: one quick and deep, one slow and shallow.</summary>
        public static readonly (Vector3 centre, Vector3 size, Vector3 cycles, Vector3 phase)[] TouchActors =
        {
            (TouchCentre + new Vector3(-0.65f, 0.18f, 0f), new Vector3(1.0f, 0.55f, 0.5f), new Vector3(0.11f, 0.5f, 0.23f), Vector3.zero),
            (TouchCentre + new Vector3(0.65f, 0.22f, 0f), new Vector3(1.0f, 0.5f, 0.5f), new Vector3(0.07f, 0.21f, 0.17f), new Vector3(0.5f, 0.25f, 0.1f)),
        };

        public static ChannelDeclaration[] TouchDeclarations() => new[]
        {
            new ChannelDeclaration(TouchChannel, ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: 0f),
            new ChannelDeclaration(GlowChannel, LinkGlowSchema.Name, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
        };

        [MenuItem(Menu + TrackedTouch)]
        public static void CreateTrackedTouch()
        {
            LinkGlowSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            LinkGraphAsset graph = MakeGraph(TouchLevelGraph, ChannelSchemas.Touch, LinkGlowSchema.Schema, TouchLevel);
            Camera camera = Stage(new Vector3(0.6f, 2.2f, -3.0f), new Vector3(30f, 0f, 0f), 55f);
            Material volumeMaterial = Lit(folder, "Touch Volume", new Color(0.16f, 0.2f, 0.2f), smoothness: 0.2f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material glowMaterial = Lit(folder, "Glow", new Color(0.05f, 0.05f, 0.06f), emissive: true, smoothness: 0.3f);
            Material boardMaterial = Lit(folder, "Board", new Color(0.07f, 0.075f, 0.09f), smoothness: 0.1f);
            Material traceMaterial = Lit(folder, "Trace", new Color(0.4f, 0.95f, 0.9f), emissive: true, smoothness: 0.1f);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, TouchDeclarations());

            GameObject volume = new("Touch Volume");
            volume.transform.position = TouchCentre;
            BoxCollider zone = volume.AddComponent<BoxCollider>();
            zone.size = TouchSize;
            zone.isTrigger = true;
            GameObject floor = Shape(PrimitiveType.Cube, "Floor", volumeMaterial, volume.transform);
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.localPosition = new Vector3(0f, -TouchSize.y * 0.5f, 0f);
            floor.transform.localScale = new Vector3(TouchSize.x, 0.02f, TouchSize.z);
            volume.AddComponent<TouchSource>().Configure(TouchChannel, zone);

            GameObject actors = new("Actors");
            for (int i = 0; i < TouchActors.Length; i++)
            {
                var a = TouchActors[i];
                GameObject actor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                actor.name = $"Finger {i + 1}";
                actor.transform.SetParent(actors.transform, false);
                actor.transform.localScale = Vector3.one * ActorRadius * 2f;
                actor.GetComponent<Renderer>().sharedMaterial = actorMaterial;
                actor.AddComponent<TouchActor>();
                LinkActorMover mover = actor.AddComponent<LinkActorMover>();
                mover.Configure(a.centre, a.size, a.cycles, a.phase);
                mover.Place(0.0);
            }

            new GameObject("Glows").AddComponent<StreamPool>().Configure(GlowChannel, GlowPrefab(folder, glowMaterial), null, 8);
            GameObject traceRoot = new("Level Trace");
            Board(traceRoot.transform, boardMaterial, TraceOrigin, TraceSize);
            Trace("Trace", traceMaterial, TraceOrigin, TraceSize, TraceTop, GlowChannel, LinkGlowSchema.Fields.Level, new Color(0.4f, 0.95f, 0.9f))
                .transform.SetParent(traceRoot.transform, true);
            FlatLabel("the loudest touch's level, the last four seconds", TraceOrigin + new Vector3(0f, TraceSize.y + 0.12f, 0f), 0.014f, 0f, "Trace Label")
                .transform.SetParent(traceRoot.transform, true);

            LinkConnection connection = Connection();
            connection.ClientName = TouchClient;
            LinkChannelShares shares = Shares(connection,
                new LinkChannelShares.Row(TouchChannel, LinkShareAccess.Readable),
                new LinkChannelShares.Row(GlowChannel, LinkShareAccess.Writable));
            LinkGraphMap map = Map(root.transform, "Graph Map", TouchChannel, GlowChannel, graph);
            TextMesh who = FlatLabel("", new Vector3(-TouchSize.x * 0.5f, 0.01f, TouchCentre.z - TouchSize.z * 0.5f - 0.08f), 0.014f, 30f, "Who Works");
            map.gameObject.AddComponent<LinkGraphHandOver>().Configure(map, shares, TouchChannel, who);
            P3.Panel(P3.Directory(connection), false);

            P1.Status(camera, $"{TrackedTouch}: two scripted fingers dip into a touch volume. The graph '{TouchLevelGraph}' (Link/Graphs) turns each touch " +
                              "into a level with a Tracked Envelope, as 1.x's tracked envelope did: it rises at the touch, higher for a fast approach; " +
                              "follows the depth while the finger stays; falls when it parts, slower for a slow parting. The glow on the floor is " +
                              "the level, and its trace is drawn behind. " +
                              $"With no hub the scene works the graph; {LoadSession(TrackedTouch)} and the hub works the same file.",
                connection);
            Save(scene, ScenePath(TrackedTouch));
            WriteGraphSession(SessionPath(TrackedTouch), TouchClient,
                new GraphRoute(TouchRoute, TouchClient, TouchChannel, ChannelSchemas.Touch, TouchClient, GlowChannel, LinkGlowSchema.Schema, TouchLevelGraph));
        }

        // ---------------------------------------------------------------- 3 Curves And Ranges

        public static readonly Vector3 PadSize = new(2.0f, 0.05f, 1.4f);
        public static readonly Vector3 PadA = new(-1.25f, 0f, 0.5f);
        public static readonly Vector3 PadB = new(1.25f, 0f, 0.5f);
        public const float PadLoop = 6f;
        /// <summary>The ids of the second pad's strokes are moved by this, so that the two pads' pointers differ.</summary>
        public const int PadBIds = 100;

        public static ChannelDeclaration[] CurvesDeclarations() => new[]
        {
            new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0f),
            new ChannelDeclaration(RawPadChannel, ChannelSchemas.PointerName, tail: 0f),
            new ChannelDeclaration(CentredChannel, LinkCentredPointerSchema.Name, tail: 0f),
            new ChannelDeclaration(GlowChannel, LinkGlowSchema.Name, initialStrands: 8, maximumStrands: 32, tail: 0.3f),
            new ChannelDeclaration(CentredGlowChannel, LinkGlowSchema.Name, initialStrands: 8, maximumStrands: 32, tail: 0.3f),
        };

        private static void Pad(string name, Vector3 centre, Material material, Camera camera, string channel, int idShift)
        {
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name;
            pad.transform.position = centre;
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = material;
            GameObject source = new($"{name} Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            P3.ScriptOnPad(script, camera, () => P3.Strokes(camera, centre, PadSize, 1f, idShift), PadLoop, live);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(channel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);
        }

        [MenuItem(Menu + CurvesAndRanges)]
        public static void CreateCurvesAndRanges()
        {
            LinkGlowSchema.EnsureRegistered();
            LinkCentredPointerSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            LinkGraphAsset glowGraph = MakeGraph(PadGlowGraph, ChannelSchemas.Pointer, LinkGlowSchema.Schema, PadGlow);
            LinkGraphAsset centredGraph = MakeGraph(PadCentredGraph, ChannelSchemas.Pointer, LinkCentredPointerSchema.Schema, PadCentred);
            Camera camera = Stage(new Vector3(0.5f, 3.6f, -2.6f), new Vector3(52f, 0f, 0f), 55f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material glowMaterial = Lit(folder, "Glow", new Color(0.05f, 0.05f, 0.06f), emissive: true, smoothness: 0.3f);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, CurvesDeclarations());

            Pad("Pad A", PadA, padMaterial, camera, PadChannel, 0);
            Pad("Pad B", PadB, padMaterial, camera, RawPadChannel, PadBIds);
            FlatLabel("pad (pointer): positions 0 to 1, speed 0 to 4", PadA + new Vector3(-PadSize.x * 0.5f, 0.05f, PadSize.z * 0.5f + 0.12f), 0.022f, 52f, "Pad A Label");
            FlatLabel("centred (centredPointer): positions -1 to 1, speed 0 to 8", PadB + new Vector3(-PadSize.x * 0.5f, 0.05f, PadSize.z * 0.5f + 0.12f), 0.022f, 52f, "Pad B Label");

            GameObject glow = GlowPrefab(folder, glowMaterial);
            new GameObject("Glows A").AddComponent<StreamPool>().Configure(GlowChannel, glow, null, 8);
            new GameObject("Glows B").AddComponent<StreamPool>().Configure(CentredGlowChannel, glow, null, 8);

            LinkConnection connection = Connection();
            connection.ClientName = CurvesClient;
            LinkChannelShares shares = Shares(connection,
                new LinkChannelShares.Row(PadChannel, LinkShareAccess.Readable),
                new LinkChannelShares.Row(CentredChannel, LinkShareAccess.Readable),
                new LinkChannelShares.Row(GlowChannel, LinkShareAccess.Writable),
                new LinkChannelShares.Row(CentredGlowChannel, LinkShareAccess.Writable));
            // The second pad's own map, always in the scene: it makes the channel of the other ranges.
            Map(root.transform, "Centring Map", RawPadChannel, CentredChannel, centredGraph);
            LinkGraphMap mapA = Map(root.transform, "Graph Map A", PadChannel, GlowChannel, glowGraph);
            LinkGraphMap mapB = Map(root.transform, "Graph Map B", CentredChannel, CentredGlowChannel, glowGraph);
            TextMesh whoA = FlatLabel("", PadA + new Vector3(-PadSize.x * 0.5f, 0.05f, -PadSize.z * 0.5f - 0.06f), 0.016f, 52f, "Who Works A");
            TextMesh whoB = FlatLabel("", PadB + new Vector3(-PadSize.x * 0.5f, 0.05f, -PadSize.z * 0.5f - 0.06f), 0.016f, 52f, "Who Works B");
            mapA.gameObject.AddComponent<LinkGraphHandOver>().Configure(mapA, shares, PadChannel, whoA);
            mapB.gameObject.AddComponent<LinkGraphHandOver>().Configure(mapB, shares, CentredChannel, whoB);
            P3.Panel(P3.Directory(connection), false);

            P1.Status(camera, $"{CurvesAndRanges}: two pads played by the same scripted fingers (or the mouse). The graph '{PadGlowGraph}' draws each " +
                              "finger as a glow: its position split, across through a curve of keys into a size, along through a gradient into a tint; " +
                              "its speed through a One Euro filter into a level; its world split and joined again. Its remaps take their range from " +
                              $"the schema. The right pad goes first through '{PadCentredGraph}' into centredPointer, which declares positions from " +
                              "-1 to 1 and speeds to 8: the same graph gives the same picture. " +
                              $"With no hub the scene works the graphs; {LoadSession(CurvesAndRanges)} and the hub works '{PadGlowGraph}'.",
                connection);
            Save(scene, ScenePath(CurvesAndRanges));
            WriteGraphSession(SessionPath(CurvesAndRanges), CurvesClient,
                new GraphRoute(PadRoute, CurvesClient, PadChannel, ChannelSchemas.Pointer, CurvesClient, GlowChannel, LinkGlowSchema.Schema, PadGlowGraph),
                new GraphRoute(CentredRoute, CurvesClient, CentredChannel, LinkCentredPointerSchema.Schema, CurvesClient, CentredGlowChannel, LinkGlowSchema.Schema, PadGlowGraph));
        }

        // ---------------------------------------------------------------- 4 One Graph Two Places

        public static readonly Vector3 EchoPadCentre = new(-2.0f, 0f, 0.6f);
        public static readonly Vector3 EchoPadSize = new(1.6f, 0.05f, 1.1f);
        public static readonly Vector3 SceneEchoOffset = new(2.0f, 0f, 0f);
        public static readonly Vector3 HubEchoOffset = new(4.0f, 0f, 0f);
        public static readonly Vector3 EchoTraceOrigin = new(-2.8f, 0f, -1.1f);
        public static readonly Vector2 EchoTraceSize = new(1.8f, 0.45f);
        public const float EchoTraceGap = 2.05f;

        public static ChannelDeclaration[] TwoPlacesDeclarations() => new[]
        {
            new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0f),
            new ChannelDeclaration(SceneEchoChannel, ChannelSchemas.PointerName, initialStrands: 8, maximumStrands: 32, tail: 0f),
            new ChannelDeclaration(HubEchoChannel, ChannelSchemas.PointerName, initialStrands: 8, maximumStrands: 32, tail: 0f),
        };

        private static GameObject EchoPrefab(string folder, string name, Material material, Vector3 offset, Color colour)
        {
            GameObject dot = Shape(PrimitiveType.Sphere, name, material);
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.AddComponent<LinkEchoDot>().Configure(offset + new Vector3(0f, 0.08f, 0f), dot.GetComponent<Renderer>(), colour);
            return Prefab(dot, folder, name);
        }

        [MenuItem(Menu + OneGraphTwoPlaces)]
        public static void CreateOneGraphTwoPlaces()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            LinkGraphAsset graph = MakeGraph(PadEchoGraph, ChannelSchemas.Pointer, ChannelSchemas.Pointer, PadEcho);
            Camera camera = Stage(new Vector3(0.0f, 3.4f, -3.2f), new Vector3(45f, 0f, 0f), 58f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material echoMaterial = Lit(folder, "Echo Pad", new Color(0.13f, 0.14f, 0.17f), smoothness: 0.2f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material boardMaterial = Lit(folder, "Board", new Color(0.07f, 0.075f, 0.09f), smoothness: 0.1f);
            Material sceneTraceMaterial = Lit(folder, "Scene Trace", new Color(0.45f, 0.85f, 1f), emissive: true, smoothness: 0.1f);
            Material hubTraceMaterial = Lit(folder, "Hub Trace", new Color(1f, 0.65f, 0.35f), emissive: true, smoothness: 0.1f);
            Material differenceMaterial = Lit(folder, "Difference Trace", new Color(1f, 0.35f, 0.45f), emissive: true, smoothness: 0.1f);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, TwoPlacesDeclarations());

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.position = EchoPadCentre;
            pad.transform.localScale = EchoPadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;
            for (int i = 0; i < 2; i++)
            {
                Vector3 shift = i == 0 ? SceneEchoOffset : HubEchoOffset;
                GameObject echo = Shape(PrimitiveType.Cube, i == 0 ? "Scene Echo Pad" : "Hub Echo Pad", echoMaterial);
                echo.transform.position = EchoPadCentre + shift;
                echo.transform.localScale = EchoPadSize;
            }
            float tilt = 45f;
            FlatLabel("pad: the scripted fingers, or the mouse", EchoPadCentre + new Vector3(-EchoPadSize.x * 0.5f, 0.05f, EchoPadSize.z * 0.5f + 0.1f), 0.02f, tilt, "Pad Label");
            FlatLabel("scene-echo: the graph worked in the scene", EchoPadCentre + SceneEchoOffset + new Vector3(-EchoPadSize.x * 0.5f, 0.05f, EchoPadSize.z * 0.5f + 0.1f), 0.02f, tilt, "Scene Label");
            FlatLabel("hub-echo: the same file worked by the hub", EchoPadCentre + HubEchoOffset + new Vector3(-EchoPadSize.x * 0.5f, 0.05f, EchoPadSize.z * 0.5f + 0.1f), 0.02f, tilt, "Hub Label");

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            P3.ScriptOnPad(script, camera, () => P3.Strokes(camera, EchoPadCentre, EchoPadSize, 1f, 0), P3.PadLoop, live);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(PadChannel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            new GameObject("Scene Echoes").AddComponent<StreamPool>().Configure(SceneEchoChannel,
                EchoPrefab(folder, "Scene Echo Dot", dotMaterial, Vector3.zero + SceneEchoOffset, new Color(0.45f, 0.85f, 1f)), null, 4);
            new GameObject("Hub Echoes").AddComponent<StreamPool>().Configure(HubEchoChannel,
                EchoPrefab(folder, "Hub Echo Dot", dotMaterial, HubEchoOffset, new Color(1f, 0.65f, 0.35f)), null, 4);

            GameObject traces = new("Traces");
            Vector3[] origins = { EchoTraceOrigin, EchoTraceOrigin + new Vector3(EchoTraceGap, 0f, 0f), EchoTraceOrigin + new Vector3(2f * EchoTraceGap, 0f, 0f) };
            foreach (Vector3 o in origins) Board(traces.transform, boardMaterial, o, EchoTraceSize);
            LinkLevelTrace sceneTrace = Trace("Scene Trace", sceneTraceMaterial, origins[0], EchoTraceSize, 1.3f, SceneEchoChannel, ChannelSchemas.PointerFields.Pressure, new Color(0.45f, 0.85f, 1f));
            LinkLevelTrace hubTrace = Trace("Hub Trace", hubTraceMaterial, origins[1], EchoTraceSize, 1.3f, HubEchoChannel, ChannelSchemas.PointerFields.Pressure, new Color(1f, 0.65f, 0.35f));
            LinkLevelTrace differenceTrace = Trace("Difference Trace", differenceMaterial, origins[2], EchoTraceSize, 0.5f, "", ChannelSchemas.PointerFields.Pressure, new Color(1f, 0.35f, 0.45f));
            sceneTrace.transform.SetParent(traces.transform, true);
            hubTrace.transform.SetParent(traces.transform, true);
            differenceTrace.transform.SetParent(traces.transform, true);
            FlatLabel("scene: pressure of the echo", origins[0] + new Vector3(0f, EchoTraceSize.y + 0.12f, 0f), 0.014f, 0f, "Scene Trace Label").transform.SetParent(traces.transform, true);
            FlatLabel("hub: pressure of the echo", origins[1] + new Vector3(0f, EchoTraceSize.y + 0.12f, 0f), 0.014f, 0f, "Hub Trace Label").transform.SetParent(traces.transform, true);
            FlatLabel("difference, paired by pointer (top: 0.5)", origins[2] + new Vector3(0f, EchoTraceSize.y + 0.12f, 0f), 0.014f, 0f, "Difference Trace Label").transform.SetParent(traces.transform, true);
            TextMesh differenceText = FlatLabel("", origins[0] + new Vector3(0f, -0.08f, 0f), 0.016f, 0f, "Difference");
            differenceText.transform.SetParent(traces.transform, true);
            differenceTrace.gameObject.AddComponent<LinkEchoDifference>().Configure(SceneEchoChannel, HubEchoChannel, differenceTrace, differenceText);

            LinkConnection connection = Connection();
            connection.ClientName = TwoPlacesClient;
            Shares(connection,
                new LinkChannelShares.Row(PadChannel, LinkShareAccess.Readable),
                new LinkChannelShares.Row(HubEchoChannel, LinkShareAccess.Writable));
            Map(root.transform, "Graph Map", PadChannel, SceneEchoChannel, graph);
            P3.Panel(P3.Directory(connection), false);

            P1.Status(camera, $"{OneGraphTwoPlaces}: one graph file, '{PadEchoGraph}' (Link/Graphs), worked twice: by the scene, into scene-echo " +
                              $"(middle), and by the hub through a route, into hub-echo (right). {LoadSession(OneGraphTwoPlaces)} to see the hub's. " +
                              "The graph copies the pointer, smooths its speed and gives its pressure a Tracked Envelope modulated by the speed, " +
                              "so each echo outlives its stroke. The traces below draw the two pressures and their difference, the streams " +
                              "paired by their pointer: the hub's come a little later (the trip to the hub and back, and its own ticks).",
                connection);
            Save(scene, ScenePath(OneGraphTwoPlaces));
            WriteGraphSession(SessionPath(OneGraphTwoPlaces), TwoPlacesClient,
                new GraphRoute(EchoRoute, TwoPlacesClient, PadChannel, ChannelSchemas.Pointer, TwoPlacesClient, HubEchoChannel, ChannelSchemas.Pointer, PadEchoGraph));
        }

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateStrikeEnvelopes();
            CreateTrackedTouch();
            CreateCurvesAndRanges();
            CreateOneGraphTwoPlaces();
            AssetDatabase.SaveAssets();
            Debug.Log("Link Phase 4: four scenes, five graphs and four hub sessions written.");
        }
    }
}
