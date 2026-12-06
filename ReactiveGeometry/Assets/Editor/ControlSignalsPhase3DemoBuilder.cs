using System.Collections.Generic;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// Control Signals Phase 3: named Timeline control curves (cube.a..d) on one
    /// clip plus an overlapping clip for two of them drive four cube heights; a
    /// <see cref="ControlInputs"/> component drives a fifth cube from the
    /// Inspector or code. Replaces the old Phase9 ParameterBank and curve scenes.
    /// </summary>
    public static class ControlSignalsPhase3DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase3";
        private const string ScenePath = Folder + "/CurveCubeHeights.unity";
        private const string GraphPath = Folder + "/CurveCubeHeights.controlgraph";
        private const string TimelinePath = Folder + "/CurveCubeHeights.playable";
        private const float Duration = 10f;

        public static readonly string[] Channels = { "cube.a", "cube.b", "cube.c", "cube.d" };
        public const string InspectorChannel = "cube.e";

        public static string HeightOutput(string channel) => "height." + channel.Substring(channel.LastIndexOf('.') + 1);

        [MenuItem(MenuRoot + "Phase 3/Create Curve Cube Heights Demo")]
        public static void Create()
        {
            EnsureFolder(Folder);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = CreateTimeline();
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);
            var names = new List<string>(Channels) { InspectorChannel };
            for (int index = 0; index < names.Count; index++)
            {
                float y = index * 160;
                string channel = names[index];
                var input = Input(graph, 0, y, channel);
                var remap = Add<RemapNode>(graph, 260, y);
                SetPort(remap, "Out Min", 0.2f);
                SetPort(remap, "Out Max", 4f);
                var output = Output(graph, 760, y, HeightOutput(channel));
                if (channel == InspectorChannel)
                {
                    // Inspector edits are stepped; smooth them so the cube eases.
                    var smooth = Add<SmoothNode>(graph, 500, y, "Time", 0.15f);
                    Connect(graph, input, remap, "In");
                    Connect(graph, remap, smooth, "In");
                    Connect(graph, smooth, output, ControlOutputNode.ValuePort);
                }
                else
                {
                    Connect(graph, input, remap, "In");
                    Connect(graph, remap, output, ControlOutputNode.ValuePort);
                }
            }
            return Compile(graph, GraphPath);
        }

        private static TimelineAsset CreateTimeline()
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            ControlCurveTrack track = timeline.CreateTrack<ControlCurveTrack>(null, "Cube Curves");

            TimelineClip main = AddCurveClip(track, "Cubes", 0, 8);
            Channel(main, "cube.a", ControlValueTypeOption.Float, Curve(0, 0, 2, 1, 4, 0, 6, 1, 8, 0));
            Channel(main, "cube.b", ControlValueTypeOption.Float, Curve(0, 1, 4, 0, 8, 1));
            Channel(main, "cube.c", ControlValueTypeOption.Float, Curve(0, 0.2f, 1, 0.9f, 3, 0.1f, 5, 0.7f, 8, 0.3f));
            Channel(main, "cube.d", ControlValueTypeOption.Float, Curve(0, 0.5f, 8, 0.5f));

            // Overlaps the main clip from 6 to 8 s; only cube.a and cube.b are blended.
            TimelineClip accent = AddCurveClip(track, "Accent a+b", 6, 4);
            Channel(accent, "cube.a", ControlValueTypeOption.Float, Constant(4, 1f));
            Channel(accent, "cube.b", ControlValueTypeOption.Float, Curve(0, 0, 4, 1));

            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            Scene scene = NewScene(new Vector3(0, 3, -10), new Vector3(0, 1.5f, 0));

            var routes = new List<ControlRoute>();
            var names = new List<string>(Channels) { InspectorChannel };
            for (int index = 0; index < names.Count; index++)
            {
                GameObject cube = Primitive(PrimitiveType.Cube, $"Cube {names[index]}", new Vector3((index - 2) * 1.6f, 0, 0));
                TransformHeightControlSlot slot = cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform, 0.1f, 5f);
                routes.Add(new ControlRoute(HeightOutput(names[index]), slot, "height"));
            }

            ControlSignalTarget target = Target("Control Target", graph, routes.ToArray());
            ControlInputs inputs = target.gameObject.AddComponent<ControlInputs>();
            inputs.Define(InspectorChannel, ControlSignalKind.Continuous, ControlValueTypeOption.Float);
            inputs.Set(inputs.Resolve(InspectorChannel), 0.5f);
            inputs.SetTarget(target);
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }
    }
}
