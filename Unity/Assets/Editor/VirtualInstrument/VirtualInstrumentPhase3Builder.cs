using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Layout.Splines;
using Sonosthesia.Sound.Unity;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using static Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentDemoUtility;
using P1 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;
using P2 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase2Builder;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Virtual Instrument Phase 3 (its plan §5.7): layouts along one Bézier
    /// curve and between two, made from the presets that ship and played as the scenes of Phase 2
    /// are, with their fingers, mallets, voices and materials. Change the builder, not the scenes.
    /// Holds the names and numbers the scene tests read.
    /// </summary>
    public static class VirtualInstrumentPhase3Builder
    {
        public const string BarsScene = "1 Bars On A Curve";
        public const string BarsLayout = "Bars";
        public static readonly Vector3 BarsAt = new(0f, 0.5f, 0f);
        public const float DropPeriod = 0.3f;
        public static readonly float[] BarWidths = { 0.04f, 0.03f, 0.02f };

        public const string BetweenScene = "2 Between Two Curves";
        public const string HarpLayout = "Harp";
        public const string FanLayout = "Fan";
        public static readonly Vector3 HarpAt = new(-0.42f, 0.05f, 0f), FanAt = new(0.34f, 0.25f, -0.1f);
        public const float SweepSpeed = 0.3f;
        public static readonly float[] FanWidths = { 0.03f, 0.045f, 0.015f };

        public const string SplinesScene = "3 Between Two Unity Splines";
        public const string WaveLayout = "Wave Harp", LowSpline = "Low Spline", HighSpline = "High Spline";
        public static readonly Vector3 WaveAt = new(0.1f, 0.05f, 0f);
        /// <summary>The knots of the two splines, smoothed by Unity: more than one Bézier segment can draw.</summary>
        public static readonly float3[] LowKnots = { new(-0.6f, 0f, -0.1f), new(-0.2f, 0.1f, 0.12f), new(0.2f, 0f, -0.08f), new(0.6f, 0.08f, 0.1f) };
        public static readonly float3[] HighKnots = { new(-0.65f, 0.75f, 0.02f), new(-0.35f, 0.55f, 0.15f), new(0f, 0.66f, 0f), new(0.32f, 0.36f, 0.05f), new(0.6f, 0.4f, 0.02f) };
        public const int WaveStrings = 22;

        public static string ScenePath(string scene) => $"{Phase3Root}/{scene}.unity";

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 3/Create All", priority = 0)]
        public static void CreateAll()
        {
            CreateBars();
            CreateBetween();
            CreateSplines();
        }

        // ------------------------------------------------------------------ 1 Bars On A Curve

        /// <summary>The curves scene 1 turns through, the preset's first.</summary>
        public static LayoutShaper.CurveChoice[] BarCurves()
        {
            CurveParameters s = LayoutPresets.MakeOrThrow(LayoutPresets.CurvedBars).curve;
            return new[]
            {
                new LayoutShaper.CurveChoice { title = "an S", curve = new CurveShape(s.start, s.startHandle, s.end, s.endHandle) },
                new LayoutShaper.CurveChoice { title = "a stair", curve = new CurveShape(new Vector3(-0.5f, -0.1f, 0f), new Vector3(0.45f, 0f, 0f), new Vector3(0.5f, 0.2f, 0f), new Vector3(-0.45f, 0f, 0f)) },
                new LayoutShaper.CurveChoice { title = "around the player", curve = new CurveShape(new Vector3(-0.55f, 0f, -0.15f), new Vector3(0.15f, 0f, 0.4f), new Vector3(0.55f, 0f, -0.15f), new Vector3(-0.15f, 0f, 0.4f)) },
            };
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 3/1 Bars On A Curve", priority = 40)]
        public static void CreateBars()
        {
            EnsureFolder(Phase3Root);
            EnsureFolder(P2.MaterialFolder);
            if (P1.Response(Phase1Patch.StruckBar) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the new scene: making it unloads assets nothing refers to.
            GestureResponse bar = P1.Response(Phase1Patch.StruckBar);
            GestureResponse plucked = P1.Response(Phase1Patch.PluckedString);
            PhysicsMaterial bouncy = Bouncy(P2.MaterialFolder, "Mallet Bounce", P2.MalletBounce);
            Material head = Lit(P2.MaterialFolder, "Mallet", new Color(0.92f, 0.9f, 0.82f), 0.6f);

            GameObject root = new(BarsScene);
            Camera view = Camera(root.transform, new Vector3(-0.17f, 1.6f, -1.05f), new Vector3(-0.17f, 0.5f, -0.03f));
            Sun(root.transform);
            ControlChannelHub hub = P2.GestureHub(root.transform);
            root.AddComponent<SceneBounceThreshold>().Configure(P1.BounceThreshold);
            P2.Floor(root.transform, 0f, collider: true);

            PitchedLayout bars = P2.MakeLayout(BarsLayout, hub.transform, BarsAt, LayoutPresets.MakeOrThrow(LayoutPresets.CurvedBars));
            GameObject mapObject = new("Gesture Map");
            mapObject.transform.SetParent(hub.transform, false);
            mapObject.AddComponent<GestureMap>().Configure(P2.Strikes, P2.Gestures, AssetDatabase.LoadAssetAtPath<GestureMapping>(P1.CollisionMappingPath), 60f);
            var (voices, state) = P2.Voices(root.transform, bar);

            GameObject dropperObject = new("Layout Dropper");
            dropperObject.transform.SetParent(root.transform, false);
            dropperObject.transform.localPosition = new Vector3(0f, 0f, -0.5f);
            LayoutDropper dropper = dropperObject.AddComponent<LayoutDropper>();
            dropper.Configure(new[] { new LayoutDropper.Run { layout = bars } }, P2.MakeMallets(root.transform, head, bouncy), voices, new[] { bar, plucked }, view, DropPeriod);

            LayoutShaper shaper = Shaper(root.transform);
            shaper.Configure(bars, dropper, BarCurves(), BarWidths, byItself: true);

            Overlay(root.transform, "1 Bars On A Curve: a marimba laid out along a Bézier curve; mallets run up it and down, and between two runs it bends into another. Select Bars to see the curve's ends and handles",
                P2.Strikes, state, shaper, new[] { "pitch", "approachSpeed", "momentum", "incidence", "actorHardness" });
            Finish(scene, BarsScene);
        }

        // ------------------------------------------------------------------ 2 Between Two Curves

        /// <summary>Flat bars from a short arc to a wide one: they lie over each other at the narrow end, in one plane.</summary>
        public static LayoutDefinition FanDefinition()
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.TwoCurves };
            d.pitches.scale = "major-pentatonic";
            d.pitches.root = new TypedPitch("C4", 60f);
            d.pitches.stepCount = 13;
            d.twoCurves.a = new CurveShape(new Vector3(-0.07f, 0f, 0f), new Vector3(0.02f, 0f, 0.05f), new Vector3(0.07f, 0f, 0f), new Vector3(-0.02f, 0f, 0.05f));
            d.twoCurves.b = new CurveShape(new Vector3(-0.36f, 0f, 0.14f), new Vector3(0.14f, 0f, 0.26f), new Vector3(0.36f, 0f, 0.14f), new Vector3(-0.14f, 0f, 0.26f));
            d.templates[0] = ElementTemplates.Make(ElementTemplates.Key, "bar", new Vector3(FanWidths[0], 0.012f, 0.3f));
            d.defaultTemplate = "bar";
            d.channels.touch = P2.Touches;
            return d;
        }

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 3/2 Between Two Curves", priority = 41)]
        public static void CreateBetween()
        {
            EnsureFolder(Phase3Root);
            EnsureFolder(P2.MaterialFolder);
            if (P1.Response(Phase1Patch.PluckedString) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GestureResponse plucked = P1.Response(Phase1Patch.PluckedString);
            GestureResponse bar = P1.Response(Phase1Patch.StruckBar);
            Material skin = Lit(P2.MaterialFolder, "Finger", new Color(0.95f, 0.75f, 0.6f), 0.4f);

            GameObject root = new(BetweenScene);
            Camera view = Camera(root.transform, new Vector3(-0.33f, 1f, -1.7f), new Vector3(-0.31f, 0.3f, 0.05f));
            Sun(root.transform);
            ControlChannelHub hub = P2.GestureHub(root.transform);
            P2.Floor(root.transform, 0f);

            LayoutDefinition strings = LayoutPresets.MakeOrThrow(LayoutPresets.CurvedHarp);
            strings.channels.touch = P2.Touches;
            PitchedLayout harp = P2.MakeLayout(HarpLayout, hub.transform, HarpAt, strings);
            PitchedLayout fan = P2.MakeLayout(FanLayout, hub.transform, FanAt, FanDefinition());
            P2.Map(hub);
            var (voices, state) = P2.Voices(root.transform, plucked);

            Transform finger = P2.Finger(root.transform, "Plectrum", skin);
            Transform mouse = P2.Finger(root.transform, "Mouse Finger", skin);
            GameObject playerObject = new("Layout Player");
            playerObject.transform.SetParent(root.transform, false);
            LayoutPlayer player = playerObject.AddComponent<LayoutPlayer>();
            player.Configure(new[] { harp, fan }, finger, mouse, LayoutPlayer.Gesture.Sweep, voices, new[] { plucked, bar }, view, sweepSpeed: SweepSpeed);

            LayoutShaper shaper = Shaper(root.transform);
            shaper.Configure(fan, player, null, FanWidths, byItself: false);

            Overlay(root.transform, "2 Between Two Curves: a harp whose strings reach from a level curve to a rising one, and a fan of flat bars that lie over each other at their narrow end; a plectrum runs up one, then the other",
                P2.Touches, state, shaper, new[] { "pitch", "approachSpeed", "momentum", "partSpeed", "actorHardness" });
            Finish(scene, BetweenScene);
        }

        // ------------------------------------------------------------------ 3 Between Two Unity Splines

        [MenuItem("Sonosthesia/Virtual Instrument/Phase 3/3 Between Two Unity Splines", priority = 42)]
        public static void CreateSplines()
        {
            EnsureFolder(Phase3Root);
            EnsureFolder(P2.MaterialFolder);
            if (P1.Response(Phase1Patch.PluckedString) == null) P1.WriteAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GestureResponse plucked = P1.Response(Phase1Patch.PluckedString);
            GestureResponse bar = P1.Response(Phase1Patch.StruckBar);
            Material skin = Lit(P2.MaterialFolder, "Finger", new Color(0.95f, 0.75f, 0.6f), 0.4f);

            GameObject root = new(SplinesScene);
            Camera view = Camera(root.transform, new Vector3(-0.15f, 0.95f, -1.6f), new Vector3(-0.15f, 0.38f, 0f));
            Sun(root.transform);
            ControlChannelHub hub = P2.GestureHub(root.transform);
            P2.Floor(root.transform, 0f);

            LayoutDefinition strings = LayoutPresets.MakeOrThrow(LayoutPresets.CurvedHarp);
            strings.channels.touch = P2.Touches;
            strings.pitches.stepCount = WaveStrings;
            PitchedLayout harp = P2.MakeLayout(WaveLayout, hub.transform, WaveAt, strings);
            LayoutSplines splines = harp.gameObject.AddComponent<LayoutSplines>();
            splines.SplineA = new SplineChoice(Smooth(harp.transform, LowSpline, LowKnots));
            splines.SplineB = new SplineChoice(Smooth(harp.transform, HighSpline, HighKnots));
            splines.Follow();
            P2.Map(hub);
            var (voices, state) = P2.Voices(root.transform, plucked);

            Transform finger = P2.Finger(root.transform, "Plectrum", skin);
            Transform mouse = P2.Finger(root.transform, "Mouse Finger", skin);
            GameObject playerObject = new("Layout Player");
            playerObject.transform.SetParent(root.transform, false);
            LayoutPlayer player = playerObject.AddComponent<LayoutPlayer>();
            player.Configure(new[] { harp }, finger, mouse, LayoutPlayer.Gesture.Sweep, voices, new[] { plucked, bar }, view, sweepSpeed: SweepSpeed);

            Overlay(root.transform, "3 Between Two Unity Splines: a harp whose strings reach from one spline of the scene to another. Select Low Spline or High Spline and shape it with Unity's spline tool, while it plays or not",
                P2.Touches, state, player, new[] { "pitch", "approachSpeed", "momentum", "partSpeed", "actorHardness" });
            Finish(scene, SplinesScene);
        }

        private static SplineContainer Smooth(Transform under, string name, float3[] knots)
        {
            GameObject made = new(name);
            made.transform.SetParent(under, false);
            SplineContainer container = made.AddComponent<SplineContainer>();
            container.Spline = new Spline(knots, TangentMode.AutoSmooth);
            return container;
        }

        // ------------------------------------------------------------------ shared

        private static LayoutShaper Shaper(Transform root)
        {
            GameObject made = new("Layout Shaper");
            made.transform.SetParent(root, false);
            return made.AddComponent<LayoutShaper>();
        }

        private static void Overlay(Transform root, string title, string contacts, NoteSynthState state, MonoBehaviour status, string[] fields)
        {
            GameObject made = new("Overlay");
            made.transform.SetParent(root, false);
            made.AddComponent<GestureOverlay>().Configure(title, contacts, P2.Gestures, state, status, fields);
        }

        private static void Finish(UnityEngine.SceneManagement.Scene scene, string name)
        {
            Selection.activeObject = null;
            // What was recorded for undo is closed now, or it marks the scene changed just after it is saved.
            Undo.FlushUndoRecordObjects();
            EditorSceneManager.SaveScene(scene, ScenePath(name));
            AssetDatabase.SaveAssets();
        }
    }
}
