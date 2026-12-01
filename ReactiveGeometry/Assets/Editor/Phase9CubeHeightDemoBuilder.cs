using System;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Timeline.Experimental;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Sonosthesia.Editor
{
    public static class Phase9CubeHeightDemoBuilder
    {
        private const string Folder = "Assets/TestScenes/Phase9";
        private const string ScenePath =
            Folder + "/Phase9-CubeHeights.unity";
        private const string GraphPath =
            Folder + "/Phase9-CubeHeightGraph.asset";
        private const string TimelinePath =
            Folder + "/Phase9-CubeHeightTimeline.playable";
        private const string AnimationClipPath =
            Folder + "/Phase9-CubeHeightCurves.anim";
        private const int CubeCount = 4;
        private const float Duration = 8f;

        [MenuItem("Sonosthesia/Phase 9/Create Cube Height Curve Demo")]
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
            CompiledControlGraph graph =
                AssetDatabase.LoadAssetAtPath<CompiledControlGraph>(GraphPath);
            if (graph == null)
            {
                graph = ScriptableObject.CreateInstance<CompiledControlGraph>();
                AssetDatabase.CreateAsset(graph, GraphPath);
            }

            var descriptors = new ControlSignalDescriptor[CubeCount];
            var operations = new ControlOperation[CubeCount * 3];
            var outputs = new ControlGraphOutput[CubeCount];
            for (int index = 0; index < CubeCount; index++)
            {
                string signalName = SignalName(index);
                descriptors[index] = new ControlSignalDescriptor
                {
                    Name = signalName,
                    Type = ControlSignalType.Continuous
                };

                int source = index * 3;
                int remap = source + 1;
                int smooth = source + 2;
                operations[source] = new ControlOperation
                {
                    Kind = ControlOperationKind.ContinuousSource,
                    OutputType = ControlSignalType.Continuous,
                    InputA = -1,
                    InputB = -1,
                    InputC = -1,
                    InputD = -1,
                    SourceIndex = index
                };
                operations[remap] = new ControlOperation
                {
                    Kind = ControlOperationKind.Remap,
                    OutputType = ControlSignalType.Continuous,
                    InputA = source,
                    InputB = -1,
                    InputC = -1,
                    InputD = -1,
                    ParameterA = 0f,
                    ParameterB = 1f,
                    ParameterC = 0.35f + index * 0.1f,
                    ParameterD = 2.2f + index * 0.35f
                };
                operations[smooth] = new ControlOperation
                {
                    Kind = ControlOperationKind.Smoothstep,
                    OutputType = ControlSignalType.Continuous,
                    InputA = remap,
                    InputB = -1,
                    InputC = -1,
                    InputD = -1,
                    ParameterA = 0.15f,
                    ParameterB = 3.25f
                };
                string outputName = $"cube.{index}.height";
                outputs[index] = new ControlGraphOutput
                {
                    Name = outputName,
                    Id = ControlSignalId.FromString(outputName).Value,
                    OperationIndex = smooth,
                    Type = ControlSignalType.Continuous
                };
            }

            graph.Configure(
                new ControlSignalProfile(
                    "Phase 9 Cube Height Controls",
                    descriptors,
                    Array.Empty<ControlSignalDescriptor>()),
                operations,
                outputs,
                0,
                0);
            EditorUtility.SetDirty(graph);
            return graph;
        }

        private static AnimationClip CreateCurves()
        {
            AnimationClip clip =
                AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimationClipPath);
            if (clip == null)
            {
                clip = new AnimationClip
                {
                    name = "Phase 9 Cube Height Curves",
                    legacy = false
                };
                AssetDatabase.CreateAsset(clip, AnimationClipPath);
            }
            clip.ClearCurves();
            clip.SetCurve(
                "",
                typeof(ControlCurveParameterBank),
                "channel00",
                AnimationCurve.EaseInOut(0, 0, 4, 1));
            clip.SetCurve(
                "",
                typeof(ControlCurveParameterBank),
                "channel01",
                OffsetCurve(0.2f));
            clip.SetCurve(
                "",
                typeof(ControlCurveParameterBank),
                "channel02",
                WaveCurve(1));
            clip.SetCurve(
                "",
                typeof(ControlCurveParameterBank),
                "channel03",
                WaveCurve(0.5f));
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
                    "Cube Height Manual Curves");
            TimelineClip clip = track.CreateClip(curves);
            clip.displayName = "Four Cubes";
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
            cameraObject.transform.position = new Vector3(0, 3.5f, -8);
            cameraObject.transform.rotation =
                Quaternion.Euler(18f, 0f, 0f);
            cameraObject.AddComponent<Camera>();

            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation =
                Quaternion.Euler(45f, -30f, 0f);
            lightObject.AddComponent<Light>().type = LightType.Directional;

            GameObject floor = GameObject.CreatePrimitive(
                PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0, -0.1f, 0);
            floor.transform.localScale = new Vector3(9f, 0.2f, 3f);

            var controlObject = new GameObject("Cube Height Control Target");
            ControlSignalTarget target =
                controlObject.AddComponent<ControlSignalTarget>();
            ControlCurveParameterBank bank =
                controlObject.AddComponent<ControlCurveParameterBank>();
            Animator animator = controlObject.AddComponent<Animator>();
            PlayableDirector director =
                controlObject.AddComponent<PlayableDirector>();
            target.BindGraph(graph);

            var routes = new ControlRouteBinding[CubeCount];
            for (int index = 0; index < CubeCount; index++)
            {
                GameObject cube = GameObject.CreatePrimitive(
                    PrimitiveType.Cube);
                cube.name = $"Cube {index + 1}";
                cube.transform.position =
                    new Vector3((index - 1.5f) * 1.8f, 0.5f, 0);
                cube.transform.localScale =
                    new Vector3(1f, 1f, 1f);
                TransformHeightControlSlot slot =
                    cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform);

                var binding = new ControlRouteBinding();
                binding.Configure(
                    $"cube.{index}.height",
                    slot,
                    "height");
                routes[index] = binding;
            }
            target.SetRoutes(routes);

            bank.Configure(CreateBindings(), target, true, director);
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.Loop;
            director.playOnAwake = true;
            foreach (PlayableBinding output in timeline.outputs)
                director.SetGenericBinding(output.sourceObject, animator);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static ControlCurveBinding[] CreateBindings()
        {
            var bindings = new ControlCurveBinding[CubeCount];
            for (int index = 0; index < CubeCount; index++)
            {
                bindings[index] = new ControlCurveBinding(
                    index,
                    SignalName(index));
            }
            return bindings;
        }

        private static AnimationCurve OffsetCurve(float offset)
        {
            var curve = new AnimationCurve(
                new Keyframe(offset, 0f),
                new Keyframe(2f + offset, 0.75f),
                new Keyframe(4f + offset, 0.25f),
                new Keyframe(6f + offset, 1f),
                new Keyframe(8f, 0f));
            Smooth(curve);
            return curve;
        }

        private static AnimationCurve WaveCurve(float phase)
        {
            var curve = new AnimationCurve(
                new Keyframe(0, 0.5f + Mathf.Sin(phase) * 0.5f),
                new Keyframe(2, 0.5f + Mathf.Sin(phase + 1.57f) * 0.5f),
                new Keyframe(4, 0.5f + Mathf.Sin(phase + 3.14f) * 0.5f),
                new Keyframe(6, 0.5f + Mathf.Sin(phase + 4.71f) * 0.5f),
                new Keyframe(8, 0.5f + Mathf.Sin(phase) * 0.5f));
            Smooth(curve);
            return curve;
        }

        private static void Smooth(AnimationCurve curve)
        {
            for (int index = 0; index < curve.length; index++)
            {
                curve.SmoothTangents(index, 0f);
            }
        }

        private static string SignalName(int index) =>
            $"manual.cube{index:00}";
    }
}
