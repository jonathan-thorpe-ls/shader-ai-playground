using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Signals;
using Sonosthesia.Channels.Signals.Editor;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using TMPro;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ControlChannels.Editor.ControlChannelsDemoUtility;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase2Builder;
using CS = Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.ControlChannels.Bridge
{
    /// <summary>
    /// Builds scenes 5 to 7 of Control Channels Phase 2 (plan §5.10), the bridge's, and holds
    /// the menu that builds all seven. Their signal graphs are built from code with the Control
    /// Signals builders' helpers, which are called and never changed (D14); that is why this
    /// builder has no assembly definition: it compiles into <c>Assembly-CSharp-Editor</c> with
    /// those helpers. The names and numbers are in <c>ControlChannelsPhase2Builder</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsBridgeBuilder
    {
        [MenuItem(B.Menu + "Create All")]
        public static void CreateAll()
        {
            B.CreateChannelScenes();
            CreateSummaryGraph();
            CreateStreamGraphs();
            CreateStrandLanes();
        }

        private static ControlSignalGraph NewGraph(string name)
        {
            Folder(B.Phase, "Graphs");
            return CS.NewGraph(B.GraphPath(name));
        }

        private static T Channel<T>(ControlSignalGraph graph, string channel, string schema, string fields, params object[] options)
            where T : ChannelSchemaNode, new()
        {
            object[] all = new object[] { ChannelSchemaNode.SchemaOption, schema, ChannelSchemaNode.FieldsOption, fields };
            if (channel != null) all = all.Concat(new object[] { ChannelNodeBase.ChannelOption, channel }).ToArray();
            return CS.Add<T>(graph, all.Concat(options).ToArray());
        }

        private static RemapNode Remap(ControlSignalGraph graph, INode from, string port, Vector2 input, Vector2 output)
        {
            RemapNode remap = CS.Add<RemapNode>(graph);
            CS.SetPort(remap, "In Min", input.x);
            CS.SetPort(remap, "In Max", input.y);
            CS.SetPort(remap, "Out Min", output.x);
            CS.SetPort(remap, "Out Max", output.y);
            CS.Connect(graph, from, port, remap, "In");
            return remap;
        }

        private static void ToOutput(ControlSignalGraph graph, INode from, string port, string name,
            ControlSignalKind kind = ControlSignalKind.Continuous, ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            ControlOutputNode output = CS.Output(graph, name, kind, type);
            CS.Connect(graph, from, port, output, ControlOutputNode.ValuePort);
        }

        private static TextMeshPro Text(string text, Vector3 position, Quaternion rotation, float size, float width)
        {
            GameObject go = new("Text");
            go.transform.SetPositionAndRotation(position, rotation);
            TextMeshPro label = go.AddComponent<TextMeshPro>();
            label.text = text;
            label.fontSize = size * 10f;
            label.color = new Color(0.9f, 0.92f, 0.95f);
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(width, size * 2.4f);
            return label;
        }

        private static ParticleSystem Burst(string folder, Transform parent)
        {
            Material sparks = Particles(folder, "Sparks", new Color(1f, 0.8f, 0.45f, 1f));
            GameObject burstObject = new("Burst");
            burstObject.transform.SetParent(parent, false);
            burstObject.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem system = burstObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.gravityModifier = 0.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.1f;
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparks;
            return system;
        }

        // ---------------------------------------------------------------- 5 Summary Graph

        /// <summary>
        /// The pad summarised: <c>count</c> sets the room light's intensity, the fastest pointer's
        /// speed (max) its hue, both shown in a text; each begin fires a burst.
        /// </summary>
        public static CompiledControlGraph SummaryGraph()
        {
            ControlSignalGraph graph = NewGraph(B.SummaryGraph);
            ChannelSummaryNode summary = Channel<ChannelSummaryNode>(graph, "pad", ChannelSchemas.PointerName, "",
                ChannelSummaryNode.ReduceOption, ChannelReduce.Max,
                ChannelSummaryNode.PayloadOption, "pressure");

            ToOutput(graph, summary, ChannelSummaryNode.CountPort, B.CountOutput);
            RemapNode intensity = Remap(graph, summary, ChannelSummaryNode.CountPort, new Vector2(0f, B.SummaryCountMax), B.SummaryIntensity);
            ToOutput(graph, intensity, "Out", B.RoomIntensityOutput);

            ToOutput(graph, summary, ChannelSchemas.PointerFields.Speed, B.SpeedOutput);
            RemapNode hue = Remap(graph, summary, ChannelSchemas.PointerFields.Speed, B.SummarySpeed, B.SummaryHue);
            FromHsvNode colour = CS.Add<FromHsvNode>(graph);
            CS.SetPort(colour, "Saturation", 0.7f);
            CS.Connect(graph, hue, "Out", colour, "Hue");
            ToOutput(graph, colour, "Color", B.RoomColorOutput, type: ControlValueTypeOption.Color);

            ToOutput(graph, summary, ChannelSummaryNode.BegunPort, B.BurstOutput, ControlSignalKind.Event);
            return CS.Compile(graph, B.GraphPath(B.SummaryGraph));
        }

        [MenuItem(B.Menu + B.SummaryGraph)]
        public static void CreateSummaryGraph()
        {
            CompiledControlGraph graph = SummaryGraph();
            Scene scene = NewScene();
            string folder = Folder(B.Phase);
            Camera camera = Stage(B.PadCamera, B.PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Hub(new ChannelDeclaration("pad", ChannelSchemas.PointerName));

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.localScale = B.PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;

            GameObject sun = GameObject.Find("Sun");
            if (sun != null) sun.GetComponent<Light>().intensity = 0.25f;
            GameObject room = new("Room Light");
            room.transform.position = new Vector3(0f, 3.5f, 0f);
            Light light = room.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 14f;
            light.intensity = 3f;
            light.color = Color.white;
            room.AddComponent<LightControlSlot>().Configure(light);

            TextMeshPro text = Text("", new Vector3(0f, 1.6f, 3.4f), Quaternion.Euler(40f, 0f, 0f), 0.6f, 16f);
            TextValueControlSlot textSlot = text.gameObject.AddComponent<TextValueControlSlot>();
            textSlot.Configure(text, "{0:0} touching    fastest {1:0.00} pad widths/s", TextValueMode.Number, TextValueMode.Number);
            textSlot.Argument(0).step = 1f;
            textSlot.Argument(1).step = 0.01f;

            GameObject burstRoot = new("Burst");
            burstRoot.transform.position = new Vector3(0f, 0.1f, 0f);
            ParticleSystem system = Burst(folder, burstRoot.transform);
            ParticleSystemControlSlot particles = system.gameObject.AddComponent<ParticleSystemControlSlot>();
            particles.Configure(system, B.SummaryBurstCount);

            ControlSignalTarget target = CS.Target("Signals", graph,
                new ControlRoute(B.RoomIntensityOutput, room.GetComponent<LightControlSlot>(), LightControlSlot.IntensitySlot),
                new ControlRoute(B.RoomColorOutput, room.GetComponent<LightControlSlot>(), LightControlSlot.ColorSlot),
                new ControlRoute(B.CountOutput, textSlot, TextValueControlSlot.ValueSlot),
                new ControlRoute(B.SpeedOutput, textSlot, TextValueControlSlot.Value1Slot),
                new ControlRoute(B.BurstOutput, particles, ParticleSystemControlSlot.BurstSlot));
            target.gameObject.AddComponent<ChannelSignals>();

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            script.Configure(B.SummaryStrokes(), B.SummaryLoop, true, camera, live, 2f);
            source.AddComponent<PointerChannelSource>().ConfigureCollider("pad", pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("5 Summary Graph: one signal graph reads the pad as a whole: the count lights the room, the fastest finger sets its hue, each touch fires a burst",
                    false, "pad");

            Save(scene, B.ScenePath(B.SummaryGraph));
        }

        // ---------------------------------------------------------------- 6 Stream Graphs

        /// <summary>
        /// The graph every pooled object runs on its own stream: an envelope from <c>begin</c>
        /// (scaled by <c>level</c>), a colour from <c>hue</c>, to a material slot and a light slot.
        /// </summary>
        public static CompiledControlGraph StreamGraph()
        {
            ControlSignalGraph graph = NewGraph(B.StreamGraphs);
            StreamNode stream = Channel<StreamNode>(graph, null, ChannelSchemas.EmptyName, B.StreamFields,
                StreamNode.PayloadOption, "level");
            var e = B.StreamEnvelope;
            EnvelopeNode envelope = CS.Add<EnvelopeNode>(graph,
                "Mode", ControlEnvelopeMode.Adsr,
                "Scale", ControlEnvelopeScale.Payload,
                "Attack", e.attack,
                "Decay", e.decay,
                "Sustain Level", e.level,
                "Sustain", e.sustain,
                "Release", e.release,
                "Voices", 2);
            CS.Connect(graph, stream, StreamNode.BeginPort, envelope, "Trigger");

            FromHsvNode colour = CS.Add<FromHsvNode>(graph);
            CS.Connect(graph, stream, "hue", colour, "Hue");
            ToOutput(graph, colour, "Color", B.ColourOutput, type: ControlValueTypeOption.Color);

            MultiplyScalarNode glow = CS.Add<MultiplyScalarNode>(graph);
            CS.Connect(graph, colour, "Color", glow, "Color");
            CS.Connect(graph, envelope, "Out", glow, "Scale");
            ToOutput(graph, glow, "Color", B.EmissionOutput, type: ControlValueTypeOption.Color);
            ToOutput(graph, envelope, "Out", B.IntensityOutput);
            return CS.Compile(graph, B.GraphPath(B.StreamGraphs));
        }

        [MenuItem(B.Menu + B.StreamGraphs)]
        public static void CreateStreamGraphs()
        {
            CompiledControlGraph graph = StreamGraph();
            Scene scene = NewScene();
            string folder = Folder(B.Phase);
            Stage(new Vector3(0f, 2.5f, -10.5f), new Vector3(4f, 0f, 0f));
            GameObject sun = GameObject.Find("Sun");
            if (sun != null) sun.GetComponent<Light>().intensity = 0.3f;
            Material orb = Lit(folder, "Orb", new Color(0.12f, 0.12f, 0.14f), emissive: true, smoothness: 0.7f);
            Material wall = Lit(folder, "Wall", new Color(0.3f, 0.31f, 0.34f), smoothness: 0.1f);

            Hub(new ChannelDeclaration("notes", ChannelSchemas.EmptyName, B.StreamFields, 8, 64));

            GameObject back = Shape(PrimitiveType.Cube, "Wall", wall);
            back.transform.position = new Vector3(0f, 2.3f, 0.9f);
            back.transform.localScale = new Vector3(14f, 6f, 0.2f);

            GameObject prefab = new("Orb");
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Vector3Field, "place");
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", orb, prefab.transform);
            ball.transform.localScale = Vector3.one * 0.6f;
            MaterialPropertyControlSlot material = ball.AddComponent<MaterialPropertyControlSlot>();
            material.Configure(ball.GetComponent<Renderer>(),
                new MaterialPropertyEntry("emission", "_EmissionColor", MaterialPropertyKind.Color, B.StreamGain));
            GameObject lightObject = new("Light");
            lightObject.transform.SetParent(prefab.transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 0f, -0.5f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 2f;
            light.intensity = 2f;
            LightControlSlot lightSlot = lightObject.AddComponent<LightControlSlot>();
            lightSlot.Configure(light);
            ControlSignalTarget target = prefab.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(
                new ControlRoute(B.EmissionOutput, material, "material.emission"),
                new ControlRoute(B.IntensityOutput, lightSlot, LightControlSlot.IntensitySlot),
                new ControlRoute(B.ColourOutput, lightSlot, LightControlSlot.ColorSlot));
            prefab.AddComponent<StreamSignals>().Configure(ChannelSchemas.EmptyName, B.StreamFields);
            GameObject asset = Prefab(prefab, folder, "Orb");

            // Free objects are deactivated, so no target evaluates for a stream that is not there
            // (each begin then costs the target's rebuild: Design §19).
            new GameObject("Orbs").AddComponent<StreamPool>().Configure("notes", asset, null, B.StreamWaveB);
            new GameObject("Sequencer").AddComponent<ChannelSequencer>().Configure("notes", B.StreamSteps(), B.StreamLoop);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("6 Stream Graphs: each orb runs one signal graph on its own stream: an envelope from its begin, a colour from its hue. 4 streams, then 40",
                    false, "notes");

            Save(scene, B.ScenePath(B.StreamGraphs));
        }

        // ---------------------------------------------------------------- 7 Strand Lanes

        /// <summary>The first eight strands as eight lanes: glow = gate × level, hue from pitch.</summary>
        public static CompiledControlGraph LanesGraph()
        {
            ControlSignalGraph graph = NewGraph(B.StrandLanes);
            ChannelStrandsNode strands = Channel<ChannelStrandsNode>(graph, "notes", ChannelSchemas.EmptyName, B.LaneFields,
                ChannelStrandsNode.StrandsOption, B.LaneCount);
            MultiplyNode level = CS.Add<MultiplyNode>(graph);
            CS.Connect(graph, strands, ChannelStrandsNode.GatePort, level, "A");
            CS.Connect(graph, strands, "level", level, "B");
            RemapNode hue = Remap(graph, strands, "pitch", B.LanePitches, B.LaneHue);
            FromHsvNode colour = CS.Add<FromHsvNode>(graph);
            CS.Connect(graph, hue, "Out", colour, "Hue");
            MultiplyScalarNode glow = CS.Add<MultiplyScalarNode>(graph);
            CS.Connect(graph, colour, "Color", glow, "Color");
            CS.Connect(graph, level, "Out", glow, "Scale");
            ToOutput(graph, glow, "Color", B.LaneOutputPattern, type: ControlValueTypeOption.Color);
            return CS.Compile(graph, B.GraphPath(B.StrandLanes));
        }

        [MenuItem(B.Menu + B.StrandLanes)]
        public static void CreateStrandLanes()
        {
            CompiledControlGraph graph = LanesGraph();
            Scene scene = NewScene();
            string folder = Folder(B.Phase);
            Stage(new Vector3(0f, 1.2f, -10f), new Vector3(4f, 0f, 0f));
            Material lampMaterial = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            Hub(new ChannelDeclaration("notes", ChannelSchemas.EmptyName, B.LaneFields, 16, 16, tail: B.LaneTail));

            GameObject lamps = new("Lamps");
            for (int lane = 0; lane < B.LaneCount; lane++)
            {
                GameObject lamp = Shape(PrimitiveType.Sphere, $"Lamp {lane}", lampMaterial, lamps.transform);
                lamp.transform.position = new Vector3(-5.25f + 1.5f * lane, 0.8f, 0f);
                lamp.transform.localScale = Vector3.one * 0.9f;
                lamp.AddComponent<MaterialPropertyControlSlot>().Configure(lamp.GetComponent<Renderer>(),
                    new MaterialPropertyEntry("emission", "_EmissionColor", MaterialPropertyKind.Color, B.LaneGain));
                Label($"strand {lane}", new Vector3(lamp.transform.position.x, -0.1f, 0f), 0.06f, TextAnchor.MiddleCenter);
            }
            Label("A ninth stream (strand 8) is not read: the target reports it", new Vector3(-6f, 2.4f, 0f), 0.07f);

            ControlSignalTarget target = CS.Target("Signals", graph);
            target.SetRouteGroups(new ControlRouteGroup(B.LaneOutputPattern, lamps.transform, "material.emission",
                string.Join(", ", ControlLaneSet.Range(B.LaneCount))));
            target.gameObject.AddComponent<ChannelSignals>();

            new GameObject("Sequencer").AddComponent<ChannelSequencer>().Configure("notes", B.LaneSteps(), B.LaneLoop);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("7 Strand Lanes: strands 0 to 7 of one channel as eight lanes of one graph, into eight fixed lamps through a route group",
                    false, "notes");

            Save(scene, B.ScenePath(B.StrandLanes));
        }
    }
}
