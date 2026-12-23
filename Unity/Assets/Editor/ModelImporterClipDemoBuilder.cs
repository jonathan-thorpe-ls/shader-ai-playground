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
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using static Sonosthesia.ReactiveGeometry.Editor.ModelImporterPathDemoBuilder;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the clip demo: three copies of an imported tentacle that carries two
    /// Blender actions, each showing one way to play them.
    /// <list type="bullet">
    /// <item>Left: a clip on the player's own clock, its speed routed from a Timeline
    /// curve, with a path wave added on top of the animation. A band over
    /// DistanceFromRoot (model importer phase 2, use case 4) slides a bulge to the tip, pushes
    /// the surface along FlowDirection and lights its colour, from one weight source; per
    /// pixel a cloud scrolls along the surface ahead of it.</item>
    /// <item>Middle: a clip scrubbed by a Timeline curve routed to its time, faded in
    /// and out by another routed to its weight.</item>
    /// <item>Right: two clips in turn, cross-faded from a script.</item>
    /// </list>
    /// </summary>
    public static class ModelImporterClipDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/04_ImportedClips.unity";
        public const string GraphPath = ModelImporterDemoBuilder.Folder + "/ImportedClips.controlgraph";
        public const string TimelinePath = ModelImporterDemoBuilder.Folder + "/ImportedClips.playable";
        public const string ModelPath = "Assets/Models/AnimatedTentacle.rglb";

        public const string TempoChannel = "tempo";
        public const string RippleChannel = "ripple";
        public const string ScrubChannel = "scrub";
        public const string PresenceChannel = "presence";
        public const string SqueezeChannel = "squeeze";
        public const string DriftChannel = "drift";
        public const string SpeedOutput = "curl.speed";
        public const string RippleOutput = "curl.ripple";
        public const string TimeOutput = "swirl.time";
        public const string WeightOutput = "swirl.weight";
        public const string SqueezeOutput = "curl.squeeze";
        public const string DriftOutput = "curl.drift";
        public const string BandChannel = "Band";

        public const string PlayedName = "Tentacle (clock)";
        public const string ScrubbedName = "Tentacle (scrubbed)";
        public const string FadedName = "Tentacle (cross-fade)";

        private const float Loop = 12f;
        /// <summary>Length of the Swirl clip, which the scrub curve spans.</summary>
        private const float SwirlSeconds = 4f;

        [MenuItem("Sonosthesia/Model Importer/Create Imported Clips Demo")]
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
            Scaled(graph, TempoChannel, 0.25f, 2.5f, SpeedOutput);
            Scaled(graph, RippleChannel, 0f, 0.06f, RippleOutput);
            Scaled(graph, ScrubChannel, 0f, SwirlSeconds, TimeOutput);
            Scaled(graph, PresenceChannel, 0f, 1f, WeightOutput);
            Scaled(graph, SqueezeChannel, 0f, 1f, SqueezeOutput);
            Scaled(graph, DriftChannel, 0f, 1f, DriftOutput);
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
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Clips");
            TimelineClip clip = AddCurveClip(track, "Clip controls", 0, Loop);
            // Each curve ends where it starts, so the loop has no seam.
            Channel(clip, TempoChannel, ControlValueTypeOption.Float, Curve(0, 0.35f, 4, 0.35f, 7, 1, 10, 0.1f, Loop, 0.35f));
            Channel(clip, RippleChannel, ControlValueTypeOption.Float, Curve(0, 0, 3, 0, 6, 1, 9, 0, Loop, 0));
            // Forwards through the clip, a pause, then back at twice the pace.
            Channel(clip, ScrubChannel, ControlValueTypeOption.Float, Curve(0, 0, 6, 1, 8, 1, 11, 0, Loop, 0));
            Channel(clip, PresenceChannel, ControlValueTypeOption.Float, Curve(0, 0, 1.5f, 1, 10, 1, 11.5f, 0, Loop, 0));
            // The band runs from root to tip in ten seconds, then starts again below the root.
            Channel(clip, SqueezeChannel, ControlValueTypeOption.Float,
                Curve(0, -0.15f, 10, 1.15f, 10.5f, -0.15f, Loop, -0.15f));
            Channel(clip, DriftChannel, ControlValueTypeOption.Float, Curve(0, 0, Loop, 2f));
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 2.2f, -7.6f), new Vector3(0f, 1.55f, 0f));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.05f, 0.06f, 0.08f);

            ReactiveModelAsset model = Load(ModelPath);
            if (model == null)
                return;
            if (model.Content.clips.Length == 0)
            {
                Debug.LogError($"{ModelPath} has no clips. Build it with Blender/build.py.");
                return;
            }

            // Left: the clip runs on the player's clock; a curve sets how fast. The
            // wave is a path deformer like any other: it adds to the animated shape.
            ProceduralMeshRenderer played = Host(PlayedName, model, new Vector3(-3.1f, 0f, 0f));
            PathClipPlayer playedPlayer = Player(played, "Curl", playing: true);
            PathWaveDeformer ripple = played.gameObject.AddComponent<PathWaveDeformer>();
            Set(ripple, ("localDirection", Vector3.right), ("spatialFrequency", 9f), ("speed", 6f), ("amplitude", 0f));
            Peristalsis(played, out AttributeWeightSource band, out MaterialPropertyControlSlot bandMaterial);

            // Middle: the clock is off; a curve is the clip's time and another its weight.
            ProceduralMeshRenderer scrubbed = Host(ScrubbedName, model, Vector3.zero);
            PathClipPlayer scrubbedPlayer = Player(scrubbed, "Swirl", playing: false);

            // Right: a script starts each clip in turn and the player fades between them.
            ProceduralMeshRenderer faded = Host(FadedName, model, new Vector3(3.1f, 0f, 0f));
            PathClipPlayer fadedPlayer = Player(faded, "Curl", playing: true);
            ClipCrossFadeDemo switcher = faded.gameObject.AddComponent<ClipCrossFadeDemo>();
            SerializedObject serialized = new(switcher);
            serialized.FindProperty("player").objectReferenceValue = fadedPlayer;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Set(switcher, ("interval", 3f), ("fade", 1f));

            ControlSignalTarget target = Target("Clip Control Target", graph,
                new ControlRoute(SpeedOutput, GeometryControlSlots.For(playedPlayer), "procgeo.clip.speed"),
                new ControlRoute(RippleOutput, GeometryControlSlots.For(ripple), "procgeo.pathWave.amplitude"),
                new ControlRoute(TimeOutput, GeometryControlSlots.For(scrubbedPlayer), "procgeo.clip.time"),
                new ControlRoute(WeightOutput, GeometryControlSlots.For(scrubbedPlayer), "procgeo.clip.weight"),
                new ControlRoute(SqueezeOutput, GeometryControlSlots.For(band), "procgeo.attributeWeight.position"),
                new ControlRoute(SqueezeOutput, bandMaterial, "material.bandPosition"),
                new ControlRoute(DriftOutput, bandMaterial, "material.drift"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
            Debug.Log($"Created {ScenePath}.");
        }

        /// <summary>
        /// Use case 4 of model importer phase 2: one band over DistanceFromRoot for a bulge along
        /// the normal, a push along FlowDirection and a colour; the material, made from the field
        /// demo's peristalsis graph, scrolls a cloud ahead of it. The band's position and the
        /// material's are routed from one signal.
        /// </summary>
        private static void Peristalsis(
            ProceduralMeshRenderer host, out AttributeWeightSource band, out MaterialPropertyControlSlot material)
        {
            ImportedModelGeneratorSettings settings = (ImportedModelGeneratorSettings)host.GeneratorSettings;
            settings.staticChannels.Add(new ImportedStaticChannel("DistanceFromRoot", ChannelSlot.TexCoord1, 0));
            host.SetGeneratorSettings(settings);
            host.SetDynamicChannels(new[] { new VertexChannelDeclaration(BandChannel, ChannelSlot.Color, 0, 1) });
            host.Material = ModelImporterFieldDemoBuilder.MaterialFor(ModelImporterFieldDemoBuilder.PeristalsisGraphPath);

            band = host.gameObject.AddComponent<AttributeWeightSource>();
            AttributeWeightSettings weight = AttributeWeightSettings.Default("DistanceFromRoot", AttributeWeightShape.Band);
            weight.position = -0.15f;
            weight.width = 0.12f;
            band.Settings = weight;
            VertexAttributeOffsetDeformer bulge = host.gameObject.AddComponent<VertexAttributeOffsetDeformer>();
            bulge.Amount = 0.07f;
            bulge.WeightSource = band;
            // One offset deformer per GameObject: the push is on a child of the host.
            GameObject pushObject = new("Push Along The Flow");
            pushObject.transform.SetParent(host.transform, false);
            VertexAttributeOffsetDeformer push = pushObject.AddComponent<VertexAttributeOffsetDeformer>();
            push.Amount = 0.05f;
            push.Direction = VertexOffsetDirection.Attribute;
            push.DirectionAttribute = "FlowDirection";
            push.WeightSource = band;
            AttributeBandChannelEffect glow = host.gameObject.AddComponent<AttributeBandChannelEffect>();
            glow.Channel = BandChannel;
            glow.Blend = ChannelBlend.Replace;
            glow.Value = Vector4.one;
            glow.WeightSource = band;
            glow.Amplitude = 1f;
            material = ModelImporterFieldDemoBuilder.MaterialSlot(host,
                new MaterialPropertyEntry("bandPosition", ModelImporterFieldDemoBuilder.BandPositionProperty,
                    MaterialPropertyKind.Float),
                new MaterialPropertyEntry("drift", ModelImporterFieldDemoBuilder.DriftProperty, MaterialPropertyKind.Float));
        }

        private static PathClipPlayer Player(ProceduralMeshRenderer host, string clip, bool playing)
        {
            PathClipPlayer player = host.gameObject.AddComponent<PathClipPlayer>();
            Set(player, ("clip", clip), ("playing", playing), ("speed", 1f), ("weight", 1f), ("loop", true),
                ("crossFade", 1f));
            return player;
        }
    }
}
