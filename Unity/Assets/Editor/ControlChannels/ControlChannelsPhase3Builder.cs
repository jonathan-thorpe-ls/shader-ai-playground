using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.XR;
using Sonosthesia.ControlChannels.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ControlChannels.Editor.ControlChannelsDemoUtility;
#if SONOSTHESIA_R3
using Sonosthesia.ControlChannels.Demos.Reactive;
#endif

namespace Sonosthesia.ControlChannels.Editor
{
    /// <summary>
    /// Builds scenes 1 to 3, 6 and 7 of Control Channels Phase 3 (plan §5.6) under
    /// <c>Assets/Scenes/ControlChannels/Phase3</c>, and holds every Phase 3 scene's names and
    /// numbers for the tests. Scenes 4 and 5 use the bridge and are built by
    /// <c>ControlChannelsPhase3BridgeBuilder</c>. These five use the channels packages alone
    /// (scene 7 the R3 adapter too, and it is built only when R3 is present). Change the builder,
    /// not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase3Builder
    {
        public const string Phase = "Phase3";
        public const string Menu = "Sonosthesia/Control Channels/Phase 3/";

        public const string TouchPads = "1 Touch Pads";
        public const string Gates = "2 Gates";
        public const string GroupsAndKillZone = "3 Groups And Kill Zone";
        public const string DragAndTorque = "4 Drag And Torque";
        public const string Deform = "5 Deform";
        public const string Hands = "6 Hands";
        public const string DoubleTap = "7 Double Tap";

        public static readonly string[] SceneNames = { TouchPads, Gates, GroupsAndKillZone, DragAndTorque, Deform, Hands, DoubleTap };

        /// <summary>The scenes that use the channels packages alone (scene 7 also the R3 adapter).</summary>
        public static readonly string[] ChannelSceneNames = { TouchPads, Gates, GroupsAndKillZone, Hands, DoubleTap };

        /// <summary>The scenes that use the bridge, and the names of their graphs.</summary>
        public static readonly string[] BridgeSceneNames = { DragAndTorque, Deform };
        public static readonly string[] BridgeGraphNames = { TorqueGraph, DeformGraph };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";
        public static string GraphPath(string name) => $"{PhaseFolder}/Graphs/{name}.controlgraph";

        /// <summary>Builds scenes 1 to 3, 6 and 7; the bridge builder's menu builds all seven.</summary>
        public static void CreateChannelScenes()
        {
            CreateTouchPads();
            CreateGates();
            CreateGroupsAndKillZone();
            CreateHands();
            CreateDoubleTap();
        }

        // ---------------------------------------------------------------- shared

        /// <summary>The pads of scenes 1 and 6: three boxes, 60 cm square, 10 cm high, their tops at 5 cm.</summary>
        public static readonly Vector3[] PadCentres = { new(-0.8f, 0f, 0f), new(0f, 0f, 0f), new(0.8f, 0f, 0f) };
        public static readonly Vector3 PadSize = new(0.6f, 0.1f, 0.6f);
        public const float TouchTail = 0.3f;
        public static readonly Vector3 PadCamera = new(0f, 1.25f, -1.45f);
        public static readonly Vector3 PadCameraEuler = new(40f, 0f, 0f);

        /// <summary>The character size of the pad labels: about 1.1 cm a letter, so 40 letters span a 50 cm pad.</summary>
        public const float PadLabelSize = 0.008f;

        /// <summary>A label standing on the back edge of a pad, centred on it; break long texts with '\n'.</summary>
        public static TextMesh PadLabel(string text, Vector3 centre, float depth, float height = 0.06f) =>
            Label(text, centre + new Vector3(0f, height, depth * 0.5f + 0.02f), PadLabelSize, TextAnchor.LowerCenter);

        /// <summary>A box pad with a touch source on channel <paramref name="channel"/>, and its endpoint.</summary>
        public static TouchSource Pad(string name, Vector3 centre, Vector3 size, Material material, string channel = "touch", Transform parent = null)
        {
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name;
            if (parent != null) pad.transform.SetParent(parent, false);
            pad.transform.position = centre;
            pad.transform.localScale = size;
            pad.GetComponent<Renderer>().sharedMaterial = material;
            TouchSource source = pad.AddComponent<TouchSource>();
            source.Configure(channel, pad.GetComponent<Collider>());
            return source;
        }

        /// <summary>A sphere that touches, moved on a Lissajous figure.</summary>
        public static TouchMover Actor(string name, float radius, Material material, Vector3 centre, Vector3 size, Vector3 cycles,
            Vector3 phase, float spin = 0f, Transform parent = null)
        {
            GameObject actor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            actor.name = name;
            if (parent != null) actor.transform.SetParent(parent, false);
            actor.transform.localScale = Vector3.one * radius * 2f;
            actor.GetComponent<Renderer>().sharedMaterial = material;
            actor.AddComponent<TouchActor>();
            TouchMover mover = actor.AddComponent<TouchMover>();
            mover.Configure(centre, size, cycles, phase, spin);
            mover.Place(0.0);
            return mover;
        }

        /// <summary>
        /// The marker of a touch stream: a ball at <c>position</c> in the pad's frame, lifted by
        /// <c>distance</c>, on a stem; its size follows <c>speed</c>, it glows while the stream lives.
        /// </summary>
        public static GameObject Marker(string folder, string name, Color color, float heightPerMetre = 0.5f)
        {
            Material ballMaterial = Lit(folder, "Marker", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material stemMaterial = Lit(folder, "Stem", new Color(0.55f, 0.58f, 0.64f));
            GameObject prefab = new(name);
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", ballMaterial, prefab.transform);
            ball.transform.localScale = Vector3.one * 0.04f;
            GameObject stem = Shape(PrimitiveType.Cylinder, "Stem", stemMaterial, prefab.transform);
            prefab.AddComponent<TouchMarker>().Configure(ChannelSchemas.TouchFields.Position, ChannelSchemas.TouchFields.Distance,
                heightPerMetre, 0.03f, stem.transform, 0.006f);
            prefab.AddComponent<StreamScale>().Configure(ball.transform, ChannelSchemas.TouchFields.Speed, 0.04f, 1f, 1.5f, 3f);
            prefab.AddComponent<StreamGlow>().Configure(ball.GetComponent<Renderer>(), "", color, 1.2f);
            return Prefab(prefab, folder, name);
        }

        private static void Markers(string folder, string channel, string name, Color color, int count = 8)
        {
            GameObject prefab = Marker(folder, name, color);
            new GameObject($"{name}s").AddComponent<StreamPool>().Configure(channel, prefab, null, count);
        }

        public static void Floor(string folder)
        {
            Material floorMaterial = Lit(folder, "Floor", new Color(0.12f, 0.13f, 0.15f));
            GameObject floor = Shape(PrimitiveType.Plane, "Floor", floorMaterial);
            floor.transform.position = new Vector3(0f, -0.06f, 0f);
            floor.transform.localScale = new Vector3(0.4f, 1f, 0.3f);
        }

        // ---------------------------------------------------------------- 1 Touch Pads

        /// <summary>The scripted actors of scene 1: centre, size, cycles per second, phase, spin.</summary>
        public static readonly (string name, Vector3 centre, Vector3 size, Vector3 cycles, Vector3 phase, float spin)[] PadActors =
        {
            ("Actor A", new Vector3(-0.4f, 0.06f, 0f), new Vector3(0.9f, 0.08f, 0.22f), new Vector3(0.13f, 0.7f, 0.31f), Vector3.zero, 0f),
            ("Actor B", new Vector3(0.4f, 0.06f, 0f), new Vector3(0.8f, 0.08f, 0.2f), new Vector3(0.17f, 0.53f, 0.23f), new Vector3(0.5f, 0.25f, 0.1f), 0f),
            ("Actor C", new Vector3(0f, 0.05f, 0.05f), new Vector3(1.1f, 0.06f, 0.15f), new Vector3(0.09f, 0.41f, 0.37f), new Vector3(0.25f, 0.5f, 0.6f), 0f),
            ("Actor D", new Vector3(0.8f, 0.03f, 0f), new Vector3(0.15f, 0.04f, 0.15f), new Vector3(0.3f, 0.6f, 0.3f), new Vector3(0f, 0f, 0.25f), 90f),
        };

        public const float ActorRadius = 0.04f;

        [MenuItem(Menu + TouchPads)]
        public static void CreateTouchPads()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(PadCamera, PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Floor(folder);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: TouchTail));
            for (int i = 0; i < PadCentres.Length; i++)
                Pad($"Pad {i + 1}", PadCentres[i], PadSize, padMaterial);

            GameObject actors = new("Actors");
            foreach (var a in PadActors)
                Actor(a.name, ActorRadius, actorMaterial, a.centre, a.size, a.cycles, a.phase, a.spin, actors.transform);

            GameObject mouse = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mouse.name = "Mouse Actor";
            mouse.transform.localScale = Vector3.one * ActorRadius * 2f;
            mouse.transform.position = new Vector3(0f, -10f, 0f);
            mouse.GetComponent<Renderer>().sharedMaterial = actorMaterial;
            mouse.AddComponent<TouchActor>();
            InputSystemPointerProvider live = mouse.AddComponent<InputSystemPointerProvider>();
            mouse.AddComponent<PointerTouchFollower>().Configure(live, camera, 0.03f);

            Markers(folder, "touch", "Marker", new Color(0.3f, 0.85f, 1f));

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("1 Touch Pads: three touch volumes and moving actors (press the mouse on a pad for one more). A marker per stream at its position, lifted by its distance from the pad's centre, sized by its speed",
                    true, "touch");
            Save(scene, ScenePath(TouchPads));
        }

        // ---------------------------------------------------------------- 2 Gates

        public static readonly Vector3 ApproachPad = new(-0.6f, 0f, 0f);
        public static readonly Vector3 LayerPadA = new(0.25f, 0f, 0f);
        public static readonly Vector3 LayerPadB = new(0.95f, 0f, 0f);
        public static readonly Vector3 GatePadSize = new(0.5f, 0.1f, 0.5f);
        public const float ApproachCone = 45f;

        [MenuItem(Menu + Gates)]
        public static void CreateGates()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0.15f, 1.2f, -1.5f), PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material layer1 = Lit(folder, "Layer 1", new Color(0.85f, 0.35f, 0.3f), smoothness: 0.6f);
            Material layer2 = Lit(folder, "Layer 2", new Color(0.3f, 0.55f, 0.95f), smoothness: 0.6f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Floor(folder);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: TouchTail));

            // A pad that answers only from above: one actor comes down onto it, one slides in from the side.
            TouchSource approach = Pad("Approach Pad", ApproachPad, GatePadSize, padMaterial);
            approach.gameObject.AddComponent<ApproachGate>().Configure(Vector3.up, ApproachCone);
            Actor("From Above", ActorRadius, actorMaterial, ApproachPad + new Vector3(0f, 0.12f, 0f), new Vector3(0.1f, 0.12f, 0f),
                new Vector3(0.25f, 0.5f, 0f), Vector3.zero);
            Actor("From The Side", ActorRadius, actorMaterial, ApproachPad + new Vector3(0f, 0.02f, -0.1f), new Vector3(0.45f, 0f, 0f),
                new Vector3(0.2f, 0f, 0f), new Vector3(0.25f, 0f, 0f));
            PadLabel("Approach Gate:\nfrom above only", ApproachPad, GatePadSize.z);

            // Two pads on two layers, and an actor on each layer crossing both.
            TouchSource a = Pad("Layer 1 Pad", LayerPadA, GatePadSize, layer1);
            a.Endpoint.Configure("", InteractionLayers.Layer(1));
            TouchSource b = Pad("Layer 2 Pad", LayerPadB, GatePadSize, layer2);
            b.Endpoint.Configure("", InteractionLayers.Layer(2));
            Vector3 middle = (LayerPadA + LayerPadB) * 0.5f;
            TouchMover red = Actor("Layer 1 Actor", ActorRadius, layer1, middle + new Vector3(0f, 0.03f, -0.1f), new Vector3(0.55f, 0f, 0.05f),
                new Vector3(0.15f, 0f, 0.4f), Vector3.zero);
            red.GetComponent<InteractionEndpoint>().Configure("", InteractionLayers.Layer(1));
            TouchMover blue = Actor("Layer 2 Actor", ActorRadius, layer2, middle + new Vector3(0f, 0.03f, 0.1f), new Vector3(0.55f, 0f, 0.05f),
                new Vector3(0.15f, 0f, 0.4f), new Vector3(0.5f, 0f, 0f));
            blue.GetComponent<InteractionEndpoint>().Configure("", InteractionLayers.Layer(2));
            PadLabel("Layers: each actor touches\nonly the pad of its colour", middle, GatePadSize.z);

            Markers(folder, "touch", "Marker", new Color(0.3f, 0.85f, 1f));
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("2 Gates: the left pad answers only from above (Approach Gate); the right pads are on two layers that ignore each other's actors",
                    true, "touch");
            Save(scene, ScenePath(Gates));
        }

        // ---------------------------------------------------------------- 3 Groups And Kill Zone

        public const int GroupPads = 6;
        public const int InnerLimit = 2;
        public const int OuterLimit = 3;
        public static readonly Vector3 GroupPadSize = new(0.36f, 0.1f, 0.5f);
        public static float GroupPadX(int pad) => -1.0f + 0.4f * pad;
        public static readonly Vector3 KillZoneCentre = new(GroupPadX(4), 0.04f, 0f);
        public static readonly Vector3 KillZoneSize = new(0.36f, 0.06f, 0.5f);

        /// <summary>The actors of scene 3: each sweeps along the row at its own pace.</summary>
        public static readonly (Vector3 cycles, Vector3 phase)[] GroupActors =
        {
            (new Vector3(0.11f, 0.9f, 0f), new Vector3(0.00f, 0f, 0f)),
            (new Vector3(0.13f, 0.7f, 0f), new Vector3(0.15f, 0.3f, 0f)),
            (new Vector3(0.07f, 1.1f, 0f), new Vector3(0.40f, 0.1f, 0f)),
            (new Vector3(0.17f, 0.6f, 0f), new Vector3(0.65f, 0.6f, 0f)),
            (new Vector3(0.09f, 0.8f, 0f), new Vector3(0.80f, 0.4f, 0f)),
            (new Vector3(0.12f, 1.0f, 0f), new Vector3(0.30f, 0.8f, 0f)),
        };

        [MenuItem(Menu + GroupsAndKillZone)]
        public static void CreateGroupsAndKillZone()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 1.3f, -1.6f), PadCameraEuler);
            Material inner = Lit(folder, "Inner Pad", new Color(0.3f, 0.26f, 0.38f), smoothness: 0.2f);
            Material outer = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material zone = Lit(folder, "Kill Zone", new Color(0.8f, 0.2f, 0.15f), smoothness: 0.1f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Floor(folder);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 32, tail: TouchTail));

            GameObject outerGroup = new($"Outer Group ({OuterLimit}, refuse)");
            outerGroup.AddComponent<InteractionGroup>().Configure(OuterLimit, InteractionGroupFullPolicy.Refuse);
            GameObject innerGroup = new($"Inner Group ({InnerLimit}, steal oldest)");
            innerGroup.transform.SetParent(outerGroup.transform, false);
            innerGroup.AddComponent<InteractionGroup>().Configure(InnerLimit, InteractionGroupFullPolicy.StealOldest);
            for (int i = 0; i < GroupPads; i++)
            {
                bool isInner = i < 3;
                Pad($"Pad {i + 1}", new Vector3(GroupPadX(i), 0f, 0f), GroupPadSize, isInner ? inner : outer, "touch",
                    isInner ? innerGroup.transform : outerGroup.transform);
            }
            PadLabel($"Inner group: pads 1 to 3\n{InnerLimit} at most, steals the oldest", new Vector3(GroupPadX(1), 0f, 0f), GroupPadSize.z);
            PadLabel($"Outer group: all six pads, {OuterLimit} at most, refuses",
                new Vector3((GroupPadX(0) + GroupPadX(GroupPads - 1)) * 0.5f, 0f, 0f), GroupPadSize.z, 0.26f);

            GameObject killZone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            killZone.name = "Kill Zone";
            killZone.transform.position = KillZoneCentre + new Vector3(0f, 0.08f, 0f);
            killZone.transform.localScale = KillZoneSize;
            killZone.GetComponent<Renderer>().sharedMaterial = zone;
            killZone.AddComponent<InteractionKillZone>().Configure(killZone.GetComponent<Collider>(), InteractionLayers.Everything);
            PadLabel("Kill zone:\nends what enters it", new Vector3(KillZoneCentre.x, 0f, 0f), KillZoneSize.z, 0.17f);

            GameObject actors = new("Actors");
            float middle = (GroupPadX(0) + GroupPadX(GroupPads - 1)) * 0.5f;
            float half = (GroupPadX(GroupPads - 1) - GroupPadX(0)) * 0.5f + 0.1f;
            for (int i = 0; i < GroupActors.Length; i++)
                Actor($"Actor {i + 1}", ActorRadius, actorMaterial, new Vector3(middle, 0.08f, -0.15f + 0.06f * i),
                    new Vector3(half, 0.08f, 0f), GroupActors[i].cycles, GroupActors[i].phase, 0f, actors.transform);

            Markers(folder, "touch", "Marker", new Color(0.3f, 0.85f, 1f), 12);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("3 Groups And Kill Zone: six pads under two nested groups (2 and 3 at most) and a zone that ends what enters it. The counters show refusals, steals and kills",
                    true, "touch");
            Save(scene, ScenePath(GroupsAndKillZone));
        }

        // ---------------------------------------------------------------- 4 and 5 (built by the bridge builder)

        // Names and numbers of scenes 4 and 5, for the tests.
        public const string TorqueGraph = "Drag And Torque";
        public const string DeformGraph = "Deform";
        public const string TorqueOutput = "torque";
        public const string TwistOutput = "twist";
        public const string AmplitudeOutput = "amplitude";
        public static readonly Vector2 TwistRange = new(-360f, 360f);
        public static readonly Vector2 TorqueRange = new(-0.6f, 0.6f);
        public static readonly Vector2 SpeedRange = new(0f, 1.5f);
        public static readonly Vector2 AmplitudeRange = new(0.02f, 0.12f);
        public static readonly Vector3 TorquePad = new(-0.45f, 0f, 0f);
        public static readonly Vector3 TorquePadSize = new(0.7f, 0.1f, 0.7f);
        public static readonly Vector3 Wheel = new(0.6f, 0.25f, 0.1f);

        /// <summary>
        /// Scene 5's surface: a tube lying on the floor along x. A tube, because vertex deformers
        /// run only on geometry bound to paths (or on an imported model's surface stage); a
        /// parametric plane has no path, and a deformer on it does nothing.
        /// </summary>
        public static readonly Vector3 DeformTube = new(0f, 0.16f, 0f);
        public const float DeformTubeLength = 1.6f;
        public const float DeformTubeRadius = 0.14f;
        public static readonly Vector3 DeformVolumeSize = new(1.7f, 0.44f, 0.44f);

        /// <summary>The actors of scene 4: offset from the pad, size, cycles, phase, spin (degrees per second).</summary>
        public static readonly (Vector3 offset, Vector3 size, Vector3 cycles, Vector3 phase, float spin)[] TorqueActors =
        {
            (new Vector3(-0.15f, 0.08f, 0.1f), new Vector3(0.1f, 0.06f, 0.08f), new Vector3(0.2f, 0.25f, 0.3f), Vector3.zero, 120f),
            (new Vector3(0.15f, 0.08f, -0.1f), new Vector3(0.08f, 0.06f, 0.1f), new Vector3(0.3f, 0.2f, 0.2f), new Vector3(0.3f, 0.5f, 0f), -90f),
        };

        /// <summary>
        /// The actors of scene 5: centre, size, cycles, phase. They run along the tube and over its
        /// skin, and out past its ends, so streams end and begin again.
        /// </summary>
        public static readonly (Vector3 centre, Vector3 size, Vector3 cycles, Vector3 phase)[] DeformActors =
        {
            (new Vector3(-0.25f, 0.16f, 0f), new Vector3(0.95f, 0.17f, 0.17f), new Vector3(0.11f, 0.4f, 0.4f), new Vector3(0f, 0f, 0.25f)),
            (new Vector3(0.25f, 0.16f, 0f), new Vector3(0.95f, 0.17f, 0.17f), new Vector3(0.13f, 0.33f, 0.33f), new Vector3(0.5f, 0.3f, 0.55f)),
            (new Vector3(0f, 0.16f, 0f), new Vector3(1.0f, 0.18f, 0.18f), new Vector3(0.17f, 0.5f, 0.5f), new Vector3(0.25f, 0.6f, 0.85f)),
        };


        // ---------------------------------------------------------------- 6 Hands

        public const float SmoothMinCutoff = 1.0f;
        public const float SmoothBeta = 2f;
        public const int GatedPad = 1;
        public const float HandPalmDot = 0.035f;
        public const float HandTipDot = 0.018f;

        /// <summary>The wrists of scene 6: side, centre, size, cycles, phase; and the pinch cycle.</summary>
        public static readonly (HandSide side, Vector3 centre, Vector3 size, Vector3 cycles, Vector3 phase, float period, float offset)[] HandRig =
        {
            (HandSide.Left, new Vector3(-0.45f, 0.1f, -0.12f), new Vector3(0.45f, 0.07f, 0.08f), new Vector3(0.1f, 0.6f, 0.23f), Vector3.zero, 2.4f, 0f),
            (HandSide.Right, new Vector3(0.45f, 0.1f, -0.12f), new Vector3(0.45f, 0.07f, 0.08f), new Vector3(0.12f, 0.5f, 0.19f), new Vector3(0.5f, 0.2f, 0f), 3.1f, 0.5f),
        };

        [MenuItem(Menu + Hands)]
        public static void CreateHands()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(PadCamera, PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material gated = Lit(folder, "Pinch Pad", new Color(0.3f, 0.26f, 0.38f), smoothness: 0.2f);
            Material wristMaterial = Lit(folder, "Wrist", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Floor(folder);

            ControlChannelHub hub = Hub(
                new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 16, maximumStrands: 32, tail: TouchTail),
                new ChannelDeclaration("touch-smooth", ChannelSchemas.TouchName, initialStrands: 16, maximumStrands: 32, tail: TouchTail));
            GameObject smoothing = new("Smooth");
            smoothing.transform.SetParent(hub.transform, false);
            smoothing.AddComponent<ChannelSmooth>().ConfigureOneEuro("touch", "touch-smooth", SmoothMinCutoff, SmoothBeta, 1f,
                ChannelSchemas.TouchFields.Position);

            for (int i = 0; i < PadCentres.Length; i++)
            {
                TouchSource pad = Pad($"Pad {i + 1}", PadCentres[i], PadSize, i == GatedPad ? gated : padMaterial);
                if (i == GatedPad)
                    pad.gameObject.AddComponent<HandShapeGate>().Configure(new Vector2(0.7f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), true);
            }
            PadLabel("Hand Shape Gate:\nneeds a pinch", PadCentres[GatedPad], PadSize.z);

            GameObject rig = new("Hands");
            ScriptedHandProvider scripted = rig.AddComponent<ScriptedHandProvider>();
            XRHandsPoseProvider tracked = rig.AddComponent<XRHandsPoseProvider>();
            tracked.enabled = false;
            foreach (var hand in HandRig)
            {
                GameObject wrist = new($"{hand.side} Wrist");
                wrist.transform.SetParent(rig.transform, false);
                TouchMover mover = wrist.AddComponent<TouchMover>();
                mover.Configure(hand.centre, hand.size, hand.cycles, hand.phase, 0f, new Vector3(30f, 0f, 0f));
                mover.Place(0.0);
                HandPuppet puppet = wrist.AddComponent<HandPuppet>();
                puppet.Configure(scripted, hand.side, wrist.transform, hand.period, 0.4f, hand.offset);

                GameObject actors = new($"{hand.side} Hand");
                actors.transform.SetParent(rig.transform, false);
                HandTouchActors handActors = actors.AddComponent<HandTouchActors>();
                handActors.Configure(scripted, hand.side);

                // The actors are invisible triggers: a dot on each joint shows the hand.
                Transform[] dots = new Transform[HandState.JointCount];
                for (int j = 0; j < dots.Length; j++)
                {
                    HandJoint joint = (HandJoint)j;
                    GameObject dot = Shape(PrimitiveType.Sphere, $"{joint}", wristMaterial, actors.transform);
                    dot.transform.localScale = Vector3.one * (joint is HandJoint.Wrist or HandJoint.Palm ? HandPalmDot : HandTipDot);
                    dots[j] = dot.transform;
                }
                actors.AddComponent<HandJointDots>().Configure(handActors, dots);
            }

            Markers(folder, "touch-smooth", "Marker", new Color(0.3f, 0.85f, 1f), 16);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("6 Hands: two scripted hands touch the pads with their fingertips and palms; the markers follow the smoothed streams; the middle pad needs a pinch",
                    true, "touch", "touch-smooth");
            Save(scene, ScenePath(Hands));
        }

        // ---------------------------------------------------------------- 7 Double Tap

        public const float DoubleTapWindow = 0.3f;
        public const float TapLoop = 2.4f;
        public const float TapPress = 0.08f;
        public static readonly float[] DoubleTaps = { 0.0f, 0.2f, 1.0f, 1.6f, 1.85f };
        public static readonly float[] SingleTaps = { 0.0f, 0.6f, 1.2f, 1.8f };
        public static readonly Vector3 DoublePad = new(-0.4f, 0f, 0f);
        public static readonly Vector3 SinglePad = new(0.4f, 0f, 0f);

        /// <summary>Double taps on the left pad in one loop: (0, 0.2) and (1.6, 1.85); 1.0 is alone.</summary>
        public const int DoubleTapsPerLoop = 2;

        [MenuItem(Menu + DoubleTap)]
        public static void CreateDoubleTap()
        {
#if SONOSTHESIA_R3
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 1.1f, -1.3f), PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Floor(folder);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 16, tail: 0.15f),
                new ChannelDeclaration("double", ChannelSchemas.EmptyName, "level", 4, 8, tail: 0.5f));

            Pad("Double Pad", DoublePad, GatePadSize, padMaterial);
            Pad("Single Pad", SinglePad, GatePadSize, padMaterial);
            Tapper("Tapper Double", actorMaterial, DoublePad, DoubleTaps);
            Tapper("Tapper Single", actorMaterial, SinglePad, SingleTaps);
            PadLabel("Taps 0.2 s and 0.25 s apart:\ntwo double taps a loop", DoublePad, GatePadSize.z);
            PadLabel("Taps 0.6 s apart:\nnever a double tap", SinglePad, GatePadSize.z);

            GameObject prefab = new("Lamp");
            GameObject bulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, prefab.transform);
            bulb.transform.localScale = Vector3.one * 0.12f;
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Strand, "", DoublePad + new Vector3(-0.1f, 0.3f, 0.2f),
                default, default, new Vector3(0.2f, 0f, 0f));
            prefab.AddComponent<StreamGlow>().Configure(bulb.GetComponent<Renderer>(), "level", new Color(1f, 0.62f, 0.25f), 2f);
            new GameObject("Lamps").AddComponent<StreamPool>().Configure("double", Prefab(prefab, folder, "Lamp"), null, 4);
            Markers(folder, "touch", "Marker", new Color(0.3f, 0.85f, 1f), 4);

            new GameObject("Double Tap Rule").AddComponent<DoubleTapRule>().Configure("touch", "double", "level", DoubleTapWindow);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("7 Double Tap: a rule written with R3. Two touches within 300 ms on one pad begin a stream on a second channel, which lights a lamp",
                    true, "touch", "double");
            Save(scene, ScenePath(DoubleTap));
#else
            Debug.LogWarning("7 Double Tap needs R3 (com.cysharp.r3): not built.");
#endif
        }

        private static void Tapper(string name, Material material, Vector3 pad, float[] taps)
        {
            GameObject tapper = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tapper.name = name;
            tapper.transform.localScale = Vector3.one * ActorRadius * 2f;
            tapper.GetComponent<Renderer>().sharedMaterial = material;
            tapper.AddComponent<TouchActor>();
            TapPattern pattern = tapper.AddComponent<TapPattern>();
            pattern.Configure(pad + new Vector3(0f, 0.16f, 0f), pad + new Vector3(0f, 0.03f, 0f), TapPress, TapLoop, taps);
            pattern.Place(0.5);
        }
    }
}
