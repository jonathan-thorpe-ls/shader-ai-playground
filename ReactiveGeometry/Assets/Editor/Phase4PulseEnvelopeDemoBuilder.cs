using System.IO;
using System.Linq;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Sonosthesia.Editor
{
    public static class Phase4PulseEnvelopeDemoBuilder
    {
        private const string Folder = "Assets/TestScenes/ControlSignalsPhase4";
        private const string ScenePath =
            Folder + "/PulseEnvelopeCube.unity";
        private const string GraphPath =
            Folder + "/PulseEnvelopeGraph.controlgraph";
        private const string TimelinePath =
            Folder + "/PulseEnvelopeTimeline.playable";
        private const string AnalysisPath =
            Folder + "/PulseEnvelopeXas.asset";
        private const string ShapePath =
            Folder + "/PulseEnvelopeShape.asset";
        private const string StreamingRelativePath =
            "ControlSignalsPhase4/PulseEnvelopes.xas";
        private const float Duration = 8f;

        [MenuItem(
            "Sonosthesia/Control Signals/Phase 4/Create Pulse Envelope Demo")]
        public static void Create()
        {
            Selection.activeObject = null;
            EnsureFolder();
            XasAnalysisAsset analysis = CreateAnalysisAsset();
            PulseEnvelopeShape shape = CreateShape();
            CompiledControlGraph graph = CreateGraph(shape);
            TimelineAsset timeline = CreateTimeline(analysis);
            CreateScene(graph, timeline);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = GetSceneAsset();
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(
                    "Assets/TestScenes/ControlSignalsPhase4"))
            {
                AssetDatabase.CreateFolder(
                    "Assets/TestScenes",
                    "ControlSignalsPhase4");
            }
        }

        private static XasAnalysisAsset CreateAnalysisAsset()
        {
            string path = Path.Combine(
                Application.streamingAssetsPath,
                StreamingRelativePath);
            double duration = PulseEnvelopeXasWriter.Write(path);
            AssetDatabase.Refresh();

            var analysis = AssetDatabase.LoadAssetAtPath<XasAnalysisAsset>(
                AnalysisPath);
            if (analysis == null)
            {
                analysis = ScriptableObject.CreateInstance<XasAnalysisAsset>();
                AssetDatabase.CreateAsset(analysis, AnalysisPath);
            }
            analysis.Configure(
                StreamingRelativePath,
                "Control Signals Phase 4 Pulse Fixture",
                duration);
            EditorUtility.SetDirty(analysis);
            return analysis;
        }

        private static PulseEnvelopeShape CreateShape()
        {
            var shape = AssetDatabase.LoadAssetAtPath<PulseEnvelopeShape>(
                ShapePath);
            if (shape == null)
            {
                shape = ScriptableObject.CreateInstance<PulseEnvelopeShape>();
                AssetDatabase.CreateAsset(shape, ShapePath);
            }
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
            ControlSignalGraph graph =
                GraphDatabase.LoadGraph<ControlSignalGraph>(GraphPath)
                ?? GraphDatabase.CreateGraph<ControlSignalGraph>(GraphPath);
            graph.UndoBeginRecordGraph("Build pulse envelope demo graph");
            foreach (INode node in graph.GetNodes().ToArray())
                graph.RemoveNode(node);

            var pulse = new XasMainPulseNode
            {
                Position = new Vector2(0, 120)
            };
            graph.AddNode(pulse);
            AddEnvelopeBranch(
                graph,
                pulse,
                shape,
                PulseEnvelopeOverlap.Max,
                "cube.max.height",
                0);
            AddEnvelopeBranch(
                graph,
                pulse,
                shape,
                PulseEnvelopeOverlap.Add,
                "cube.add.height",
                240);

            GraphDatabase.SaveGraph(graph);
            graph.UndoEndRecordGraph();
            AssetDatabase.ImportAsset(
                GraphPath,
                ImportAssetOptions.ForceSynchronousImport);
            var compiled = AssetDatabase.LoadMainAssetAtPath(GraphPath)
                as CompiledControlGraph;
            if (compiled == null)
                throw new System.InvalidOperationException(
                    "Pulse envelope graph did not compile.");
            return compiled;
        }

        private static void AddEnvelopeBranch(
            ControlSignalGraph graph,
            XasMainPulseNode pulse,
            PulseEnvelopeShape shape,
            PulseEnvelopeOverlap overlap,
            string outputName,
            float y)
        {
            var envelope = new PulseEnvelopeNode
            {
                Position = new Vector2(300, y)
            };
            var output = new FloatControlOutputNode
            {
                Position = new Vector2(650, y)
            };
            graph.AddNode(envelope);
            graph.AddNode(output);
            envelope.GetNodeOptionByName("Mode")
                .TrySetValue(PulseEnvelopeMode.CustomCurve);
            envelope.GetNodeOptionByName("Shape").TrySetValue(shape);
            envelope.GetNodeOptionByName("Duration").TrySetValue(0.8f);
            envelope.GetNodeOptionByName("Overlap").TrySetValue(overlap);
            envelope.GetNodeOptionByName("Scale")
                .TrySetValue(PulseEnvelopeScale.Strength);
            envelope.GetNodeOptionByName("Maximum Voices").TrySetValue(16);
            output.GetNodeOptionByName("Name").TrySetValue(outputName);
            graph.Connect(
                pulse.GetOutputPortByName("Value"),
                envelope.GetInputPortByName("A"));
            graph.Connect(
                envelope.GetOutputPortByName("Value"),
                output.GetInputPortByName("Value"));
        }

        private static TimelineAsset CreateTimeline(XasAnalysisAsset analysis)
        {
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(
                TimelinePath);
            if (timeline == null)
            {
                timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, TimelinePath);
            }
            foreach (TrackAsset track in timeline.GetRootTracks())
                timeline.DeleteTrack(track);

            XasTrack trackAsset = timeline.CreateTrack<XasTrack>(
                null,
                "Pulse Envelope XAS");
            TimelineClip clip = trackAsset.CreateClip<XasPlayableAsset>();
            clip.start = 0;
            clip.duration = Duration;
            clip.displayName = "Pulse Envelope Fixture";
            (clip.asset as XasPlayableAsset).Configure(analysis);
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(
            CompiledControlGraph graph,
            TimelineAsset timeline)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(
                new Vector3(0, 3.5f, -8),
                Quaternion.Euler(18f, 0f, 0f));
            cameraObject.AddComponent<Camera>();

            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation =
                Quaternion.Euler(45f, -30f, 0f);
            lightObject.AddComponent<Light>().type = LightType.Directional;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0, -0.1f, 0);
            floor.transform.localScale = new Vector3(6f, 0.2f, 3f);

            var targetObject = new GameObject("Pulse Envelope Control Target");
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            target.BindGraph(graph);

            var routes = new ControlRouteBinding[2];
            routes[0] = CreateCube(
                "Max Overlap",
                new Vector3(-1.4f, 0.05f, 0),
                "cube.max.height");
            routes[1] = CreateCube(
                "Add Overlap",
                new Vector3(1.4f, 0.05f, 0),
                "cube.add.height");
            target.SetRoutes(routes);

            var directorObject = new GameObject("Pulse Envelope Timeline");
            PlayableDirector director =
                directorObject.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.Loop;
            director.playOnAwake = true;
            foreach (TrackAsset track in timeline.GetRootTracks())
                director.SetGenericBinding(track, target);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static ControlRouteBinding CreateCube(
            string name,
            Vector3 position,
            string outputName)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = new Vector3(1f, 0.1f, 1f);
            TransformHeightControlSlot slot =
                cube.AddComponent<TransformHeightControlSlot>();
            slot.Configure(cube.transform, 0.1f, 5f);
            var route = new ControlRouteBinding();
            route.Configure(outputName, slot, "height", 3.5f);
            return route;
        }

        private static SceneAsset GetSceneAsset()
        {
            return AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        }
    }
}
