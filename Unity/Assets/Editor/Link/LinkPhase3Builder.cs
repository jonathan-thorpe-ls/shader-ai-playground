using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.UI;
using Sonosthesia.Midi.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using static Sonosthesia.Link.Demos.Editor.LinkDemoUtility;
using P1 = Sonosthesia.Link.Demos.Editor.LinkPhase1Builder;

namespace Sonosthesia.Link.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Link Phase 3 (plan §5.9) in <c>Assets/Scenes/Link/Phase3</c>: the hub
    /// and its peers seen from a scene, and control channels shared with the hub. Each scene
    /// connects to the first hub found unless its <see cref="LinkConnection"/> is set otherwise,
    /// and names on its caption the hub session to load, a file of <c>Link/Sessions</c> at the root
    /// of the repository, where the hub's window opens its dialogs. Change the builder,
    /// not the scenes; the tests give each a scripted hub.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkPhase3Builder
    {
        public const string Menu = "Sonosthesia/Link/Phase 3/";
        public const string Phase = "Phase3";

        public const string HubDirectory = "1 Hub Directory";
        public const string SharedChannels = "2 Shared Channels";
        public const string LoopbackMapping = "3 Loopback Mapping";
        public const string TwoClients = "4 Two Clients";
        public const string TouchToMpe = "5 Touch To MPE";
        public const string StrikesToNotes = "6 Strikes To Notes";
        public const string ChannelLatency = "7 Channel Latency";

        public static readonly string[] SceneNames = { HubDirectory, SharedChannels, LoopbackMapping, TwoClients, TouchToMpe, StrikesToNotes, ChannelLatency };

        public static string ScenePath(string name) => $"{SceneRoot}/{Phase}/{name}.unity";

        /// <summary>
        /// The repository's folder of hub sessions, <c>Link/Sessions</c>, where the hub's window
        /// opens and saves them and where <c>--hub-session</c> finds a session by its name.
        /// </summary>
        public static string SessionsFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link", "Sessions"));

        /// <summary>The hub session of a scene, of the scene's name (Channels.md §7).</summary>
        public static string SessionPath(string name) => Path.Combine(SessionsFolder, $"{name}.hubsession.json");

        /// <summary>How a caption says to load a scene's session.</summary>
        private static string LoadSession(string name) =>
            $"Load the hub session '{name}' (Link/Sessions) in the hub: Open… in its window, or Link/hub.sh --session \"{name}\"";

        public const string Document = "Packages/com.sonosthesia.link/Runtime/UI/LinkHubPanel.uxml";
        public const string Theme = "Packages/com.sonosthesia.link/Runtime/UI/LinkTheme.tss";
        public static string WorldPanelSettings => $"{SceneRoot}/{Phase}/Link Panel World.asset";
        public static string ScreenPanelSettings => $"{SceneRoot}/{Phase}/Link Panel Screen.asset";

        /// <summary>The world panel: one pixel a millimetre (scale 0.1, 100 pixels a unit), 1 m by 1.1 m.</summary>
        public static readonly Vector2 WorldPanelSize = new(1000f, 1100f);
        public const float WorldPanelScale = 0.1f;

        /// <summary>The client names the scenes say hello with: the owners in their sessions.</summary>
        public const string DirectoryClient = "Hub Directory";
        public const string SharedClient = "Shared Channels";
        public const string LoopbackClient = "Loopback Mapping";
        public const string LeftClient = "Left";
        public const string RightClient = "Right";

        public const string PadChannel = "pad";
        public const string TouchChannel = "touch";
        public const string GuestChannel = "guest";
        public const string BackRoute = "pad back";

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateHubDirectory();
            CreateSharedChannels();
            CreateLoopbackMapping();
            CreateTwoClients();
            CreateTouchToMpe();
            CreateStrikesToNotes();
            CreateChannelLatency();
        }

        // ---------------------------------------------------------------- shared parts

        /// <summary>The panel settings of the scenes, with the Link theme, made or updated.</summary>
        public static PanelSettings Settings(string path, PanelRenderMode mode)
        {
            Folder(Phase);
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, path);
            }
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Theme);
            settings.renderMode = mode;
            if (mode == PanelRenderMode.ScreenSpaceOverlay)
            {
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1920, 1080);
                settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                settings.match = 0.5f;
            }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        /// <summary>The directory beside the connection.</summary>
        public static LinkHubDirectory Directory(LinkConnection connection)
        {
            GameObject o = new("Hub Directory");
            o.transform.SetParent(connection.transform, false);
            LinkHubDirectory directory = o.AddComponent<LinkHubDirectory>();
            directory.Configure(connection);
            return directory;
        }

        /// <summary>The panel: on the screen, or in the world where it is put.</summary>
        public static LinkHubPanel Panel(LinkHubDirectory directory, bool world, Vector3 position = default, Quaternion rotation = default)
        {
            GameObject o = new(world ? "Hub Panel (world)" : "Hub Panel (screen)");
            o.transform.SetParent(directory.transform, false);
            PanelRenderer renderer = o.AddComponent<PanelRenderer>();
            renderer.panelSettings = Settings(world ? WorldPanelSettings : ScreenPanelSettings,
                world ? PanelRenderMode.WorldSpace : PanelRenderMode.ScreenSpaceOverlay);
            renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Document);
            if (world)
            {
                o.transform.SetPositionAndRotation(position, rotation == default ? Quaternion.identity : rotation);
                o.transform.localScale = Vector3.one * WorldPanelScale;
                renderer.worldSpaceSize = WorldPanelSize;
            }
            LinkHubPanel panel = o.AddComponent<LinkHubPanel>();
            panel.Configure(directory);
            return panel;
        }

        /// <summary>An unlit material in the folder's Materials folder, made or updated.</summary>
        public static Material Unlit(string folder, string name, Color color)
        {
            string materials = $"{folder}/Materials";
            if (!AssetDatabase.IsValidFolder(materials)) AssetDatabase.CreateFolder(folder, "Materials");
            string path = $"{materials}/{name}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>
        /// The object of a peer: a ball coloured by its kind, its name above, a blue disc under it
        /// for this scene, and a small cube for each channel, named under it.
        /// </summary>
        public static LinkPeerMarker MarkerPrefab(string folder)
        {
            Material body = Lit(folder, "Peer", new Color(0.3f, 0.3f, 0.34f), emissive: true, smoothness: 0.6f);
            Material self = Lit(folder, "This Scene", new Color(0.2f, 0.4f, 0.9f), emissive: true);
            Material chip = Lit(folder, "Channel", new Color(0.3f, 0.3f, 0.34f), emissive: true, smoothness: 0.5f);

            GameObject root = new("Peer");
            GameObject ball = Shape(PrimitiveType.Sphere, "Body", body, root.transform);
            ball.transform.localScale = Vector3.one * 0.3f;
            TextMesh label = Label("", new Vector3(0f, 0.22f, 0f), 0.02f, TextAnchor.LowerCenter, root.transform);
            label.alignment = TextAlignment.Center;
            label.richText = true;
            label.fontSize = 64;
            GameObject mark = Shape(PrimitiveType.Cylinder, "This Scene", self, root.transform);
            mark.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            mark.transform.localScale = new Vector3(0.45f, 0.01f, 0.45f);
            Transform channels = new GameObject("Channels").transform;
            channels.SetParent(root.transform, false);
            channels.localPosition = new Vector3(0f, -0.42f, 0f);
            GameObject template = Shape(PrimitiveType.Cube, "Channel", chip, root.transform);
            template.transform.localScale = Vector3.one * 0.08f;
            // Half the peer's label (0.02 at 64 points): 0.0133 at 48 in the world, in a cube scaled 0.08.
            TextMesh name = Label("", Vector3.zero, 0.0133f / 0.08f, TextAnchor.UpperCenter, template.transform);
            name.transform.localPosition = new Vector3(0f, -0.8f, 0f);
            name.alignment = TextAlignment.Center;
            name.fontSize = 48;
            template.SetActive(false);
            LinkPeerMarker marker = root.AddComponent<LinkPeerMarker>();
            marker.Configure(ball.GetComponent<Renderer>(), label, mark, channels, template.GetComponent<Renderer>(), 0.32f);
            return Prefab(root, folder, "Peer").GetComponent<LinkPeerMarker>();
        }

        /// <summary>The hub and its peers as objects, around the hub's own marker.</summary>
        public static LinkPeerObjects Objects(string folder, LinkHubDirectory directory, Vector3 centre, float radius)
        {
            LinkPeerMarker prefab = MarkerPrefab(folder);
            GameObject o = new("Peer Objects");
            o.transform.SetParent(directory.transform, false);
            o.transform.position = centre;
            LinkPeerMarker hub = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject)).GetComponent<LinkPeerMarker>();
            hub.name = "Hub";
            hub.transform.SetParent(o.transform, false);
            // Below and in front of the arc, so that it hides no peer.
            hub.transform.localPosition = new Vector3(0f, -0.55f, -0.35f);
            LinkPeerObjects objects = o.AddComponent<LinkPeerObjects>();
            objects.Configure(directory, prefab, hub, Unlit(folder, "Route", new Color(0.5f, 0.95f, 0.65f)), LinkPeerObjects.Layout.Arc, radius);
            return objects;
        }

        // ---------------------------------------------------------------- 1 Hub Directory

        [MenuItem(Menu + HubDirectory)]
        public static void CreateHubDirectory()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 1.75f, -2.4f), new Vector3(12f, 0f, 0f), 60f);

            LinkConnection connection = Connection();
            connection.ClientName = DirectoryClient;
            LinkHubDirectory directory = Directory(connection);
            Panel(directory, true, new Vector3(-1.25f, 1.45f, 0.4f), Quaternion.Euler(0f, -28f, 0f));
            Objects(folder, directory, new Vector3(0.75f, 1.05f, 1.1f), 1.3f);

            P1.Status(camera, "1 Hub Directory: the hub and everything connected to it, read from hub/state. Left, the panel in the world, " +
                              "as a headset would see it at arm's length: each peer with its kind, what it runs on and its channels " +
                              "(r readable, w writable, wanted at the rate the hub asks), the routes with their errors. Right, an object for " +
                              "each peer around the hub: blue an engine, orange a workstation, green a tool, this scene on a blue disc, a cube " +
                              "for each channel, a line for each bound route. Start link-mock, Live or link-probe beside it to see a " +
                              "workstation or a tool appear. No hub session needed.", connection);
            Save(scene, ScenePath(HubDirectory));
        }

        // ---------------------------------------------------------------- 2 Shared Channels

        public static readonly Vector3 PadCentre = new(-1.5f, 0f, 0.9f);
        public static readonly Vector3 PadSize = new(2.4f, 0.05f, 1.5f);
        /// <summary>Where the strokes that come back are drawn: beside the pad.</summary>
        public static readonly Vector3 EchoOffset = new(3.0f, 0f, 0f);
        public static readonly Vector3 TouchCentre = new(0f, 0.15f, -1.0f);
        public static readonly Vector3 TouchSize = new(2.6f, 0.3f, 0.7f);
        public const float PadLoop = 6f;
        public const float ActorRadius = 0.07f;

        /// <summary>Three scripted fingers on the pad, as points of the pad (x, z from -0.5 to 0.5), turned into viewports by the scene's camera.</summary>
        public static readonly (int id, float start, float duration, float pressure, Vector2[] points)[] PadStrokes =
        {
            (3101, 0.0f, 2.4f, 1.0f, new[] { new Vector2(-0.3f, -0.25f), new Vector2(-0.1f, 0.1f), new Vector2(-0.25f, 0.3f) }),
            (3102, 0.8f, 2.2f, 0.7f, new[] { new Vector2(0.2f, -0.2f), new Vector2(0.3f, 0.2f) }),
            (3103, 3.2f, 2.3f, 0.5f, new[] { new Vector2(0.35f, 0.3f), new Vector2(-0.35f, -0.3f) }),
        };

        /// <summary>The actors that cross the touch volume: centre, size, cycles a second, phase.</summary>
        public static readonly (Vector3 centre, Vector3 size, Vector3 cycles, Vector3 phase)[] TouchActors =
        {
            (TouchCentre + new Vector3(-0.6f, 0.15f, 0f), new Vector3(1.2f, 0.5f, 0.5f), new Vector3(0.11f, 0.4f, 0.23f), Vector3.zero),
            (TouchCentre + new Vector3(0.6f, 0.15f, 0f), new Vector3(1.2f, 0.5f, 0.5f), new Vector3(0.17f, 0.33f, 0.29f), new Vector3(0.5f, 0.25f, 0.1f)),
        };

        public static ChannelDeclaration[] SharedDeclarations() => new[]
        {
            new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0.2f),
            new ChannelDeclaration(TouchChannel, ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(GuestChannel, ChannelSchemas.PointerName, tail: 0.2f),
        };

        public static LinkChannelShares.Row[] SharedRows() => new[]
        {
            new LinkChannelShares.Row(PadChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(TouchChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(GuestChannel, LinkShareAccess.Writable),
        };

        private static GameObject Dot(string folder, string name, Material material, Color colour, string field, bool local, Vector3 offset, bool age,
            Vector3? mask = null, float ageSize = 0.025f)
        {
            GameObject dot = new(name);
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", material, dot.transform);
            ball.transform.localScale = Vector3.one * 0.12f;
            TextMesh label = null;
            if (age)
            {
                label = Label("", new Vector3(0f, 0.12f, 0f), ageSize, TextAnchor.LowerCenter, dot.transform);
                label.fontSize = 48;
                label.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            }
            dot.AddComponent<LinkStreamDot>().Configure(field, local, offset, ball.GetComponent<Renderer>(), label, colour, mask);
            return Prefab(dot, folder, name);
        }

        [MenuItem(Menu + SharedChannels)]
        public static void CreateSharedChannels()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            // To the right of the scene, so that the panel's column at the right of the screen hides none of it.
            Camera camera = Stage(new Vector3(1.6f, 4.6f, -4.6f), new Vector3(42f, 0f, 0f), 55f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material echoMaterial = Lit(folder, "Echo Pad", new Color(0.13f, 0.14f, 0.17f), smoothness: 0.2f);
            Material volumeMaterial = Lit(folder, "Touch Volume", new Color(0.16f, 0.2f, 0.2f), smoothness: 0.2f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            GameObject root = new("Channels");
            ControlChannelHub channels = root.AddComponent<ControlChannelHub>();
            channels.Configure(ChannelClockMode.Game, true, SharedDeclarations());

            // The pointer pad, played by three scripted fingers until someone presses it.
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.position = PadCentre;
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;
            Label("pad: shared readable", PadCentre + new Vector3(-PadSize.x * 0.5f, 0.05f, PadSize.z * 0.5f + 0.1f), 0.03f, TextAnchor.LowerLeft)
                .transform.rotation = Quaternion.Euler(42f, 0f, 0f);
            GameObject echo = Shape(PrimitiveType.Cube, "Echo Pad", echoMaterial);
            echo.transform.position = PadCentre + EchoOffset;
            echo.transform.localScale = PadSize;
            Label("guest: shared writable, what the hub writes", PadCentre + EchoOffset + new Vector3(-PadSize.x * 0.5f, 0.05f, PadSize.z * 0.5f + 0.1f),
                0.03f, TextAnchor.LowerLeft).transform.rotation = Quaternion.Euler(42f, 0f, 0f);

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            ScriptOnPad(script, camera, () => Strokes(camera), PadLoop, live);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(PadChannel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            GameObject padDot = Dot(folder, "Pad Dot", dotMaterial, new Color(0.85f, 0.9f, 1f), ChannelSchemas.PointerFields.World, false, new Vector3(0f, 0.08f, 0f), false);
            new GameObject("Pad Dots").AddComponent<StreamPool>().Configure(PadChannel, padDot, null, 4);
            GameObject echoDot = Dot(folder, "Echo Dot", dotMaterial, new Color(0.45f, 0.85f, 1f), ChannelSchemas.PointerFields.World, false, EchoOffset + new Vector3(0f, 0.08f, 0f), true);
            new GameObject("Echo Dots").AddComponent<StreamPool>().Configure(GuestChannel, echoDot, null, 4);

            // The touch volume: not scaled, so that its streams' positions are in metres from its centre.
            GameObject volume = new("Touch Volume");
            volume.transform.position = TouchCentre;
            BoxCollider zone = volume.AddComponent<BoxCollider>();
            zone.size = TouchSize;
            zone.isTrigger = true;
            GameObject floor = Shape(PrimitiveType.Cube, "Floor", volumeMaterial, volume.transform);
            floor.transform.localPosition = new Vector3(0f, -TouchSize.y * 0.5f, 0f);
            floor.transform.localScale = new Vector3(TouchSize.x, 0.02f, TouchSize.z);
            volume.AddComponent<TouchSource>().Configure(TouchChannel, zone);
            Label("touch: shared readable", TouchCentre + new Vector3(-TouchSize.x * 0.5f, -0.1f, -TouchSize.z * 0.5f - 0.05f), 0.03f, TextAnchor.UpperLeft)
                .transform.rotation = Quaternion.Euler(42f, 0f, 0f);
            // On the volume's floor, under its actor.
            GameObject touchDot = Dot(folder, "Touch Dot", dotMaterial, new Color(0.5f, 1f, 0.6f), ChannelSchemas.TouchFields.Position, true,
                new Vector3(0f, -TouchSize.y * 0.5f + 0.04f, 0f), false, new Vector3(1f, 0f, 1f));
            new GameObject("Touch Dots").AddComponent<StreamPool>().Configure(TouchChannel, touchDot, volume.transform, 4);

            GameObject actors = new("Actors");
            for (int i = 0; i < TouchActors.Length; i++)
            {
                var a = TouchActors[i];
                GameObject actor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                actor.name = $"Actor {i + 1}";
                actor.transform.SetParent(actors.transform, false);
                actor.transform.localScale = Vector3.one * ActorRadius * 2f;
                actor.GetComponent<Renderer>().sharedMaterial = actorMaterial;
                actor.AddComponent<TouchActor>();
                LinkActorMover mover = actor.AddComponent<LinkActorMover>();
                mover.Configure(a.centre, a.size, a.cycles, a.phase);
                mover.Place(0.0);
            }

            LinkConnection connection = Connection();
            connection.ClientName = SharedClient;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = sharesObject.AddComponent<LinkChannelShares>();
            shares.Configure(connection, SharedRows());
            TextMesh demand = Label("", new Vector3(-2.0f, 0.05f, -1.75f), 0.022f, TextAnchor.UpperLeft);
            demand.name = "Demand";
            demand.transform.rotation = Quaternion.Euler(42f, 0f, 0f);
            sharesObject.AddComponent<LinkShareStatus>().Configure(shares, demand);

            LinkHubDirectory directory = Directory(connection);
            Panel(directory, false);

            P1.Status(camera, $"2 Shared Channels: a pointer pad (left) and a touch volume (front) shared with the hub as readable, and guest " +
                              $"(right) shared as writable, drawn where the hub writes it. {LoadSession(SharedChannels)}. " +
                              $"Its route '{BackRoute}' copies the pad to guest, and each " +
                              "stroke comes back beside itself with its age when it arrived. The text under the pads shows the demand: " +
                              "nothing is sent until a route reads a channel. Three scripted fingers play when no one presses the pad.",
                connection);
            Save(scene, ScenePath(SharedChannels));
            WriteSession(SessionPath(SharedChannels), "Shared Channels", new[]
            {
                (BackRoute, SharedClient, PadChannel, SharedClient, GuestChannel, ChannelSchemas.PointerName, ChannelSchemas.PointerName)
            });
        }

        // ---------------------------------------------------------------- 3 Loopback Mapping

        public const string StrikeChannel = "strike";
        public const string GlowChannel = "glow";
        public const string LoopRoute = "strike to glow";
        public static readonly Vector3 FloorSize = new(3.2f, 0.1f, 2.0f);
        public const float BallRadius = 0.08f, BallMass = 0.2f, BallBounce = 0.6f, DropPeriod = 4f;
        public const int BallCount = 5;
        /// <summary>The longest a contact stays a stream (s): a ball at rest gets no more contacts.</summary>
        public const float StrikeLength = 2f;

        /// <summary>Where the balls fall from, in turn: x and z over the floor, y the height.</summary>
        public static readonly Vector3[] DropPlaces =
        {
            new(-1.1f, 1.6f, 0.4f), new(-0.4f, 0.7f, -0.3f), new(0.3f, 1.2f, 0.5f), new(1.0f, 0.45f, -0.4f), new(0.0f, 2.0f, 0.0f),
            new(-0.8f, 1.0f, -0.6f), new(0.7f, 1.8f, 0.2f), new(-0.2f, 0.35f, 0.6f), new(1.2f, 1.4f, 0.6f), new(-1.3f, 0.6f, -0.1f),
        };

        public static ChannelDeclaration[] LoopbackDeclarations() => new[]
        {
            new ChannelDeclaration(StrikeChannel, ChannelSchemas.CollisionName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(GlowChannel, LinkGlowSchema.Name, initialStrands: 8, maximumStrands: 32, tail: 0.8f),
        };

        public static LinkChannelShares.Row[] LoopbackRows() => new[]
        {
            new LinkChannelShares.Row(StrikeChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(GlowChannel, LinkShareAccess.Writable),
        };

        /// <summary>
        /// The mapping of the loopback route (Channels.md §5): where is the contact's point; the
        /// size a modulation, the speed it came at shrunk by its age; the level a curve of the
        /// impulse; the tint warm for a fast ball and cool for a slow one, a remap a component.
        /// </summary>
        public const string LoopAssignments =
            "[\n" +
            "        { \"to\": \"where\", \"kind\": \"copy\", \"from\": \"point\" },\n" +
            "        { \"to\": \"size\", \"kind\": \"modulation\",\n" +
            "          \"base\": { \"from\": \"approachSpeed\", \"in\": [0, 6], \"out\": [0.08, 0.8] },\n" +
            "          \"modulators\": [ { \"from\": \"age\", \"in\": [0, 1.5], \"out\": [1, 0.25], \"op\": \"multiply\" } ] },\n" +
            "        { \"to\": \"level\", \"kind\": \"curve\", \"from\": \"impulse\", \"in\": [0, 2], \"out\": [0.15, 1], \"curve\": { \"type\": \"power\", \"exponent\": 0.5 } },\n" +
            "        { \"to\": \"tint.r\", \"kind\": \"remap\", \"from\": \"approachSpeed\", \"in\": [0, 6], \"out\": [0.25, 1] },\n" +
            "        { \"to\": \"tint.g\", \"kind\": \"constant\", \"value\": 0.55 },\n" +
            "        { \"to\": \"tint.b\", \"kind\": \"remap\", \"from\": \"approachSpeed\", \"in\": [0, 6], \"out\": [1, 0.25] },\n" +
            "        { \"to\": \"tint.a\", \"kind\": \"constant\", \"value\": 1 } ]";

        /// <summary>A physics material in the folder's Materials folder, made or updated.</summary>
        public static PhysicsMaterial Bouncy(string folder, string name, float bounciness)
        {
            string materials = $"{folder}/Materials";
            if (!AssetDatabase.IsValidFolder(materials)) AssetDatabase.CreateFolder(folder, "Materials");
            string path = $"{materials}/{name}.asset";
            PhysicsMaterial material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(material, path);
            }
            material.bounciness = bounciness;
            material.bounceCombine = PhysicsMaterialCombine.Maximum;
            material.dynamicFriction = 0.4f;
            material.staticFriction = 0.4f;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        [MenuItem(Menu + LoopbackMapping)]
        public static void CreateLoopbackMapping()
        {
            LinkGlowSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            // To the left of the scene's middle, so that the panel's column at the right hides none of it.
            Camera camera = Stage(new Vector3(0.95f, 2.6f, -3.25f), new Vector3(37f, 0f, 0f), 55f);
            Material floorMaterial = Lit(folder, "Floor", new Color(0.14f, 0.15f, 0.18f), smoothness: 0.2f);
            Material ballMaterial = Lit(folder, "Ball", new Color(0.8f, 0.8f, 0.85f), smoothness: 0.7f);
            Material glowMaterial = Lit(folder, "Glow", new Color(0.05f, 0.05f, 0.06f), emissive: true, smoothness: 0.3f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            PhysicsMaterial ballBounce = Bouncy(folder, "Ball Bounce", BallBounce);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, LoopbackDeclarations());

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -FloorSize.y * 0.5f, 0f);
            floor.transform.localScale = FloorSize;
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            floor.GetComponent<Collider>().sharedMaterial = ballBounce;
            floor.AddComponent<CollisionChannelSource>().Configure(StrikeChannel, 0f, StrikeLength);
            TextMesh legend = Label("strike: shared readable, a stream a contact (the small white dot)\nglow: shared writable, what the hub's mapping makes of each strike (the disc)",
                new Vector3(-FloorSize.x * 0.5f, 0.01f, -FloorSize.z * 0.5f - 0.06f), 0.014f, TextAnchor.UpperLeft);
            legend.name = "Legend";
            legend.transform.rotation = Quaternion.Euler(36f, 0f, 0f);

            GameObject ballsRoot = new("Balls");
            Rigidbody[] bodies = new Rigidbody[BallCount];
            for (int i = 0; i < BallCount; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Ball {i + 1}";
                ball.transform.SetParent(ballsRoot.transform, false);
                ball.transform.position = DropPlaces[i] + new Vector3(0f, 8f, 0f); // above the camera until its first turn
                ball.transform.localScale = Vector3.one * (2f * BallRadius);
                ball.GetComponent<Renderer>().sharedMaterial = ballMaterial;
                ball.GetComponent<Collider>().sharedMaterial = ballBounce;
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = BallMass;
                body.useGravity = true;
                body.isKinematic = true; // until its first turn: the dropper lets it go
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                bodies[i] = body;
            }
            ballsRoot.AddComponent<LinkBallDrop>().Configure(bodies, DropPlaces, DropPeriod);

            GameObject strikeDot = Dot(folder, "Strike Dot", dotMaterial, new Color(0.95f, 0.95f, 1f), ChannelSchemas.CollisionFields.Point, false, new Vector3(0f, 0.02f, 0f), false);
            strikeDot.transform.localScale = Vector3.one * 0.35f;
            PrefabUtility.SavePrefabAsset(strikeDot);
            new GameObject("Strike Dots").AddComponent<StreamPool>().Configure(StrikeChannel, strikeDot, null, 8);

            GameObject glow = Shape(PrimitiveType.Cylinder, "Glow", glowMaterial);
            Object.DestroyImmediate(glow.GetComponent<Collider>());
            glow.AddComponent<LinkGlowDot>().Configure(glow.GetComponent<Renderer>());
            GameObject glowPrefab = Prefab(glow, folder, "Glow");
            new GameObject("Glows").AddComponent<StreamPool>().Configure(GlowChannel, glowPrefab, null, 16);

            LinkConnection connection = Connection();
            connection.ClientName = LoopbackClient;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = sharesObject.AddComponent<LinkChannelShares>();
            shares.Configure(connection, LoopbackRows());
            TextMesh demand = Label("", new Vector3(-FloorSize.x * 0.5f, 0.01f, -FloorSize.z * 0.5f - 0.28f), 0.014f, TextAnchor.UpperLeft);
            demand.name = "Demand";
            demand.transform.rotation = Quaternion.Euler(36f, 0f, 0f);
            sharesObject.AddComponent<LinkShareStatus>().Configure(shares, demand);

            LinkHubDirectory directory = Directory(connection);
            Panel(directory, false);

            P1.Status(camera, $"3 Loopback Mapping: balls fall on the floor; each contact is a stream of the channel strike (collision), shared readable. " +
                              $"{LoadSession(LoopbackMapping)}. Its route " +
                              $"'{LoopRoute}' maps each strike into glow, a channel of another schema of this scene, drawn as a disc: where the ball " +
                              "struck; as wide as its speed, shrinking with its age (a modulation); as bright as a curve of its impulse; warm when fast, " +
                              "cool when slow (remaps). Edit the route in the window's Routes tab while the balls fall and the discs change.",
                connection);
            Save(scene, ScenePath(LoopbackMapping));
            WriteSession(SessionPath(LoopbackMapping), "Loopback Mapping", new[]
            {
                (LoopRoute, LoopbackClient, StrikeChannel, LoopbackClient, GlowChannel, ChannelSchemas.CollisionName, LinkGlowSchema.Name, LoopAssignments)
            });
        }

        // ---------------------------------------------------------------- 4 Two Clients

        public static readonly Vector3 LeftPadCentre = new(-1.5f, 0f, 0.8f);
        public static readonly Vector3 RightPadCentre = new(1.5f, 0f, 0.8f);
        public static readonly Vector3 TwoPadSize = new(2.2f, 0.05f, 1.3f);
        /// <summary>The guests of a side are drawn on the echo pad in front of it, at this distance from its pad.</summary>
        public static readonly Vector3 EchoForward = new(0f, 0f, -1.7f);
        public const string LeftToRight = "left to right";
        public const string RightToLeft = "right to left";
        public const int RightIdShift = 100;

        /// <summary>A side of scene 4 declares and shares its pad and its guests, and nothing else.</summary>
        public static ChannelDeclaration[] TwoDeclarations() => new[]
        {
            new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0.2f),
            new ChannelDeclaration(GuestChannel, ChannelSchemas.PointerName, tail: 0.2f),
        };

        public static LinkChannelShares.Row[] TwoRows() => new[]
        {
            new LinkChannelShares.Row(PadChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(GuestChannel, LinkShareAccess.Writable),
        };

        /// <summary>Where each side's demand is written: in a column under the scene, Left above Right.</summary>
        public static Vector3 DemandAt(int side) => new(-2.65f, 0.05f, -2.05f - 0.3f * side);

        /// <summary>One client of the scene: its channel hub, pad, echo pad, pointer source, pools, connection and shares, under one root.</summary>
        private static LinkConnection Side(string folder, Camera camera, string client, int side, Vector3 padCentre, Vector3 otherPadCentre, float mirror, int idShift,
            Material padMaterial, Material echoMaterial, Material dotMaterial, Color padColour, Color echoColour)
        {
            GameObject root = new(client);
            // Neither is the scene's default: each side's components find theirs above them.
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, false, TwoDeclarations());

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.SetParent(root.transform, false);
            pad.transform.position = padCentre;
            pad.transform.localScale = TwoPadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;
            Label($"{client}: pad, shared readable", padCentre + new Vector3(-TwoPadSize.x * 0.5f, 0.05f, TwoPadSize.z * 0.5f + 0.1f), 0.03f, TextAnchor.LowerLeft, root.transform)
                .transform.rotation = Quaternion.Euler(42f, 0f, 0f);
            Vector3 echoCentre = padCentre + EchoForward;
            GameObject echo = Shape(PrimitiveType.Cube, "Echo Pad", echoMaterial, root.transform);
            echo.transform.position = echoCentre;
            echo.transform.localScale = TwoPadSize;
            Label($"{client}: guest, shared writable,\nthe other's strokes", echoCentre + new Vector3(-TwoPadSize.x * 0.5f, 0.05f, -TwoPadSize.z * 0.5f - 0.05f), 0.022f,
                TextAnchor.UpperLeft, root.transform).transform.rotation = Quaternion.Euler(42f, 0f, 0f);

            GameObject source = new("Pointer Source");
            source.transform.SetParent(root.transform, false);
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            ScriptOnPad(script, camera, () => Strokes(camera, padCentre, TwoPadSize, mirror, idShift), PadLoop, live);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(PadChannel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            GameObject padDot = Dot(folder, $"{client} Pad Dot", dotMaterial, padColour, ChannelSchemas.PointerFields.World, false, new Vector3(0f, 0.08f, 0f), false);
            GameObject pads = new("Pad Dots");
            pads.transform.SetParent(root.transform, false);
            pads.AddComponent<StreamPool>().Configure(PadChannel, padDot, null, 4);
            // The other side's strokes, moved from its pad onto this side's echo pad.
            GameObject echoDot = Dot(folder, $"{client} Echo Dot", dotMaterial, echoColour, ChannelSchemas.PointerFields.World, false,
                echoCentre - otherPadCentre + new Vector3(0f, 0.08f, 0f), true);
            GameObject echoes = new("Echo Dots");
            echoes.transform.SetParent(root.transform, false);
            echoes.AddComponent<StreamPool>().Configure(GuestChannel, echoDot, null, 4);

            LinkConnection connection = Connection();
            connection.name = $"Link {client}";
            connection.transform.SetParent(root.transform, false);
            connection.ClientName = client;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = sharesObject.AddComponent<LinkChannelShares>();
            shares.Configure(connection, TwoRows());
            TextMesh demand = Label("", DemandAt(side), 0.016f, TextAnchor.UpperLeft, root.transform);
            demand.name = "Demand";
            demand.transform.rotation = Quaternion.Euler(42f, 0f, 0f);
            sharesObject.AddComponent<LinkShareStatus>().Configure(shares, demand);
            return connection;
        }

        [MenuItem(Menu + TwoClients)]
        public static void CreateTwoClients()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(1.25f, 4.4f, -4.6f), new Vector3(45f, 0f, 0f), 58f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material echoMaterial = Lit(folder, "Echo Pad", new Color(0.13f, 0.14f, 0.17f), smoothness: 0.2f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Color leftColour = new(1f, 0.7f, 0.35f), rightColour = new(0.45f, 0.85f, 1f);

            LinkConnection left = Side(folder, camera, LeftClient, 0, LeftPadCentre, RightPadCentre, 1f, 0, padMaterial, echoMaterial, dotMaterial, leftColour, rightColour);
            Side(folder, camera, RightClient, 1, RightPadCentre, LeftPadCentre, -1f, RightIdShift, padMaterial, echoMaterial, dotMaterial, rightColour, leftColour);

            LinkHubDirectory directory = Directory(left);
            Panel(directory, false);

            P1.Status(camera, $"4 Two Clients: two connections in one scene, {LeftClient} and {RightClient}, each with its own channel hub, a pad shared " +
                              $"readable and guest shared writable. {LoadSession(TwoClients)}. '{LeftToRight}' routes the left pad " +
                              $"(orange) to the right's guest, drawn on the right's echo pad, and '{RightToLeft}' the right pad (blue) to the left's. " +
                              "Disable one side's connection and its routes show a missing client in the panel and the window. The panel follows Left.",
                left);
            Save(scene, ScenePath(TwoClients));
            WriteSession(SessionPath(TwoClients), "Two Clients", new[]
            {
                (LeftToRight, LeftClient, PadChannel, RightClient, GuestChannel, ChannelSchemas.PointerName, ChannelSchemas.PointerName),
                (RightToLeft, RightClient, PadChannel, LeftClient, GuestChannel, ChannelSchemas.PointerName, ChannelSchemas.PointerName),
            });
        }

        /// <summary>The aspect the scripted strokes are laid out for: the scene tests' and a full HD screen's.</summary>
        public const float StrokeAspect = 16f / 9f;

        /// <summary>
        /// A point of the world in the camera's viewport at <see cref="StrokeAspect"/>, whatever the
        /// size of the Game view the builder runs with: a stroke written for another aspect misses
        /// its pad.
        /// </summary>
        public static Vector2 Viewport(Camera camera, Vector3 world)
        {
            _strokeWorlds?.Add(world);
            camera.aspect = StrokeAspect;
            Vector3 v = camera.WorldToViewportPoint(world);
            camera.ResetAspect();
            return new Vector2(v.x, v.y);
        }

        private static List<Vector3> _strokeWorlds;

        /// <summary>
        /// Gives the provider its script, made by <paramref name="strokes"/> through
        /// <see cref="Viewport"/>, and a <see cref="LinkStrokesFollowView"/> that holds the points of
        /// the world those were made from, so that in Play Mode the strokes stay on their pad
        /// whatever the shape of the Game view.
        /// </summary>
        public static void ScriptOnPad(ScriptedPointerProvider script, Camera camera, System.Func<ScriptedStroke[]> strokes, float loop, MonoBehaviour live)
        {
            _strokeWorlds = new List<Vector3>();
            ScriptedStroke[] made;
            Vector3[] worlds;
            try
            {
                made = strokes();
                worlds = _strokeWorlds.ToArray();
            }
            finally
            {
                _strokeWorlds = null;
            }
            script.Configure(made, loop, true, camera, live, 2f);
            script.gameObject.AddComponent<LinkStrokesFollowView>().Configure(script, camera, worlds);
        }

        /// <summary>The scripted strokes, from points of the pad to the camera's viewport.</summary>
        public static ScriptedStroke[] Strokes(Camera camera) => Strokes(camera, PadCentre, PadSize, 1f, 0);

        /// <summary>
        /// The scripted strokes on a pad of any centre and size, turned into the camera's viewport;
        /// <paramref name="mirror"/> -1 mirrors them left to right, and the ids are moved by <paramref name="idShift"/>.
        /// </summary>
        public static ScriptedStroke[] Strokes(Camera camera, Vector3 centre, Vector3 size, float mirror, int idShift)
        {
            ScriptedStroke[] strokes = new ScriptedStroke[PadStrokes.Length];
            for (int i = 0; i < PadStrokes.Length; i++)
            {
                var s = PadStrokes[i];
                Vector2[] viewport = new Vector2[s.points.Length];
                for (int p = 0; p < s.points.Length; p++)
                {
                    Vector3 world = centre + new Vector3(mirror * s.points[p].x * size.x, size.y * 0.5f, s.points[p].y * size.z);
                    viewport[p] = Viewport(camera, world);
                }
                strokes[i] = new ScriptedStroke(s.id + idShift, s.start, s.duration, viewport) { pressure = s.pressure };
            }
            return strokes;
        }


        // ---------------------------------------------------------------- notes (5 and 6)

        public const string TouchClient = "Touch To MPE";
        public const string StrikesClient = "Strikes To Notes";
        /// <summary>The hub channel of the note schema the routes of scenes 5 and 6 write, and the note outputs play.</summary>
        public const string NotesHubChannel = "notes";
        /// <summary>The port the note outputs play on: a virtual port the hub makes by that name where it can (Channels.md §8.2).</summary>
        public const string NotesPort = "Link Notes";
        public const string TouchOutput = "touch mpe";
        public const string StrikesOutput = "bars";

        public const string KeysTouch = "touch", KeysChannel = "keys", PadsPointer = "pad", PadsChannel = "pads";
        public const string KeysRoute = "keys to notes", PadsRoute = "pads to notes";
        public const string BarsContacts = "contacts", BarsChannel = "strikes", BarsRoute = "strikes to notes";

        /// <summary>
        /// The default mappings of Channels.md §8.4 for the pitched schemas, as <c>link-channels</c>
        /// writes them (<c>defaults.rs</c>); <c>scene_sessions.rs</c> fails when they differ.
        /// </summary>
        private const string Velocity = "{ \"to\": \"velocity\", \"kind\": \"modulation\",\n" +
                                        "          \"base\": { \"from\": \"{0}\", \"in\": [0, {1}], \"out\": [{2}, 1], \"curve\": { \"type\": \"power\", \"exponent\": 0.5 } },\n" +
                                        "          \"modulators\": [ { \"from\": \"incidence\", \"in\": [0, 1], \"out\": [0.5, 1], \"amount\": 1, \"op\": \"multiply\" } ] }";

        private static string VelocityOf(string from, string most, string low) =>
            Velocity.Replace("{0}", from).Replace("{1}", most).Replace("{2}", low);

        private static string Bend(string position, string start, string low, string high) =>
            "{ \"to\": \"bend\", \"kind\": \"modulation\", \"clamp\": false,\n" +
            $"          \"base\": {{ \"from\": \"{position}\", \"in\": [{low}, {high}], \"out\": [-12, 12] }},\n" +
            $"          \"modulators\": [ {{ \"from\": \"{start}\", \"in\": [{low}, {high}], \"out\": [12, -12], \"amount\": 1, \"op\": \"add\" }} ] }}";

        public static string PitchedTouchMapping =>
            "[\n" +
            "        { \"to\": \"pitch\", \"kind\": \"copy\", \"from\": \"pitch\" },\n" +
            "        " + VelocityOf("approachSpeed", "2", "0.2") + ",\n" +
            "        { \"to\": \"pressure\", \"kind\": \"remap\", \"from\": \"depth\", \"in\": [0, 0.05], \"out\": [0, 1] },\n" +
            "        { \"to\": \"slide\", \"kind\": \"remap\", \"from\": \"position.z\", \"in\": [-0.5, 0.5], \"out\": [0, 1] },\n" +
            "        " + Bend("position.x", "startPosition.x", "-0.5", "0.5") + ",\n" +
            "        { \"to\": \"releaseVelocity\", \"kind\": \"remap\", \"from\": \"partSpeed\", \"in\": [0, 2], \"out\": [0, 1] } ]";

        public static string PitchedPointerMapping =>
            "[\n" +
            "        { \"to\": \"pitch\", \"kind\": \"copy\", \"from\": \"pitch\" },\n" +
            "        { \"to\": \"velocity\", \"kind\": \"constant\", \"value\": 0.8 },\n" +
            "        { \"to\": \"slide\", \"kind\": \"remap\", \"from\": \"position.y\", \"in\": [0, 1], \"out\": [0, 1] },\n" +
            "        " + Bend("position.x", "startPosition.x", "0", "1") + ",\n" +
            "        { \"to\": \"releaseVelocity\", \"kind\": \"constant\", \"value\": 0.5 } ]";

        public static string PitchedCollisionMapping =>
            "[\n" +
            "        { \"to\": \"pitch\", \"kind\": \"copy\", \"from\": \"pitch\" },\n" +
            "        " + VelocityOf("momentum", "1.5", "0.15") + ",\n" +
            "        { \"to\": \"pressure\", \"kind\": \"remap\", \"from\": \"force\", \"in\": [0, 20], \"out\": [0, 1] },\n" +
            "        { \"to\": \"slide\", \"kind\": \"remap\", \"from\": \"slideSpeed\", \"in\": [0, 1], \"out\": [0, 1] },\n" +
            "        { \"to\": \"bend\", \"kind\": \"remap\", \"from\": \"twist\", \"in\": [-90, 90], \"out\": [-2, 2] },\n" +
            "        { \"to\": \"releaseVelocity\", \"kind\": \"remap\", \"from\": \"partSpeed\", \"in\": [0, 2], \"out\": [0, 1] } ]";

        private static string NotesHubChannels => "[ { \"channel\": " + Quote(NotesHubChannel) + ", \"schema\": \"note\", \"streams\": 64 } ]";

        private static string NoteOutput(string name, string mode, int midiChannel, float leastLength) =>
            "[ { \"name\": " + Quote(name) + ", \"channel\": " + Quote(NotesHubChannel) + ", \"port\": " + Quote(NotesPort) + ", \"on\": true,\n" +
            "      \"mode\": " + Quote(mode) + ", \"zone\": \"lower\", \"members\": 15, \"midiChannel\": " + midiChannel.ToString(CultureInfo.InvariantCulture) +
            ", \"polyPressure\": true, \"slideController\": 74,\n" +
            "      \"velocity\": 0.8, \"releaseVelocity\": 0.5, \"leastLength\": " + leastLength.ToString("0.###", CultureInfo.InvariantCulture) + " } ]";

        /// <summary>The note output a scene's caption and its lit targets follow, written beside it.</summary>
        public static string NoteOutputOf(string scene) => scene == StrikesToNotes ? StrikesOutput : TouchOutput;

        private static LinkSoundingKeys SoundingKeys(LinkHubDirectory directory, string output, int[] keys, Renderer[] targets, Material[] idle, Material lit,
            Vector3 at, float tilt)
        {
            TextMesh text = Label("", at, 0.007f, TextAnchor.UpperLeft);
            text.name = "Sounding";
            text.transform.rotation = Quaternion.Euler(tilt, 0f, 0f);
            LinkSoundingKeys sounding = text.gameObject.AddComponent<LinkSoundingKeys>();
            sounding.Configure(directory, output, keys, targets, idle, lit, text);
            return sounding;
        }

        // ---------------------------------------------------------------- 5 Touch To MPE

        /// <summary>The keys: touch volumes, C major from middle C.</summary>
        public static readonly int[] KeyPitches = { 60, 62, 64, 65, 67, 69, 71, 72 };
        /// <summary>A key's volume, in metres: not scaled, so that positions are metres from its centre.</summary>
        public static readonly Vector3 KeySize = new(0.14f, 0.12f, 0.5f);
        public const float KeySpacing = 0.16f;
        public const float KeysZ = 0.45f;
        public const float FingerRadius = 0.03f;

        /// <summary>The pads: a row read by the pointer, C minor pentatonic from C3.</summary>
        public static readonly int[] PadPitches = { 48, 51, 53, 55, 58 };
        public static readonly Vector3 PadOfRowSize = new(0.24f, 0.03f, 0.3f);
        public const float PadSpacing = 0.28f;
        public const float PadsZ = -0.45f;
        public const float PadsLoop = 7f;

        public static Vector3 KeyCentre(int i) => new((i - (KeyPitches.Length - 1) * 0.5f) * KeySpacing, KeySize.y * 0.5f, KeysZ);
        public static Vector3 PadOfRowCentre(int i) => new((i - (PadPitches.Length - 1) * 0.5f) * PadSpacing, 0f, PadsZ);

        /// <summary>The scripted fingers: the key each presses, and how fast it goes down and up, sideways and along.</summary>
        public static readonly (int key, Vector3 cycles, Vector3 phase)[] Fingers =
        {
            (0, new Vector3(0.23f, 0.7f, 0.17f), new Vector3(0f, 0f, 0f)),
            (2, new Vector3(0.31f, 0.53f, 0.13f), new Vector3(0.25f, 0.4f, 0.5f)),
            (4, new Vector3(0.19f, 0.41f, 0.21f), new Vector3(0.6f, 0.15f, 0.2f)),
        };

        /// <summary>Where a finger moves: over its key, from above the volume to two thirds into it; a little sideways (a bend) and along (a slide).</summary>
        public static (Vector3 centre, Vector3 size) FingerPath(int key) =>
            (KeyCentre(key) + new Vector3(0f, 0.06f, 0f), new Vector3(0.06f, 0.18f, 0.3f));

        public static ChannelDeclaration[] TouchDeclarations() => new[]
        {
            new ChannelDeclaration(KeysTouch, ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(KeysChannel, LinkPitchedSchemas.PitchedTouchName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(PadsPointer, ChannelSchemas.PointerName, tail: 0.2f),
            new ChannelDeclaration(PadsChannel, LinkPitchedSchemas.PitchedPointerName, tail: 0.2f),
        };

        public static LinkChannelShares.Row[] TouchRows() => new[]
        {
            new LinkChannelShares.Row(KeysChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(PadsChannel, LinkShareAccess.Readable),
        };

        [MenuItem(Menu + TouchToMpe)]
        public static void CreateTouchToMpe()
        {
            LinkPitchedSchemas.EnsureRegistered();
            MidiNoteSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            // To the left of the panel's column at the right of the screen.
            Camera camera = Stage(new Vector3(0.5f, 1.75f, -1.25f), new Vector3(55f, 0f, 0f), 55f);
            Material keyIdle = Lit(folder, "Key", new Color(0.78f, 0.78f, 0.74f), smoothness: 0.5f);
            Material keyLit = Lit(folder, "Key Sounding", new Color(0.35f, 0.95f, 0.5f), emissive: true, smoothness: 0.5f);
            Material padIdle = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material padLit = Lit(folder, "Pad Sounding", new Color(0.45f, 0.8f, 1f), emissive: true, smoothness: 0.3f);
            Material fingerMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, TouchDeclarations());
            root.AddComponent<LinkPitchOperation>().Configure(KeysTouch, KeysChannel);
            root.AddComponent<LinkPitchOperation>().Configure(PadsPointer, PadsChannel, PadPitches[0]);

            // The keyboard: a touch volume a key, each with its pitch, its body a slab at its floor.
            GameObject keyboard = new("Keyboard");
            Renderer[] keyBodies = new Renderer[KeyPitches.Length];
            for (int i = 0; i < KeyPitches.Length; i++)
            {
                GameObject key = new($"Key {LinkNoteOutputInfo.KeyName(KeyPitches[i])}");
                key.transform.SetParent(keyboard.transform, false);
                key.transform.position = KeyCentre(i);
                BoxCollider zone = key.AddComponent<BoxCollider>();
                zone.size = KeySize;
                zone.isTrigger = true;
                key.AddComponent<TouchSource>().Configure(KeysTouch, zone);
                key.AddComponent<LinkPitch>().Configure(KeyPitches[i]);
                GameObject body = Shape(PrimitiveType.Cube, "Body", keyIdle, key.transform);
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.localPosition = new Vector3(0f, -KeySize.y * 0.5f, 0f);
                body.transform.localScale = new Vector3(KeySize.x - 0.01f, 0.02f, KeySize.z);
                keyBodies[i] = body.GetComponent<Renderer>();
                TextMesh name = Label(LinkNoteOutputInfo.KeyName(KeyPitches[i]), KeyCentre(i) + new Vector3(0f, -KeySize.y * 0.5f + 0.012f, -KeySize.z * 0.5f + 0.03f), 0.012f,
                    TextAnchor.LowerCenter, key.transform);
                name.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                name.color = new Color(0.15f, 0.16f, 0.2f); // dark on a light key
            }
            Label("keys: a touch volume each, with its pitch; shared as keys (pitchedTouch)",
                KeyCentre(0) + new Vector3(-KeySize.x * 0.5f, -KeySize.y * 0.5f, KeySize.z * 0.5f + 0.04f), 0.008f, TextAnchor.LowerLeft)
                .transform.rotation = Quaternion.Euler(55f, 0f, 0f);

            GameObject fingers = new("Fingers");
            for (int i = 0; i < Fingers.Length; i++)
            {
                var f = Fingers[i];
                (Vector3 centre, Vector3 size) = FingerPath(f.key);
                GameObject finger = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                finger.name = $"Finger {i + 1}";
                finger.transform.SetParent(fingers.transform, false);
                finger.transform.localScale = Vector3.one * FingerRadius * 2f;
                finger.GetComponent<Renderer>().sharedMaterial = fingerMaterial;
                finger.AddComponent<TouchActor>();
                LinkActorMover mover = finger.AddComponent<LinkActorMover>();
                mover.Configure(centre, size, f.cycles, f.phase);
                mover.Place(0.0);
            }

            // The pads: one pointer source a pad, every one fed by the mouse, or by the script when the mouse is idle.
            GameObject pointers = new("Pointers");
            InputSystemPointerProvider live = pointers.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = pointers.AddComponent<ScriptedPointerProvider>();
            ScriptOnPad(script, camera, () => PadStrokesOnRow(camera), PadsLoop, live);
            GameObject pads = new("Pads");
            Renderer[] padBodies = new Renderer[PadPitches.Length];
            for (int i = 0; i < PadPitches.Length; i++)
            {
                GameObject pad = Solid($"Pad {LinkNoteOutputInfo.KeyName(PadPitches[i])}", padIdle, pads.transform);
                pad.transform.position = PadOfRowCentre(i);
                pad.transform.localScale = PadOfRowSize;
                pad.AddComponent<InteractionEndpoint>();
                pad.AddComponent<LinkPitch>().Configure(PadPitches[i]);
                pad.AddComponent<PointerChannelSource>().ConfigureCollider(PadsPointer, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);
                padBodies[i] = pad.GetComponent<Renderer>();
                Label(LinkNoteOutputInfo.KeyName(PadPitches[i]), PadOfRowCentre(i) + new Vector3(0f, PadOfRowSize.y * 0.5f + 0.002f, -PadOfRowSize.z * 0.5f + 0.03f), 0.012f,
                    TextAnchor.LowerCenter, pads.transform).transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            Label("pads: press with the mouse and slide sideways to bend; shared as pads (pitchedPointer)",
                PadOfRowCentre(0) + new Vector3(-PadOfRowSize.x * 0.5f, 0f, -PadOfRowSize.z * 0.5f - 0.03f), 0.006f, TextAnchor.UpperLeft)
                .transform.rotation = Quaternion.Euler(55f, 0f, 0f);

            LinkConnection connection = Connection();
            connection.ClientName = TouchClient;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = sharesObject.AddComponent<LinkChannelShares>();
            shares.Configure(connection, TouchRows());
            LinkHubDirectory directory = Directory(connection);
            Panel(directory, false);

            // A key lights green and a pad blue while the hub sounds its note, whichever played it.
            LinkSoundingKeys keysLit = SoundingKeys(directory, TouchOutput, (int[])KeyPitches.Clone(), keyBodies, Fill(keyBodies.Length, keyIdle), keyLit,
                PadOfRowCentre(0) + new Vector3(-PadOfRowSize.x * 0.5f, 0f, -PadOfRowSize.z * 0.5f - 0.09f), 55f);
            LinkSoundingKeys padsLit = SoundingKeys(directory, TouchOutput, (int[])PadPitches.Clone(), padBodies, Fill(padBodies.Length, padIdle), padLit,
                Vector3.zero, 42f);
            // One caption is enough: the pads' text is not shown.
            padsLit.GetComponent<MeshRenderer>().enabled = false;
            padsLit.name = "Sounding Pads";
            keysLit.name = "Sounding";

            P1.Status(camera, $"5 Touch To MPE: a keyboard of touch volumes, each with its pitch (C major from C4), played by three scripted fingers, " +
                              $"and a row of pads (C minor pentatonic from C3) played by the mouse, or by a script when the mouse is idle. A Link Pitch " +
                              $"Operation writes each contact's target pitch; keys and pads are shared readable. The scene has no MIDI. " +
                              $"{LoadSession(TouchToMpe)}: its routes map them by the default mappings to its channel notes, which '{TouchOutput}' plays " +
                              $"as MPE on the port '{NotesPort}' (made by the hub). Choose that port as the MIDI input of an MPE synth or a track of Live. " +
                              "A key or pad lights while the hub says its note sounds.", connection);
            Save(scene, ScenePath(TouchToMpe));
            WriteSession(SessionPath(TouchToMpe), "Touch To MPE", new[]
            {
                (KeysRoute, TouchClient, KeysChannel, "hub", NotesHubChannel, LinkPitchedSchemas.PitchedTouchName, MidiNoteSchema.Name, PitchedTouchMapping),
                (PadsRoute, TouchClient, PadsChannel, "hub", NotesHubChannel, LinkPitchedSchemas.PitchedPointerName, MidiNoteSchema.Name, PitchedPointerMapping),
            }, NotesHubChannels, NoteOutput(TouchOutput, "mpe", 1, 0f));
        }

        /// <summary>A cube that keeps its collider (<c>Shape</c> takes it away).</summary>
        private static GameObject Solid(string name, Material material, Transform parent)
        {
            GameObject o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            if (parent != null) o.transform.SetParent(parent, false);
            o.GetComponent<Renderer>().sharedMaterial = material;
            return o;
        }

        private static Material[] Fill(int count, Material material)
        {
            Material[] all = new Material[count];
            for (int i = 0; i < count; i++) all[i] = material;
            return all;
        }

        /// <summary>Two scripted strokes on the pads: one that slides across a pad and back (a bend), one that holds still.</summary>
        public static ScriptedStroke[] PadStrokesOnRow(Camera camera)
        {
            Vector2 V(int pad, float x, float z)
            {
                return Viewport(camera, PadOfRowCentre(pad) + new Vector3(x * PadOfRowSize.x, PadOfRowSize.y * 0.5f, z * PadOfRowSize.z));
            }
            return new[]
            {
                new ScriptedStroke(5101, 0.5f, 2.4f, V(1, -0.3f, 0f), V(1, 0.3f, 0.1f), V(1, -0.1f, -0.1f)) { pressure = 0.9f },
                new ScriptedStroke(5102, 3.6f, 1.6f, V(3, 0f, 0f), V(3, 0.02f, 0.05f)) { pressure = 0.6f },
            };
        }

        // ---------------------------------------------------------------- 6 Strikes To Notes

        /// <summary>The bars: C major from C5, shorter as they go up.</summary>
        public static readonly int[] BarPitches = { 72, 74, 76, 77, 79, 81, 83, 84 };
        public const float BarSpacing = 0.13f, BarWidth = 0.09f, BarHeight = 0.04f, BarTilt = 12f;
        public const float StrikerRadius = 0.035f, StrikerMass = 0.3f, StrikerBounce = 0.5f, StrikePeriod = 3f;
        public const int StrikerCount = 4;
        /// <summary>The longest a contact stays a stream (s).</summary>
        public const float BarStrikeLength = 0.6f;

        public static Vector3 BarCentre(int i) => new((i - (BarPitches.Length - 1) * 0.5f) * BarSpacing, 0f, 0f);
        public static float BarLength(int i) => Mathf.Lerp(0.5f, 0.3f, i / (float)(BarPitches.Length - 1));

        /// <summary>Where the strikers fall from, in turn: above a bar, from a height that sets the momentum.</summary>
        public static readonly (int bar, float height)[] StrikeDrops =
        {
            (0, 0.5f), (2, 0.9f), (4, 0.7f), (7, 1.2f), (5, 0.4f), (3, 1.0f), (1, 0.6f), (6, 0.8f),
        };

        public static Vector3[] StrikePlaces()
        {
            Vector3[] places = new Vector3[StrikeDrops.Length];
            for (int i = 0; i < places.Length; i++)
                places[i] = BarCentre(StrikeDrops[i].bar) + new Vector3(0f, StrikeDrops[i].height, 0.02f);
            return places;
        }

        public static ChannelDeclaration[] StrikesDeclarations() => new[]
        {
            new ChannelDeclaration(BarsContacts, ChannelSchemas.CollisionName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(BarsChannel, LinkPitchedSchemas.PitchedCollisionName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
        };

        public static LinkChannelShares.Row[] StrikesRows() => new[] { new LinkChannelShares.Row(BarsChannel, LinkShareAccess.Readable) };

        [MenuItem(Menu + StrikesToNotes)]
        public static void CreateStrikesToNotes()
        {
            LinkPitchedSchemas.EnsureRegistered();
            MidiNoteSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0.3f, 1.15f, -1.45f), new Vector3(32f, 0f, 0f), 55f);
            Material barIdle = Lit(folder, "Bar", new Color(0.62f, 0.42f, 0.26f), smoothness: 0.55f);
            Material barLit = Lit(folder, "Bar Sounding", new Color(1f, 0.8f, 0.35f), emissive: true, smoothness: 0.55f);
            Material floorMaterial = Lit(folder, "Floor", new Color(0.14f, 0.15f, 0.18f), smoothness: 0.2f);
            Material strikerMaterial = Lit(folder, "Ball", new Color(0.8f, 0.8f, 0.85f), smoothness: 0.7f);
            PhysicsMaterial bounce = Bouncy(folder, "Striker Bounce", StrikerBounce);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, StrikesDeclarations());
            root.AddComponent<LinkPitchOperation>().Configure(BarsContacts, BarsChannel, BarPitches[0]);

            GameObject bars = new("Bars");
            Renderer[] bodies = new Renderer[BarPitches.Length];
            for (int i = 0; i < BarPitches.Length; i++)
            {
                GameObject bar = Solid($"Bar {LinkNoteOutputInfo.KeyName(BarPitches[i])}", barIdle, bars.transform);
                bar.transform.SetPositionAndRotation(BarCentre(i), Quaternion.Euler(-BarTilt, 0f, 0f)); // tilted down towards the camera: a ball bounces off
                bar.transform.localScale = new Vector3(BarWidth, BarHeight, BarLength(i));
                bar.GetComponent<Collider>().sharedMaterial = bounce;
                bar.AddComponent<InteractionEndpoint>();
                bar.AddComponent<LinkPitch>().Configure(BarPitches[i]);
                bar.AddComponent<CollisionChannelSource>().Configure(BarsContacts, 0.02f, BarStrikeLength);
                bodies[i] = bar.GetComponent<Renderer>();
                Label(LinkNoteOutputInfo.KeyName(BarPitches[i]), BarCentre(i) + new Vector3(0f, -0.02f, -BarLength(i) * 0.5f - 0.03f), 0.012f, TextAnchor.UpperCenter)
                    .transform.rotation = Quaternion.Euler(30f, 0f, 0f);
            }
            GameObject floor = Solid("Floor", floorMaterial, null);
            floor.transform.position = new Vector3(0f, -0.45f, -0.1f);
            floor.transform.localScale = new Vector3(2.4f, 0.05f, 1.6f);

            GameObject strikersRoot = new("Strikers");
            Rigidbody[] strikers = new Rigidbody[StrikerCount];
            Vector3[] places = StrikePlaces();
            for (int i = 0; i < StrikerCount; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Striker {i + 1}";
                ball.transform.SetParent(strikersRoot.transform, false);
                ball.transform.position = places[i] + new Vector3(0f, 8f, 0f); // above the camera until its first turn
                ball.transform.localScale = Vector3.one * (2f * StrikerRadius);
                ball.GetComponent<Renderer>().sharedMaterial = strikerMaterial;
                ball.GetComponent<Collider>().sharedMaterial = bounce;
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = StrikerMass;
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                strikers[i] = body;
            }
            strikersRoot.AddComponent<LinkBallDrop>().Configure(strikers, places, StrikePeriod);

            LinkConnection connection = Connection();
            connection.ClientName = StrikesClient;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            sharesObject.AddComponent<LinkChannelShares>().Configure(connection, StrikesRows());
            LinkHubDirectory directory = Directory(connection);
            Panel(directory, false);

            SoundingKeys(directory, StrikesOutput, (int[])BarPitches.Clone(), bodies, Fill(bodies.Length, barIdle), barLit,
                BarCentre(0) + new Vector3(-BarWidth * 0.5f, -0.06f, -0.36f), 30f);

            P1.Status(camera, $"6 Strikes To Notes: balls fall on a row of bars, each bar with its pitch (C major from C5). Each contact is a stream " +
                              $"of a collision channel; a Link Pitch Operation gives it the pitch of the bar it struck, and strikes (pitchedCollision) " +
                              $"is shared readable. {LoadSession(StrikesToNotes)}. Its route maps each strike to a note by the default " +
                              $"mapping, the momentum as the velocity, and '{StrikesOutput}' plays it as plain MIDI on the port '{NotesPort}'. " +
                              "A bar lights while the hub says its note sounds.", connection);
            Save(scene, ScenePath(StrikesToNotes));
            WriteSession(SessionPath(StrikesToNotes), "Strikes To Notes", new[]
            {
                (BarsRoute, StrikesClient, BarsChannel, "hub", NotesHubChannel, LinkPitchedSchemas.PitchedCollisionName, MidiNoteSchema.Name, PitchedCollisionMapping),
            }, NotesHubChannels, NoteOutput(StrikesOutput, "plain", 1, 0.08f));
        }

        // ---------------------------------------------------------------- 7 Channel Latency

        public const string LatencyClient = "Channel Latency";
        public const string EchoChannel = "echo";
        public const string LatencyOutput = "latency notes";
        public static readonly Vector3 LatencyPadCentre = new(-1.55f, 0f, 0.75f);
        public static readonly Vector3 LatencyPadSize = new(1.4f, 0.05f, 0.9f);
        /// <summary>Where the strokes that come back are drawn: beside the pad.</summary>
        public static readonly Vector3 LatencyEchoOffset = new(1.6f, 0f, 0f);
        /// <summary>Three bars, struck in turn: the contacts whose notes the hub measures.</summary>
        public static readonly int[] LatencyBarPitches = { 72, 76, 79 };
        public static readonly Vector3 LatencyBarsCentre = new(1.55f, 0f, 0.75f);
        public const float LatencyStrikePeriod = 1.5f;
        public static Vector3 LatencyBarCentre(int i) => LatencyBarsCentre + new Vector3((i - 1) * 0.2f, 0f, 0f);
        public static readonly Vector3 DelaysAt = new(-1.0f, 0.02f, -0.15f);
        public const float DelaysWidth = 2.6f, DelaysSpacing = 0.3f;

        public static readonly (int bar, float height)[] LatencyDrops = { (0, 0.6f), (1, 0.9f), (2, 0.7f), (1, 0.5f) };

        public static Vector3[] LatencyDropPlaces()
        {
            Vector3[] places = new Vector3[LatencyDrops.Length];
            for (int i = 0; i < places.Length; i++)
                places[i] = LatencyBarCentre(LatencyDrops[i].bar) + new Vector3(0f, LatencyDrops[i].height, 0.02f);
            return places;
        }

        public static ChannelDeclaration[] LatencyDeclarations() => new[]
        {
            new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0.2f),
            new ChannelDeclaration(EchoChannel, ChannelSchemas.PointerName, tail: 0.2f),
            new ChannelDeclaration(BarsContacts, ChannelSchemas.CollisionName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
            new ChannelDeclaration(BarsChannel, LinkPitchedSchemas.PitchedCollisionName, initialStrands: 8, maximumStrands: 32, tail: 0.2f),
        };

        public static LinkChannelShares.Row[] LatencyRows() => new[]
        {
            new LinkChannelShares.Row(PadChannel, LinkShareAccess.Readable),
            new LinkChannelShares.Row(EchoChannel, LinkShareAccess.Writable),
            new LinkChannelShares.Row(BarsChannel, LinkShareAccess.Readable),
        };

        /// <summary>The rows of <see cref="LinkChannelLatencyView"/>, flat in front of the pads, on a scale from 10 µs to 100 ms.</summary>
        private static LinkChannelLatencyView ChannelDelays(string folder, LinkConnection connection, LinkChannelShares shares, LinkHubDirectory directory)
        {
            Material track = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));
            Material median = Lit(folder, "Median", new Color(0.3f, 0.75f, 1f));
            Material mark = Lit(folder, "Mark", new Color(1f, 0.6f, 0.25f));
            Material worst = Lit(folder, "Worst", new Color(1f, 0.25f, 0.25f));
            GameObject view = new("Delays");
            // Facing the camera, its rows going down towards it.
            view.transform.SetPositionAndRotation(DelaysAt, Quaternion.Euler(48f, 0f, 0f));
            int rows = LinkChannelLatencyView.Rows;
            Transform[] medians = new Transform[rows], p99s = new Transform[rows], worsts = new Transform[rows];
            TextMesh[] values = new TextMesh[rows];
            for (int i = 0; i < rows; i++)
            {
                Transform row = new GameObject(LinkChannelLatencyView.RowNames[i]).transform;
                row.SetParent(view.transform, false);
                row.localPosition = new Vector3(0f, -(i + 0.5f) * DelaysSpacing, 0f);
                TextMesh name = Label(LinkChannelLatencyView.RowNames[i], Vector3.zero, 0.011f, TextAnchor.MiddleRight, row);
                name.transform.localPosition = new Vector3(-0.08f, 0f, 0f);
                name.transform.localRotation = Quaternion.identity;
                GameObject guide = Shape(PrimitiveType.Cube, "Scale", track, row);
                guide.transform.localPosition = new Vector3(DelaysWidth * 0.5f, 0f, 0.01f);
                guide.transform.localScale = new Vector3(DelaysWidth, 0.012f, 0.012f);
                medians[i] = Shape(PrimitiveType.Cube, "Median", median, row).transform;
                medians[i].localScale = new Vector3(0.01f, 0.07f, 0.02f);
                p99s[i] = Shape(PrimitiveType.Cube, "P99", mark, row).transform;
                p99s[i].localScale = new Vector3(0.012f, 0.1f, 0.025f);
                worsts[i] = Shape(PrimitiveType.Cube, "Worst", worst, row).transform;
                worsts[i].localScale = new Vector3(0.012f, 0.12f, 0.025f);
                values[i] = Label("", Vector3.zero, 0.009f, TextAnchor.UpperLeft, row);
                values[i].transform.localPosition = new Vector3(0.02f, -0.07f, 0f);
                values[i].transform.localRotation = Quaternion.identity;
                values[i].name = "Value";
            }
            string[] ticks = { "10 µs", "100 µs", "1 ms", "10 ms", "100 ms" };
            for (int t = 0; t < ticks.Length; t++)
            {
                float x = t / 4f * DelaysWidth;
                TextMesh tickLabel = Label(ticks[t], Vector3.zero, 0.009f, TextAnchor.LowerCenter, view.transform);
                tickLabel.transform.localPosition = new Vector3(x, 0.02f, 0f);
                tickLabel.transform.localRotation = Quaternion.identity;
                GameObject tick = Shape(PrimitiveType.Cube, "Tick " + ticks[t], track, view.transform);
                tick.transform.localPosition = new Vector3(x, -rows * DelaysSpacing * 0.5f, 0.015f);
                tick.transform.localScale = new Vector3(0.004f, rows * DelaysSpacing, 0.004f);
            }
            LinkChannelLatencyView latency = view.AddComponent<LinkChannelLatencyView>();
            latency.Configure(connection, shares, EchoChannel, directory, LatencyOutput, medians, p99s, worsts, values, DelaysWidth);
            return latency;
        }

        [MenuItem(Menu + ChannelLatency)]
        public static void CreateChannelLatency()
        {
            LinkPitchedSchemas.EnsureRegistered();
            MidiNoteSchema.EnsureRegistered();
            Scene scene = NewScene();
            string folder = Folder(Phase);
            // To the right of the scene, so that the panel's column at the right of the screen hides none of it.
            Camera camera = Stage(new Vector3(0.75f, 2.6f, -2.45f), new Vector3(48f, 0f, 0f), 55f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material echoMaterial = Lit(folder, "Echo Pad", new Color(0.13f, 0.14f, 0.17f), smoothness: 0.2f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material barIdle = Lit(folder, "Bar", new Color(0.62f, 0.42f, 0.26f), smoothness: 0.55f);
            Material barLit = Lit(folder, "Bar Sounding", new Color(1f, 0.8f, 0.35f), emissive: true, smoothness: 0.55f);
            Material floorMaterial = Lit(folder, "Floor", new Color(0.14f, 0.15f, 0.18f), smoothness: 0.2f);
            Material strikerMaterial = Lit(folder, "Ball", new Color(0.8f, 0.8f, 0.85f), smoothness: 0.7f);
            PhysicsMaterial bounce = Bouncy(folder, "Striker Bounce", StrikerBounce);

            GameObject root = new("Channels");
            root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Game, true, LatencyDeclarations());
            root.AddComponent<LinkPitchOperation>().Configure(BarsContacts, BarsChannel, LatencyBarPitches[0]);

            // The pad, played by three scripted fingers until someone presses it, and where its strokes come back.
            GameObject pad = Solid("Pad", padMaterial, null);
            pad.transform.position = LatencyPadCentre;
            pad.transform.localScale = LatencyPadSize;
            Label("pad: shared readable", LatencyPadCentre + new Vector3(-LatencyPadSize.x * 0.5f, 0.03f, LatencyPadSize.z * 0.5f + 0.16f), 0.012f, TextAnchor.LowerLeft)
                .transform.rotation = Quaternion.Euler(48f, 0f, 0f);
            GameObject echo = Shape(PrimitiveType.Cube, "Echo Pad", echoMaterial);
            echo.transform.position = LatencyPadCentre + LatencyEchoOffset;
            echo.transform.localScale = LatencyPadSize;
            Label("echo: shared writable, the route back", LatencyPadCentre + LatencyEchoOffset + new Vector3(-LatencyPadSize.x * 0.5f, 0.03f, LatencyPadSize.z * 0.5f + 0.16f),
                0.012f, TextAnchor.LowerLeft).transform.rotation = Quaternion.Euler(48f, 0f, 0f);

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            ScriptOnPad(script, camera, () => Strokes(camera, LatencyPadCentre, LatencyPadSize, 1f, 4000), PadLoop, live);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(PadChannel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            GameObject padDot = Dot(folder, "Latency Pad Dot", dotMaterial, new Color(0.85f, 0.9f, 1f), ChannelSchemas.PointerFields.World, false, new Vector3(0f, 0.06f, 0f), false);
            new GameObject("Pad Dots").AddComponent<StreamPool>().Configure(PadChannel, padDot, null, 4);
            GameObject echoDot = Dot(folder, "Latency Echo Dot", dotMaterial, new Color(0.45f, 0.85f, 1f), ChannelSchemas.PointerFields.World, false,
                LatencyEchoOffset + new Vector3(0f, 0.06f, 0f), true, ageSize: 0.012f);
            new GameObject("Echo Dots").AddComponent<StreamPool>().Configure(EchoChannel, echoDot, null, 4);

            // Three bars, struck in turn, whose notes the hub plays and measures.
            GameObject bars = new("Bars");
            Renderer[] bodies = new Renderer[LatencyBarPitches.Length];
            for (int i = 0; i < LatencyBarPitches.Length; i++)
            {
                GameObject bar = Solid($"Bar {LinkNoteOutputInfo.KeyName(LatencyBarPitches[i])}", barIdle, bars.transform);
                bar.transform.SetPositionAndRotation(LatencyBarCentre(i), Quaternion.Euler(-BarTilt, 0f, 0f));
                bar.transform.localScale = new Vector3(BarWidth * 1.4f, BarHeight, 0.5f);
                bar.GetComponent<Collider>().sharedMaterial = bounce;
                bar.AddComponent<InteractionEndpoint>();
                bar.AddComponent<LinkPitch>().Configure(LatencyBarPitches[i]);
                bar.AddComponent<CollisionChannelSource>().Configure(BarsContacts, 0.02f, BarStrikeLength);
                bodies[i] = bar.GetComponent<Renderer>();
            }
            Label("strikes: shared readable, to notes", LatencyBarsCentre + new Vector3(-0.35f, 0.03f, 0.35f), 0.012f, TextAnchor.LowerLeft)
                .transform.rotation = Quaternion.Euler(48f, 0f, 0f);
            GameObject floor = Solid("Floor", floorMaterial, null);
            floor.transform.position = new Vector3(1.55f, -0.3f, 0.95f);
            floor.transform.localScale = new Vector3(0.9f, 0.05f, 0.7f);

            GameObject strikersRoot = new("Strikers");
            Vector3[] places = LatencyDropPlaces();
            Rigidbody[] strikers = new Rigidbody[2];
            for (int i = 0; i < strikers.Length; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Striker {i + 1}";
                ball.transform.SetParent(strikersRoot.transform, false);
                ball.transform.position = places[i] + new Vector3(0f, 8f, 0f);
                ball.transform.localScale = Vector3.one * (2f * StrikerRadius);
                ball.GetComponent<Renderer>().sharedMaterial = strikerMaterial;
                ball.GetComponent<Collider>().sharedMaterial = bounce;
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = StrikerMass;
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                strikers[i] = body;
            }
            strikersRoot.AddComponent<LinkBallDrop>().Configure(strikers, places, LatencyStrikePeriod);

            LinkConnection connection = Connection();
            connection.ClientName = LatencyClient;
            GameObject sharesObject = new("Channel Shares");
            sharesObject.transform.SetParent(connection.transform, false);
            LinkChannelShares shares = sharesObject.AddComponent<LinkChannelShares>();
            shares.Configure(connection, LatencyRows());
            LinkHubDirectory directory = Directory(connection);
            Panel(directory, false);
            SoundingKeys(directory, LatencyOutput, (int[])LatencyBarPitches.Clone(), bodies, Fill(bodies.Length, barIdle), barLit,
                LatencyBarsCentre + new Vector3(-0.35f, 0.02f, -0.35f), 48f);
            ChannelDelays(folder, connection, shares, directory);

            P1.Status(camera, $"7 Channel Latency: the delays of channels through the hub. {LoadSession(ChannelLatency)}. Its route " +
                              $"'{BackRoute}' copies the pad to echo, and '{BarsRoute}' plays the bars' strikes as notes on '{NotesPort}'. The rows " +
                              "show the round trip to the hub, a stroke's age when it comes back (when its frame arrives, and when it is begun in " +
                              "the channel), and the hub's own delay of a contact to its bytes. Bar: median; marks: 99th percentile and worst; " +
                              "scale from 10 µs to 100 ms.", connection);
            Save(scene, ScenePath(ChannelLatency));
            WriteSession(SessionPath(ChannelLatency), "Channel Latency", new[]
            {
                (BackRoute, LatencyClient, PadChannel, LatencyClient, EchoChannel, ChannelSchemas.PointerName, ChannelSchemas.PointerName, (string)null),
                (BarsRoute, LatencyClient, BarsChannel, "hub", NotesHubChannel, LinkPitchedSchemas.PitchedCollisionName, MidiNoteSchema.Name, PitchedCollisionMapping),
            }, NotesHubChannels, NoteOutput(LatencyOutput, "plain", 1, 0.08f));
        }

        // ---------------------------------------------------------------- hub sessions

        /// <summary>Writes a hub session (Channels.md §7): routes with empty mappings, each end's schema from the registry.</summary>
        public static void WriteSession(string path, string name,
            IEnumerable<(string route, string fromOwner, string fromChannel, string toOwner, string toChannel, string fromSchema, string toSchema)> routes)
        {
            List<(string, string, string, string, string, string, string, string)> all = new();
            foreach (var r in routes) all.Add((r.route, r.fromOwner, r.fromChannel, r.toOwner, r.toChannel, r.fromSchema, r.toSchema, null));
            WriteSession(path, name, all);
        }

        /// <summary>
        /// Writes a hub session (Channels.md §7), each route with its mapping as JSON (the text of
        /// its <c>assignments</c> array, or null for none) and each end's schema from the registry.
        /// </summary>
        public static void WriteSession(string path, string name,
            IEnumerable<(string route, string fromOwner, string fromChannel, string toOwner, string toChannel, string fromSchema, string toSchema, string assignments)> routes,
            string hubChannels = "[]", string noteOutputs = "[]")
        {
            StringBuilder b = new();
            b.Append("{ \"format\": \"sonosthesia-link-hub-session\", \"version\": 1,\n  \"name\": ").Append(Quote(name)).Append(",\n");
            b.Append("  \"channels\": [],\n  \"hubChannels\": ").Append(hubChannels).Append(",\n  \"noteOutputs\": ").Append(noteOutputs).Append(",\n  \"routes\": [");
            bool first = true;
            foreach (var r in routes)
            {
                b.Append(first ? "\n" : ",\n");
                first = false;
                b.Append("    { \"name\": ").Append(Quote(r.route)).Append(", \"on\": true,\n");
                b.Append("      \"from\": { \"owner\": ").Append(Quote(r.fromOwner)).Append(", \"channel\": ").Append(Quote(r.fromChannel))
                    .Append(", \"schema\": ").Append(SchemaJson(r.fromSchema)).Append(" },\n");
                b.Append("      \"to\": { \"owner\": ").Append(Quote(r.toOwner)).Append(", \"channel\": ").Append(Quote(r.toChannel))
                    .Append(", \"schema\": ").Append(SchemaJson(r.toSchema)).Append(" },\n");
                b.Append("      \"mapping\": { \"assignments\": ").Append(string.IsNullOrEmpty(r.assignments) ? "[]" : r.assignments).Append(" } }");
            }
            b.Append(" ] }\n");
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, b.ToString());
        }

        private static string SchemaJson(string schemaName)
        {
            if (!ChannelSchemas.TryGet(schemaName, out ChannelSchema schema))
                throw new System.ArgumentException($"no schema '{schemaName}'");
            StringBuilder b = new();
            b.Append("{ \"name\": ").Append(Quote(schema.Name)).Append(", \"fields\": [");
            for (int i = 0; i < schema.FieldCount; i++)
            {
                ChannelField f = schema.Fields[i];
                if (i > 0) b.Append(',');
                b.Append(" { \"name\": ").Append(Quote(f.Name))
                    .Append(", \"type\": ").Append(Quote(((LinkFieldType)(byte)f.Type).ToString().ToLowerInvariant()))
                    .Append(", \"mode\": ").Append(Quote(((LinkFieldMode)(byte)f.Mode).ToString().ToLowerInvariant())).Append(" }");
            }
            b.Append(" ] }");
            return b.ToString();
        }

        private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
