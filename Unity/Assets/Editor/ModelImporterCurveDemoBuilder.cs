using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.ReactiveGeometry.TestScenes;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the curve demo (model importer phase 2, M11): three models whose paths
    /// were drawn as curves in Blender and carried without an armature. A ring on one
    /// closed path, which a wave runs round without end and a twist turns inside out;
    /// a ribbon drawn as a Bezier curve with tilt, bent and twisted; and a bed of two
    /// hundred kelp strands grown by a node group, swaying under one noise deformer
    /// and pulled by one attractor. Every deformer is driven from a control graph fed
    /// by curves on a Timeline.
    /// </summary>
    public static class ModelImporterCurveDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/08_ImportedCurves.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedCurves.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedCurves.playable";
        public const string RingModelPath = "Assets/Models/Ring.rglb";
        public const string RibbonModelPath = "Assets/Models/Ribbon.rglb";
        public const string KelpModelPath = "Assets/Models/Kelp.rglb";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        public const string RunChannel = "run";
        public const string TurnChannel = "turn";
        public const string SwayChannel = "sway";
        public const string PullChannel = "pull";
        public const string RingWaveOutput = "ring.wave";
        public const string RingTwistOutput = "ring.twist";
        public const string RibbonBendOutput = "ribbon.bend";
        public const string RibbonTwistOutput = "ribbon.twist";
        public const string KelpNoiseOutput = "kelp.noise";
        public const string KelpPullOutput = "kelp.pull";

        private const float Loop = 12f;

        [MenuItem("Sonosthesia/Model Importer/Create Imported Curves Demo")]
        public static void Create()
        {
            EnsureFolder(ModelImporterDemoBuilder.Folder);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline();
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);
            var run = Input(graph, RunChannel);
            var turn = Input(graph, TurnChannel);
            Scaled(graph, run, 0f, 1f, 0f, 0.12f, RingWaveOutput);
            Scaled(graph, turn, -1f, 1f, -180f, 180f, RingTwistOutput);
            Scaled(graph, turn, -1f, 1f, 50f, -50f, RibbonBendOutput);
            Scaled(graph, run, 0f, 1f, 0f, 160f, RibbonTwistOutput);
            Scaled(graph, Input(graph, SwayChannel), 0f, 1f, 0f, 0.25f, KelpNoiseOutput);
            Scaled(graph, Input(graph, PullChannel), 0f, 1f, 0f, 0.6f, KelpPullOutput);
            return Compile(graph, GraphPath);
        }

        private static void Scaled(
            ControlSignalGraph graph, ControlInputNode input, float inMinimum, float inMaximum,
            float outMinimum, float outMaximum, string output)
        {
            var remap = Add<RemapNode>(graph);
            SetPort(remap, "In Min", inMinimum);
            SetPort(remap, "In Max", inMaximum);
            SetPort(remap, "Out Min", outMinimum);
            SetPort(remap, "Out Max", outMaximum);
            Connect(graph, input, remap, "In");
            Connect(graph, remap, Output(graph, output), ControlOutputNode.ValuePort);
        }

        private static TimelineAsset CreateTimeline()
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Motion");
            TimelineClip clip = AddCurveClip(track, "Curves", 0, Loop);
            // Each curve ends where it starts, so the loop has no seam.
            Channel(clip, RunChannel, ControlValueTypeOption.Float, Curve(0, 0.3f, 4, 1, 8, 0.1f, Loop, 0.3f));
            Channel(clip, TurnChannel, ControlValueTypeOption.Float, Curve(0, 0, 3, 1, 9, -1, Loop, 0));
            Channel(clip, SwayChannel, ControlValueTypeOption.Float, Curve(0, 0.4f, 6, 1, Loop, 0.4f));
            Channel(clip, PullChannel, ControlValueTypeOption.Float, Curve(0, 0, 5, 0, 7, 1, 10, 0, Loop, 0));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.8f, -6.8f), new Vector3(0f, 1f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.05f, 0.06f, 0.08f);

            ReactiveModelAsset ringModel = ModelImporterPathDemoBuilder.Load(RingModelPath);
            ReactiveModelAsset ribbonModel = ModelImporterPathDemoBuilder.Load(RibbonModelPath);
            ReactiveModelAsset kelpModel = ModelImporterPathDemoBuilder.Load(KelpModelPath);
            if (ringModel == null || ribbonModel == null || kelpModel == null)
                return;

            // Ring: a knot on one closed path, stood up to face the camera. The wave
            // travels round the loop and never reaches an end.
            ProceduralMeshRenderer ring = ModelImporterPathDemoBuilder.Host(
                "Imported Ring", ringModel, new Vector3(-3.2f, 1.2f, 0f));
            ring.transform.rotation = Quaternion.Euler(-80f, 0f, 0f);
            PathWaveDeformer ringWave = ring.gameObject.AddComponent<PathWaveDeformer>();
            ModelImporterPathDemoBuilder.Set(ringWave, ("localDirection", Vector3.up), ("spatialFrequency", 3f),
                ("speed", 1.5f), ("amplitude", 0f));
            PathTwistDeformer ringTwist = ring.gameObject.AddComponent<PathTwistDeformer>();
            ModelImporterPathDemoBuilder.Set(ringTwist, ("angle", 0f));

            // Ribbon: a hand-drawn band with tilt, held at its base.
            ProceduralMeshRenderer ribbon = ModelImporterPathDemoBuilder.Host(
                "Imported Ribbon", ribbonModel, new Vector3(0f, 0f, 0f));
            PathBendDeformer ribbonBend = ribbon.gameObject.AddComponent<PathBendDeformer>();
            ModelImporterPathDemoBuilder.Set(ribbonBend, ("localAxis", Vector3.forward), ("falloffStart", 0f),
                ("falloffEnd", 0f), ("angle", 0f));
            PathTwistDeformer ribbonTwist = ribbon.gameObject.AddComponent<PathTwistDeformer>();
            ModelImporterPathDemoBuilder.Set(ribbonTwist, ("angle", 0f));

            // Kelp: two hundred strands, one noise deformer and one attractor for all of them.
            ProceduralMeshRenderer kelp = ModelImporterPathDemoBuilder.Host(
                "Imported Kelp", kelpModel, new Vector3(3.6f, 0f, 1f));
            kelp.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
            PathNoiseDeformer kelpNoise = kelp.gameObject.AddComponent<PathNoiseDeformer>();
            ModelImporterPathDemoBuilder.Set(kelpNoise, ("amplitude", 0f), ("spatialFrequency", 1.2f),
                ("temporalSpeed", 0.4f));
            PathAttractorDeformer kelpPull = kelp.gameObject.AddComponent<PathAttractorDeformer>();
            ModelImporterPathDemoBuilder.Set(kelpPull, ("localTarget", new Vector3(-1.5f, 2.2f, -0.5f)),
                ("strength", 0f), ("power", 1.5f));

            UIDocument document = ring.gameObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            ring.gameObject.AddComponent<ImportedModelDemoController>();

            ControlSignalTarget target = Target("Curve Control Target", graph,
                new ControlRoute(RingWaveOutput, GeometryControlSlots.For(ringWave), "procgeo.pathWave.amplitude"),
                new ControlRoute(RingTwistOutput, GeometryControlSlots.For(ringTwist), "procgeo.pathTwist.angle"),
                new ControlRoute(RibbonBendOutput, GeometryControlSlots.For(ribbonBend), "procgeo.pathBend.angle"),
                new ControlRoute(RibbonTwistOutput, GeometryControlSlots.For(ribbonTwist), "procgeo.pathTwist.angle"),
                new ControlRoute(KelpNoiseOutput, GeometryControlSlots.For(kelpNoise), "procgeo.pathNoise.amplitude"),
                new ControlRoute(KelpPullOutput, GeometryControlSlots.For(kelpPull), "procgeo.pathAttractor.strength"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }
    }
}
