using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using static Sonosthesia.ReactiveGeometry.Editor.ModelImporterPathDemoBuilder;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the region demo: an imported shell that Blender cut into plates, each a
    /// region the host moves as a rigid piece. Two region deformers act on it, both
    /// driven by Timeline curves over the order the plates carry (0 at an impact point,
    /// 1 opposite it):
    /// <list type="bullet">
    /// <item>a band that crosses the shell and lifts the plates it passes;</item>
    /// <item>a front that breaks the shell apart from the impact point, then puts it back.</item>
    /// </list>
    /// A channel effect lights each plate by how strongly it is driven, and the model's
    /// own per-region and per-point attributes colour it at rest.
    /// </summary>
    public static class ModelImporterRegionDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/05_ImportedShell.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedShell.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedShell.playable";
        public const string ShaderGraphPath = ModelImporterDemoBuilder.Folder + "/ShellPlates.shadergraph";
        public const string MaterialPath = ModelImporterDemoBuilder.Folder + "/ShellPlates.mat";
        public const string CoreMaterialPath = ModelImporterDemoBuilder.Folder + "/ShellCore.mat";
        public const string ModelPath = "Assets/Models/Shell.rglb";

        public const string GlowChannel = "Glow";

        public const string WaveChannel = "wave";
        public const string ShatterChannel = "shatter";
        public const string GlowLevelChannel = "glow";
        public const string WaveOutput = "wave.position";
        public const string ShatterOutput = "shatter.position";
        public const string GlowOutput = "glow.gain";

        public const string ShellName = "Imported Shell";
        public const string WaveName = "Wave";
        public const string ShatterName = "Shatter";

        private const float Loop = 14f;
        private const float WaveWidth = 0.22f;
        private const float ShatterWidth = 0.25f;

        [MenuItem("Sonosthesia/Model Importer/Create Imported Shell Demo")]
        public static void Create()
        {
            EnsureFolder(ModelImporterDemoBuilder.Folder);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline();
            CreateShaderGraph();
            CreateScene(graph, timeline);
        }

        /// <summary>
        /// The plates' material. It reads the model's RegionOrder and Outside from UV1
        /// (static channels) and the glow colour from the vertex colour (a dynamic one).
        /// </summary>
        [MenuItem("Sonosthesia/Model Importer/Create Shell Plates Shader Graph")]
        public static Shader CreateShaderGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer");

            // Outside: a colour that runs across the shell by plate. Inside: one dark colour.
            object near = graph.Color("Near Color", "_NearColor", new Color(0.55f, 0.62f, 0.70f), false, -1000f, -260f);
            object far = graph.Color("Far Color", "_FarColor", new Color(0.12f, 0.20f, 0.34f), false, -1000f, -200f);
            object inside = graph.Color("Inside Color", "_InsideColor", new Color(0.05f, 0.03f, 0.03f), false, -700f, -320f);
            object attributes = graph.Node("UVNode", -1480f, 40f);
            graph.Set(attributes, "uvChannel", 1);
            object attributeParts = graph.Node("SplitNode", -1240f, 40f);
            object outsideColor = graph.Node("LerpNode", -700f, -220f);
            object baseColor = graph.Node("LerpNode", -420f, -220f);
            graph.Connect(attributes, "Out", attributeParts, "In");
            graph.Connect(near, null, outsideColor, "A");
            graph.Connect(far, null, outsideColor, "B");
            graph.Connect(attributeParts, "R", outsideColor, "T");
            graph.Connect(inside, null, baseColor, "A");
            graph.Connect(outsideColor, "Out", baseColor, "B");
            graph.Connect(attributeParts, "G", baseColor, "T");
            graph.Connect(baseColor, "Out", graph.SurfaceBlock("BaseColor"), null);

            // Emission is the glow channel, as the effects wrote it this frame.
            object channels = graph.Node("VertexColorNode", -1000f, 380f);
            object intensity = graph.Float("Glow Intensity", "_GlowIntensity", 1f, -1000f, 560f);
            object emission = graph.Node("MultiplyNode", -700f, 380f);
            graph.Connect(channels, "Out", emission, "A");
            graph.Connect(intensity, null, emission, "B");
            graph.Connect(emission, "Out", graph.SurfaceBlock("Emission"), null);

            Shader shader = graph.Write(ShaderGraphPath);
            Debug.Log($"Created {ShaderGraphPath}.");
            return shader;
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);
            // A band or front that is its width outside the 0 to 1 range touches no plate,
            // so the curves can rest there.
            Scaled(graph, WaveChannel, -WaveWidth, 1f + WaveWidth, WaveOutput);
            Scaled(graph, ShatterChannel, 0f, 1f + ShatterWidth, ShatterOutput);
            Scaled(graph, GlowLevelChannel, 0f, 1f, GlowOutput);
            return Compile(graph, GraphPath);
        }

        /// <summary>A curve from 0 to 1, stretched to the range a slot takes.</summary>
        private static void Scaled(ControlSignalGraph graph, string channel, float minimum, float maximum, string output)
        {
            var remap = Add<RemapNode>(graph);
            SetPort(remap, "In Min", 0f);
            SetPort(remap, "In Max", 1f);
            SetPort(remap, "Out Min", minimum);
            SetPort(remap, "Out Max", maximum);
            Connect(graph, Input(graph, channel), remap, "In");
            Connect(graph, remap, Output(graph, output), ControlOutputNode.ValuePort);
        }

        private static TimelineAsset CreateTimeline()
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Plates");
            TimelineClip clip = AddCurveClip(track, "Plate controls", 0, Loop);
            // The band crosses the shell twice, and waits outside it in between.
            Channel(clip, WaveChannel, ControlValueTypeOption.Float,
                Curve(0, 0, 3, 1, 3.5f, 1, 6, 0, Loop, 0));
            // Then the shell breaks from the impact point, hangs, and closes again.
            Channel(clip, ShatterChannel, ControlValueTypeOption.Float,
                Curve(0, 0, 6.5f, 0, 9, 1, 10.5f, 1, 13.5f, 0, Loop, 0));
            // Bright for the band, dimmer while every plate is driven at once.
            Channel(clip, GlowLevelChannel, ControlValueTypeOption.Float,
                Curve(0, 1, 6, 1, 7.5f, 0.35f, 12, 0.35f, 13.5f, 1, Loop, 1));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 2.1f, -4.8f), new Vector3(0f, 1.5f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
            GameObject.Find("Directional Light").GetComponent<Light>().intensity = 1.2f;

            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(ModelPath);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderGraphPath);
            if (model == null || !model.IsValid || !model.Content.regionSet.HasRegions || shader == null)
            {
                Debug.LogError(shader == null
                    ? $"{ShaderGraphPath} is missing."
                    : $"{ModelPath} is missing, failed to import or has no regions. Build it with Blender/build.py.");
                return;
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.shader = shader;
            EditorUtility.SetDirty(material);

            // The model moves as its regions, and hands two of its attributes to the
            // material: the order of each plate, and which side of a plate a point is on.
            ImportedModelGeneratorSettings settings = new(model) { useRegions = true };
            // No plate goes further than this, so the bounds need not allow for more.
            settings.regionDeformation = new RegionDeformationSettings
            {
                maximumOffset = 1.2f, maximumScale = 1f, maximumDeltaTime = 1f / 30f
            };
            settings.staticChannels.Add(new ImportedStaticChannel("RegionOrder", ChannelSlot.TexCoord1, 0));
            settings.staticChannels.Add(new ImportedStaticChannel("Outside", ChannelSlot.TexCoord1, 1));

            GameObject shellObject = new(ShellName);
            shellObject.transform.position = new Vector3(0f, 1.5f, 0f);
            ProceduralMeshRenderer shell = shellObject.AddComponent<ProceduralMeshRenderer>();
            shell.SetGeneratorSettings(settings);
            shell.SetDynamicChannels(new[] { new VertexChannelDeclaration(GlowChannel, ChannelSlot.Color, 0, 3) });
            shell.Material = material;

            // A band over the plates' order: the plates it passes lift, turn and settle.
            RegionMotionDeformer wave = Motion(shellObject, WaveName);
            Set(wave, ("shape", (int)RegionWeightShape.Band), ("attribute", "RegionOrder"),
                ("position", -WaveWidth), ("width", WaveWidth), ("loop", false), ("amount", 1f),
                ("lift", 0.32f), ("spin", 35f), ("tumble", 0f), ("scale", 1f), ("variation", 0.35f), ("seed", 3));

            // A front over the same order: every plate it has passed flies off and tumbles.
            RegionMotionDeformer shatter = Motion(shellObject, ShatterName);
            Set(shatter, ("shape", (int)RegionWeightShape.Front), ("attribute", "RegionOrder"),
                ("position", 0f), ("width", ShatterWidth), ("loop", false), ("amount", 1f),
                ("lift", 0.9f), ("spin", 0f), ("tumble", 130f), ("scale", 0.7f), ("variation", 0.55f), ("seed", 8));

            // Plates light up by how strongly they are driven.
            RegionActivityChannelEffect glow = shellObject.AddComponent<RegionActivityChannelEffect>();
            Set(glow, ("channel", GlowChannel), ("blend", (int)ChannelBlend.Replace),
                ("value", new Vector4(1f, 0.42f, 0.12f, 1f)), ("gain", 1f), ("maximum", 1f));
            shell.RefreshDeformers();

            // Something to see through the cracks.
            GameObject core = Primitive(PrimitiveType.Sphere, "Core", shellObject.transform.position, 1.55f);
            Object.DestroyImmediate(core.GetComponent<Collider>());
            Material coreMaterial = AssetDatabase.LoadAssetAtPath<Material>(CoreMaterialPath);
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (coreMaterial == null)
            {
                coreMaterial = new Material(unlit);
                AssetDatabase.CreateAsset(coreMaterial, CoreMaterialPath);
            }
            coreMaterial.shader = unlit;
            coreMaterial.SetColor("_BaseColor", new Color(0.85f, 0.26f, 0.06f));
            EditorUtility.SetDirty(coreMaterial);
            core.GetComponent<MeshRenderer>().sharedMaterial = coreMaterial;

            ControlSignalTarget target = Target("Shell Control Target", graph,
                new ControlRoute(WaveOutput, GeometryControlSlots.For(wave), "procgeo.regionMotion.position"),
                new ControlRoute(ShatterOutput, GeometryControlSlots.For(shatter), "procgeo.regionMotion.position"),
                new ControlRoute(GlowOutput, GeometryControlSlots.For(glow), "procgeo.channelRegion.gain"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }

        private static RegionMotionDeformer Motion(GameObject host, string name)
        {
            GameObject child = new(name);
            child.transform.SetParent(host.transform, false);
            return child.AddComponent<RegionMotionDeformer>();
        }
    }
}
