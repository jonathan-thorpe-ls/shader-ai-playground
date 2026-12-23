using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo
{
    /// <summary>What a scene's Play Mode test does after its first 30 frames.</summary>
    public enum DemoAction
    {
        /// <summary>Nothing: the scene moves by itself, or is meant to stay still.</summary>
        None,
        /// <summary>The Phase 2 controller's impulse, as the panel's <i>Impulse</i> button does.</summary>
        ControllerImpulse,
        /// <summary><c>TriggerImpulse</c> and <c>TriggerWave</c> on every <c>ImpulseWaveSource</c> of the scene.</summary>
        TriggerImpulseAndWave,
        /// <summary>
        /// Nothing is triggered: the scene's view has started its director on the demo track, from the
        /// director's initial time, and the test lets it play for <see cref="ReactiveGeometryDemoCatalogue.TrackSeconds"/>.
        /// </summary>
        PlayDemoTrack,
        /// <summary>
        /// Nothing is triggered: spheres touch the scene's membranes by themselves (Phase 8). After
        /// its frames the test reads each host's contact and wave counters once: strikes happened,
        /// the wave holds something, and nothing is invalid.
        /// </summary>
        ContactStrikes,
        /// <summary>
        /// Nothing is triggered: a script strikes the scene's waves from code over and over
        /// (Phase 9 <c>01_ShadingBench</c>). After <see cref="ReactiveGeometryDemoCatalogue.ContactSeconds"/>
        /// the test reads each host's wave once: it was struck, holds something, and nothing is invalid.
        /// </summary>
        WaveStrikes,
        /// <summary>
        /// Nothing is triggered: spheres or a probe touch the scene's membranes by themselves, and
        /// each touch is written to a channel and played as a note (Phase 9 <c>02</c> to <c>05</c>).
        /// The test checks what <see cref="ContactStrikes"/> checks, and the touches, streams and
        /// notes of <c>TouchSceneTests</c>.
        /// </summary>
        TouchNotes
    }

    /// <summary>One generating host of a scene and the geometry it must generate.</summary>
    public readonly struct DemoHost
    {
        public DemoHost(string objectName, int vertices, int triangles)
        {
            ObjectName = objectName;
            Vertices = vertices;
            Triangles = triangles;
        }

        public string ObjectName { get; }
        public int Vertices { get; }
        public int Triangles { get; }
    }

    /// <summary>
    /// One demo scene of the Reactive Geometry section and what its tests expect
    /// (Docs/ReactiveGeometry/Demos.md).
    /// </summary>
    public sealed class DemoScene
    {
        public DemoScene(string path, bool panel, DemoAction action, bool moves, params DemoHost[] hosts)
            : this(path, panel, action, moves, false, hosts)
        {
        }

        public DemoScene(string path, bool panel, DemoAction action, bool moves, bool needsDemoTrack, params DemoHost[] hosts)
        {
            Path = path;
            Panel = panel;
            Action = action;
            Moves = moves;
            NeedsDemoTrack = needsDemoTrack;
            Hosts = hosts;
        }

        /// <summary>Under <see cref="ReactiveGeometryDemoCatalogue.SceneRoot"/>, without extension: <c>Phase1/01_IcosphereGeneration</c>.</summary>
        public string Path { get; }
        public string AssetPath => $"{ReactiveGeometryDemoCatalogue.SceneRoot}/{Path}.unity";
        /// <summary>The phase folder: <c>Phase1</c>.</summary>
        public string Folder => Path.Substring(0, Path.IndexOf('/'));
        /// <summary>The scene has a UI Toolkit panel and a controller (Phase 1 to 3).</summary>
        public bool Panel { get; }
        public DemoAction Action { get; }
        /// <summary>The live positions leave the rest positions in Play Mode (after the action).</summary>
        public bool Moves { get; }
        public IReadOnlyList<DemoHost> Hosts { get; }
        /// <summary>
        /// The scene plays the Control Signals demo track, which git ignores: without it, at
        /// <see cref="ReactiveGeometryDemoCatalogue.DemoTrackAnalysisPath"/>, its tests are ignored.
        /// </summary>
        public bool NeedsDemoTrack { get; }

        public override string ToString() => Path;
    }

    /// <summary>
    /// The demo scenes of the section, the one place that names their folder (the repository
    /// rule: builders and tests name a section's folder in one constant), and what their scene
    /// tests expect (Phase 7, M6).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryDemoCatalogue
    {
        public const string SceneRoot = "Assets/Scenes/ReactiveGeometry";

        /// <summary>
        /// The analysis of the demo track imported by the Control Signals menu <i>Phase 9 > Import
        /// Demo Track</i> (<c>Phase9DemoTrack.AnalysisPath</c>, which tests cannot reference). The
        /// Phase 7 scene plays it; git ignores it.
        /// </summary>
        public const string DemoTrackAnalysisPath = "Assets/Scenes/ControlSignals/Phase9/Track/DemoTrack.xas";

        /// <summary>How long the Play Mode test lets a <see cref="DemoAction.PlayDemoTrack"/> scene play, in seconds.</summary>
        public const float TrackSeconds = 5f;

        private const int Sphere4Vertices = 162;
        private const int Sphere4Triangles = 320;
        // Phase2/02 is built at frequency 2 (D11): 10 × 2² + 2 vertices, 20 × 2² triangles.

        /// <summary>
        /// The panel elements each phase's controller looks up by name when it binds, with the
        /// type it asks for. The Edit Mode scene test finds them in the panel's tree; the Play
        /// Mode test checks that the controller bound.
        /// </summary>
        public static IReadOnlyList<(string Name, Type Type)> PanelElements(string phaseFolder) => phaseFolder switch
        {
            "Phase1" => Phase1Elements,
            "Phase2" => Phase2Elements,
            "Phase3" => Phase3Elements,
            _ => Array.Empty<(string, Type)>()
        };

        private static readonly (string, Type)[] Phase1Elements =
        {
            ("sceneTitle", typeof(Label)), ("sceneSubtitle", typeof(Label)), ("diagnostics", typeof(Label)),
            ("frequencySlider", typeof(SliderInt)), ("radiusSlider", typeof(Slider)),
            ("frequencyValue", typeof(Label)), ("radiusValue", typeof(Label)),
            ("regenerateButton", typeof(Button)), ("baseButton", typeof(Button)), ("mediumButton", typeof(Button)),
            ("highButton", typeof(Button)), ("stressButton", typeof(Button))
        };

        private static readonly (string, Type)[] Phase2Elements =
        {
            ("sceneTitle", typeof(Label)), ("sceneSubtitle", typeof(Label)), ("diagnostics", typeof(Label)),
            ("pauseButton", typeof(Button)), ("densitySlider", typeof(SliderInt)), ("densityValue", typeof(Label)),
            ("stiffnessSlider", typeof(Slider)), ("restoringStiffnessSlider", typeof(Slider)),
            ("dampingSlider", typeof(Slider)),
            ("impulseButton", typeof(Button)), ("resetButton", typeof(Button)), ("singleStepButton", typeof(Button)),
            ("regenerateButton", typeof(Button)), ("gentleButton", typeof(Button)), ("nominalButton", typeof(Button)),
            ("maximumButton", typeof(Button))
        };

        private static readonly (string, Type)[] Phase3Elements =
        {
            ("root", typeof(VisualElement)), ("sceneTitle", typeof(Label)), ("sceneSubtitle", typeof(Label)),
            ("densitySlider", typeof(SliderInt)), ("sourceSlider", typeof(SliderInt)),
            ("amplitudeSlider", typeof(Slider)), ("widthSlider", typeof(Slider)), ("pulseRateSlider", typeof(Slider)),
            ("directionalStrengthSlider", typeof(Slider)),
            ("fieldNoneButton", typeof(Button)), ("fieldPulseButton", typeof(Button)),
            ("fieldDirectionalButton", typeof(Button)), ("fieldCombinedButton", typeof(Button)),
            ("litButton", typeof(Button)), ("distanceButton", typeof(Button)), ("curvatureButton", typeof(Button)),
            ("wireframeToggle", typeof(Toggle)), ("verticesToggle", typeof(Toggle)), ("normalsToggle", typeof(Toggle)),
            ("diagnostics", typeof(Label)), ("inspection", typeof(Label)), ("pauseButton", typeof(Button)),
            ("applyButton", typeof(Button)), ("resetButton", typeof(Button)), ("inspectButton", typeof(Button))
        };

        /// <summary>Seconds a Phase 8 scene plays in its Play Mode test, so that spheres reach their membranes.</summary>
        public const float ContactSeconds = 3f;

        public static readonly DemoScene[] Scenes =
        {
            new("Phase1/01_IcosphereGeneration", true, DemoAction.None, false,
                new DemoHost("Icosphere - Icosphere generation", Sphere4Vertices, Sphere4Triangles)),
            new("Phase1/02_MetadataAndTopology", true, DemoAction.None, false,
                new DemoHost("Icosphere - Metadata and topology", Sphere4Vertices, Sphere4Triangles)),
            new("Phase1/03_DetailAndRegeneration", true, DemoAction.None, false,
                new DemoHost("Icosphere - Detail and regeneration", Sphere4Vertices, Sphere4Triangles)),
            new("Phase2/01_RestAndRecovery", true, DemoAction.ControllerImpulse, true,
                new DemoHost("Icosphere - Rest and Recovery", Sphere4Vertices, Sphere4Triangles)),
            new("Phase2/02_NeighbourPropagation", true, DemoAction.ControllerImpulse, true,
                new DemoHost("Icosphere - Neighbour Propagation", 42, 80)),
            new("Phase2/03_StabilityStress", true, DemoAction.None, true,
                new DemoHost("Icosphere - Stability Stress", Sphere4Vertices, Sphere4Triangles)),
            new("Phase3/01_GraphDistance", true, DemoAction.None, false,
                new DemoHost("Icosphere - Graph distance", Sphere4Vertices, Sphere4Triangles)),
            new("Phase3/02_FieldComposition", true, DemoAction.None, true,
                new DemoHost("Icosphere - Field composition", Sphere4Vertices, Sphere4Triangles)),
            new("Phase3/03_DebugInspection", true, DemoAction.None, true,
                new DemoHost("Icosphere - Debug inspection", Sphere4Vertices, Sphere4Triangles)),
            new("Phase4/01_ParametricGallery", false, DemoAction.None, false,
                new DemoHost("Plane", 153, 256),
                new DemoHost("Sine", 153, 256),
                new DemoHost("Saddle", 153, 256),
                new DemoHost("Twist", 153, 256),
                new DemoHost("Cylinder", 144, 256),
                new DemoHost("Torus", 128, 256),
                new DemoHost("Mobius", 144, 256)),
            new("Phase4/02_KnotAndFrames", false, DemoAction.None, false,
                new DemoHost("Torus Knot Tube", 1152, 2304)),
            new("Phase4/03_NoiseDeformation", false, DemoAction.None, true,
                new DemoHost("Noise Target Torus", 5000, 10000)),
            new("Phase4/04_ImpulseAndWaveSources", false, DemoAction.TriggerImpulseAndWave, true,
                new DemoHost("Impulse Wave Grid", 1681, 3200)),
            new("Phase5/01_PathAndVertexDeformers", false, DemoAction.None, true,
                new DemoHost("Phase 5 Knot", 768, 1536)),
            new("Phase5/02_SpatialDeformerSources", false, DemoAction.None, true,
                new DemoHost("Phase 5 Spatial Knot", 768, 1536)),
            new("Phase6/01_BranchGraphs", false, DemoAction.None, true,
                new DemoHost("Phase 6 Branch Graph", 6944, 13884)),
            new("Phase7/01_TreeAndMembraneOnTrack", false, DemoAction.PlayDemoTrack, true, true,
                new DemoHost("Track Tree", 6944, 13884),
                new DemoHost("Track Membrane", 1681, 3200)),
            new("Phase8/01_SphereSwarm", false, DemoAction.ContactStrikes, true,
                new DemoHost("Contact Membrane", 2562, 5120)),
            new("Phase8/02_TouchProperties", false, DemoAction.ContactStrikes, true,
                new DemoHost("Crisp Membrane", 1089, 2048),
                new DemoHost("Heavy Membrane", 1089, 2048),
                new DemoHost("Lasting Membrane", 1089, 2048)),
            new("Phase8/03_ContactAcrossSurfaces", false, DemoAction.ContactStrikes, true,
                new DemoHost("Contact Torus", 1728, 3456),
                new DemoHost("Contact Mobius", 1248, 2304),
                new DemoHost("Contact Sine", 1681, 3200),
                new DemoHost("Contact Cylinder", 1088, 2048)),
            new("Phase8/04_DrivenProbe", false, DemoAction.ContactStrikes, true,
                new DemoHost("Probe Membrane", 1681, 3200)),
            new("Phase9/01_ShadingBench", false, DemoAction.WaveStrikes, true,
                new DemoHost("Phase 8 Icosphere", 10242, 20480),
                new DemoHost("Remedied Icosphere", 10242, 20480),
                new DemoHost("Phase 8 Plane", 25929, 51200),
                new DemoHost("Remedied Plane", 25929, 51200),
                new DemoHost("Phase 8 Torus", 12800, 25600),
                new DemoHost("Remedied Torus", 12800, 25600)),
            new("Phase9/02_SwarmChimes", false, DemoAction.TouchNotes, true,
                new DemoHost("Chime Membrane", 10242, 20480)),
            new("Phase9/03_TouchPropertiesHeard", false, DemoAction.TouchNotes, true,
                new DemoHost("Crisp Membrane", 1089, 2048),
                new DemoHost("Heavy Membrane", 1089, 2048),
                new DemoHost("Lasting Membrane", 1089, 2048)),
            new("Phase9/04_ProbePad", false, DemoAction.TouchNotes, true,
                new DemoHost("Pad Membrane", 1681, 3200)),
            new("Phase9/05_DenseSwarm", false, DemoAction.TouchNotes, true,
                new DemoHost("Dense Membrane", 64002, 128000))
        };
    }
}
