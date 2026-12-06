using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// Control Signals Phase 2: XAS plus a Control Curve track with two
    /// overlapping multi-channel clips drive Vector2, Vector3 and Color outputs.
    /// Replaces the old Phase8 scene.
    /// </summary>
    public static class ControlSignalsPhase2DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase2";
        private const string ScenePath = Folder + "/HybridTypedControls.unity";
        private const string GraphPath = Folder + "/HybridTypedControls.controlgraph";
        private const string TimelinePath = Folder + "/HybridTypedControls.playable";
        private const string AnalysisPath = Folder + "/Synthetic-Xas.asset";
        private const string MaterialPath = Folder + "/HybridLit.mat";
        private const string StreamingRelativePath = "ControlSignalsPhase1/Synthetic.xas";
        private const double Duration = 187.0 * 512.0 / 48000.0;

        public const string Radius = "manual.radius";
        public const string Angle = "manual.angle";
        public const string Angle3 = "manual.angle3";
        public const string Height = "manual.height";
        public const string Hue = "manual.hue";

        [MenuItem(MenuRoot + "Phase 2/Create Hybrid Typed Controls Demo")]
        public static void Create()
        {
            EnsureFolder(Folder);
            MoveIfPresent("Assets/StreamingAssets/Phase7/Synthetic.xas", "Assets/StreamingAssets/" + StreamingRelativePath);
            XasAnalysisAsset analysis = Analysis(AnalysisPath, StreamingRelativePath, "Synthetic XAS", Duration);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline(analysis);
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            // Vector2: (RMS remap + manual radius, manual angle) -> Polar.
            var rms = Add<XasRmsNode>(graph, 0, 0);
            var rmsRemap = Add<RemapNode>(graph, 240, 0);
            SetPort(rmsRemap, "In Min", -45f);
            SetPort(rmsRemap, "In Max", -15f);
            SetPort(rmsRemap, "Out Min", 0f);
            SetPort(rmsRemap, "Out Max", 0.75f);
            var radius = Input(graph, 240, 140, Radius);
            var addRadius = Add<AddNode>(graph, 480, 40);
            var angle = Input(graph, 480, 180, Angle);
            var polar = Add<PolarNode>(graph, 720, 60);
            var position2 = Output(graph, 960, 60, "hybrid.position2", ControlSignalKind.Continuous, ControlValueTypeOption.Vector2);
            Connect(graph, rms, rmsRemap, "In");
            Connect(graph, rmsRemap, addRadius, "A");
            Connect(graph, radius, addRadius, "B");
            Connect(graph, addRadius, polar, "Radius");
            Connect(graph, angle, polar, "Angle");
            Connect(graph, polar, position2, ControlOutputNode.ValuePort);

            // Vector3: (Lows remap, manual angle3, manual height) -> Cylindrical.
            var lows = Add<XasLowsNode>(graph, 0, 340);
            var lowsRemap = Add<RemapNode>(graph, 240, 340);
            SetPort(lowsRemap, "In Min", -50f);
            SetPort(lowsRemap, "In Max", -15f);
            SetPort(lowsRemap, "Out Min", 0.2f);
            SetPort(lowsRemap, "Out Max", 2f);
            var angle3 = Input(graph, 240, 480, Angle3);
            var height = Input(graph, 240, 560, Height);
            var cylindrical = Add<CylindricalNode>(graph, 600, 420);
            var position3 = Output(graph, 900, 420, "hybrid.position3", ControlSignalKind.Continuous, ControlValueTypeOption.Vector3);
            Connect(graph, lows, lowsRemap, "In");
            Connect(graph, lowsRemap, cylindrical, "Radius");
            Connect(graph, angle3, cylindrical, "Angle");
            Connect(graph, height, cylindrical, "Height");
            Connect(graph, cylindrical, position3, ControlOutputNode.ValuePort);

            // Color: (manual hue, Highs remap as value) -> HSV.
            var hue = Input(graph, 240, 720, Hue);
            var highs = Add<XasHighsNode>(graph, 0, 820);
            var highsRemap = Add<RemapNode>(graph, 240, 820);
            SetPort(highsRemap, "In Min", -60f);
            SetPort(highsRemap, "In Max", -25f);
            SetPort(highsRemap, "Out Min", 0.2f);
            SetPort(highsRemap, "Out Max", 1f);
            var hsv = Add<FromHsvNode>(graph, 600, 760);
            var color = Output(graph, 900, 760, "material.color", ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            Connect(graph, hue, hsv, "Hue");
            Connect(graph, highs, highsRemap, "In");
            Connect(graph, highsRemap, hsv, "Value");
            Connect(graph, hsv, color, ControlOutputNode.ValuePort);

            return Compile(graph, GraphPath);
        }

        private static TimelineAsset CreateTimeline(XasAnalysisAsset analysis)
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            AddXasClip(timeline, analysis);

            // Two overlapping clips: the overlap (40%..60%) blends the channels.
            float half = (float)(Duration * 0.6);
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Manual Curves");

            TimelineClip first = AddCurveClip(track, "Orbit", 0, half);
            Channel(first, Radius, ControlValueTypeOption.Float, Curve(0, 0.5f, half, 1f));
            Channel(first, Angle, ControlValueTypeOption.Float, Curve(0, 0, half, 360));
            Channel(first, Angle3, ControlValueTypeOption.Float, Curve(0, 0, half, 180));
            Channel(first, Height, ControlValueTypeOption.Float, Curve(0, 0, half * 0.5f, 1.5f, half, 0));
            Channel(first, Hue, ControlValueTypeOption.Float, Curve(0, 0, half, 0.5f));

            TimelineClip second = AddCurveClip(track, "Spiral", Duration - half, half);
            Channel(second, Radius, ControlValueTypeOption.Float, Curve(0, 1.5f, half, 0.25f));
            Channel(second, Angle, ControlValueTypeOption.Float, Curve(0, 360, half, -360));
            Channel(second, Angle3, ControlValueTypeOption.Float, Curve(0, 180, half, 720));
            Channel(second, Height, ControlValueTypeOption.Float, Curve(0, -1f, half, 1f));
            Channel(second, Hue, ControlValueTypeOption.Float, Curve(0, 0.6f, half, 1f));

            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            Scene scene = NewScene(new Vector3(0, 1, -7), new Vector3(0, 0.5f, 0));

            GameObject marker2 = Primitive(PrimitiveType.Sphere, "Vector2 Marker", Vector3.zero, 0.2f);
            GameObject marker3 = Primitive(PrimitiveType.Sphere, "Vector3 Marker", new Vector3(1, 0, 0), 0.2f);
            GameObject colorObject = Primitive(PrimitiveType.Sphere, "URP Lit Color Target", new Vector3(0, 2, 0), 1.25f);
            MeshRenderer colorRenderer = colorObject.GetComponent<MeshRenderer>();
            colorRenderer.sharedMaterial = LitMaterial(MaterialPath, Color.white);

            var targetObject = new GameObject("Control Target");
            HybridControlConsumer hybrid = targetObject.AddComponent<HybridControlConsumer>();
            hybrid.Configure(marker2.transform, marker3.transform);
            UrpLitColorControlSlot colorSlot = colorObject.AddComponent<UrpLitColorControlSlot>();
            colorSlot.Configure(colorRenderer);
            ControlSignalTarget target = targetObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(
                new ControlRoute("hybrid.position2", hybrid, "hybrid.position2"),
                new ControlRoute("hybrid.position3", hybrid, "hybrid.position3"),
                new ControlRoute("material.color", colorSlot, "material.color"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }
    }
}
