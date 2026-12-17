using System.Collections.Generic;
using Sonosthesia.Editor;
using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.ReactiveGeometry.TestScenes;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the shapes demo (model importer phase 2, M13): shape keys sculpted in Blender
    /// blended by control signals. The blob's four keys follow four signals of an audio
    /// analysis, one each, and add up. A bulge travels down a curling tentacle: its key is
    /// masked by a band over the distance from the root, which a glow shares. The coral's
    /// branch tips open behind a front over the arrival time, and close again.
    /// </summary>
    public static class ModelImporterShapeDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/09_ImportedShapes.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedShapes.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedShapes.playable";
        public const string AnalysisPath = ModelImporterDemoBuilder.Folder + "/ImportedShapes-Xas.asset";
        public const string BlobModelPath = "Assets/Models/Blob.rglb";
        public const string TentacleModelPath = "Assets/Models/AnimatedTentacle.rglb";
        public const string CoralModelPath = "Assets/Models/Coral.rglb";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        public const string BlobName = "Four Shapes (Blob)";
        public const string TentacleName = "Swallow (Animated Tentacle)";
        public const string CoralName = "Bloom (Coral)";

        // Timeline channels and graph outputs.
        public const string SwallowChannel = "swallow";
        public const string BloomChannel = "bloom";
        public const string SwellOutput = "blob.swell";
        public const string SpikesOutput = "blob.spikes";
        public const string LobesOutput = "blob.lobes";
        public const string PinchOutput = "blob.pinch";
        public const string SwallowOutput = "tentacle.swallow";
        public const string BloomOutput = "coral.bloom";

        public const string GlowChannel = "Glow";
        public const float SwallowWidth = 0.1f;
        public const float BloomWidth = 0.15f;

        /// <summary>The blob's keys and the outputs that weigh them.</summary>
        public static readonly (string Shape, string Output)[] BlobShapes =
        {
            ("Swell", SwellOutput),
            ("Spikes", SpikesOutput),
            ("Lobes", LobesOutput),
            ("Pinch", PinchOutput),
        };

        [MenuItem("Sonosthesia/Model Importer/Create Imported Shapes Demo")]
        public static void Create()
        {
            EnsureFolder(ModelImporterDemoBuilder.Folder);
            XasAnalysisAsset analysis = ControlSignalsPhase4DemoBuilder.CreateFixture(AnalysisPath, "Shapes Fixture");
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline(analysis);
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            // Four signals of the analysis, one per key. The swell goes below 0 and past 1 at the
            // ends of its range: the deformer's clamp (-1 to 2) holds it, and the bounds follow.
            Scaled(graph, Add<XasLowsNode>(graph), -47f, -23f, -0.6f, 1.6f, SwellOutput);
            Scaled(graph, Add<XasHighsNode>(graph), -55f, -35f, 0f, 1f, SpikesOutput);
            Scaled(graph, Add<XasRmsNode>(graph), -45f, -20f, 0f, 1f, LobesOutput);
            // Each peak pinches the waist and lets it go.
            var peak = Add<XasMainPeakNode>(graph);
            var envelope = Add<EnvelopeNode>(graph,
                "Mode", ControlEnvelopeMode.Adsr,
                "Overlap", ControlEnvelopeOverlap.Max,
                "Attack", 0.05f,
                "Decay", 0.2f,
                "Sustain Level", 0.5f,
                "Sustain", 0.1f,
                "Release", 0.6f);
            Connect(graph, peak, envelope, "Trigger");
            Scaled(graph, envelope, 0f, 1f, 0f, 0.9f, PinchOutput);

            Connect(graph, Input(graph, SwallowChannel), Output(graph, SwallowOutput), ControlOutputNode.ValuePort);
            Connect(graph, Input(graph, BloomChannel), Output(graph, BloomOutput), ControlOutputNode.ValuePort);
            return Compile(graph, GraphPath);
        }

        private static void Scaled(
            ControlSignalGraph graph, Unity.GraphToolkit.Editor.INode input, float inMinimum, float inMaximum,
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

        private static TimelineAsset CreateTimeline(XasAnalysisAsset analysis)
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            AddXasClip(timeline, analysis, "Audio Analysis");
            float loop = (float)analysis.DurationSeconds;
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Shapes");
            TimelineClip clip = AddCurveClip(track, "Curves", 0, loop);
            // The bulge enters at the tip and is swallowed down to the root in six seconds,
            // then waits off the root for the loop.
            Channel(clip, SwallowChannel, ControlValueTypeOption.Float,
                Curve(0, 1f + SwallowWidth, 6, -SwallowWidth, loop, -SwallowWidth));
            // The tips open behind a front from the base, hold, and close before the loop.
            Channel(clip, BloomChannel, ControlValueTypeOption.Float,
                Curve(0, -BloomWidth, 4, 1f + BloomWidth, 5.5f, 1f + BloomWidth, 7.5f, -BloomWidth, loop, -BloomWidth));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.6f, -6.2f), new Vector3(0f, 1.1f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.04f, 0.045f, 0.06f);

            ReactiveModelAsset blobModel = Load(BlobModelPath, "Lobes");
            ReactiveModelAsset tentacleModel = Load(TentacleModelPath, "Bulge");
            ReactiveModelAsset coralModel = Load(CoralModelPath, "Open");
            if (blobModel == null || tentacleModel == null || coralModel == null)
                return;

            List<ControlRoute> routes = new();

            // 1. Four keys on the blob, on its surface stage, each weighed by one signal.
            GameObject blobObject = new(BlobName);
            blobObject.transform.position = new Vector3(-3.3f, 0f, 0f);
            blobObject.transform.localScale = Vector3.one * 0.85f;
            ProceduralMeshRenderer blob = blobObject.AddComponent<ProceduralMeshRenderer>();
            blob.SetGeneratorSettings(new ImportedModelGeneratorSettings(blobModel, usePaths: false) { useSurface = true });
            blob.SetColor(new Color(0.85f, 0.45f, 0.3f));
            foreach ((string shape, string output) in BlobShapes)
            {
                // One child per key, named after it.
                GameObject keyObject = new(shape);
                keyObject.transform.SetParent(blobObject.transform, false);
                ShapeKeyDeformer key = keyObject.AddComponent<ShapeKeyDeformer>();
                key.Shape = shape;
                key.Weight = 0f;
                routes.Add(new ControlRoute(output, GeometryControlSlots.For(key), "procgeo.shapeKey.weight"));
            }

            // 2. A bulge swallowed down a curling tentacle: the key under a band over the
            // distance from the root, and a glow that shares the band.
            GameObject tentacleObject = new(TentacleName);
            ProceduralMeshRenderer tentacle = tentacleObject.AddComponent<ProceduralMeshRenderer>();
            ImportedModelGeneratorSettings tentacleSettings = new(tentacleModel);
            tentacleSettings.staticChannels.Add(new ImportedStaticChannel("DistanceFromRoot", ChannelSlot.TexCoord1, 0));
            tentacleSettings.staticChannels.Add(new ImportedStaticChannel("TipWeight", ChannelSlot.TexCoord1, 1));
            tentacle.SetGeneratorSettings(tentacleSettings);
            tentacle.SetDynamicChannels(new[] { new ChannelDeclaration(GlowChannel, ChannelSlot.Color, 0, 3) });
            tentacle.Material = AssetDatabase.LoadAssetAtPath<Material>(ModelImporterGlowDemoBuilder.MaterialPath);
            PathClipPlayer curl = tentacleObject.AddComponent<PathClipPlayer>();
            curl.Clip = "Curl";
            curl.Playing = true;
            curl.Speed = 0.5f;
            curl.Weight = 0.8f;
            curl.Loop = true;
            AttributeWeightSource band = tentacleObject.AddComponent<AttributeWeightSource>();
            AttributeWeightSettings bandSettings = AttributeWeightSettings.Default("DistanceFromRoot", AttributeWeightShape.Band);
            bandSettings.position = 1f + SwallowWidth;
            bandSettings.width = SwallowWidth;
            band.Settings = bandSettings;
            ShapeKeyDeformer bulge = tentacleObject.AddComponent<ShapeKeyDeformer>();
            bulge.Shape = "Bulge";
            bulge.Weight = 1f;
            bulge.WeightSource = band;
            AttributeBandChannelEffect glow = tentacleObject.AddComponent<AttributeBandChannelEffect>();
            glow.Channel = GlowChannel;
            glow.Blend = ChannelBlend.Replace;
            glow.Value = new Vector4(1f, 0.45f, 0.15f, 1f);
            glow.WeightSource = band;
            glow.Amplitude = 1f;
            routes.Add(new ControlRoute(SwallowOutput, GeometryControlSlots.For(band), "procgeo.attributeWeight.position"));

            // 3. The coral's tips open behind a front over the arrival time from its base.
            GameObject coralObject = new(CoralName);
            coralObject.transform.position = new Vector3(3.3f, 0f, 0.4f);
            coralObject.transform.localScale = Vector3.one * 0.9f;
            ProceduralMeshRenderer coral = coralObject.AddComponent<ProceduralMeshRenderer>();
            coral.SetGeneratorSettings(new ImportedModelGeneratorSettings(coralModel));
            coral.SetColor(new Color(0.35f, 0.75f, 0.7f));
            ShapeKeyDeformer open = coralObject.AddComponent<ShapeKeyDeformer>();
            open.Shape = "Open";
            open.Weight = 1f;
            AttributeWeightSettings front = AttributeWeightSettings.Default("ArrivalTime", AttributeWeightShape.Front);
            front.position = -BloomWidth;
            front.width = BloomWidth;
            open.Mask = front;
            routes.Add(new ControlRoute(BloomOutput, GeometryControlSlots.For(open), "procgeo.shapeKey.position"));

            UIDocument document = blobObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            blobObject.AddComponent<ImportedModelDemoController>();

            ControlSignalTarget target = Target("Shape Control Target", graph, routes.ToArray());
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }

        private static ReactiveModelAsset Load(string path, string shape)
        {
            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            if (model != null && model.IsValid && model.Content.shapes.IndexOf(shape) >= 0)
                return model;
            Debug.LogError($"{path} is missing, failed to import or has no shape key {shape}. Build it with Blender/build.py.");
            return null;
        }
    }
}
