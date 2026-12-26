using System;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentDemoUtility;
using Object = UnityEngine.Object;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Virtual Instrument Phase 1 (plan §5.5) and the assets they use: the
    /// sound mappings of the four patches, the gesture mappings, materials. Change the builder, not
    /// the scenes. Holds the names and numbers the scene tests read.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class VirtualInstrumentPhase1Builder
    {
        public const string Contacts = "collision";
        public const string Gestures = "gestures";
        public const string Voices = "voices";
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

        public const string BarsAndStrikersScene = "3 Bars And Strikers";
        /// <summary>The bars of scene 3, low to high: a pentatonic row.</summary>
        public static readonly float[] BarPitches = { 60f, 62f, 64f, 67f, 69f };
        public const float BarSpacing = 0.14f;
        /// <summary>The strikers of scene 3: name, diameter (m), sharpness, hardness, mass (kg).</summary>
        public static readonly (string name, float size, float sharpness, float hardness, float mass)[] Strikers =
        {
            ("Nail", 0.03f, 1f, 1f, 0.03f),
            ("Palm", 0.09f, 0f, 0.1f, 0.4f),
            ("Heavy", 0.07f, 0.5f, 0.8f, 1f),
            ("Light", 0.045f, 0.5f, 0.5f, 0.02f),
        };
        private static readonly Color[] StrikerColors =
        {
            new(0.8f, 0.82f, 0.88f), new(0.9f, 0.68f, 0.55f), new(0.25f, 0.25f, 0.3f), new(0.95f, 0.95f, 0.7f),
        };

        public const string MappingComparisonScene = "4 Mapping Comparison";
        /// <summary>Seconds of silence between two passes of the take, when scene 4 changes lane.</summary>
        public const float ComparisonGap = 2f;

        public const string MappingFolder = Phase1Root + "/Mappings";
        public const string MaterialFolder = Phase1Root + "/Materials";
        public const string CollisionMappingPath = MappingFolder + "/DefaultCollision.asset";
        public const string TouchMappingPath = MappingFolder + "/DefaultTouch.asset";
        public const string HeavyIsDarkMappingPath = MappingFolder + "/HeavyIsDark.asset";
        /// <summary>Scene 4's take: recorded by the scene 1 test (<c>StrikeBenchTests.RecordedTake</c>) and copied here.</summary>
        public const string StrikeTakePath = Phase1Root + "/Takes/StrikeBench.json";

        public static string ScenePath(string scene) => $"{Phase1Root}/{scene}.unity";

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/Create All", priority = 0)]
        public static void CreateAll()
        {
            WriteAssets();
            CreateStrikeBench();
            CreateHoldAndTwist();
            CreateBarsAndStrikers();
            CreateMappingComparison();
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/Write Mappings", priority = 20)]
        public static void WriteAssets()
        {
            EnsureFolder(Phase1Root);
            foreach (Phase1Patch patch in VirtualInstrumentPhase1Patches.All)
                Save(VirtualInstrumentPhase1Patches.MakeMapping(patch), VirtualInstrumentPhase1Patches.MappingPath(patch));
            GestureMapping collision = GestureMappings.DefaultCollision();
            collision.name = "DefaultCollision";
            Save(collision, CollisionMappingPath);
            GestureMapping touch = GestureMappings.DefaultTouch();
            touch.name = "DefaultTouch";
            Save(touch, TouchMappingPath);
            GestureMapping dark = HeavyIsDark();
            dark.name = "HeavyIsDark";
            Save(dark, HeavyIsDarkMappingPath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Scene 4's second mapping: the default collision mapping, with brightness from the
        /// striker's sharpness and its lightness, so that a heavier striker is darker as well as
        /// louder (the question of Checkpoint 1a: does a heavier striker sound heavier).
        /// </summary>
        public static GestureMapping HeavyIsDark()
        {
            GestureMapping basis = GestureMappings.DefaultCollision();
            var fields = new System.Collections.Generic.List<GestureFieldMapping>();
            foreach (GestureFieldMapping entry in basis.Fields)
                fields.Add(entry.field != GestureField.Brightness ? entry : new GestureFieldMapping(GestureField.Brightness, GestureCombine.Mean,
                    new GestureTerm(ChannelSchemas.CollisionFields.ActorSharpness, 0f, 1f),
                    new GestureTerm(ChannelSchemas.CollisionFields.Mass, 0.01f, 1f, TermScale.Logarithmic, inverted: true)));
            Object.DestroyImmediate(basis);
            GestureMapping mapping = ScriptableObject.CreateInstance<GestureMapping>();
            mapping.Configure(ChannelSchemas.CollisionName,
                "Scene 4's second mapping: the default for collisions, with brightness from the striker's sharpness and its " +
                "lightness (mass from 0.01 to 1 kg, logarithmic, inverted), so that a heavier striker is darker as well as louder.",
                fields.ToArray());
            return mapping;
        }

        public static SoundMapping Mapping(Phase1Patch patch) =>
            AssetDatabase.LoadAssetAtPath<SoundMapping>(VirtualInstrumentPhase1Patches.MappingPath(patch));

        /// <summary>A patch and its mapping, as a scene holds them.</summary>
        public static PlayedSound Sound(Phase1Patch patch) => new(VirtualInstrumentPhase1Patches.LoadPatch(patch), Mapping(patch));

        /// <summary>Writes the assets the scenes use when one is missing. Called before a new scene is made.</summary>
        internal static void EnsureAssets()
        {
            foreach (Phase1Patch patch in VirtualInstrumentPhase1Patches.All)
                if (Mapping(patch) == null)
                {
                    WriteAssets();
                    return;
                }
            foreach (string path in new[] { CollisionMappingPath, TouchMappingPath, HeavyIsDarkMappingPath })
                if (AssetDatabase.LoadAssetAtPath<GestureMapping>(path) == null)
                {
                    WriteAssets();
                    return;
                }
        }

        public static ChannelDeclaration GestureRow(string name = Gestures) =>
            new(name, GestureSchema.Name, "", GestureStreams, GestureStreams, ChannelFullPolicy.StealOldest);

        /// <summary>The row of the voices: as many as gestures, with the fields that the mappings of the patches add.</summary>
        public static ChannelDeclaration VoiceRow(string name, params Phase1Patch[] patches) =>
            new(name, SoundVoiceSchema.Name, SoundMapping.AddedFields(Array.ConvertAll(patches, Mapping)), GestureStreams, GestureStreams, ChannelFullPolicy.StealOldest);

        private static ChannelDeclaration[] Channels(string contacts, string schema, int streams, params Phase1Patch[] patches) => new[]
        {
            new ChannelDeclaration(contacts, schema, "", 8, streams),
            GestureRow(),
            VoiceRow(Voices, patches),
        };

        /// <summary>
        /// From the gestures to the sound: the sound map on the hub, the wavetable instrument with the
        /// first patch and a state for the overlay, the voices that play it, and the switch between
        /// the patches.
        /// </summary>
        internal static (VoicePlayer voices, SoundSwitch sounds, NoteSynthState state) Sounds(ControlChannelHub hub, Transform root, params Phase1Patch[] patches)
        {
            GameObject mapObject = new("Sound Map");
            mapObject.transform.SetParent(hub.transform, false);
            SoundMap map = mapObject.AddComponent<SoundMap>();
            map.Configure(Gestures, Voices, Mapping(patches[0]));

            GameObject made = new("Wavetable Synth");
            made.transform.SetParent(root, false);
            made.AddComponent<AudioSource>().playOnAwake = false;
            WavetableSynthGenerator synth = made.AddComponent<WavetableSynthGenerator>();
            synth.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
            synth.initialPatch = VirtualInstrumentPhase1Patches.ReadPatch(patches[0]);
            NoteSynthState state = made.AddComponent<NoteSynthState>();
            state.Generator = synth;

            GameObject voicesObject = new("Voice Player");
            voicesObject.transform.SetParent(root, false);
            VoicePlayer voices = voicesObject.AddComponent<VoicePlayer>();
            voices.Configure(Voices, synth);
            SoundSwitch sounds = voicesObject.AddComponent<SoundSwitch>();
            sounds.Configure(map, synth, Array.ConvertAll(patches, Sound));
            return (voices, sounds, state);
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/1 Strike Bench", priority = 40)]
        public static void CreateStrikeBench()
        {
            EnsureFolder(Phase1Root);
            EnsureAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(CollisionMappingPath);
            Material wood = Lit(MaterialFolder, "Bar", new Color(0.55f, 0.36f, 0.2f));
            Material steel = Lit(MaterialFolder, "Striker", new Color(0.75f, 0.75f, 0.8f), 0.7f);
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));
            PhysicsMaterial bouncy = Bouncy(MaterialFolder, "Striker Bounce", 0.6f);

            GameObject root = new(StrikeBenchScene);
            // The bar right of centre, clear of the overlay on the left.
            Camera(root.transform, new Vector3(-0.3f, 0.38f, -1.15f), new Vector3(-0.3f, 0f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Contacts, ChannelSchemas.CollisionName, ContactStreams, Phase1Patch.StruckBar, Phase1Patch.PluckedString));
            root.AddComponent<SceneBounceThreshold>().Configure(BounceThreshold);

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform);
            ground.transform.localPosition = new Vector3(0f, -0.13f, 0f);
            ground.transform.localScale = new Vector3(1.6f, 0.02f, 0.8f);

            GameObject barObject = Shape(PrimitiveType.Cube, "Bar", wood, root.transform, collider: true);
            barObject.transform.localScale = new Vector3(0.6f, 0.05f, 0.1f);
            barObject.AddComponent<InteractionEndpoint>();
            barObject.AddComponent<ContactProfile>().Configure(BarSharpness, BarHardness);
            barObject.AddComponent<ContactPitch>().Configure(BarPitch);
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

            var (voices, sounds, state) = Sounds(hub, root.transform, Phase1Patch.StruckBar, Phase1Patch.PluckedString);

            GameObject benchObject = new("Strike Bench");
            benchObject.transform.SetParent(root.transform, false);
            Demos.StrikeBench bench = benchObject.AddComponent<Demos.StrikeBench>();
            bench.Configure(body, profile, barObject.GetComponent<BoxCollider>(), sounds);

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
            EnsureAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(TouchMappingPath);
            Material padMaterial = Lit(MaterialFolder, "Pad", new Color(0.22f, 0.3f, 0.36f), 0.6f);
            Material bodyMaterial = Lit(MaterialFolder, "Puck", new Color(0.8f, 0.55f, 0.35f), 0.5f);
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));

            GameObject root = new(HoldAndTwistScene);
            // The pad right of centre, clear of the overlay on the left.
            Camera view = Camera(root.transform, new Vector3(-0.21f, 0.8f, -1.14f), new Vector3(-0.21f, 0f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Touches, ChannelSchemas.TouchName, TouchStreams, Phase1Patch.BowedGlass, Phase1Patch.Breath));

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform);
            ground.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            ground.transform.localScale = new Vector3(4f, 0.02f, 3f);

            GameObject pad = Shape(PrimitiveType.Cube, "Pad", padMaterial, root.transform, collider: true);
            pad.transform.localScale = PadSize;
            pad.AddComponent<InteractionEndpoint>();
            pad.AddComponent<ContactProfile>().Configure(PadSharpness, PadHardness);
            pad.AddComponent<ContactPitch>().Configure(PadPitch);
            pad.AddComponent<TouchSource>().Configure(Touches, pad.GetComponent<BoxCollider>());

            GameObject body = Shape(PrimitiveType.Cube, "Puck", bodyMaterial, root.transform, collider: true);
            body.transform.localScale = BodySize;
            body.AddComponent<InteractionEndpoint>();
            body.AddComponent<TouchActor>();
            body.AddComponent<ContactProfile>().Configure(BodySharpness, BodyHardness, BodyMass);

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Touches, Gestures, mapping, PadPitch);

            var (voices, sounds, state) = Sounds(hub, root.transform, Phase1Patch.BowedGlass, Phase1Patch.Breath);

            GameObject benchObject = new("Hold Bench");
            benchObject.transform.SetParent(root.transform, false);
            HoldBench bench = benchObject.AddComponent<HoldBench>();
            bench.Configure(body.transform, pad.transform, 0.5f * PadSize.y, 0.5f * BodySize.y, voices, sounds, view);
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
        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/3 Bars And Strikers", priority = 42)]
        public static void CreateBarsAndStrikers()
        {
            EnsureFolder(Phase1Root);
            EnsureAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(CollisionMappingPath);
            Material wood = Lit(MaterialFolder, "Bar", new Color(0.55f, 0.36f, 0.2f));
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));
            Material rail = Lit(MaterialFolder, "Rail", new Color(0.12f, 0.12f, 0.14f));
            PhysicsMaterial bouncy = Bouncy(MaterialFolder, "Striker Bounce", 0.6f);

            GameObject root = new(BarsAndStrikersScene);
            Camera view = Camera(root.transform, new Vector3(-0.22f, 0.72f, -0.95f), new Vector3(-0.2f, 0f, 0.02f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Contacts, ChannelSchemas.CollisionName, ContactStreams, Phase1Patch.StruckBar, Phase1Patch.PluckedString));
            root.AddComponent<SceneBounceThreshold>().Configure(BounceThreshold);

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform, collider: true);
            ground.transform.localPosition = new Vector3(0f, -0.13f, 0f);
            ground.transform.localScale = new Vector3(4f, 0.02f, 3f);
            foreach (float z in new[] { -0.1f, 0.1f })
            {
                GameObject r = Shape(PrimitiveType.Cube, "Rail", rail, root.transform);
                r.transform.localPosition = new Vector3(0f, -0.035f, z);
                r.transform.localScale = new Vector3(0.75f, 0.02f, 0.02f);
            }

            Collider[] bars = new Collider[BarPitches.Length];
            for (int i = 0; i < BarPitches.Length; i++)
            {
                GameObject b = Shape(PrimitiveType.Cube, $"Bar {i + 1} ({BarPitches[i]:0})", wood, root.transform, collider: true);
                b.transform.localPosition = new Vector3((i - (BarPitches.Length - 1) * 0.5f) * BarSpacing, -0.0075f, 0f);
                b.transform.localScale = new Vector3(0.08f, 0.035f, 0.42f - 0.035f * i);
                b.AddComponent<InteractionEndpoint>();
                b.AddComponent<ContactProfile>().Configure(BarSharpness, BarHardness);
                b.AddComponent<ContactPitch>().Configure(BarPitches[i]);
                b.AddComponent<CollisionChannelSource>().Configure(Contacts, hold: 0.05f);
                b.AddComponent<GestureFlash>().Configure(Gestures, b.GetComponent<Renderer>(), wood.GetColor("_BaseColor"), new Color(1f, 0.8f, 0.4f));
                bars[i] = b.GetComponent<BoxCollider>();
            }

            Rigidbody[] bodies = new Rigidbody[Strikers.Length];
            string[] names = new string[Strikers.Length];
            for (int i = 0; i < Strikers.Length; i++)
            {
                var s = Strikers[i];
                GameObject striker = Shape(PrimitiveType.Sphere, s.name, Lit(MaterialFolder, $"Striker {s.name}", StrikerColors[i], 0.6f), root.transform, collider: true);
                striker.transform.localScale = Vector3.one * s.size;
                striker.transform.localPosition = new Vector3(-0.3f + 0.2f * i, -0.12f + 0.5f * s.size, -0.3f);
                striker.GetComponent<SphereCollider>().sharedMaterial = bouncy;
                Rigidbody body = striker.AddComponent<Rigidbody>();
                body.mass = s.mass;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                striker.AddComponent<InteractionEndpoint>();
                striker.AddComponent<ContactProfile>().Configure(s.sharpness, s.hardness, s.mass);
                bodies[i] = body;
                names[i] = s.name;
            }

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Contacts, Gestures, mapping, BarPitch);

            var (voices, sounds, state) = Sounds(hub, root.transform, Phase1Patch.StruckBar, Phase1Patch.PluckedString);

            GameObject dropperObject = new("Striker Dropper");
            dropperObject.transform.SetParent(root.transform, false);
            StrikerDropper dropper = dropperObject.AddComponent<StrikerDropper>();
            dropper.Configure(bodies, names, bars, sounds, view);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "3 Bars And Strikers: a nail, a palm, a heavy and a light striker fall in turn onto five pitched bars; pick one up with the mouse and throw it",
                Contacts, Gestures, state, dropper);

            EditorSceneManager.SaveScene(scene, ScenePath(BarsAndStrikersScene));
            AssetDatabase.SaveAssets();
        }

        /// <summary>The sounds of scene 4, which its lanes name by their place.</summary>
        public static readonly Phase1Patch[] ComparisonSounds = { Phase1Patch.StruckBar, Phase1Patch.PluckedString };

        /// <summary>Scene 4's lanes: the default mapping on the bar, the heavy-is-dark mapping on the bar, the default mapping on the string.</summary>
        public static ComparisonLane[] ComparisonLanes() => new[]
        {
            new ComparisonLane("Default, struck bar", AssetDatabase.LoadAssetAtPath<GestureMapping>(CollisionMappingPath), 0),
            new ComparisonLane("Heavy is dark, struck bar", AssetDatabase.LoadAssetAtPath<GestureMapping>(HeavyIsDarkMappingPath), 0),
            new ComparisonLane("Default, plucked string", AssetDatabase.LoadAssetAtPath<GestureMapping>(CollisionMappingPath), 1),
        };

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 1/4 Mapping Comparison", priority = 43)]
        public static void CreateMappingComparison()
        {
            EnsureFolder(Phase1Root);
            EnsureAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            TextAsset take = AssetDatabase.LoadAssetAtPath<TextAsset>(StrikeTakePath);
            if (take == null) Debug.LogWarning($"{StrikeTakePath} is missing: scene 4 plays nothing until it is there (run StrikeBenchTests and copy its take).");
            ComparisonLane[] lanes = ComparisonLanes();
            Material wood = Lit(MaterialFolder, "Bar", new Color(0.55f, 0.36f, 0.2f));
            Material floor = Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f));

            GameObject root = new(MappingComparisonScene);
            Camera(root.transform, new Vector3(0f, 0.38f, -1.15f), new Vector3(0f, 0f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = Hub(root.transform, Channels(Contacts, ChannelSchemas.CollisionName, ContactStreams, ComparisonSounds));

            GameObject ground = Shape(PrimitiveType.Cube, "Floor", floor, root.transform);
            ground.transform.localPosition = new Vector3(0f, -0.13f, 0f);
            ground.transform.localScale = new Vector3(4f, 0.02f, 3f);
            // The bar the take was recorded on, as a picture only: it flashes at each gesture.
            GameObject barObject = Shape(PrimitiveType.Cube, "Bar", wood, root.transform);
            barObject.transform.localScale = new Vector3(0.6f, 0.05f, 0.1f);
            barObject.AddComponent<GestureFlash>().Configure(Gestures, barObject.GetComponent<Renderer>(), wood.GetColor("_BaseColor"), new Color(1f, 0.8f, 0.4f));

            GameObject takeObject = new("Take Player");
            takeObject.transform.SetParent(hub.transform, false);
            TakePlayer player = takeObject.AddComponent<TakePlayer>();
            player.Configure(Contacts, take, looping: true, silence: ComparisonGap);

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            GestureMap map = mapObject.AddComponent<GestureMap>();
            map.Configure(Contacts, Gestures, lanes[0].mapping, BarPitch);

            var (voices, sounds, state) = Sounds(hub, root.transform, ComparisonSounds);

            GameObject comparisonObject = new("Mapping Comparison");
            comparisonObject.transform.SetParent(root.transform, false);
            MappingComparison comparison = comparisonObject.AddComponent<MappingComparison>();
            comparison.Configure(player, map, voices, sounds, state, Gestures, lanes);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "4 Mapping Comparison: one take of the strike bench (a palm to a nail, then the mass), each pass through the next mapping and sound",
                Contacts, Gestures, state, comparison);

            EditorSceneManager.SaveScene(scene, ScenePath(MappingComparisonScene));
            AssetDatabase.SaveAssets();
        }
    }
}
