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
    /// Builds the path-skinned model demo: an imported coral and tentacle, bound to
    /// the paths made from their bone chains, moved by the stock path deformers.
    /// The deformers' control slots are driven by a control graph fed from curves
    /// on a Timeline, as they would be for a procedural tube or tree.
    /// </summary>
    public static class ModelImporterPathDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/02_ImportedCoral.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedCoral.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedCoral.playable";
        public const string CoralModelPath = "Assets/Models/Coral.rglb";
        public const string TentacleModelPath = "Assets/Models/Tentacle.rglb";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        public const string SwayChannel = "sway";
        public const string WaveChannel = "wave";
        public const string TwistChannel = "twist";
        public const string CoralBendOutput = "coral.bend";
        public const string CoralWaveOutput = "coral.wave";
        public const string TentacleBendOutput = "tentacle.bend";
        public const string TentacleTwistOutput = "tentacle.twist";

        private const float Loop = 8f;

        [MenuItem("Sonosthesia/Model Importer/Create Imported Coral Demo")]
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

            // One sway curve leans the coral one way and the tentacle the other.
            var sway = Input(graph, SwayChannel);
            Scaled(graph, sway, -1f, 1f, -9f, 9f, CoralBendOutput);
            Scaled(graph, sway, -1f, 1f, 16f, -16f, TentacleBendOutput);
            Scaled(graph, Input(graph, WaveChannel), 0f, 1f, 0f, 0.04f, CoralWaveOutput);
            Scaled(graph, Input(graph, TwistChannel), 0f, 1f, -100f, 100f, TentacleTwistOutput);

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
            TimelineClip clip = AddCurveClip(track, "Sway", 0, Loop);
            // Each curve ends where it starts, so the loop has no seam.
            Channel(clip, SwayChannel, ControlValueTypeOption.Float, Curve(0, 0, 2, 1, 6, -1, Loop, 0));
            Channel(clip, WaveChannel, ControlValueTypeOption.Float, Curve(0, 0.15f, 4, 1, Loop, 0.15f));
            Channel(clip, TwistChannel, ControlValueTypeOption.Float, Curve(0, 0.5f, 3, 1, 6, 0, Loop, 0.5f));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.5f, -6.2f), new Vector3(0f, 1.25f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.05f, 0.06f, 0.08f);

            ReactiveModelAsset coralModel = Load(CoralModelPath);
            ReactiveModelAsset tentacleModel = Load(TentacleModelPath);
            if (coralModel == null || tentacleModel == null)
                return;

            // Coral: leans about a horizontal axis through its base, with a wave
            // travelling out along every branch.
            ProceduralMeshRenderer coral = Host("Imported Coral", coralModel, new Vector3(-1.4f, 0f, 0f));
            PathBendDeformer coralBend = coral.gameObject.AddComponent<PathBendDeformer>();
            Set(coralBend, ("localAxis", Vector3.forward), ("falloffStart", 0f), ("falloffEnd", 0f), ("angle", 0f));
            PathWaveDeformer coralWave = coral.gameObject.AddComponent<PathWaveDeformer>();
            Set(coralWave, ("localDirection", Vector3.right), ("spatialFrequency", 5f), ("speed", 2.5f),
                ("amplitude", 0f));

            // Tentacle: leans the other way and twists about its spine.
            ProceduralMeshRenderer tentacle = Host("Imported Tentacle", tentacleModel, new Vector3(1.5f, 0f, 0f));
            PathBendDeformer tentacleBend = tentacle.gameObject.AddComponent<PathBendDeformer>();
            Set(tentacleBend, ("localAxis", Vector3.forward), ("falloffStart", 0f), ("falloffEnd", 0f), ("angle", 0f));
            PathTwistDeformer tentacleTwist = tentacle.gameObject.AddComponent<PathTwistDeformer>();
            Set(tentacleTwist, ("angle", 0f));

            UIDocument document = coral.gameObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            coral.gameObject.AddComponent<ImportedModelDemoController>();

            ControlSignalTarget target = Target("Path Control Target", graph,
                new ControlRoute(CoralBendOutput, GeometryControlSlots.For(coralBend), "procgeo.pathBend.angle"),
                new ControlRoute(CoralWaveOutput, GeometryControlSlots.For(coralWave), "procgeo.pathWave.amplitude"),
                new ControlRoute(TentacleBendOutput, GeometryControlSlots.For(tentacleBend), "procgeo.pathBend.angle"),
                new ControlRoute(TentacleTwistOutput, GeometryControlSlots.For(tentacleTwist), "procgeo.pathTwist.angle"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }

        internal static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            if (model != null && model.IsValid && model.Content.paths.HasPaths)
                return model;
            Debug.LogError($"{path} is missing, failed to import or has no bone chains. Build it with Blender/build.py.");
            return null;
        }

        internal static ProceduralMeshRenderer Host(string name, ReactiveModelAsset model, Vector3 position)
        {
            GameObject hostObject = new(name);
            hostObject.transform.position = position;
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(model));
            return host;
        }

        /// <summary>Sets serialized fields by name; an enum takes its integer value.</summary>
        internal static void Set(Object component, params (string name, object value)[] fields)
        {
            SerializedObject serialized = new(component);
            foreach ((string name, object value) in fields)
            {
                SerializedProperty property = serialized.FindProperty(name);
                if (property == null)
                {
                    Debug.LogError($"{component.GetType().Name} has no serialized field '{name}'.");
                    continue;
                }
                switch (value)
                {
                    case float number:
                        property.floatValue = number;
                        break;
                    case Vector3 vector:
                        property.vector3Value = vector;
                        break;
                    case Vector2 pair:
                        property.vector2Value = pair;
                        break;
                    case Vector4 quad:
                        property.vector4Value = quad;
                        break;
                    case string text:
                        property.stringValue = text;
                        break;
                    case bool flag:
                        property.boolValue = flag;
                        break;
                    case int index:
                        property.intValue = index;
                        break;
                    default:
                        Debug.LogError($"{component.GetType().Name}.{name}: no setter for a {value.GetType().Name}.");
                        break;
                }
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
