using System.IO;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// Control Signals Phase 4: XAS peak events trigger envelopes (Max and Add
    /// overlap), a magnitude-payload envelope, and an RMS threshold-crossing
    /// envelope, each driving a cube height.
    /// </summary>
    public static class ControlSignalsPhase4DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase4";
        private const string ScenePath = Folder + "/PulseEnvelopeCube.unity";
        private const string GraphPath = Folder + "/PulseEnvelopeGraph.controlgraph";
        private const string TimelinePath = Folder + "/PulseEnvelopeTimeline.playable";
        private const string AnalysisPath = Folder + "/PulseEnvelopeXas.asset";
        private const string ShapePath = Folder + "/PulseEnvelopeShape.asset";
        public const string StreamingRelativePath = "ControlSignalsPhase4/PulseEnvelopes.xas";

        public const string MaxOutput = "height.max";
        public const string AddOutput = "height.add";
        public const string MagnitudeOutput = "height.magnitude";
        public const string ThresholdOutput = "height.threshold";
        public const float RmsThreshold = -32.5f;

        [MenuItem(MenuRoot + "Phase 4/Create Pulse Envelope Demo")]
        public static void Create()
        {
            EnsureFolder(Folder);
            XasAnalysisAsset analysis = CreateFixture(AnalysisPath, "Pulse Envelope Fixture");
            PulseEnvelopeShape shape = CreateShape();
            CompiledControlGraph graph = CreateGraph(shape);
            TimelineAsset timeline = NewTimeline(TimelinePath);
            AddXasClip(timeline, analysis, "Pulse Envelope XAS");
            EditorUtility.SetDirty(timeline);
            CreateScene(graph, timeline);
        }

        /// <summary>Writes the pulse fixture and returns an analysis asset for it (also used by Phase 5).</summary>
        public static XasAnalysisAsset CreateFixture(string analysisPath, string displayName)
        {
            string path = Path.Combine(Application.streamingAssetsPath, StreamingRelativePath);
            double duration = PulseEnvelopeXasWriter.Write(path);
            AssetDatabase.ImportAsset("Assets/StreamingAssets/" + StreamingRelativePath, ImportAssetOptions.ForceUpdate);
            return Analysis(analysisPath, StreamingRelativePath, displayName, duration);
        }

        private static PulseEnvelopeShape CreateShape()
        {
            PulseEnvelopeShape shape = LoadOrCreate<PulseEnvelopeShape>(ShapePath);
            shape.Configure(new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.08f, 1f),
                new Keyframe(0.35f, 0.55f),
                new Keyframe(1f, 0f)));
            EditorUtility.SetDirty(shape);
            return shape;
        }

        private static CompiledControlGraph CreateGraph(PulseEnvelopeShape shape)
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            var peak = Add<XasMainPeakNode>(graph, 0, 120);
            CurveBranch(graph, peak, shape, ControlEnvelopeOverlap.Max, MaxOutput, 0);
            CurveBranch(graph, peak, shape, ControlEnvelopeOverlap.Add, AddOutput, 200);

            // The magnitude event carries the peak magnitude instead of its strength.
            var magnitude = Add<XasMainPeakMagnitudeNode>(graph, 0, 440);
            CurveBranch(graph, magnitude, shape, ControlEnvelopeOverlap.Max, MagnitudeOutput, 400);

            var rms = Add<XasRmsNode>(graph, 0, 640);
            var crossing = Add<ThresholdCrossingNode>(graph, 240, 640,
                "Threshold", RmsThreshold,
                "Hysteresis", 1f,
                "Edge", ControlEdge.Rising,
                "Payload", ControlCrossingPayload.Fixed,
                "Fixed Value", 1f);
            var envelope = Add<EnvelopeNode>(graph, 500, 640,
                "Mode", ControlEnvelopeMode.Adsr,
                "Attack", 0.05f,
                "Decay", 0.3f,
                "Sustain Level", 0.6f,
                "Sustain", 0.6f,
                "Release", 0.8f);
            Connect(graph, rms, crossing, "In");
            Connect(graph, crossing, envelope, "Trigger");
            ToHeight(graph, envelope, ThresholdOutput, 640);

            return Compile(graph, GraphPath);
        }

        private static void CurveBranch(
            ControlSignalGraph graph, INode trigger, PulseEnvelopeShape shape,
            ControlEnvelopeOverlap overlap, string output, float y)
        {
            var envelope = Add<EnvelopeNode>(graph, 260, y,
                "Mode", ControlEnvelopeMode.CustomCurve,
                "Overlap", overlap,
                "Scale", ControlEnvelopeScale.Payload,
                "Duration", 0.8f,
                "Voices", 16,
                EnvelopeNode.ShapeOption, shape);
            Connect(graph, trigger, envelope, "Trigger");
            ToHeight(graph, envelope, output, y);
        }

        /// <summary>Envelope 0..1 to a height; replaces the old route gain of 3.5.</summary>
        private static void ToHeight(ControlSignalGraph graph, INode envelope, string name, float y)
        {
            var remap = Add<RemapNode>(graph, 560, y);
            SetPort(remap, "Out Min", 0.1f);
            SetPort(remap, "Out Max", 3.6f);
            var output = Output(graph, 800, y, name);
            Connect(graph, envelope, remap, "In");
            Connect(graph, remap, output, ControlOutputNode.ValuePort);
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            Scene scene = NewScene(new Vector3(0, 3.5f, -9), new Vector3(0, 1, 0));
            GameObject floor = Primitive(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 0));
            floor.transform.localScale = new Vector3(8f, 0.2f, 3f);

            string[] outputs = { MaxOutput, AddOutput, MagnitudeOutput, ThresholdOutput };
            string[] labels = { "Max Overlap", "Add Overlap", "Magnitude Payload", "RMS Threshold" };
            var routes = new ControlRoute[outputs.Length];
            for (int index = 0; index < outputs.Length; index++)
            {
                GameObject cube = Primitive(PrimitiveType.Cube, $"{labels[index]} Cube", new Vector3((index - 1.5f) * 1.8f, 0, 0));
                TransformHeightControlSlot slot = cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform, 0.1f, 5f);
                routes[index] = new ControlRoute(outputs[index], slot, "height");
            }

            ControlSignalTarget target = Target("Pulse Envelope Control Target", graph, routes);
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }
    }
}
