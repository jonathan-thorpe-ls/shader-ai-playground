using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentDemoUtility;
using P1 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Virtual Instrument Phase 2 (plan §5.12). Each layout is made through
    /// the calls the Inspector makes (<see cref="LayoutEditorHooks"/>), its channels added to the
    /// hub by the Inspector's button. Each scene plays by itself through the gesture map and the
    /// voices of Phase 1. Change the builder, not the scenes. Holds the names and numbers the scene
    /// tests read.
    /// </summary>
    public static class VirtualInstrumentPhase2Builder
    {
        public const string Gestures = P1.Gestures;
        public const string Touches = "layout-touch";
        public const int TouchStreams = 16;
        /// <summary>A finger: its radius (m), sharpness, hardness and mass (kg); the mass sets the energy of a press.</summary>
        public const float FingerRadius = 0.007f, FingerSharpness = 0.5f, FingerHardness = 0.4f, FingerMass = 0.2f;

        public const string KeyboardScene = "1 Keyboard";
        public const string KeyboardLayout = "Keyboard";
        /// <summary>Scene 1's range: from C4, fifteen steps of the major scale (two octaves, 25 keys).</summary>
        public const int KeyboardSteps = 15;
        public const float KeyboardHold = 0.3f;

        public const string HarpScene = "2 Raga Harp";
        public const string ShrutiHarp = "Yaman on the 22 shruti";
        public const string EqualHarp = "Yaman on 12 equal steps";
        /// <summary>Scene 2's range: from Sa (C4), fifteen steps of Yaman (two octaves).</summary>
        public const int HarpSteps = 15;
        public const float HarpWidth = 0.62f, HarpBend = 70f, HarpGap = 0.2f, HarpLowestString = 0.5f, SweepSpeed = 0.3f;

        public const string Strikes = "layout-strike";
        public const int StrikeStreams = 16;
        public const string KitAndBarsScene = "3 Kit And Bars";
        public const string KitLayout = "Drum Kit";
        public const string MarimbaLayout = "Marimba";
        /// <summary>A mallet: its diameter (m), mass (kg), sharpness, hardness and bounce.</summary>
        public const float MalletSize = 0.03f, MalletMass = 0.06f, MalletSharpness = 0.6f, MalletHardness = 0.75f, MalletBounce = 0.6f;
        public const int Mallets = 4;
        public const float DropPeriod = 0.4f;
        public static readonly Vector3 KitAt = new(-0.75f, 0f, 0.1f), MarimbaAt = new(0.55f, 0.45f, -0.25f);
        /// <summary>The groove the mallets play on the kit, by the pieces' labels.</summary>
        public static readonly string[] Groove =
        {
            "Kick", "Hi-Hat", "Snare", "Hi-Hat", "Kick", "Kick", "Snare", "Hi-Hat",
            "High Tom", "Mid Tom", "Floor Tom", "Crash", "Kick", "Ride", "Snare", "Ride",
        };

        public const string DomeAndGridScene = "4 Dome And Grid";
        public const string DomeLayout = "Pads";
        public const float DomeHold = 0.25f;
        public static readonly Vector3 DomeAt = new(0f, 0.9f, 0.2f);
        public static readonly int[] DomeRanges = { 15, 20, 10 };
        public static readonly ArrangementKind[] DomeArrangements = { ArrangementKind.Dome, ArrangementKind.Spiral, ArrangementKind.Ring, ArrangementKind.Grid };

        public static string ScenePath(string scene) => $"{Phase2Root}/{scene}.unity";
        public const string MaterialFolder = Phase2Root + "/Materials";

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 2/Create All", priority = 0)]
        public static void CreateAll()
        {
            CreateKeyboard();
            CreateRagaHarp();
            CreateKitAndBars();
            CreateDomeAndGrid();
        }

        private static PitchLibrary Library => AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);

        /// <summary>A layout made as the Inspector makes it: the component, its definition, one rebuild in the Editor's factory, its channels added to the hub.</summary>
        public static PitchedLayout MakeLayout(string name, Transform parent, Vector3 position, LayoutDefinition definition)
        {
            GameObject made = new(name);
            made.transform.SetParent(parent, false);
            made.transform.localPosition = position;
            PitchedLayout layout = made.AddComponent<PitchedLayout>();
            layout.Configure(definition, Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            LayoutEditorHooks.AddMissingChannels(layout);
            return layout;
        }

        internal static Transform Finger(Transform parent, string name, Material material)
        {
            GameObject finger = Shape(PrimitiveType.Sphere, name, material, parent);
            finger.transform.localScale = Vector3.one * (2f * FingerRadius);
            finger.AddComponent<SphereCollider>();
            finger.AddComponent<InteractionEndpoint>();
            finger.AddComponent<TouchActor>();
            finger.AddComponent<ContactProfile>().Configure(FingerSharpness, FingerHardness, FingerMass);
            finger.transform.localPosition = new Vector3(0f, -2f, 0f);
            return finger.transform;
        }

        internal static (GestureVoices voices, NoteSynthState state) Voices(Transform root, GestureResponse response)
        {
            GameObject made = new("Wavetable Synth");
            made.transform.SetParent(root, false);
            made.AddComponent<AudioSource>().playOnAwake = false;
            WavetableSynthGenerator synth = made.AddComponent<WavetableSynthGenerator>();
            synth.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
            synth.initialPatch = response.Patch.Clone();
            NoteSynthState state = made.AddComponent<NoteSynthState>();
            state.Generator = synth;
            GameObject voicesObject = new("Gesture Voices");
            voicesObject.transform.SetParent(root, false);
            GestureVoices voices = voicesObject.AddComponent<GestureVoices>();
            voices.Configure(Gestures, synth, response);
            return (voices, state);
        }

        internal static ControlChannelHub GestureHub(Transform root)
        {
            // Only the gesture channel: the layouts add theirs, as the Inspector's button does.
            ControlChannelHub hub = Hub(root, new ChannelDeclaration(Gestures, GestureSchema.Name, "", P1.GestureStreams, P1.GestureStreams, ChannelFullPolicy.StealOldest));
            return hub;
        }

        internal static void Map(ControlChannelHub hub)
        {
            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Touches, Gestures, AssetDatabase.LoadAssetAtPath<GestureMapping>(P1.TouchMappingPath), 60f);
        }

        internal static void Floor(Transform root, float y, bool collider = false)
        {
            GameObject ground = Shape(PrimitiveType.Cube, "Floor", Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f)), root, collider);
            ground.transform.localPosition = new Vector3(0f, y - 0.01f, 0.2f);
            ground.transform.localScale = new Vector3(4f, 0.02f, 3f);
        }

        // ------------------------------------------------------------------ 1 Keyboard

        public static LayoutDefinition KeyboardDefinition()
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.Keyboard };
            d.pitches.tuning = "12-edo";
            d.pitches.scale = "ionian";
            d.pitches.root = new TypedPitch("C4", 60f);
            d.pitches.firstStep = 0;
            d.pitches.stepCount = KeyboardSteps;
            d.keyboard.keySize = new Vector3(0.022f, 0.02f, 0.14f);
            d.keyboard.gap = 0.002f;
            d.keyboard.rows = "ionian";
            d.templates[0] = new ElementTemplate
            {
                name = "key", shape = TemplateShape.Cube, contact = ContactKind.Touch, sharpness = 0.35f, hardness = 0.55f,
                material = Lit(MaterialFolder, "Key", new Color(0.85f, 0.85f, 0.85f), 0.5f),
            };
            d.channels.touch = Touches;
            return d;
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 2/1 Keyboard", priority = 40)]
        public static void CreateKeyboard()
        {
            EnsureFolder(Phase2Root);
            EnsureFolder(MaterialFolder);
            if (P1.Response(Phase1Patch.BowedGlass) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GestureResponse glass = P1.Response(Phase1Patch.BowedGlass);
            GestureResponse breath = P1.Response(Phase1Patch.Breath);
            Material skin = Lit(MaterialFolder, "Finger", new Color(0.95f, 0.75f, 0.6f), 0.4f);

            GameObject root = new(KeyboardScene);
            // The keys right of centre, clear of the overlay on the left.
            Camera view = Camera(root.transform, new Vector3(-0.17f, 0.36f, -0.36f), new Vector3(-0.1f, 0f, 0.0f));
            Sun(root.transform);
            ControlChannelHub hub = GestureHub(root.transform);
            Floor(root.transform, -0.012f);

            PitchedLayout keyboard = MakeLayout(KeyboardLayout, hub.transform, Vector3.zero, KeyboardDefinition());
            Map(hub);
            var (voices, state) = Voices(root.transform, glass);

            Transform finger = Finger(root.transform, "Finger", skin);
            Transform mouse = Finger(root.transform, "Mouse Finger", skin);
            GameObject playerObject = new("Layout Player");
            playerObject.transform.SetParent(root.transform, false);
            LayoutPlayer player = playerObject.AddComponent<LayoutPlayer>();
            player.Configure(new[] { keyboard }, finger, mouse, LayoutPlayer.Gesture.Press, voices, new[] { glass, breath }, view, KeyboardHold);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "1 Keyboard: two octaves of 12 equal steps as touch keys; a finger plays C major up and down. Select the keyboard to see its pitches and handles",
                Touches, Gestures, state, player, new[] { "pitch", "depth", "approachSpeed", "momentum", "slideSpeed", "actorHardness" });

            Selection.activeObject = null;
            EditorSceneManager.SaveScene(scene, ScenePath(KeyboardScene));
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ 2 Raga Harp

        public static LayoutDefinition HarpDefinition(string tuning, string scale)
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.Line };
            d.pitches.tuning = tuning;
            d.pitches.scale = scale;
            d.pitches.root = new TypedPitch("C4", 60f);
            d.pitches.firstStep = 0;
            d.pitches.stepCount = HarpSteps;
            d.line.start = new Vector3(-HarpWidth * 0.5f, 0f, 0f);
            d.line.end = new Vector3(HarpWidth * 0.5f, 0f, 0f);
            d.line.bend = HarpBend;
            d.sizeByPitch = new SizeByPitch
            {
                mode = SizeMode.String, lengthAtLowest = HarpLowestString, least = 0.08f, greatest = 1f, axis = LayoutAxis.Y,
            };
            d.templates[0] = new ElementTemplate
            {
                name = "string", shape = TemplateShape.Cylinder, contact = ContactKind.Touch, size = new Vector3(0.006f, 0.3f, 0.006f),
                sharpness = 0.6f, hardness = 0.7f, material = Lit(MaterialFolder, "String", new Color(0.9f, 0.85f, 0.7f), 0.7f),
            };
            d.channels.touch = Touches;
            return d;
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 2/2 Raga Harp", priority = 41)]
        public static void CreateRagaHarp()
        {
            EnsureFolder(Phase2Root);
            EnsureFolder(MaterialFolder);
            if (P1.Response(Phase1Patch.PluckedString) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GestureResponse plucked = P1.Response(Phase1Patch.PluckedString);
            GestureResponse bar = P1.Response(Phase1Patch.StruckBar);
            Material skin = Lit(MaterialFolder, "Finger", new Color(0.95f, 0.75f, 0.6f), 0.4f);

            GameObject root = new(HarpScene);
            Camera view = Camera(root.transform, new Vector3(-0.3f, 0.62f, -1.25f), new Vector3(-0.2f, 0.3f, 0.1f));
            Sun(root.transform);
            ControlChannelHub hub = GestureHub(root.transform);
            Floor(root.transform, 0f);

            float y = 0.5f * HarpLowestString + 0.05f;
            float x = 0.5f * (HarpWidth + HarpGap);
            PitchedLayout shruti = MakeLayout(ShrutiHarp, hub.transform, new Vector3(-x, y, 0f), HarpDefinition("shruti-22", "raga-yaman-22"));
            PitchedLayout equal = MakeLayout(EqualHarp, hub.transform, new Vector3(x, y, 0f), HarpDefinition("12-edo", "raga-yaman"));
            Map(hub);
            var (voices, state) = Voices(root.transform, plucked);

            Transform finger = Finger(root.transform, "Plectrum", skin);
            Transform mouse = Finger(root.transform, "Mouse Finger", skin);
            GameObject playerObject = new("Layout Player");
            playerObject.transform.SetParent(root.transform, false);
            LayoutPlayer player = playerObject.AddComponent<LayoutPlayer>();
            player.Configure(new[] { shruti, equal }, finger, mouse, LayoutPlayer.Gesture.Sweep, voices, new[] { plucked, bar }, view, sweepSpeed: SweepSpeed);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "2 Raga Harp: raga Yaman on the 22 shruti (left) and on 12 equal steps (right); a plectrum runs up one, then the other",
                Touches, Gestures, state, player, new[] { "pitch", "approachSpeed", "momentum", "partSpeed", "actorHardness" });

            Selection.activeObject = null;
            EditorSceneManager.SaveScene(scene, ScenePath(HarpScene));
            AssetDatabase.SaveAssets();
        }
    
        /// <summary>The mallets a dropper lets fall: spheres of a mallet's mass, sharpness and bounce, still until they are dropped.</summary>
        internal static Rigidbody[] MakeMallets(Transform root, Material head, PhysicsMaterial bouncy)
        {
            Rigidbody[] bodies = new Rigidbody[Mallets];
            for (int i = 0; i < Mallets; i++)
            {
                GameObject mallet = Shape(PrimitiveType.Sphere, $"Mallet {i + 1}", head, root, collider: true);
                mallet.transform.localScale = Vector3.one * MalletSize;
                mallet.transform.localPosition = new Vector3(0.2f * i, -2f, 0f);
                mallet.GetComponent<SphereCollider>().sharedMaterial = bouncy;
                Rigidbody body = mallet.AddComponent<Rigidbody>();
                body.mass = MalletMass;
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                // Swept, not speculative: a speculative contact with the bar beside the one struck
                // (1 cm apart) begins a collision stream there too, with no impulse.
                body.collisionDetectionMode = CollisionDetectionMode.Continuous;
                mallet.AddComponent<InteractionEndpoint>();
                mallet.AddComponent<ContactProfile>().Configure(MalletSharpness, MalletHardness, MalletMass);
                bodies[i] = body;
            }
            return bodies;
        }

        // ------------------------------------------------------------------ 3 Kit And Bars

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 2/3 Kit And Bars", priority = 42)]
        public static void CreateKitAndBars()
        {
            EnsureFolder(Phase2Root);
            EnsureFolder(MaterialFolder);
            if (P1.Response(Phase1Patch.StruckBar) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureResponse bar = P1.Response(Phase1Patch.StruckBar);
            GestureResponse plucked = P1.Response(Phase1Patch.PluckedString);
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(P1.CollisionMappingPath);
            PhysicsMaterial bouncy = Bouncy(MaterialFolder, "Mallet Bounce", MalletBounce);
            Material head = Lit(MaterialFolder, "Mallet", new Color(0.92f, 0.9f, 0.82f), 0.6f);

            GameObject root = new(KitAndBarsScene);
            Camera view = Camera(root.transform, new Vector3(-0.3f, 2.0f, -3.3f), new Vector3(-0.2f, 0.3f, 0.2f));
            Sun(root.transform);
            ControlChannelHub hub = GestureHub(root.transform);
            root.AddComponent<SceneBounceThreshold>().Configure(P1.BounceThreshold);
            Floor(root.transform, 0f, collider: true);

            // Both made from the shipped presets, as the window's button makes them.
            PitchedLayout kit = MakeLayout(KitLayout, hub.transform, KitAt, LayoutPresets.MakeOrThrow(LayoutPresets.DrumKit));
            PitchedLayout marimba = MakeLayout(MarimbaLayout, hub.transform, MarimbaAt, LayoutPresets.MakeOrThrow(LayoutPresets.Marimba));

            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(Strikes, Gestures, mapping, 60f);
            var (voices, state) = Voices(root.transform, bar);

            Rigidbody[] bodies = MakeMallets(root.transform, head, bouncy);

            GameObject dropperObject = new("Layout Dropper");
            dropperObject.transform.SetParent(root.transform, false);
            dropperObject.transform.localPosition = new Vector3(0f, 0f, -0.5f);
            LayoutDropper dropper = dropperObject.AddComponent<LayoutDropper>();
            dropper.Configure(new[]
            {
                new LayoutDropper.Run { layout = kit, pattern = Groove },
                new LayoutDropper.Run { layout = marimba },
            }, bodies, voices, new[] { bar, plucked }, view, DropPeriod);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "3 Kit And Bars: a drum kit placed by hand, each piece named by its General MIDI drum, and a marimba whose bars shorten as they rise; mallets fall on them in turn",
                Strikes, Gestures, state, dropper, new[] { "pitch", "approachSpeed", "momentum", "incidence", "actorHardness" });

            Selection.activeObject = null;
            EditorSceneManager.SaveScene(scene, ScenePath(KitAndBarsScene));
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ 4 Dome And Grid

        /// <summary>The pitch sets scene 4 turns through: slendro, the two pelog scales, and twelve equal steps for comparison.</summary>
        public static LayoutSwitcher.PitchChoice[] DomePitches() => new[]
        {
            new LayoutSwitcher.PitchChoice { title = "Slendro (Kanyut Mesem)", tuning = "slendro-kanyut-mesem", scale = "" },
            new LayoutSwitcher.PitchChoice { title = "Pelog bem (Udan Arum)", tuning = "pelog-udan-arum", scale = "pelog-bem" },
            new LayoutSwitcher.PitchChoice { title = "Pelog barang (Udan Arum)", tuning = "pelog-udan-arum", scale = "pelog-barang" },
            new LayoutSwitcher.PitchChoice { title = "Major pentatonic, 12 equal", tuning = "12-edo", scale = "major-pentatonic" },
        };

        /// <summary>The dome preset, with every other arrangement's parameters set so the switcher's changes look as good.</summary>
        public static LayoutDefinition DomeDefinition()
        {
            LayoutDefinition d = LayoutPresets.MakeOrThrow(LayoutPresets.Dome);
            d.ring.radius = 0.4f;
            d.ring.centre = false;
            d.spiral.radius = 0.18f;
            d.spiral.growthPerPeriod = 0.14f;
            d.grid.columns = 5;
            d.grid.rows = 3;
            d.grid.columnStep = 1;
            d.grid.rowStep = 5;
            d.grid.cell = new Vector2(0.15f, 0.15f);
            return d;
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 2/4 Dome And Grid", priority = 43)]
        public static void CreateDomeAndGrid()
        {
            EnsureFolder(Phase2Root);
            EnsureFolder(MaterialFolder);
            if (P1.Response(Phase1Patch.BowedGlass) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GestureResponse glass = P1.Response(Phase1Patch.BowedGlass);
            GestureResponse breath = P1.Response(Phase1Patch.Breath);
            Material skin = Lit(MaterialFolder, "Finger", new Color(0.95f, 0.75f, 0.6f), 0.4f);

            GameObject root = new(DomeAndGridScene);
            Camera view = Camera(root.transform, DomeAt + new Vector3(-0.25f, 0.85f, -1.75f), DomeAt + new Vector3(-0.25f, 0.12f, 0.2f));
            Sun(root.transform);
            ControlChannelHub hub = GestureHub(root.transform);
            Floor(root.transform, 0f);

            PitchedLayout pads = MakeLayout(DomeLayout, hub.transform, DomeAt, DomeDefinition());
            Map(hub);
            var (voices, state) = Voices(root.transform, glass);

            Transform finger = Finger(root.transform, "Finger", skin);
            Transform mouse = Finger(root.transform, "Mouse Finger", skin);
            GameObject playerObject = new("Layout Player");
            playerObject.transform.SetParent(root.transform, false);
            LayoutPlayer player = playerObject.AddComponent<LayoutPlayer>();
            player.Configure(new[] { pads }, finger, mouse, LayoutPlayer.Gesture.Press, voices, new[] { glass, breath }, view, DomeHold);

            GameObject switcherObject = new("Layout Switcher");
            switcherObject.transform.SetParent(root.transform, false);
            LayoutSwitcher switcher = switcherObject.AddComponent<LayoutSwitcher>();
            switcher.Configure(pads, player, DomeArrangements, DomePitches(), DomeRanges);

            GameObject overlayObject = new("Overlay");
            overlayObject.transform.SetParent(root.transform, false);
            overlayObject.AddComponent<GestureOverlay>().Configure(
                "4 Dome And Grid: touch pads in slendro on a dome; after each run they are arranged again (spiral, ring, grid), then tuned again (pelog, 12 equal) and given another range",
                Touches, Gestures, state, switcher, new[] { "pitch", "depth", "approachSpeed", "momentum", "actorHardness" });

            Selection.activeObject = null;
            EditorSceneManager.SaveScene(scene, ScenePath(DomeAndGridScene));
            AssetDatabase.SaveAssets();
        }
}
}
