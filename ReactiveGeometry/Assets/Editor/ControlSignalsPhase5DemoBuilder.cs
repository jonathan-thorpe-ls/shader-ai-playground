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
    /// Control Signals Phase 5 showcase: Quaternion curves, Vector3 events,
    /// continuous/event conversions and event dispatch in one typed graph.
    /// </summary>
    public static class ControlSignalsPhase5DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase5";
        private const string ScenePath = Folder + "/TypedEventsShowcase.unity";
        private const string GraphPath = Folder + "/TypedEventsShowcase.controlgraph";
        private const string TimelinePath = Folder + "/TypedEventsShowcase.playable";
        private const string AnalysisPath = Folder + "/PulseFixture-Xas.asset";
        private const string MaterialPath = Folder + "/PaletteLit.mat";

        public const string EulerChannel = "showcase.euler";
        public const string NudgeEvent = "showcase.nudge";
        public const string RotationOutput = "showcase.rotation";
        public const string PositionOutput = "showcase.position";
        public const string ColorOutput = "showcase.color";
        public const string BlinkOutput = "showcase.blink";
        public const int DispatchCount = 4;
        public static string DispatchOutput(int index) => $"showcase.height.{index}";

        [MenuItem(MenuRoot + "Phase 5/Create Typed Events Showcase")]
        public static void Create()
        {
            EnsureFolder(Folder);
            XasAnalysisAsset analysis = ControlSignalsPhase4DemoBuilder.CreateFixture(AnalysisPath, "Pulse Fixture");
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline(analysis);
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            // Quaternion: blended Euler curves -> From Euler -> rotation.
            var euler = Input(graph, 0, 0, EulerChannel, ControlSignalKind.Continuous, ControlValueTypeOption.Vector3);
            var fromEuler = Add<FromEulerNode>(graph, 260, 0);
            var rotation = Output(graph, 520, 0, RotationOutput, ControlSignalKind.Continuous, ControlValueTypeOption.Quaternion);
            Connect(graph, euler, fromEuler, "Euler");
            Connect(graph, fromEuler, rotation, ControlOutputNode.ValuePort);

            // Vector3: a clock samples Brownian motion; Inspector nudges (Vector3 events) are held and added.
            var clock = Add<ClockNode>(graph, 0, 180);
            SetPort(clock, "Interval", 1f);
            var brownian = Add<BrownianNode>(graph, 0, 280, "Seed", 7f);
            SetPort(brownian, "Amplitude", 1.2f);
            SetPort(brownian, "Frequency", 0.35f);
            var sample = Add<SampleAndHoldNode>(graph, 260, 200, ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            var nudge = Input(graph, 0, 400, NudgeEvent, ControlSignalKind.Event, ControlValueTypeOption.Vector3);
            var hold = Add<HoldNode>(graph, 260, 400, ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            var sum = Add<AddNode>(graph, 500, 260, ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            var smooth = Add<SmoothNode>(graph, 720, 260, ControlOpNode.TypeOption, ControlValueTypeOption.Vector3, "Time", 0.2f);
            var position = Output(graph, 960, 260, PositionOutput, ControlSignalKind.Continuous, ControlValueTypeOption.Vector3);
            Connect(graph, brownian, sample, "Value");
            Connect(graph, clock, sample, "Trigger");
            Connect(graph, nudge, hold, "Trigger");
            Connect(graph, sample, sum, "A");
            Connect(graph, hold, sum, "B");
            Connect(graph, sum, smooth, "In");
            Connect(graph, smooth, position, ControlOutputNode.ValuePort);

            // Conversions: RMS crossings count through a palette; a clock toggles a scale.
            var rms = Add<XasRmsNode>(graph, 0, 560);
            var crossing = Add<ThresholdCrossingNode>(graph, 240, 560,
                "Threshold", ControlSignalsPhase4DemoBuilder.RmsThreshold,
                "Hysteresis", 1f,
                "Edge", ControlEdge.Both,
                "Payload", ControlCrossingPayload.Fixed);
            var counter = Add<CounterNode>(graph, 480, 560, "Modulo", 4);
            var counterRemap = Add<RemapNode>(graph, 700, 560);
            SetPort(counterRemap, "In Max", 4f);
            var palette = Add<PaletteNode>(graph, 920, 560,
                "Color 0", new Color(0.95f, 0.3f, 0.2f),
                "Color 1", new Color(0.95f, 0.8f, 0.2f),
                "Color 2", new Color(0.2f, 0.8f, 0.5f),
                "Color 3", new Color(0.3f, 0.4f, 0.95f));
            var color = Output(graph, 1160, 560, ColorOutput, ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            Connect(graph, rms, crossing, "In");
            Connect(graph, crossing, counter, "Trigger");
            Connect(graph, counter, counterRemap, "In");
            Connect(graph, counterRemap, palette, "Time");
            Connect(graph, palette, color, ControlOutputNode.ValuePort);

            var blinkClock = Add<ClockNode>(graph, 0, 720);
            SetPort(blinkClock, "Interval", 0.5f);
            var toggle = Add<ToggleNode>(graph, 240, 720);
            var blinkRemap = Add<RemapNode>(graph, 480, 720);
            SetPort(blinkRemap, "Out Min", 0.4f);
            SetPort(blinkRemap, "Out Max", 1f);
            var blink = Output(graph, 720, 720, BlinkOutput);
            Connect(graph, blinkClock, toggle, "Trigger");
            Connect(graph, toggle, blinkRemap, "In");
            Connect(graph, blinkRemap, blink, ControlOutputNode.ValuePort);

            // Dispatch: successive XAS peaks move across four envelopes.
            var peak = Add<XasMainPeakNode>(graph, 0, 900);
            var dispatch = Add<DispatchNode>(graph, 240, 900, ControlOpNode.CountOption, DispatchCount);
            Connect(graph, peak, dispatch, "In");
            for (int index = 0; index < DispatchCount; index++)
            {
                float y = 860 + index * 140;
                var envelope = Add<EnvelopeNode>(graph, 500, y,
                    "Attack", 0.02f, "Decay", 0.2f, "Sustain Level", 0.5f, "Sustain", 0.1f, "Release", 0.6f);
                var remap = Add<RemapNode>(graph, 740, y);
                SetPort(remap, "Out Min", 0.1f);
                SetPort(remap, "Out Max", 3f);
                var output = Output(graph, 980, y, DispatchOutput(index));
                Connect(graph, dispatch, $"Out {index}", envelope, "Trigger");
                Connect(graph, envelope, remap, "In");
                Connect(graph, remap, output, ControlOutputNode.ValuePort);
            }

            return Compile(graph, GraphPath);
        }

        private static TimelineAsset CreateTimeline(XasAnalysisAsset analysis)
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            AddXasClip(timeline, analysis);

            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Rotation Curves");
            TimelineClip spin = AddCurveClip(track, "Spin", 0, 5);
            Channel(spin, EulerChannel, ControlValueTypeOption.Vector3,
                Constant(5, 0f), Curve(0, 0, 5, 360), Constant(5, 0f));
            TimelineClip tumble = AddCurveClip(track, "Tumble", 3, 5);
            Channel(tumble, EulerChannel, ControlValueTypeOption.Vector3,
                Curve(0, 0, 5, 180), Constant(5, 90f), Curve(0, 0, 5, 90));

            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            Scene scene = NewScene(new Vector3(0, 3, -11), new Vector3(0, 1, 0));

            GameObject rotator = Primitive(PrimitiveType.Cube, "Rotator (Quaternion curves)", new Vector3(-4, 2, 0), 1f);
            rotator.transform.localScale = new Vector3(1.5f, 0.5f, 0.8f);
            TransformControlSlot rotatorSlot = rotator.AddComponent<TransformControlSlot>();
            rotatorSlot.Configure(rotator.transform);

            GameObject jumper = Primitive(PrimitiveType.Sphere, "Jumper (Vector3 events)", new Vector3(-1.5f, 2, 0), 0.6f);
            TransformControlSlot jumperSlot = jumper.AddComponent<TransformControlSlot>();
            jumperSlot.Configure(jumper.transform);

            GameObject paletteObject = Primitive(PrimitiveType.Sphere, "Palette (RMS crossings)", new Vector3(1.5f, 2, 0), 1f);
            MeshRenderer paletteRenderer = paletteObject.GetComponent<MeshRenderer>();
            paletteRenderer.sharedMaterial = LitMaterial(MaterialPath, Color.white);
            UrpLitColorControlSlot colorSlot = paletteObject.AddComponent<UrpLitColorControlSlot>();
            colorSlot.Configure(paletteRenderer);

            GameObject blinker = Primitive(PrimitiveType.Cube, "Blinker (Clock -> Toggle)", new Vector3(4, 2, 0), 0.8f);
            TransformControlSlot blinkerSlot = blinker.AddComponent<TransformControlSlot>();
            blinkerSlot.Configure(blinker.transform);

            var routes = new System.Collections.Generic.List<ControlRoute>
            {
                new(RotationOutput, rotatorSlot, TransformControlSlot.RotationSlot),
                new(PositionOutput, jumperSlot, TransformControlSlot.PositionSlot),
                new(ColorOutput, colorSlot, "material.color"),
                new(BlinkOutput, blinkerSlot, TransformControlSlot.ScaleSlot)
            };
            for (int index = 0; index < DispatchCount; index++)
            {
                GameObject cube = Primitive(PrimitiveType.Cube, $"Dispatch {index}", new Vector3((index - 1.5f) * 1.4f, 0, 2f), 0.8f);
                TransformHeightControlSlot slot = cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform, 0.1f, 4f);
                routes.Add(new ControlRoute(DispatchOutput(index), slot, "height"));
            }

            ControlSignalTarget target = Target("Showcase Control Target", graph, routes.ToArray());
            ControlInputs inputs = target.gameObject.AddComponent<ControlInputs>();
            inputs.Define(NudgeEvent, ControlSignalKind.Event, ControlValueTypeOption.Vector3);
            inputs.SetTarget(target);
            SerializedEntryValue(inputs, new Vector4(0, 1.5f, 0, 0));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }

        private static void SerializedEntryValue(ControlInputs inputs, Vector4 value)
        {
            var serialized = new SerializedObject(inputs);
            serialized.FindProperty("entries").GetArrayElementAtIndex(0).FindPropertyRelative("value").vector4Value = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
