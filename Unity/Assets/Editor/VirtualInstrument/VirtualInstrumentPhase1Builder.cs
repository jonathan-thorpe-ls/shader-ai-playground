using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentDemoUtility;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Virtual Instrument Phase 1 (plan §5.5) and the assets they use: the
    /// responses of the four patches, the two default mappings, materials. Change the builder, not
    /// the scenes. Holds the names and numbers the scene tests read.
    /// </summary>
    public static class VirtualInstrumentPhase1Builder
    {
        public const string Contacts = "collision";
        public const string Gestures = "gestures";
        /// <summary>The wavetable instrument plays eight notes: the gesture channel gives up the oldest at the same point (D11).</summary>
        public const int GestureStreams = 8;
        public const int ContactStreams = 16;
        public const float BounceThreshold = 0.2f;

        public const string Touches = "touch";
        public const int TouchStreams = 16;

        public const string StrikeBenchScene = "1 Strike Bench";
        public const float BarPitch = 64f;
        public const float BarSharpness = 0.4f, BarHardness = 0.8f;

        public const string HoldAndTwistScene = "2 Hold And Twist";
        public const float PadPitch = 62f;
        public static readonly Vector3 PadSize = new(0.8f, 0.08f, 0.5f);
        public const float PadSharpness = 0.3f, PadHardness = 0.6f;
        public static readonly Vector3 BodySize = new(0.08f, 0.04f, 0.08f);
        public const float BodySharpness = 0.5f, BodyHardness = 0.5f, BodyMass = 0.2f;
        /// <summary>The touch fields the overlay of scene 2 shows.</summary>
        public static readonly string[] TouchFieldsShown =
        {
            "depth", "slideSpeed", "twist", "partSpeed", "incidence", "momentum", "approachSpeed", "actorSharpness", "actorHardness",
        };

        public const string MappingFolder = Phase1Root + "/Mappings";
        public const string MaterialFolder = Phase1Root + "/Materials";
        public const string CollisionMappingPath = MappingFolder + "/DefaultCollision.asset";
        public const string TouchMappingPath = MappingFolder + "/DefaultTouch.asset";

        public static string ScenePath(string scene) => $"{Phase1Root}/{scene}.unity";

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/Create All", priority = 0)]
        public static void CreateAll()
        {
            WriteAssets();
            CreateStrikeBench();
            CreateHoldAndTwist();
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/Write Responses And Mappings", priority = 20)]
        public static void WriteAssets()
        {
            EnsureFolder(Phase1Root);
            foreach (Phase1Patch patch in VirtualInstrumentPhase1Patches.All)
                Save(VirtualInstrumentPhase1Patches.MakeResponse(patch), VirtualInstrumentPhase1Patches.ResponsePath(patch));
            GestureMapping collision = GestureMappings.DefaultCollision();
            collision.name = "DefaultCollision";
            Save(collision, CollisionMappingPath);
            GestureMapping touch = GestureMappings.DefaultTouch();
            touch.name = "DefaultTouch";
            Save(touch, TouchMappingPath);
            AssetDatabase.SaveAssets();
        }

        public static GestureResponse Response(Phase1Patch patch) =>
            AssetDatabase.LoadAssetAtPath<GestureResponse>(VirtualInstrumentPhase1Patches.ResponsePath(patch));

        private static ChannelDeclaration[] Channels(string contacts, string schema, int streams) => new[]
        {
            new ChannelDeclaration(contacts, schema, "", 8, streams),
            new ChannelDeclaration(Gestures, GestureSchema.Name, "", GestureStreams, GestureStreams, ChannelFullPolicy.StealOldest),
        };

        /// <summary>The wavetable instrument with the response's patch, the factory tables and a state for the overlay.</summary>
        private static (WavetableSynthGenerator synth, SynthState state) Synth(Transform parent, GestureResponse response)
        {
            GameObject made = new("Wavetable Synth");
            made.transform.SetParent(parent, false);
            made.AddComponent<AudioSource>().playOnAwake = false;
            WavetableSynthGenerator synth = made.AddComponent<WavetableSynthGenerator>();
            synth.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
            synth.initialPatch = response.Patch.Clone();
            SynthState state = made.AddComponent<SynthState>();
            state.Generator = synth;
            return (synth, state);
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/1 Strike Bench", priority = 40)]
        public static void CreateStrikeBench()
        {
            EnsureFolder(Phase1Root);
            if (Response(Phase1Patch.StruckBar) == null) WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureResponse bar = Response(Phase1Patch.StruckBar);
            GestureResponse strung = Response(Phase1Patch.PluckedString);
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(CollisionMappingPath);
            Material wood = Lit(MaterialFolder, "Bar", new Color(0.55f, 0.36f, 0.2f));
            Material steel = Lit(MaterialFolder, "Striker", new Color(0.75f, 0.75f, 0.8f), 0.7f);
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));
            PhysicsMaterial bouncy = Bouncy(MaterialFolder, "Striker Bounce", 0.6f);

            GameObject root = new(StrikeBenchScene);
            // The bar right of centre, clear of the overlay on the left.
            Camera(root.transform, new Vector3(-0.3f, 0.38f, -1.15f), new Vector3(-0.3f, 0f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Contacts, ChannelSchemas.CollisionName, ContactStreams));
            root.AddComponent<SceneBounceThreshold>().Configure(BounceThreshold);

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform);
            ground.transform.localPosition = new Vector3(0f, -0.13f, 0f);
            ground.transform.localScale = new Vector3(1.6f, 0.02f, 0.8f);

            GameObject barObject = Shape(PrimitiveType.Cube, "Bar", wood, root.transform, collider: true);
            barObject.transform.localScale = new Vector3(0.6f, 0.05f, 0.1f);
            barObject.AddComponent<InteractionEndpoint>();
            barObject.AddComponent<ContactProfile>().Configure(BarSharpness, BarHardness);
            barObject.AddComponent<GesturePitch>().Configure(BarPitch);
            barObject.AddComponent<CollisionChannelSource>().Configure(Contacts, hold: 0.05f);
            foreach (float x in new[] { -0.24f, 0.24f })
            {
                GameObject stand = Shape(PrimitiveType.Cube, "Stand", floor, root.transform);
                stand.transform.localPosition = new Vector3(x, -0.07f, 0f);
                stand.transform.localScale = new Vector3(0.03f, 0.1f, 0.08f);
            }

            GameObject striker = Shape(PrimitiveType.Sphere, "Striker", steel, root.transform, collider: true);
            striker.transform.localScale = Vector3.one * 0.05f;
            striker.transform.localPosition = new Vector3(0f, -1f, 0f);
            striker.GetComponent<SphereCollider>().sharedMaterial = bouncy;
            Rigidbody body = striker.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            striker.AddComponent<InteractionEndpoint>();
            ContactProfile profile = striker.AddComponent<ContactProfile>();
            profile.Configure(Demos.StrikeBench.NeutralSharpness, Demos.StrikeBench.NeutralHardness);

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Contacts, Gestures, mapping, BarPitch);

            var (synth, state) = Synth(root.transform, bar);
            GameObject voicesObject = new("Gesture Voices");
            voicesObject.transform.SetParent(root.transform, false);
            GestureVoices voices = voicesObject.AddComponent<GestureVoices>();
            voices.Configure(Gestures, synth, bar);

            GameObject benchObject = new("Strike Bench");
            benchObject.transform.SetParent(root.transform, false);
            Demos.StrikeBench bench = benchObject.AddComponent<Demos.StrikeBench>();
            bench.Configure(body, profile, barObject.GetComponent<BoxCollider>(), voices, new[] { bar, strung });

            barObject.AddComponent<GestureFlash>().Configure(Gestures, barObject.GetComponent<Renderer>(), wood.GetColor("_BaseColor"), new Color(1f, 0.8f, 0.4f));

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure("1 Strike Bench: the incidence, then a palm to a nail, then the mass", Contacts, Gestures, state, bench);

            EditorSceneManager.SaveScene(scene, ScenePath(StrikeBenchScene));
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/2 Hold And Twist", priority = 41)]
        public static void CreateHoldAndTwist()
        {
            EnsureFolder(Phase1Root);
            if (Response(Phase1Patch.BowedGlass) == null) WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureResponse glass = Response(Phase1Patch.BowedGlass);
            GestureResponse breath = Response(Phase1Patch.Breath);
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(TouchMappingPath);
            Material padMaterial = Lit(MaterialFolder, "Pad", new Color(0.22f, 0.3f, 0.36f), 0.6f);
            Material bodyMaterial = Lit(MaterialFolder, "Puck", new Color(0.8f, 0.55f, 0.35f), 0.5f);
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));

            GameObject root = new(HoldAndTwistScene);
            // The pad right of centre, clear of the overlay on the left.
            Camera view = Camera(root.transform, new Vector3(-0.21f, 0.8f, -1.14f), new Vector3(-0.21f, 0f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Touches, ChannelSchemas.TouchName, TouchStreams));

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform);
            ground.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            ground.transform.localScale = new Vector3(4f, 0.02f, 3f);

            GameObject pad = Shape(PrimitiveType.Cube, "Pad", padMaterial, root.transform, collider: true);
            pad.transform.localScale = PadSize;
            pad.AddComponent<InteractionEndpoint>();
            pad.AddComponent<ContactProfile>().Configure(PadSharpness, PadHardness);
            pad.AddComponent<GesturePitch>().Configure(PadPitch);
            pad.AddComponent<TouchSource>().Configure(Touches, pad.GetComponent<BoxCollider>());

            GameObject body = Shape(PrimitiveType.Cube, "Puck", bodyMaterial, root.transform, collider: true);
            body.transform.localScale = BodySize;
            body.AddComponent<InteractionEndpoint>();
            body.AddComponent<TouchActor>();
            body.AddComponent<ContactProfile>().Configure(BodySharpness, BodyHardness, BodyMass);

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Touches, Gestures, mapping, PadPitch);

            var (synth, state) = Synth(root.transform, glass);
            GameObject voicesObject = new("Gesture Voices");
            voicesObject.transform.SetParent(root.transform, false);
            GestureVoices voices = voicesObject.AddComponent<GestureVoices>();
            voices.Configure(Gestures, synth, glass);

            GameObject benchObject = new("Hold Bench");
            benchObject.transform.SetParent(root.transform, false);
            HoldBench bench = benchObject.AddComponent<HoldBench>();
            bench.Configure(body.transform, pad.transform, 0.5f * PadSize.y, 0.5f * BodySize.y, voices, new[] { glass, breath }, view);
            body.transform.position = pad.transform.position + new Vector3(HoldBench.StartX, HoldBench.Above, 0f);

            body.AddComponent<GestureFlash>().Configure(Gestures, body.GetComponent<Renderer>(), bodyMaterial.GetColor("_BaseColor"), new Color(1f, 0.85f, 0.5f));

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "2 Hold And Twist: a puck pressed into a pad, then slid, then turned, then all three; each lifted faster than the one before",
                Touches, Gestures, state, bench, TouchFieldsShown);

            EditorSceneManager.SaveScene(scene, ScenePath(HoldAndTwistScene));
            AssetDatabase.SaveAssets();
        }
    }
}
