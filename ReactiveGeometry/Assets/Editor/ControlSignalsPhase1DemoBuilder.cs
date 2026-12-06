using Sonosthesia.ProcGeo;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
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
    /// Control Signals Phase 1: XAS RMS and Lows drive procedural mesh fields and
    /// stiffness; XAS main peaks fire impulses. Replaces the old Phase7 scene.
    /// </summary>
    public static class ControlSignalsPhase1DemoBuilder
    {
        private const string Folder = TestScenes + "/ControlSignalsPhase1";
        private const string ScenePath = Folder + "/XasProceduralMesh.unity";
        private const string GraphPath = Folder + "/XasProceduralMesh.controlgraph";
        private const string TimelinePath = Folder + "/XasProceduralMesh.playable";
        private const string AnalysisPath = Folder + "/Synthetic-Xas.asset";
        private const string StreamingRelativePath = "ControlSignalsPhase1/Synthetic.xas";
        private const double Duration = 187.0 * 512.0 / 48000.0;

        [MenuItem(MenuRoot + "Phase 1/Create XAS Procedural Mesh Demo")]
        public static void Create()
        {
            EnsureFolder(Folder);
            MoveIfPresent("Assets/StreamingAssets/Phase7/Synthetic.xas", "Assets/StreamingAssets/" + StreamingRelativePath);
            XasAnalysisAsset analysis = Analysis(AnalysisPath, StreamingRelativePath, "Synthetic XAS", Duration);
            CompiledControlGraph graph = CreateGraph();
            TimelineAsset timeline = NewTimeline(TimelinePath);
            AddXasClip(timeline, analysis);
            EditorUtility.SetDirty(timeline);
            CreateScene(graph, timeline);
        }

        private static CompiledControlGraph CreateGraph()
        {
            ControlSignalGraph graph = NewGraph(GraphPath);

            var rms = Add<XasRmsNode>(graph, 0, 0);
            var rmsRemap = Add<RemapNode>(graph, 260, 0);
            SetPort(rmsRemap, "In Min", -45f);
            SetPort(rmsRemap, "In Max", -15f);
            SetPort(rmsRemap, "Out Min", 1f);
            SetPort(rmsRemap, "Out Max", 18f);
            var amplitude = Output(graph, 560, 0, "procgeo.field.pulseAmplitude");
            Connect(graph, rms, rmsRemap, "In");
            Connect(graph, rmsRemap, amplitude, ControlOutputNode.ValuePort);

            // The old route gain of 3 now lives in the remap range (40..180 x 3).
            var lows = Add<XasLowsNode>(graph, 0, 200);
            var lowsRemap = Add<RemapNode>(graph, 260, 200);
            SetPort(lowsRemap, "In Min", -50f);
            SetPort(lowsRemap, "In Max", -15f);
            SetPort(lowsRemap, "Out Min", 120f);
            SetPort(lowsRemap, "Out Max", 540f);
            var envelope = Add<AttackReleaseNode>(graph, 560, 200, "Attack", 0.03f, "Release", 0.25f);
            var stiffness = Output(graph, 820, 200, "procgeo.simulation.stiffness");
            Connect(graph, lows, lowsRemap, "In");
            Connect(graph, lowsRemap, envelope, "In");
            Connect(graph, envelope, stiffness, ControlOutputNode.ValuePort);

            var peak = Add<XasMainPeakNode>(graph, 0, 400);
            var impulse = Output(graph, 560, 400, "procgeo.impulse.trigger", ControlSignalKind.Event);
            Connect(graph, peak, impulse, ControlOutputNode.ValuePort);

            return Compile(graph, GraphPath);
        }

        private static void CreateScene(CompiledControlGraph graph, TimelineAsset timeline)
        {
            Scene scene = NewScene(new Vector3(0, 1, -5), Vector3.zero);

            var geometry = new GameObject("Procedural Geometry");
            ProceduralMeshRenderer renderer = geometry.AddComponent<ProceduralMeshRenderer>();
            ImpulseWaveSource impulse = geometry.AddComponent<ImpulseWaveSource>();
            impulse.Configure(renderer);
            ProceduralMeshControlSlots slots = geometry.AddComponent<ProceduralMeshControlSlots>();
            slots.Configure(renderer, impulse);
            GeometryFieldSettings fieldSettings = renderer.FieldSettings;
            fieldSettings.fieldsEnabled = true;
            fieldSettings.pulseEnabled = true;
            renderer.SetFieldSettings(fieldSettings);

            ControlSignalTarget target = Target("XAS Control Target", graph,
                new ControlRoute("procgeo.field.pulseAmplitude", slots, "procgeo.field.pulseAmplitude"),
                new ControlRoute("procgeo.simulation.stiffness", slots, "procgeo.simulation.stiffness"),
                new ControlRoute("procgeo.impulse.trigger", slots, "procgeo.impulse.trigger"));
            Director("Timeline", timeline, target);

            Save(scene, ScenePath);
        }
    }
}
