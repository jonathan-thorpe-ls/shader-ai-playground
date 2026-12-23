using System.Collections.Generic;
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
using static Sonosthesia.ReactiveGeometry.Editor.ShaderGraphWriter;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the fields demo (model importer phase 2, M9b): fields baked by Geometry Nodes
    /// in Blender move and shade four models. A frost spreads over the blob from two places,
    /// swelling the surface, coating it per pixel and leaving glitter on its edge. Ripples run
    /// round a horseshoe along its surface, beside a twin whose ripples follow straight-line
    /// distance and jump the gap between its legs. The thin fins of a body flutter and let
    /// light through. Pulses run out over the coral and leave a fading trace. Each model has
    /// its own generated Shader Graph; a control graph on a Timeline drives the deformers,
    /// the effects and the materials' properties together.
    /// </summary>
    public static class ModelImporterFieldDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/07_ImportedFields.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedFields.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedFields.playable";
        public const string FrostGraphPath = ModelImporterDemoBuilder.Folder + "/FieldFrost.shadergraph";
        public const string RippleGraphPath = ModelImporterDemoBuilder.Folder + "/FieldRipple.shadergraph";
        public const string FinsGraphPath = ModelImporterDemoBuilder.Folder + "/FieldFins.shadergraph";
        public const string NervesGraphPath = ModelImporterDemoBuilder.Folder + "/FieldNerves.shadergraph";
        /// <summary>The clip demo's left tentacle (use case 4, peristalsis) reads this one.</summary>
        public const string PeristalsisGraphPath = ModelImporterDemoBuilder.Folder + "/FieldPeristalsis.shadergraph";
        public const string BandPositionProperty = "_BandPosition";
        public const string BlobModelPath = "Assets/Models/Blob.rglb";
        public const string HorseshoeModelPath = "Assets/Models/Horseshoe.rglb";
        public const string FinnedModelPath = "Assets/Models/Finned.rglb";
        public const string CoralModelPath = "Assets/Models/Coral.rglb";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        // Timeline channels and graph outputs.
        public const string FrostChannel = "frost";
        public const string RippleChannel = "ripple";
        public const string RingChannel = "rings";
        public const string FlutterChannel = "flutter";
        public const string PulseChannel = "pulse";
        public const string DriftChannel = "drift";
        public const string FrostOutput = "frost.position";
        public const string RippleOutput = "ripple.amplitude";
        public const string CrestOutput = "ripple.crest";
        public const string RingOutput = "ripple.rings";
        public const string FlutterOutput = "fins.flutter";
        public const string ShimmerOutput = "fins.shimmer";
        public const string PulseOutput = "nerves.pulse";
        public const string DriftOutput = "nerves.drift";

        // Channels on the hosts.
        public const string GlitterChannel = "Glitter";
        public const string SparkleChannel = "Sparkle";
        public const string CrestChannel = "Crest";
        public const string ShimmerChannel = "Shimmer";
        public const string PulseChannelName = "Pulse";
        public const string TraceChannel = "Trace";

        // Material properties a slot writes, by slot name (material.<name>).
        public const string FrostPositionProperty = "_FrostPosition";
        public const string RingPhaseProperty = "_RingPhase";
        public const string DriftProperty = "_Drift";

        public const float FrostWidth = 0.1f;
        public const float Loop = 12f;

        [MenuItem("Sonosthesia/Model Importer/Create Imported Fields Demo")]
        public static void Create()
        {
            EnsureFolder(ModelImporterDemoBuilder.Folder);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline();
            CreateShaderGraphs();
            CreateScene(graph, timeline);
        }

        [MenuItem("Sonosthesia/Model Importer/Create Field Shader Graphs")]
        public static void CreateShaderGraphs()
        {
            CreateFrostGraph();
            CreateRippleGraph();
            CreateFinsGraph();
            CreateNervesGraph();
            CreatePeristalsisGraph();
        }

        /// <summary>
        /// Frost: the blob's ArrivalTime in UV1.x. Behind the front a pale coat with a crystal
        /// pattern, a bright rim on the front, and the glitter trail (vertex colour G) on top.
        /// </summary>
        public static Shader CreateFrostGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer/Field Frost");
            Port arrival = graph.StaticChannel(1, "R", -2200f, 0f);
            Port position = graph.FloatPort("Frost Position", FrostPositionProperty, 0f, -2200f, 200f);
            Port width = graph.FloatPort("Frost Width", "_FrostWidth", FrostWidth, -2200f, 280f);
            Port coverage = graph.Front(arrival, position, width, out Port rim, -1800f, 0f);

            Port crystals = graph.Pattern(PatternKind.Cells, graph.ObjectPosition(-1800f, 500f),
                graph.FloatPort("Crystal Scale", "_CrystalScale", 14f, -1800f, 640f), -1500f, 500f);
            Port frost = graph.ColorPort("Frost Color", "_FrostColor", new Color(0.82f, 0.9f, 1f), false, -1300f, 420f);
            Port shaded = graph.Lerp(graph.Multiply(frost, graph.Constant(0.72f, -1300f, 620f), -1100f, 560f), frost,
                crystals, -900f, 480f);
            Port skin = graph.ColorPort("Skin Color", "_SkinColor", new Color(0.18f, 0.32f, 0.26f), false, -900f, 300f);
            graph.Connect(graph.Lerp(skin, shaded, coverage, -600f, 300f), graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Lerp(graph.Constant(0.35f, -600f, 500f), graph.Constant(0.85f, -600f, 580f), coverage,
                -400f, 520f), graph.SurfaceBlock("Smoothness"), null);

            Port rimColor = graph.ColorPort("Rim Color", "_RimColor", new Color(0.6f, 0.85f, 1.6f), true, -900f, 760f);
            Port glitter = graph.DynamicChannel("G", -1300f, 900f);
            Port glitterColor = graph.ColorPort("Glitter Color", "_GlitterColor", new Color(2.4f, 2.6f, 3f), true, -900f, 980f);
            Port emission = graph.Add(graph.Multiply(rim, rimColor, -600f, 760f),
                graph.Multiply(glitter, glitterColor, -600f, 920f), -350f, 820f);
            graph.Connect(emission, graph.SurfaceBlock("Emission"), null);
            return Write(graph, FrostGraphPath);
        }

        /// <summary>
        /// Ripple: the phase field in UV1.x. Thin rings of equal field value per pixel between
        /// the crests, and the crest glow (vertex colour R) written by the wave channel effect.
        /// </summary>
        public static Shader CreateRippleGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer/Field Ripple");
            Port field = graph.StaticChannel(1, "R", -2200f, 0f);
            Port rings = graph.Rings(field,
                graph.FloatPort("Ring Cycles", "_RingCycles", 18f, -2200f, 200f),
                graph.FloatPort("Ring Phase", RingPhaseProperty, 0f, -2200f, 280f),
                graph.FloatPort("Ring Sharpness", "_RingSharpness", 14f, -2200f, 360f), -1900f, 0f);
            Port body = graph.ColorPort("Body Color", "_BodyColor", new Color(0.12f, 0.14f, 0.2f), false, -700f, -200f);
            graph.Connect(body, graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Constant(0.6f, -700f, -100f), graph.SurfaceBlock("Smoothness"), null);

            Port ringColor = graph.ColorPort("Ring Color", "_RingColor", new Color(0.25f, 0.45f, 0.9f), true, -700f, 200f);
            Port crest = graph.DynamicChannel("R", -1100f, 500f);
            Port crestColor = graph.ColorPort("Crest Color", "_CrestColor", new Color(2.2f, 1.1f, 0.35f), true, -700f, 600f);
            Port emission = graph.Add(graph.Multiply(rings, ringColor, -450f, 100f),
                graph.Multiply(crest, crestColor, -450f, 500f), -200f, 300f);
            graph.Connect(emission, graph.SurfaceBlock("Emission"), null);
            return Write(graph, RippleGraphPath);
        }

        /// <summary>
        /// Fins: Thickness in UV1.x and Sharpness in UV1.y. Light through the thin fins, a
        /// highlight on their edges, and the shimmer (vertex colour R) over the thin parts.
        /// </summary>
        public static Shader CreateFinsGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer/Field Fins");
            Port thickness = graph.StaticChannel(1, "R", -2200f, 0f);
            Port sharpness = graph.StaticChannel(1, "G", -2200f, 400f);
            Port glow = graph.Translucency(thickness,
                graph.FloatPort("Translucency Reach", "_TranslucencyReach", 0.12f, -1900f, 160f),
                graph.ColorPort("Translucency Color", "_TranslucencyColor", new Color(1f, 0.45f, 0.25f), true, -1900f, 240f),
                graph.FloatPort("Translucency Strength", "_TranslucencyStrength", 0.9f, -1900f, 320f), -1600f, 0f);
            Port edge = graph.EdgeGlow(sharpness,
                graph.FloatPort("Edge Threshold", "_EdgeThreshold", 0.35f, -1900f, 560f),
                graph.FloatPort("Edge Softness", "_EdgeSoftness", 0.2f, -1900f, 640f),
                graph.ColorPort("Edge Color", "_EdgeColor", new Color(0.9f, 0.8f, 0.5f), true, -1900f, 720f), -1600f, 400f);
            Port shimmer = graph.DynamicChannel("R", -1400f, 900f);
            Port shimmerColor = graph.ColorPort("Shimmer Color", "_ShimmerColor", new Color(0.5f, 1.4f, 1.2f), true, -1000f, 1000f);
            Port emission = graph.Add(graph.Add(glow, edge, -900f, 200f),
                graph.Multiply(shimmer, shimmerColor, -800f, 900f), -500f, 400f);
            graph.Connect(emission, graph.SurfaceBlock("Emission"), null);
            Port body = graph.ColorPort("Body Color", "_BodyColor", new Color(0.32f, 0.16f, 0.12f), false, -700f, -200f);
            graph.Connect(body, graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Constant(0.55f, -700f, -100f), graph.SurfaceBlock("Smoothness"), null);
            return Write(graph, FinsGraphPath);
        }

        /// <summary>
        /// Nerves: ArrivalTime in UV1.x and SurfaceDistance in UV1.y. The base colour runs from
        /// early to late arrival, under a cloud that drifts out along the surface; the pulses
        /// (vertex colour R) and their trace (G) glow.
        /// </summary>
        public static Shader CreateNervesGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer/Field Nerves");
            Port arrival = graph.StaticChannel(1, "R", -2200f, 0f);
            Port distance = graph.StaticChannel(1, "G", -2200f, 300f);
            Port height = graph.Op("SplitNode", -1900f, 600f, "G", ("In", graph.ObjectPosition(-2100f, 600f)));
            Port scrolled = graph.Scroll(distance,
                graph.FloatPort("Drift", DriftProperty, 0f, -1900f, 420f), height, -1700f, 300f);
            Port cloud = graph.Pattern(PatternKind.Cloud, scrolled,
                graph.FloatPort("Cloud Scale", "_CloudScale", 9f, -1500f, 460f), -1300f, 300f);
            Port shade = graph.Add(graph.Constant(0.7f, -1100f, 420f),
                graph.Multiply(cloud, graph.Constant(0.45f, -1100f, 500f), -900f, 360f), -700f, 360f);
            Port tone = graph.Lerp(
                graph.ColorPort("Early Color", "_EarlyColor", new Color(0.32f, 0.1f, 0.16f), false, -1300f, -200f),
                graph.ColorPort("Late Color", "_LateColor", new Color(0.08f, 0.16f, 0.3f), false, -1300f, -120f),
                arrival, -1000f, -100f);
            graph.Connect(graph.Multiply(tone, shade, -500f, 0f), graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Constant(0.4f, -500f, 120f), graph.SurfaceBlock("Smoothness"), null);

            Port pulse = graph.DynamicChannel("R", -1100f, 800f);
            Port trace = graph.DynamicChannel("G", -1100f, 1000f);
            Port emission = graph.Add(
                graph.Multiply(pulse, graph.ColorPort("Pulse Color", "_PulseColor", new Color(1.6f, 2.4f, 3f), true,
                    -800f, 900f), -600f, 820f),
                graph.Multiply(trace, graph.ColorPort("Trace Color", "_TraceColor", new Color(0.9f, 0.3f, 0.7f), true,
                    -800f, 1080f), -600f, 1000f), -350f, 900f);
            graph.Connect(emission, graph.SurfaceBlock("Emission"), null);
            return Write(graph, NervesGraphPath);
        }

        /// <summary>
        /// Peristalsis, for the clip demo's tentacle: DistanceFromRoot in UV1.x. A cloud scrolls
        /// along the surface ahead of the band (the per-pixel front at the band's position, which
        /// the same signal as the weight source places), and the band's colour (vertex colour R)
        /// glows where the bulge is.
        /// </summary>
        public static Shader CreatePeristalsisGraph()
        {
            ShaderGraphWriter graph = new("Sonosthesia/Model Importer/Field Peristalsis");
            Port along = graph.StaticChannel(1, "R", -2200f, 0f);
            Port behind = graph.Front(along,
                graph.FloatPort("Band Position", BandPositionProperty, 0f, -2200f, 200f),
                graph.FloatPort("Band Width", "_BandWidth", 0.12f, -2200f, 280f), out _, -1900f, 0f);
            Port ahead = graph.OneMinus(behind, -1000f, 0f);
            Port across = graph.Op("SplitNode", -1900f, 600f, "R", ("In", graph.ObjectPosition(-2100f, 600f)));
            Port cloud = graph.Pattern(PatternKind.Cloud,
                graph.Scroll(along, graph.FloatPort("Drift", DriftProperty, 0f, -1900f, 460f), across, -1700f, 400f),
                graph.FloatPort("Cloud Scale", "_CloudScale", 7f, -1500f, 520f), -1300f, 400f);
            Port body = graph.ColorPort("Body Color", "_BodyColor", new Color(0.36f, 0.2f, 0.28f), false, -1000f, -200f);
            Port patterned = graph.Multiply(body, graph.Add(graph.Constant(0.55f, -1100f, 560f),
                graph.Multiply(cloud, graph.Constant(0.9f, -1100f, 640f), -900f, 500f), -700f, 500f), -500f, 400f);
            graph.Connect(graph.Lerp(body, patterned, ahead, -300f, 0f), graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Constant(0.5f, -300f, 160f), graph.SurfaceBlock("Smoothness"), null);
            Port band = graph.DynamicChannel("R", -1100f, 900f);
            Port bandColor = graph.ColorPort("Band Color", "_BandColor", new Color(1.8f, 0.6f, 0.25f), true, -800f, 1000f);
            graph.Connect(graph.Multiply(band, bandColor, -500f, 900f), graph.SurfaceBlock("Emission"), null);
            return Write(graph, PeristalsisGraphPath);
        }

        private static Shader Write(ShaderGraphWriter graph, string path)
        {
            Shader shader = graph.Write(path);
            Debug.Log($"Created {path}.");
            return shader;
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);
            var frost = Input(graph, FrostChannel);
            var ripple = Input(graph, RippleChannel);
            var flutter = Input(graph, FlutterChannel);
            // One signal places the front for the swelling, the glitter and the coat: the
            // per-pixel coat cannot share a weight source, so it shares the signal.
            Connect(graph, frost, Output(graph, FrostOutput), ControlOutputNode.ValuePort);
            Scaled(graph, ripple, 0f, 1f, 0f, 0.03f, RippleOutput);
            Scaled(graph, ripple, 0f, 1f, 0f, 1f, CrestOutput);
            Connect(graph, Input(graph, RingChannel), Output(graph, RingOutput), ControlOutputNode.ValuePort);
            Scaled(graph, flutter, 0f, 1f, 0f, 0.035f, FlutterOutput);
            Scaled(graph, flutter, 0f, 1f, 0f, 1f, ShimmerOutput);
            Connect(graph, Input(graph, PulseChannel), Output(graph, PulseOutput), ControlOutputNode.ValuePort);
            Connect(graph, Input(graph, DriftChannel), Output(graph, DriftOutput), ControlOutputNode.ValuePort);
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
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Fields");
            TimelineClip clip = AddCurveClip(track, "Curves", 0, Loop);
            // The frost spreads over eight seconds, holds, and melts back before the loop.
            Channel(clip, FrostChannel, ControlValueTypeOption.Float,
                Curve(0, -FrostWidth, 8, 1f + FrostWidth, 10, 1f + FrostWidth, Loop, -FrostWidth));
            Channel(clip, RippleChannel, ControlValueTypeOption.Float, Curve(0, 0.2f, 3, 1, 9, 1, Loop, 0.2f));
            // Ring phases are whole turns at both ends, so the loop has no seam.
            Channel(clip, RingChannel, ControlValueTypeOption.Float, Curve(0, 0, Loop, 6));
            Channel(clip, FlutterChannel, ControlValueTypeOption.Float, Curve(0, 0.3f, 4, 1, 7, 0.4f, Loop, 0.3f));
            Channel(clip, PulseChannel, ControlValueTypeOption.Float,
                Curve(0, 1, 4, 1, 5, 0, 7, 0, 8, 1, Loop, 1));
            Channel(clip, DriftChannel, ControlValueTypeOption.Float, Curve(0, 0, Loop, 1.5f));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.5f, -7f), new Vector3(0f, 0.9f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.03f, 0.035f, 0.05f);

            ReactiveModelAsset blobModel = Load(BlobModelPath, "ArrivalTime");
            ReactiveModelAsset horseshoeModel = Load(HorseshoeModelPath, "GuideDistance");
            ReactiveModelAsset finnedModel = Load(FinnedModelPath, "Sharpness");
            ReactiveModelAsset coralModel = Load(CoralModelPath, "SurfaceDistance");
            if (blobModel == null || horseshoeModel == null || finnedModel == null || coralModel == null)
                return;

            List<ControlRoute> routes = new();

            // 1. Frost on the blob. One weight source is the front; a second, a band on its
            // edge, places the glitter. The control graph moves both, and the coat per pixel.
            ProceduralMeshRenderer blob = Host("Frost (Blob)", blobModel, new Vector3(-4.6f, 0f, 0f), FrostGraphPath,
                new[] { new ImportedStaticChannel("ArrivalTime", ChannelSlot.TexCoord1, 0) },
                new VertexChannelDeclaration(GlitterChannel, ChannelSlot.Color, 0, 1),
                new VertexChannelDeclaration(SparkleChannel, ChannelSlot.Color, 1, 1));
            blob.transform.localScale = Vector3.one * 0.85f;
            AttributeWeightSource front = blob.gameObject.AddComponent<AttributeWeightSource>();
            front.Settings = Weight(AttributeWeightShape.Front, "ArrivalTime", -FrostWidth, FrostWidth);
            // One weight source per GameObject: the edge's is on a child of the host.
            GameObject edgeObject = new("Frost Edge");
            edgeObject.transform.SetParent(blob.transform, false);
            AttributeWeightSource edge = edgeObject.AddComponent<AttributeWeightSource>();
            edge.Settings = Weight(AttributeWeightShape.Band, "ArrivalTime", -FrostWidth, 0.06f);
            VertexAttributeOffsetDeformer swell = blob.gameObject.AddComponent<VertexAttributeOffsetDeformer>();
            swell.Amount = 0.045f;
            swell.WeightSource = front;
            AttributeNoiseChannelEffect glitter = blob.gameObject.AddComponent<AttributeNoiseChannelEffect>();
            Effect(glitter, GlitterChannel);
            glitter.WeightSource = edge;
            glitter.Frequency = 11f;
            glitter.Speed = 2.5f;
            glitter.Threshold = 0.55f;
            TrailChannelEffect sparkle = blob.gameObject.AddComponent<TrailChannelEffect>();
            Effect(sparkle, SparkleChannel);
            sparkle.SourceChannel = GlitterChannel;
            sparkle.Decay = 0.12f;
            MaterialPropertyControlSlot blobMaterial = MaterialSlot(blob,
                new MaterialPropertyEntry("frostPosition", FrostPositionProperty, MaterialPropertyKind.Float));
            routes.Add(new ControlRoute(FrostOutput, GeometryControlSlots.For(front), "procgeo.attributeWeight.position"));
            routes.Add(new ControlRoute(FrostOutput, GeometryControlSlots.For(edge), "procgeo.attributeWeight.position"));
            routes.Add(new ControlRoute(FrostOutput, blobMaterial, "material.frostPosition"));

            // 2. Ripples on two horseshoes: along the surface, and in a straight line from the
            // first foot, which reaches the second leg across the gap.
            foreach ((string name, string field, float x) in new[]
                     {
                         ("Ripple Along The Surface", "SurfaceDistance", -2.3f),
                         ("Ripple In A Straight Line", "GuideDistance", -0.7f)
                     })
            {
                ProceduralMeshRenderer horseshoe = Host(name, horseshoeModel, new Vector3(x, 0f, 0f), RippleGraphPath,
                    new[] { new ImportedStaticChannel(field, ChannelSlot.TexCoord1, 0) },
                    new VertexChannelDeclaration(CrestChannel, ChannelSlot.Color, 0, 1));
                VertexAttributeWaveDeformer wave = horseshoe.gameObject.AddComponent<VertexAttributeWaveDeformer>();
                wave.PhaseAttribute = field;
                wave.Amplitude = 0f;
                wave.Cycles = 4f;
                wave.Speed = 0.6f;
                AttributeWaveChannelEffect crest = horseshoe.gameObject.AddComponent<AttributeWaveChannelEffect>();
                Effect(crest, CrestChannel);
                crest.Follow = wave;
                crest.Sharpness = 4f;
                crest.Amplitude = 0f;
                MaterialPropertyControlSlot rings = MaterialSlot(horseshoe,
                    new MaterialPropertyEntry("ringPhase", RingPhaseProperty, MaterialPropertyKind.Float));
                routes.Add(new ControlRoute(RippleOutput, GeometryControlSlots.For(wave), "procgeo.vertexWave.amplitude"));
                routes.Add(new ControlRoute(CrestOutput, GeometryControlSlots.For(crest), "procgeo.channelWave.amplitude"));
                routes.Add(new ControlRoute(RingOutput, rings, "material.ringPhase"));
            }

            // 3. Fins: noise scaled by inverted Thickness, so the thin fins flutter and the body
            // is still; the shimmer is the same noise, on the same thin parts.
            ProceduralMeshRenderer fins = Host("Fins (Finned)", finnedModel, new Vector3(1.6f, 0.9f, 0f), FinsGraphPath,
                new[]
                {
                    new ImportedStaticChannel("Thickness", ChannelSlot.TexCoord1, 0),
                    new ImportedStaticChannel("Sharpness", ChannelSlot.TexCoord1, 1)
                },
                new VertexChannelDeclaration(ShimmerChannel, ChannelSlot.Color, 0, 1));
            // Thin is under a quarter of a metre: the fins are 0.035 thick, the body about 0.76.
            AttributeWeightSettings thin = new()
            {
                shape = AttributeWeightShape.Ramp, attribute = "Thickness", range = new Vector2(0.035f, 0.25f),
                invert = true, width = 0.15f, amount = 1f
            };
            VertexAttributeNoiseDeformer flutter = fins.gameObject.AddComponent<VertexAttributeNoiseDeformer>();
            flutter.Weight = thin;
            flutter.Amplitude = 0f;
            flutter.Frequency = 3f;
            flutter.Speed = 0.9f;
            AttributeNoiseChannelEffect shimmer = fins.gameObject.AddComponent<AttributeNoiseChannelEffect>();
            Effect(shimmer, ShimmerChannel);
            shimmer.Weight = thin;
            shimmer.Frequency = 3f;
            shimmer.Speed = 0.9f;
            shimmer.Threshold = 0.25f;
            shimmer.Amplitude = 0f;
            routes.Add(new ControlRoute(FlutterOutput, GeometryControlSlots.For(flutter), "procgeo.vertexNoise.amplitude"));
            routes.Add(new ControlRoute(ShimmerOutput, GeometryControlSlots.For(shimmer), "procgeo.channelNoise.amplitude"));

            // 4. Nerves on the coral: nothing moves. Thin rings run out along the surface and
            // leave a fading trace; the base colour is the arrival time of a slower process.
            ProceduralMeshRenderer coral = Host("Nerves (Coral)", coralModel, new Vector3(4.4f, 0f, 0.4f), NervesGraphPath,
                new[]
                {
                    new ImportedStaticChannel("ArrivalTime", ChannelSlot.TexCoord1, 0),
                    new ImportedStaticChannel("SurfaceDistance", ChannelSlot.TexCoord1, 1)
                },
                new VertexChannelDeclaration(PulseChannelName, ChannelSlot.Color, 0, 1),
                new VertexChannelDeclaration(TraceChannel, ChannelSlot.Color, 1, 1));
            coral.transform.localScale = Vector3.one * 0.9f;
            AttributeWaveChannelEffect pulse = coral.gameObject.AddComponent<AttributeWaveChannelEffect>();
            Effect(pulse, PulseChannelName);
            pulse.PhaseAttribute = "SurfaceDistance";
            pulse.Cycles = 3f;
            pulse.Speed = 0.35f;
            pulse.Sharpness = 24f;
            TrailChannelEffect trace = coral.gameObject.AddComponent<TrailChannelEffect>();
            Effect(trace, TraceChannel);
            trace.SourceChannel = PulseChannelName;
            trace.Decay = 0.3f;
            MaterialPropertyControlSlot drift = MaterialSlot(coral,
                new MaterialPropertyEntry("drift", DriftProperty, MaterialPropertyKind.Float));
            routes.Add(new ControlRoute(PulseOutput, GeometryControlSlots.For(pulse), "procgeo.channelWave.amplitude"));
            routes.Add(new ControlRoute(DriftOutput, drift, "material.drift"));

            UIDocument document = blob.gameObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            blob.gameObject.AddComponent<ImportedModelDemoController>();

            ControlSignalTarget target = Target("Field Control Target", graph, routes.ToArray());
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }

        private static ReactiveModelAsset Load(string path, string field)
        {
            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            if (model != null && model.IsValid && model.Content.TryFindAttribute(field, out _))
                return model;
            Debug.LogError($"{path} is missing, failed to import or has no {field}. Build it with Blender/build.py.");
            return null;
        }

        private static AttributeWeightSettings Weight(AttributeWeightShape shape, string attribute, float position, float width)
        {
            AttributeWeightSettings settings = AttributeWeightSettings.Default(attribute, shape);
            settings.position = position;
            settings.width = width;
            return settings;
        }

        private static void Effect(ChannelEffectComponent effect, string channel)
        {
            effect.Channel = channel;
            effect.Blend = ChannelBlend.Replace;
            effect.Value = Vector4.one;
        }

        internal static MaterialPropertyControlSlot MaterialSlot(ProceduralMeshRenderer host, params MaterialPropertyEntry[] entries)
        {
            // On an inactive child until configured, so its default entry is never looked up.
            GameObject slotObject = new("Material Properties");
            slotObject.SetActive(false);
            slotObject.transform.SetParent(host.transform, false);
            MaterialPropertyControlSlot slot = slotObject.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(host.GetComponent<MeshRenderer>(), entries);
            slotObject.SetActive(true);
            return slot;
        }

        /// <summary>
        /// A host of the model on its surface stage (or its paths, when it has them), with the
        /// fields it shades by in static channels, its dynamic channels and a material of its
        /// own made from the graph.
        /// </summary>
        private static ProceduralMeshRenderer Host(
            string name, ReactiveModelAsset model, Vector3 position, string graphPath,
            ImportedStaticChannel[] staticChannels, params VertexChannelDeclaration[] dynamicChannels)
        {
            GameObject hostObject = new(name);
            hostObject.transform.position = position;
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            ImportedModelGeneratorSettings settings = new(model) { useSurface = !model.Content.paths.HasPaths };
            settings.staticChannels.AddRange(staticChannels);
            host.SetGeneratorSettings(settings);
            host.SetDynamicChannels(dynamicChannels);
            host.Material = MaterialFor(graphPath);
            return host;
        }

        internal static Material MaterialFor(string graphPath)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(graphPath);
            if (shader == null)
                throw new System.InvalidOperationException($"{graphPath} is missing.");
            string path = System.IO.Path.ChangeExtension(graphPath, ".mat");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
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
            return material;
        }
    }
}
