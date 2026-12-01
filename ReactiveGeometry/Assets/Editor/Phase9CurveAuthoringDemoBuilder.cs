using System;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Timeline.Experimental;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Sonosthesia.Editor
{
    public static class Phase9CurveAuthoringDemoBuilder
    {
        private const string Folder = "Assets/TestScenes/Phase9";
        private const string ScenePath =
            Folder + "/Phase9-CurveAuthoringComparison.unity";
        private const string GraphPath =
            Folder + "/Phase9-CurveIdentity.asset";
        private const string ObsoleteGraphPath =
            Folder + "/Phase9-CurveIdentity.controlgraphasset";
        private const string FixedTimelinePath =
            Folder + "/Phase9-FixedFieldCurves.playable";
        private const string DirectTimelinePath =
            Folder + "/Phase9-AnimationDirect.playable";
        private const string CoordinatedTimelinePath =
            Folder + "/Phase9-AnimationCoordinated.playable";
        private const string AnimationClipPath =
            Folder + "/Phase9-ParameterBank.anim";

        [MenuItem("Sonosthesia/Phase 9/Create Curve Authoring Comparison")]
        public static void Create()
        {
            Selection.activeObject = null;
            EnsureFolder();
            AssetDatabase.DeleteAsset(ObsoleteGraphPath);
            CompiledControlGraph graph = CreateGraph();
            AnimationClip animationClip = CreateAnimationClip();
            TimelineAsset fixedTimeline = CreateFixedTimeline();
            TimelineAsset directTimeline =
                CreateAnimationTimeline(animationClip, false);
            TimelineAsset coordinatedTimeline =
                CreateAnimationTimeline(animationClip, true);
            CreateScene(
                graph,
                fixedTimeline,
                directTimeline,
                coordinatedTimeline);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = fixedTimeline;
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

            var descriptors =
                new ControlSignalDescriptor[ControlCurveValues.ChannelCount];
            var operations =
                new ControlOperation[ControlCurveValues.ChannelCount];
            var outputs =
                new ControlGraphOutput[ControlCurveValues.ChannelCount];
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                string signalName = SignalName(channel);
                descriptors[channel] = new ControlSignalDescriptor
                {
                    Name = signalName,
                    Type = ControlSignalType.Continuous
                };
                operations[channel] = new ControlOperation
                {
                    Kind = ControlOperationKind.ContinuousSource,
                    OutputType = ControlSignalType.Continuous,
                    InputA = -1,
                    InputB = -1,
                    InputC = -1,
                    InputD = -1,
                    SourceIndex = channel
                };
                outputs[channel] = new ControlGraphOutput
                {
                    Name = "output." + signalName,
                    Id = ControlSignalId.FromString(
                        "output." + signalName).Value,
                    OperationIndex = channel,
                    Type = ControlSignalType.Continuous
                };
            }

            graph.Configure(
                new ControlSignalProfile(
                    "Phase 9 Curve Comparison",
                    descriptors,
                    Array.Empty<ControlSignalDescriptor>()),
                operations,
                outputs,
                0,
                0);
            EditorUtility.SetDirty(graph);
            return graph;
        }

        private static AnimationClip CreateAnimationClip()
        {
            AnimationClip clip =
                AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimationClipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = "Phase 9 Parameter Curves" };
                AssetDatabase.CreateAsset(clip, AnimationClipPath);
            }
            clip.ClearCurves();
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                clip.SetCurve(
                    "",
                    typeof(ControlCurveParameterBank),
                    $"channel{channel:00}",
                    AnimationCurve.EaseInOut(
                        0,
                        channel * 0.05f,
                        8,
                        1f + channel * 0.05f));
            }
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static TimelineAsset CreateFixedTimeline()
        {
            TimelineAsset timeline = LoadOrCreateTimeline(FixedTimelinePath);
            ClearTracks(timeline);
            FixedControlCurveTrack track =
                timeline.CreateTrack<FixedControlCurveTrack>(
                    null,
                    "Fixed 16-Field Curves");
            TimelineClip clip =
                track.CreateClip<FixedControlCurvePlayableAsset>();
            clip.displayName = "All Control Variables";
            clip.start = 0;
            clip.duration = 8;
            var asset = clip.asset as FixedControlCurvePlayableAsset;
            asset.Configure(CreateBindings());
            clip.CreateCurves("Fixed Control Values");
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                AnimationUtility.SetEditorCurve(
                    clip.curves,
                    EditorCurveBinding.FloatCurve(
                        "",
                        typeof(FixedControlCurvePlayableAsset),
                        $"template.channel{channel:00}"),
                    AnimationCurve.EaseInOut(
                        0,
                        channel * 0.05f,
                        8,
                        1f + channel * 0.05f));
            }
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static TimelineAsset CreateAnimationTimeline(
            AnimationClip animationClip,
            bool coordinated)
        {
            TimelineAsset timeline = LoadOrCreateTimeline(
                coordinated ? CoordinatedTimelinePath : DirectTimelinePath);
            ClearTracks(timeline);
            AnimationTrack animationTrack =
                timeline.CreateTrack<AnimationTrack>(
                    null,
                    "Parameter Bank Animation");
            TimelineClip animationTimelineClip =
                animationTrack.CreateClip(animationClip);
            animationTimelineClip.displayName = "16 Named Parameters";
            animationTimelineClip.duration = 8;
            if (coordinated)
            {
                ControlCurveParameterTrack submissionTrack =
                    timeline.CreateTrack<ControlCurveParameterTrack>(
                    null,
                    "Submit to ControlSignalTarget");
                TimelineClip submissionClip =
                    submissionTrack.CreateClip<
                        ControlCurveParameterPlayableAsset>();
                submissionClip.displayName = "Submit Animated Values";
                submissionClip.start = 0;
                submissionClip.duration = 8;
                (submissionClip.asset as ControlCurveParameterPlayableAsset)
                    .Configure(8);
            }
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(
            CompiledControlGraph graph,
            TimelineAsset fixedTimeline,
            TimelineAsset directTimeline,
            TimelineAsset coordinatedTimeline)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);

            CreateFixedTarget(graph, fixedTimeline);
            CreateAnimationTarget(
                "Phase 9 Direct Animation Bank",
                graph,
                directTimeline,
                true);
            CreateAnimationTarget(
                "Phase 9 Coordinated Animation Bank",
                graph,
                coordinatedTimeline,
                false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void CreateFixedTarget(
            CompiledControlGraph graph,
            TimelineAsset timeline)
        {
            var targetObject = new GameObject("Phase 9 Fixed Curves");
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            target.BindGraph(graph);
            PlayableDirector director =
                targetObject.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.Loop;
            BindOutputs(director, target);
        }

        private static void CreateAnimationTarget(
            string name,
            CompiledControlGraph graph,
            TimelineAsset timeline,
            bool autoSubmit)
        {
            var targetObject = new GameObject(name);
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            ControlCurveParameterBank bank =
                targetObject.AddComponent<ControlCurveParameterBank>();
            Animator animator = targetObject.AddComponent<Animator>();
            PlayableDirector director =
                targetObject.AddComponent<PlayableDirector>();
            target.BindGraph(graph);
            bank.Configure(CreateBindings(), target, autoSubmit, director);
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.Loop;
            foreach (TrackAsset track in timeline.GetRootTracks())
            {
                if (track is AnimationTrack)
                    director.SetGenericBinding(track, animator);
                else if (track is ControlCurveParameterTrack)
                    director.SetGenericBinding(track, target);
            }
        }

        private static ControlCurveBinding[] CreateBindings()
        {
            var bindings =
                new ControlCurveBinding[ControlCurveValues.ChannelCount];
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                bindings[channel] = new ControlCurveBinding(
                    channel,
                    SignalName(channel),
                    channel * 0.05f);
            }
            return bindings;
        }

        private static string SignalName(int channel) =>
            $"phase9.channel{channel:00}";

        private static TimelineAsset LoadOrCreateTimeline(string path)
        {
            TimelineAsset timeline =
                AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (timeline == null)
            {
                timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, path);
            }
            return timeline;
        }

        private static void ClearTracks(TimelineAsset timeline)
        {
            foreach (TrackAsset track in timeline.GetRootTracks())
                timeline.DeleteTrack(track);
        }

        private static void BindOutputs(
            PlayableDirector director,
            ControlSignalTarget target)
        {
            TimelineAsset timeline = director.playableAsset as TimelineAsset;
            foreach (PlayableBinding output in timeline.outputs)
                director.SetGenericBinding(output.sourceObject, target);
        }
    }
}
