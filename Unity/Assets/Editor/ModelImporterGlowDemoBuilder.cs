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
using static Sonosthesia.ReactiveGeometry.Editor.ModelImporterPathDemoBuilder;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the channel demo: an imported coral whose own material (a Shader Graph)
    /// reads channels from the mesh. Two attributes of the model colour it at rest,
    /// and channel effects write a glow and a motion value every frame: a band that
    /// runs from root to tip on each audio peak, a tip glow that follows loudness,
    /// and a highlight where the branches move.
    /// </summary>
    public static class ModelImporterGlowDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/03_ImportedGlow.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedGlow.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedGlow.playable";
        public const string AnalysisPath = ModelImporterDemoBuilder.Folder + "/ImportedGlow-Xas.asset";
        public const string ShaderGraphPath = ModelImporterDemoBuilder.Folder + "/ChannelGlow.shadergraph";
        public const string MaterialPath = ModelImporterDemoBuilder.Folder + "/ChannelGlow.mat";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        public const string GlowChannel = "Glow";
        public const string MotionChannel = "Motion";

        public const string SwayChannel = "sway";
        public const string WaveChannel = "wave";
        public const string BendOutput = "coral.bend";
        public const string WaveOutput = "coral.wave";
        public const string PulseOutput = "glow.pulse";
        public const string TipsOutput = "glow.tips";

        [MenuItem("Sonosthesia/Model Importer/Create Imported Glow Demo")]
        public static void Create()
        {
            EnsureFolder(ModelImporterDemoBuilder.Folder);
            XasAnalysisAsset analysis = ControlSignalsPhase4DemoBuilder.CreateFixture(AnalysisPath, "Glow Fixture");
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline(analysis);
            CreateShaderGraph();
            CreateScene(graph, timeline);
        }

        /// <summary>
        /// The material's graph. It reads channels by the vertex attribute that
        /// carries them: the scene below puts DistanceFromRoot and TipWeight in UV1,
        /// the glow colour in the vertex colour and the motion value in its alpha.
        /// </summary>
        [MenuItem("Sonosthesia/Model Importer/Create Channel Glow Shader Graph")]
        public static Shader CreateShaderGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer");

            // Base colour runs from root to tip, and tips are glossier.
            object root = graph.Color("Root Color", "_RootColor", new Color(0.03f, 0.08f, 0.16f), false, -760f, -150f);
            object tip = graph.Color("Tip Color", "_TipColor", new Color(0.10f, 0.34f, 0.42f), false, -760f, -90f);
            object attributes = graph.Node("UVNode", -1240f, 40f);
            graph.Set(attributes, "uvChannel", 1);
            object attributeParts = graph.Node("SplitNode", -1000f, 40f);
            object baseColor = graph.Node("LerpNode", -460f, -150f);
            graph.Connect(attributes, "Out", attributeParts, "In");
            graph.Connect(root, null, baseColor, "A");
            graph.Connect(tip, null, baseColor, "B");
            graph.Connect(attributeParts, "R", baseColor, "T");
            graph.Connect(baseColor, "Out", graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(attributeParts, "G", graph.SurfaceBlock("Smoothness"), null);

            // Emission is the glow colour, plus a tint where the surface moves.
            object channels = graph.Node("VertexColorNode", -1240f, 380f);
            object channelParts = graph.Node("SplitNode", -1000f, 520f);
            object motionColor = graph.Color("Motion Color", "_MotionColor", new Color(0.22f, 0.10f, 0.38f), false, -1000f, 760f);
            object motion = graph.Node("MultiplyNode", -740f, 620f);
            object glow = graph.Node("AddNode", -500f, 380f);
            object intensity = graph.Float("Glow Intensity", "_GlowIntensity", 2.5f, -500f, 560f);
            object emission = graph.Node("MultiplyNode", -260f, 380f);
            graph.Connect(channels, "Out", channelParts, "In");
            graph.Connect(channelParts, "A", motion, "A");
            graph.Connect(motionColor, null, motion, "B");
            graph.Connect(channels, "Out", glow, "A");
            graph.Connect(motion, "Out", glow, "B");
            graph.Connect(glow, "Out", emission, "A");
            graph.Connect(intensity, null, emission, "B");
            graph.Connect(emission, "Out", graph.SurfaceBlock("Emission"), null);

            Shader shader = graph.Write(ShaderGraphPath);
            Debug.Log($"Created {ShaderGraphPath}.");
            return shader;
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            // Motion comes from curves, as in the coral demo.
            Scaled(graph, Input(graph, SwayChannel), -1f, 1f, -9f, 9f, BendOutput);
            Scaled(graph, Input(graph, WaveChannel), 0f, 1f, 0f, 0.04f, WaveOutput);

            // Each audio peak starts an envelope that sets how bright the travelling band is.
            var peak = Add<XasMainPeakNode>(graph);
            var envelope = Add<EnvelopeNode>(graph,
                "Mode", ControlEnvelopeMode.Adsr,
                "Overlap", ControlEnvelopeOverlap.Max,
                "Attack", 0.04f,
                "Decay", 0.25f,
                "Sustain Level", 0.45f,
                "Sustain", 0.15f,
                "Release", 0.7f);
            Connect(graph, peak, envelope, "Trigger");
            Scaled(graph, envelope, 0f, 1f, 0.08f, 1.6f, PulseOutput);

            // Loudness, in decibels, lights the tips.
            Scaled(graph, Add<XasRmsNode>(graph), -45f, -20f, 0f, 0.9f, TipsOutput);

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
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Motion");
            TimelineClip clip = AddCurveClip(track, "Sway", 0, loop);
            // Each curve ends where it starts, so the loop has no seam.
            Channel(clip, SwayChannel, ControlValueTypeOption.Float,
                Curve(0, 0, loop * 0.25f, 1, loop * 0.75f, -1, loop, 0));
            Channel(clip, WaveChannel, ControlValueTypeOption.Float,
                Curve(0, 0.15f, loop * 0.5f, 1, loop, 0.15f));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.5f, -4.4f), new Vector3(0f, 1.25f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
            GameObject.Find("Directional Light").GetComponent<Light>().intensity = 1f;

            ReactiveModelAsset model = Load(CoralModelPath);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderGraphPath);
            if (model == null || shader == null)
            {
                if (shader == null)
                    Debug.LogError($"{ShaderGraphPath} is missing.");
                return;
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.shader = shader;
            // Back to the graph's defaults, whatever was tried on the material since.
            for (int index = 0; index < shader.GetPropertyCount(); index++)
            {
                int id = shader.GetPropertyNameId(index);
                switch (shader.GetPropertyType(index))
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                        material.SetColor(id, shader.GetPropertyDefaultVectorValue(index));
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Float:
                    case UnityEngine.Rendering.ShaderPropertyType.Range:
                        material.SetFloat(id, shader.GetPropertyDefaultFloatValue(index));
                        break;
                }
            }
            EditorUtility.SetDirty(material);

            // Static channels come from the model and are uploaded once.
            ImportedModelGeneratorSettings settings = new(model);
            settings.staticChannels.Add(new ImportedStaticChannel("DistanceFromRoot", ChannelSlot.TexCoord1, 0));
            settings.staticChannels.Add(new ImportedStaticChannel("TipWeight", ChannelSlot.TexCoord1, 1));

            GameObject coralObject = new("Imported Coral");
            ProceduralMeshRenderer coral = coralObject.AddComponent<ProceduralMeshRenderer>();
            coral.SetGeneratorSettings(settings);
            // Dynamic channels are declared on the host and written by the effects below.
            coral.SetDynamicChannels(new[]
            {
                new ChannelDeclaration(GlowChannel, ChannelSlot.Color, 0, 3),
                new ChannelDeclaration(MotionChannel, ChannelSlot.Color, 3, 1),
            });
            coral.Material = material;

            PathBendDeformer bend = coralObject.AddComponent<PathBendDeformer>();
            Set(bend, ("localAxis", Vector3.forward), ("falloffStart", 0f), ("falloffEnd", 0f), ("angle", 0f));
            PathWaveDeformer wave = coralObject.AddComponent<PathWaveDeformer>();
            Set(wave, ("localDirection", Vector3.right), ("spatialFrequency", 5f), ("speed", 2.5f), ("amplitude", 0f));

            // A band of light that runs from root to tip; peaks set its brightness.
            AttributeBandChannelEffect pulse = coralObject.AddComponent<AttributeBandChannelEffect>();
            Set(pulse, ("channel", GlowChannel), ("blend", (int)ChannelBlend.Maximum),
                ("value", new Vector4(0.15f, 0.85f, 1f, 1f)), ("attribute", "DistanceFromRoot"),
                ("position", 0f), ("speed", 0.4f), ("width", 0.2f), ("amplitude", 0.08f), ("loop", true));

            // A warm glow that stays on the tips; loudness sets its brightness.
            AttributeBandChannelEffect tips = coralObject.AddComponent<AttributeBandChannelEffect>();
            Set(tips, ("channel", GlowChannel), ("blend", (int)ChannelBlend.Add),
                ("value", new Vector4(1f, 0.42f, 0.12f, 1f)), ("attribute", "TipWeight"),
                ("position", 1f), ("speed", 0f), ("width", 0.7f), ("amplitude", 0f), ("loop", false));

            // How far each branch has moved from rest, for the material's motion tint.
            PathSampleChannelEffect motion = coralObject.AddComponent<PathSampleChannelEffect>();
            Set(motion, ("channel", MotionChannel), ("blend", (int)ChannelBlend.Replace),
                ("value", Vector4.one), ("source", (int)PathSampleSource.Displacement),
                ("gain", 1f), ("maximum", 1f));

            UIDocument document = coralObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            coralObject.AddComponent<ImportedModelDemoController>();

            ControlSignalTarget target = Target("Glow Control Target", graph,
                new ControlRoute(BendOutput, GeometryControlSlots.For(bend), "procgeo.pathBend.angle"),
                new ControlRoute(WaveOutput, GeometryControlSlots.For(wave), "procgeo.pathWave.amplitude"),
                new ControlRoute(PulseOutput, GeometryControlSlots.For(pulse), "procgeo.channelBand.amplitude"),
                new ControlRoute(TipsOutput, GeometryControlSlots.For(tips), "procgeo.channelBand.amplitude"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }
    }
}
