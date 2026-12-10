using System;
using System.IO;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// Control Signals Phase 7: an XAS version 2 file played through requests.
    /// Section colours blend into the next section two bars early (the
    /// centrepiece), a kick envelope peaks on the hit, a ramp builds into
    /// each drop, and sixteenth notes strobe in the peak sections only.
    /// Every value is a function of the playhead, so scrubbing shows the same
    /// picture as playing. The scene tests hold the same names and numbers
    /// (<c>ControlSignalsPhase7SceneTests</c>): change both together.
    /// </summary>
    public static class ControlSignalsPhase7DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase7";
        private const string ScenePath = Folder + "/XasTimeAwareSignals.unity";
        private const string GraphPath = Folder + "/TimeAwareGraph.controlgraph";
        private const string TimelinePath = Folder + "/TimeAwareTimeline.playable";
        private const string MaterialPath = Folder + "/SectionColour.mat";
        /// <summary>The conformance fixture, copied so that it is an imported asset of the project.</summary>
        private const string AnalysisPath = Folder + "/Conformance.xas";
        private const string FixtureSource = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/conformance.xas";

        public const string ColourOutput = "section.colour";
        public const string KickOutput = "kick.height";
        public const string BuildOutput = "drop.height";
        public const string StrobeOutput = "strobe.height";
        public const string StepsOutput = "strobe.steps";
        public const string PeakOutput = "peak.active";

        public const float HeightLow = 0.1f;
        public const float HeightHigh = 3.6f;
        public const float BlendBars = 2f;

        /// <summary>One colour per section cluster of the fixture (A, B, C).</summary>
        public static readonly Color[] SectionColours =
        {
            new(0.9f, 0.25f, 0.15f, 1f), new(0.15f, 0.5f, 0.9f, 1f), new(0.25f, 0.8f, 0.35f, 1f)
        };

        [MenuItem(MenuRoot + "Phase 7/Create XAS Time-Aware Signals Demo")]
        public static void Create()
        {
            EnsureFolder(Folder);
            Xas2Analysis analysis = ImportFixture();
            CreateGraph(analysis);
            CreateTimeline(analysis);
            CreateScene();
        }

        private static Xas2Analysis ImportFixture()
        {
            File.Copy(Path.GetFullPath(FixtureSource), Path.GetFullPath(AnalysisPath), true);
            AssetDatabase.ImportAsset(AnalysisPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(AnalysisPath);
            if (analysis == null || !analysis.IsValid)
                throw new InvalidOperationException($"{AnalysisPath} did not import as an XAS version 2 analysis: {(analysis != null ? analysis.Error : "no asset")}");
            return analysis;
        }

        private static void CreateGraph(Xas2Analysis analysis)
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            // Names the file the graph is written against: a signal it lacks becomes an import warning.
            Add<Xas2ReferenceNode>(graph, Xas2ReferenceNode.AnalysisOption, analysis);

            // Section colours that blend early (worked example 5).
            var sections = Add<Xas2SegmentNode>(graph,
                Xas2EventNode.StreamOption, "structure.sections",
                Xas2SegmentNode.ValueOption, "cluster",
                Xas2SegmentNode.UnitOption, Xas2Unit.Bar);
            var current = Add<SelectNNode>(graph, ControlOpNode.TypeOption, ControlValueTypeOption.Color, ControlOpNode.CountOption, SectionColours.Length);
            var next = Add<SelectNNode>(graph, ControlOpNode.TypeOption, ControlValueTypeOption.Color, ControlOpNode.CountOption, SectionColours.Length);
            for (int index = 0; index < SectionColours.Length; index++)
            {
                var colour = Add<ColorConstantNode>(graph, ConstantNodeBase.ValueOption, SectionColours[index]);
                Connect(graph, colour, "Value", current, $"In {index}");
                Connect(graph, colour, "Value", next, $"In {index}");
            }
            Connect(graph, sections, Xas2SegmentNode.ValuePort, current, "Index");
            Connect(graph, sections, Xas2SegmentNode.NextValuePort, next, "Index");
            var early = Add<RampToNode>(graph);
            Connect(graph, sections, Xas2SegmentNode.RemainingPort, early, "Until");
            SetPort(early, "Length", BlendBars);
            var blend = Add<LerpNode>(graph, ControlOpNode.TypeOption, ControlValueTypeOption.Color);
            Connect(graph, current, "Out", blend, "A");
            Connect(graph, next, "Out", blend, "B");
            Connect(graph, early, "Out", blend, "T");
            var colourOutput = Output(graph, ColourOutput, ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            Connect(graph, blend, "Out", colourOutput, ControlOutputNode.ValuePort);

            // Kick punch that lands on the hit (worked example 1).
            var punch = Add<Xas2EnvelopeNode>(graph,
                Xas2EventNode.StreamOption, "drums.hits",
                Xas2EventNode.LabelOption, "kick",
                Xas2EnvelopeNode.AttackOption, "40 ms",
                Xas2EnvelopeNode.LeadOption, "40 ms",
                Xas2EnvelopeNode.DecayOption, "300 ms",
                Xas2EnvelopeNode.FallOption, Xas2Curve.EaseOut,
                Xas2EnvelopeNode.ScaleByOption, "velocity");
            ToHeight(graph, punch, Xas2EnvelopeNode.ValuePort, KickOutput);

            // Build into a drop (worked example 3).
            var build = Add<Xas2ApproachNode>(graph,
                Xas2EventNode.StreamOption, "structure.drops",
                Xas2ApproachNode.LengthOption, "4 bars",
                Xas2ApproachNode.CurveOption, Xas2Curve.EaseIn,
                Xas2ApproachNode.ReleaseOption, "1 beat");
            ToHeight(graph, build, Xas2ApproachNode.ValuePort, BuildOutput);

            // Sixteenth-note strobe in the peaks only (worked example 7).
            var time = Add<Xas2MusicalTimeNode>(graph);
            var grid = Add<GridTriggerNode>(graph);
            Connect(graph, time, Xas2MusicalTimeNode.BeatPositionPort, grid, "Position");
            SetPort(grid, "Division", 0.25f);
            var roles = Add<Xas2SegmentNode>(graph,
                Xas2EventNode.StreamOption, "structure.roles",
                Xas2EventNode.LabelOption, "peak");
            var gate = Add<EventGateNode>(graph);
            Connect(graph, grid, "Step", gate, "In");
            Connect(graph, roles, Xas2SegmentNode.ActivePort, gate, "Gate");
            var strobe = Add<EnvelopeNode>(graph,
                "Mode", ControlEnvelopeMode.Adsr,
                "Scale", ControlEnvelopeScale.None,
                "Attack", 0f,
                "Decay", 0.08f,
                "Sustain Level", 0f,
                "Sustain", 0f,
                "Release", 0f);
            Connect(graph, gate, "Out", strobe, "Trigger");
            ToHeight(graph, strobe, "Out", StrobeOutput);
            var steps = Output(graph, StepsOutput, ControlSignalKind.Event);
            Connect(graph, gate, "Out", steps, ControlOutputNode.ValuePort);
            var peak = Output(graph, PeakOutput);
            Connect(graph, roles, Xas2SegmentNode.ActivePort, peak, ControlOutputNode.ValuePort);

            Compile(graph, GraphPath);
        }

        /// <summary>A 0..1 response to a cube height.</summary>
        private static void ToHeight(ControlSignalGraph graph, INode source, string port, string name)
        {
            var remap = Add<RemapNode>(graph);
            SetPort(remap, "Out Min", HeightLow);
            SetPort(remap, "Out Max", HeightHigh);
            var output = Output(graph, name);
            Connect(graph, source, port, remap, "In");
            Connect(graph, remap, "Out", output, ControlOutputNode.ValuePort);
        }

        private static void CreateTimeline(Xas2Analysis analysis)
        {
            TimelineAsset timeline = NewTimeline(TimelinePath);
            Xas2Track track = timeline.CreateTrack<Xas2Track>(null, "XAS 2");
            TimelineClip clip = track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = analysis;
            clip.start = 0;
            clip.duration = analysis.Duration;
            clip.displayName = analysis.name;
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
        }

        private static void CreateScene()
        {
            Scene scene = NewScene(new Vector3(0, 3.5f, -9), new Vector3(0, 1.6f, 0));
            // Assets are loaded after the scene exists: creating a scene unloads what nothing refers to.
            var graph = AssetDatabase.LoadAssetAtPath<CompiledControlGraph>(GraphPath);
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);

            GameObject floor = Primitive(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 0));
            floor.transform.localScale = new Vector3(8f, 0.2f, 3f);

            GameObject backdrop = Primitive(PrimitiveType.Sphere, "Section Colour", new Vector3(0, 3.4f, 4f), 3f);
            var backdropRenderer = backdrop.GetComponent<MeshRenderer>();
            backdropRenderer.sharedMaterial = LitMaterial(MaterialPath, SectionColours[0]);
            UrpLitColorControlSlot colourSlot = backdrop.AddComponent<UrpLitColorControlSlot>();
            colourSlot.Configure(backdropRenderer);

            string[] outputs = { KickOutput, BuildOutput, StrobeOutput };
            string[] labels = { "Kick Punch", "Drop Build", "Peak Strobe" };
            var routes = new ControlRoute[outputs.Length + 1];
            routes[0] = new ControlRoute(ColourOutput, colourSlot, "material.color");
            for (int index = 0; index < outputs.Length; index++)
            {
                GameObject cube = Primitive(PrimitiveType.Cube, $"{labels[index]} Cube", new Vector3((index - 1) * 2f, 0, 0));
                TransformHeightControlSlot slot = cube.AddComponent<TransformHeightControlSlot>();
                slot.Configure(cube.transform, 0.1f, 5f);
                routes[index + 1] = new ControlRoute(outputs[index], slot, "height");
            }

            ControlSignalTarget target = Target("Time-Aware Control Target", graph, routes);
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }
    }
}
