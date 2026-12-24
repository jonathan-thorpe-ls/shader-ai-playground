using Sonosthesia.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using Sonosthesia.XR;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XR.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.XRInteraction.Demos.Editor.XRDemoUtility;

namespace Sonosthesia.XRInteraction.Demos.Editor
{
    /// <summary>Makes the scenes of Phase 1 (menu <i>Sonosthesia > XR Interaction > Phase 1</i>).</summary>
    public static class XRInteractionPhase1Builder
    {
        public const string ArrangePath = Phase1Root + "/1 Arrange Objects.unity";
        public const string ShapePath = Phase1Root + "/2 Shape An Instrument.unity";

        public const string TunePath = Phase1Root + "/3 Tune An Instrument.unity";

        private const string Menu = "Sonosthesia/XR Interaction/Phase 1/";

        /// <summary>The keys of the Toolkit's simulator that every scene needs, and the two of this section.</summary>
        private const string Keys =
            "<b>[</b>  <b>]</b>  move the left, the right controller       <b>Tab</b>  walk       <b>H</b>  the head\n" +
            "<b>W A S D</b>  <b>Q E</b>  move       <b>mouse</b>  aim the ray       <b>arrows</b>  turn\n" +
            "<b>G</b> or a <b>click</b>  grip: hold       <b>T</b>  trigger: select       with <b>Shift</b>: the left hand's\n" +
            "<b>2</b>  upper button: Perform / Edit       <b>U</b>  undo       <b>Shift U</b>  redo\n";

        /// <summary>What is done with them in each scene.</summary>
        private const string ArrangeWords =
            "Two hands: hold <b>G</b>, press <b>[</b>, let go, hold <b>Shift G</b>, move;  <b>]</b>  lets go\n";
        private const string ShapeWords =
            "Perform: a fingertip plays.   Edit: hold a ball, a bar or a pad to reshape the whole\n" +
            "The bar in front of an instrument moves it.   With <b>T</b> too, a ball leaves its plane\n";

        private const string TuneWords =
            "Panel: press it with a <b>click</b>, <b>T</b> or a fingertip.   <b>1</b>  lower button: bring it\n" +
            "<b>T</b> on an instrument selects it: tune it on the panel, then play it\n";

        private const string LastKeys =
            "No controllers? The same bracket twice took them: press it again\n" +
            "<b>F8</b>  start or stop a headset       leave it alone 10 s: it plays by itself\n" +
            "Corners: <color=#8C99AD>can be moved</color>   <color=#FFFFFF>pointed at</color>   <color=#FF9E26>held or selected</color>";

        [MenuItem(Menu + "Create All", priority = 0)]
        public static void CreateAll()
        {
            BuildRig();
            CreateArrangeObjects();
            CreateShapeAnInstrument();
            CreateTuneAnInstrument();
        }

        [MenuItem(Menu + "Rig Prefab", priority = 20)]
        public static void CreateRig() => BuildRig();

        [MenuItem(Menu + "1 Arrange Objects", priority = 21)]
        public static void CreateArrangeObjects()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // After the new scene, which unloads what nothing refers to.
            GameObject rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rig == null) rig = BuildRig();
            Transform room = Room();

            Material wood = Material("Table", new Color(0.34f, 0.27f, 0.22f));
            Material rail = Material("Rail", new Color(0.5f, 0.53f, 0.58f), smoothness: 0.7f);
            Material blue = Material("Blue", new Color(0.25f, 0.47f, 0.78f));
            Material teal = Material("Teal", new Color(0.18f, 0.62f, 0.58f));
            Material red = Material("Red", new Color(0.78f, 0.32f, 0.27f));
            Material sand = Material("Sand", new Color(0.8f, 0.72f, 0.52f));
            Material violet = Material("Violet", new Color(0.52f, 0.4f, 0.75f));

            const float top = 0.95f;
            Transform table = new GameObject("Table").transform;
            Shape(PrimitiveType.Cube, "Top", wood, table, new Vector3(0f, top - 0.02f, 0.7f), new Vector3(1.5f, 0.04f, 0.7f));
            foreach (float x in new[] { -0.7f, 0.7f })
                foreach (float z in new[] { 0.4f, 1f })
                    Shape(PrimitiveType.Cube, "Leg", wood, table, new Vector3(x, (top - 0.04f) * 0.5f, z), new Vector3(0.05f, top - 0.04f, 0.05f));

            Transform things = new GameObject("Things").transform;
            Movable cube = MovableShape(PrimitiveType.Cube, "Cube", blue, things, new Vector3(0.28f, top + 0.05f, 0.6f), Vector3.one * 0.1f);
            MovableShape(PrimitiveType.Sphere, "Ball", red, things, new Vector3(0.44f, top + 0.035f, 0.52f), Vector3.one * 0.07f);
            MovableShape(PrimitiveType.Capsule, "Capsule", sand, things, new Vector3(0.46f, top + 0.09f, 0.78f), new Vector3(0.07f, 0.09f, 0.07f));
            MoveRules upright = MoveRules.Default;
            upright.turn = MoveTurn.Upright;
            Movable pillar = MovableShape(PrimitiveType.Cylinder, "Pillar", teal, things, new Vector3(0.06f, top + 0.12f, 0.66f), new Vector3(0.09f, 0.12f, 0.09f), upright);
            Movable wide = MovableShape(PrimitiveType.Cube, "Board", violet, things, new Vector3(0f, top + 0.02f, 0.86f), new Vector3(0.36f, 0.04f, 0.14f));

            Shape(PrimitiveType.Cube, "Rail", rail, table, new Vector3(-0.42f, top + 0.012f, 0.6f), new Vector3(0.5f, 0.024f, 0.02f), false);
            Movable slider = MovableShape(PrimitiveType.Cube, "Slider", red, things, new Vector3(-0.52f, top + 0.035f, 0.6f), new Vector3(0.06f, 0.07f, 0.08f),
                new MoveRules { turn = MoveTurn.None, path = MovePath.Line, axis = Vector3.right });

            Movable far = MovableShape(PrimitiveType.Cube, "Crate", sand, things, new Vector3(1.5f, 0.3f, 3.2f), Vector3.one * 0.6f);
            MovableShape(PrimitiveType.Sphere, "Globe", blue, things, new Vector3(-2f, 1.35f, 3.4f), Vector3.one * 0.5f);

            Transform labels = new GameObject("Labels").transform;
            Quaternion lying = Quaternion.Euler(55f, 0f, 0f);
            Vector2 small = new(0.3f, 0.03f);
            Words("Free", "free", labels, new Vector3(0.4f, top + 0.012f, 0.4f), small, 0.016f, TextAlignmentOptions.Center, lying);
            Words("Upright", "stays upright", labels, new Vector3(0.06f, top + 0.012f, 0.4f), small, 0.016f, TextAlignmentOptions.Center, lying);
            Words("On A Rail", "on a rail", labels, new Vector3(-0.42f, top + 0.012f, 0.4f), small, 0.016f, TextAlignmentOptions.Center, lying);

            ArrangeShow show = new GameObject("Show").AddComponent<ArrangeShow>();
            show.Configure(cube, pillar, slider, far, wide);
            SimulationDirector director = Person(rig, show, new Vector3(0f, 1.62f, -0.2f), new Vector3(0f, 1.2f, 0.9f));
            Sign(room, "Arrange objects", ArrangeWords, director);

            EnsureFolder(Phase1Root);
            EditorSceneManager.SaveScene(scene, ArrangePath);
        }

        /// <summary>The instruments of scene 2, by the names the scene and its tests use.</summary>
        public const string Bars = "Arc Of Bars", Bells = "Ring", Pads = "Grid";

        [MenuItem(Menu + "2 Shape An Instrument", priority = 22)]
        public static void CreateShapeAnInstrument()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rig == null) rig = BuildRig();
            Transform room = Room();
            ControlChannelHub hub = Hub();

            // Around a person who stands at the origin, at the height of a table, each turned to them.
            LayoutDefinition arc = LayoutPresets.MakeOrThrow(LayoutPresets.Marimba);
            arc.pitches.stepCount = 11;
            arc.line.start = new Vector3(-0.29f, 0f, 0f);
            arc.line.end = new Vector3(0.29f, 0f, 0f);
            arc.line.bend = 60f;
            arc.templates[0].size = new Vector3(0.042f, 0.02f, 0.2f);
            arc.sizeByPitch.lengthAtLowest = 0.2f;
            LayoutEditing bars = MakeInstrument(hub, Bars, arc, Phase1Patch.StruckBar, new Vector3(0f, 1f, 0.5f), 0f, new Color(0.62f, 0.44f, 0.3f));

            LayoutDefinition ring = LayoutPresets.MakeOrThrow(LayoutPresets.Handpan);
            ring.ring.radius = 0.15f;
            LayoutEditing bells = MakeInstrument(hub, Bells, ring, Phase1Patch.PluckedString, new Vector3(-0.68f, 1f, 0.3f), -45f, new Color(0.35f, 0.5f, 0.62f));

            LayoutDefinition grid = LayoutPresets.MakeOrThrow(LayoutPresets.GridInFourths);
            grid.grid.columns = 6;
            grid.grid.cell = new Vector2(0.06f, 0.06f);
            grid.templates[0].size = new Vector3(0.05f, 0.015f, 0.05f);
            LayoutEditing pads = MakeInstrument(hub, Pads, grid, Phase1Patch.BowedGlass, new Vector3(0.72f, 1f, 0.3f), 45f, new Color(0.5f, 0.42f, 0.62f));

            ShapeShow show = new GameObject("Show").AddComponent<ShapeShow>();
            show.Configure(bars, bells, pads);
            SimulationDirector director = Person(rig, show, new Vector3(0f, 1.62f, -0.6f), new Vector3(0f, 1.22f, 0.6f), 1.25f);
            Sign(room, "Shape an instrument", ShapeWords, director);

            EnsureFolder(Phase1Root);
            EditorSceneManager.SaveScene(scene, ShapePath);
        }

        /// <summary>The instruments of scene 3, by the names the scene and its tests use.</summary>
        public const string Harp = "Raga Harp", Keyboard = "Keyboard";

        [MenuItem(Menu + "3 Tune An Instrument", priority = 23)]
        public static void CreateTuneAnInstrument()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rig == null) rig = BuildRig();
            Transform room = Room();
            ControlChannelHub hub = Hub();

            // Smaller than Virtual Instrument's, which nobody has to reach: an instrument on each side of the panel.
            LayoutDefinition harp = VirtualInstrumentPhase2Builder.HarpDefinition("shruti-22", "raga-yaman-22");
            harp.line.start = new Vector3(-0.23f, 0f, 0f);
            harp.line.end = new Vector3(0.23f, 0f, 0f);
            harp.line.bend = 50f;
            harp.sizeByPitch.lengthAtLowest = 0.4f;
            harp.templates[0].size = new Vector3(0.008f, 0.3f, 0.008f);
            LayoutEditing strings = MakeInstrument(hub, Harp, harp, Phase1Patch.PluckedString, new Vector3(-0.52f, 1.2f, 0.45f), -40f, new Color(0.85f, 0.72f, 0.42f));

            LayoutDefinition keys = VirtualInstrumentPhase2Builder.KeyboardDefinition();
            LayoutEditing glass = MakeInstrument(hub, Keyboard, keys, Phase1Patch.BowedGlass, new Vector3(0.5f, 1.02f, 0.42f), 38f, new Color(0.55f, 0.62f, 0.72f));

            GameObject board = new("Panel");
            board.transform.position = new Vector3(0f, 1.18f, 0.62f);
            board.AddComponent<PlainPage>();
            InstrumentPage page = board.AddComponent<InstrumentPage>();
            XRPanel panel = board.AddComponent<XRPanel>();
            panel.Configure(MakePanelSettings(), Marks());

            TuneShow show = new GameObject("Show").AddComponent<TuneShow>();
            show.Configure(strings, glass, panel, page);
            SimulationDirector director = Person(rig, show, new Vector3(0f, 1.62f, -0.45f), new Vector3(0f, 1.34f, 0.6f), 1.05f);
            // Higher than elsewhere: the panel stands before it.
            Sign(room, "Tune an instrument", TuneWords, director, 0.35f);

            EnsureFolder(Phase1Root);
            EditorSceneManager.SaveScene(scene, TunePath);
        }

        private static Transform Room()
        {
            Transform room = new GameObject("Room").transform;
            Light(room);
            Shape(PrimitiveType.Cube, "Floor", Material("Floor", new Color(0.2f, 0.21f, 0.24f)), room, new Vector3(0f, -0.05f, 1.5f), new Vector3(9f, 0.1f, 9f));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.44f, 0.5f);
            RenderSettings.skybox = null;
            return room;
        }

        /// <summary>The board behind the table: the title, the state of the workspace, and the keys.</summary>
        private static void Sign(Transform room, string title, string words, SimulationDirector director, float raised = 0f)
        {
            Transform board = new GameObject("Sign").transform;
            board.SetParent(room, false);
            board.localPosition = new Vector3(0f, 1.55f + raised, 2.6f);
            Shape(PrimitiveType.Cube, "Board", Material("Board", new Color(0.11f, 0.12f, 0.15f)), board, new Vector3(0f, -0.03f, 0.03f), new Vector3(2.3f, 1.12f, 0.03f), false);
            Words("Title", title, board, new Vector3(0f, 0.41f, 0f), new Vector2(2.15f, 0.12f), 0.075f, TextAlignmentOptions.Left);
            TextMeshPro state = Words("State", "", board, new Vector3(0f, 0.2f, 0f), new Vector2(2.15f, 0.2f), 0.05f, TextAlignmentOptions.TopLeft);
            Words("Keys", Keys + words + LastKeys, board, new Vector3(0f, -0.22f, 0f), new Vector2(2.2f, 0.58f), 0.043f, TextAlignmentOptions.TopLeft);
            board.gameObject.AddComponent<WorkspaceSign>().Configure(state, director);
        }
    }
}
