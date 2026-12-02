using System;
using System.Linq;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Timeline.Experimental;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Unity.GraphToolkit.Editor;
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
            Folder + "/Phase9-CubeHeightGraph.controlgraph";
        private const string ObsoleteGraphPath =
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
            AssetDatabase.DeleteAsset(ObsoleteGraphPath);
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
            graph.UndoBeginRecordGraph("Build Phase 9 cube height graph");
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

            AnimationTrack animationTrack =
                timeline.CreateTrack<AnimationTrack>(
                    null,
                    "Cube Height Manual Curves");
            TimelineClip animationClip = animationTrack.CreateClip(curves);
            animationClip.displayName = "Four Cubes";
            animationClip.start = 0;
            animationClip.duration = Duration;

            ControlCurveParameterTrack submissionTrack =
                timeline.CreateTrack<ControlCurveParameterTrack>(
                    null,
                    "Publish Manual Signals");
            TimelineClip submissionClip =
                submissionTrack.CreateClip<
                    ControlCurveParameterPlayableAsset>();
            submissionClip.displayName = "Publish Four Control Signals";
            submissionClip.start = 0;
            submissionClip.duration = Duration;
            (submissionClip.asset as ControlCurveParameterPlayableAsset)
                .Configure(Duration, "Phase9CubeHeightParameterBank");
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
                    "height",
                    2.4f + index * 0.2f);
                routes[index] = binding;
            }
            target.SetRoutes(routes);

            bank.Configure(CreateBindings(), target, false, director);
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.Loop;
            director.playOnAwake = true;
            foreach (TrackAsset timelineTrack in timeline.GetRootTracks())
            {
                if (timelineTrack is AnimationTrack)
                    director.SetGenericBinding(timelineTrack, animator);
                else if (timelineTrack is ControlCurveParameterTrack)
                {
                    director.SetGenericBinding(timelineTrack, target);
                    foreach (TimelineClip clip in timelineTrack.GetClips())
                    {
                        var asset =
                            clip.asset as ControlCurveParameterPlayableAsset;
                        director.SetReferenceValue(
                            asset.ParameterBankProperty,
                            bank);
                    }
                }
            }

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
