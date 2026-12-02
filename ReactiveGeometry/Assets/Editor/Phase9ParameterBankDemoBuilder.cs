using System;
using System.Linq;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Sonosthesia.Signals.Timeline;

namespace Sonosthesia.Editor
{
    public static class Phase9ParameterBankDemoBuilder
    {
        private const string Folder = "Assets/TestScenes/Phase9";
        private const string ScenePath =
            Folder + "/Phase9-ParameterBankCubeHeights.unity";
        private const string GraphPath =
            Folder + "/Phase9-ParameterBankCubeGraph.controlgraph";
        private const string TimelinePath =
            Folder + "/Phase9-ParameterBankTimeline.playable";
        private const string AnimationClipPath =
            Folder + "/Phase9-ParameterBankCubeCurves.anim";
        private const int CubeCount = 4;
        private const float Duration = 8f;

        [MenuItem("Sonosthesia/Phase 9/Create Parameter Bank Cube Demo")]
        public static void Create()
        {
            Selection.activeObject = null;
            EnsureFolder();
            CompiledControlGraph graph = CreateGraph();
            AnimationClip curves = CreateCurves();
            TimelineAsset timeline = CreateTimeline(curves);
            CreateScene(graph, timeline);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = timeline;
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/TestScenes", "Phase9");
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph =
                GraphDatabase.LoadGraph<ControlSignalGraph>(GraphPath)
                ?? GraphDatabase.CreateGraph<ControlSignalGraph>(GraphPath);
            graph.UndoBeginRecordGraph("Build Phase 9 ParameterBank graph");
            foreach (INode node in graph.GetNodes().ToArray())
                graph.RemoveNode(node);

            for (int index = 0; index < CubeCount; index++)
            {
                float y = index * 180f;
                var input = new ContinuousSignalInputNode
                {
                    Position = new Vector2(0, y)
                };
                var remap = new RemapNode
                {
                    Position = new Vector2(280, y)
                };
                var smooth = new SmoothstepNode
                {
                    Position = new Vector2(560, y)
                };
                var output = new FloatControlOutputNode
                {
                    Position = new Vector2(840, y)
                };
                graph.AddNode(input);
                graph.AddNode(remap);
                graph.AddNode(smooth);
                graph.AddNode(output);

                input.GetNodeOptionByName("Signal")
                    .TrySetValue(SignalName(index));
                remap.GetNodeOptionByName("Input Min").TrySetValue(0f);
                remap.GetNodeOptionByName("Input Max").TrySetValue(1f);
                remap.GetNodeOptionByName("Output Min").TrySetValue(0f);
                remap.GetNodeOptionByName("Output Max").TrySetValue(1f);
                smooth.GetNodeOptionByName("Minimum").TrySetValue(0f);
                smooth.GetNodeOptionByName("Maximum").TrySetValue(1f);
                output.GetNodeOptionByName("Name")
                    .TrySetValue($"cube.{index}.height");

                graph.Connect(
                    input.GetOutputPortByName("Value"),
                    remap.GetInputPortByName("A"));
                graph.Connect(
                    remap.GetOutputPortByName("Value"),
                    smooth.GetInputPortByName("A"));
                graph.Connect(
                    smooth.GetOutputPortByName("Value"),
                    output.GetInputPortByName("Value"));
            }

            GraphDatabase.SaveGraph(graph);
            graph.UndoEndRecordGraph();
            AssetDatabase.ImportAsset(
                GraphPath,
                ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadMainAssetAtPath(
                GraphPath) as CompiledControlGraph;
        }

        private static AnimationClip CreateCurves()
        {
            AnimationClip clip =
                AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimationClipPath);
            if (clip == null)
            {
                clip = new AnimationClip
                {
                    name = "Phase 9 Parameter Bank Curves",
                    legacy = false
                };
                AssetDatabase.CreateAsset(clip, AnimationClipPath);
            }
            clip.ClearCurves();
            for (int channel = 1; channel <= CubeCount; channel++)
            {
                clip.SetCurve(
                    "",
                    typeof(ParameterBank),
                    $"channel{channel:00}",
                    WaveCurve(channel * 0.4f));
            }
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static TimelineAsset CreateTimeline(AnimationClip curves)
        {
            TimelineAsset timeline =
                AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (timeline == null)
            {
                timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, TimelinePath);
            }
            foreach (TrackAsset existingTrack in timeline.GetRootTracks())
                timeline.DeleteTrack(existingTrack);

            AnimationTrack track =
                timeline.CreateTrack<AnimationTrack>(
                    null,
                    "Parameter Bank Curves");
            TimelineClip clip = track.CreateClip(curves);
            clip.displayName = "Four Parameter Channels";
            clip.start = 0;
            clip.duration = Duration;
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
            floor.transform.localScale = new Vector3(9f, 0.2f, 3f);

            var targetObject = new GameObject("Parameter Bank Control Target");
            ParameterBank bank = targetObject.AddComponent<ParameterBank>();
            Animator animator = targetObject.AddComponent<Animator>();
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            target.BindGraph(graph);
            target.SetParameterBank(bank);
            target.SetParameterBindings(CreateBindings());

            var routes = new ControlRouteBinding[CubeCount];
            for (int index = 0; index < CubeCount; index++)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"Cube {index + 1}";
                cube.transform.position =
                    new Vector3((index - 1.5f) * 1.8f, 0.5f, 0);
                TransformHeightControlSlot slot =
                    cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform);
                var route = new ControlRouteBinding();
                route.Configure(
                    $"cube.{index}.height",
                    slot,
                    "height",
                    2.4f + index * 0.2f);
                routes[index] = route;
            }
            target.SetRoutes(routes);

            var directorObject = new GameObject("Phase 9 Parameter Timeline");
            PlayableDirector director =
                directorObject.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;
            director.extrapolationMode = DirectorWrapMode.Loop;
            foreach (TrackAsset timelineTrack in timeline.GetRootTracks())
                director.SetGenericBinding(timelineTrack, animator);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static ParameterBinding[] CreateBindings()
        {
            var bindings = new ParameterBinding[CubeCount];
            for (int index = 0; index < CubeCount; index++)
            {
                bindings[index] = new ParameterBinding(
                    index + 1,
                    SignalName(index));
            }
            return bindings;
        }

        private static AnimationCurve WaveCurve(float phase)
        {
            var curve = new AnimationCurve(
                new Keyframe(0, 0.5f + Mathf.Sin(phase) * 0.5f),
                new Keyframe(2, 0.5f + Mathf.Sin(phase + 1.57f) * 0.5f),
                new Keyframe(4, 0.5f + Mathf.Sin(phase + 3.14f) * 0.5f),
                new Keyframe(6, 0.5f + Mathf.Sin(phase + 4.71f) * 0.5f),
                new Keyframe(8, 0.5f + Mathf.Sin(phase) * 0.5f));
            for (int index = 0; index < curve.length; index++)
                curve.SmoothTangents(index, 0f);
            return curve;
        }

        private static string SignalName(int index) =>
            $"manual.cube{index:00}";
    }
}
