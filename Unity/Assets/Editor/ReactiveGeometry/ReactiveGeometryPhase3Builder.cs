using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 3 scenes (fields, operators and debugging): one simulated icosphere with
    /// a <see cref="GeometryDebugOverlay"/>, the Phase 3 panel and
    /// <see cref="Phase3SceneController"/>, which runs in a different mode in each scene
    /// (Demos §5).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase3Builder
    {
        private const string Folder = "Phase3";
        private const string Uxml = SceneRoot + "/Phase3/Phase3Controls.uxml";
        private const string Menu = MenuRoot + "Phase 3/";

        /// <summary>Euler (50, -30, 0), as saved.</summary>
        private static readonly Quaternion LightRotation = new(0.408217937f, -0.234569728f, 0.109381661f, 0.8754261f);

        [MenuItem(Menu + "Create Graph Distance")]
        private static void GraphDistanceMenu() { if (ConfirmReplaceOpenScenes()) BuildGraphDistance(); }

        [MenuItem(Menu + "Create Field Composition")]
        private static void FieldCompositionMenu() { if (ConfirmReplaceOpenScenes()) BuildFieldComposition(); }

        [MenuItem(Menu + "Create Debug Inspection")]
        private static void DebugInspectionMenu() { if (ConfirmReplaceOpenScenes()) BuildDebugInspection(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildGraphDistance();
            BuildFieldComposition();
            BuildDebugInspection();
        }

        public static void BuildGraphDistance() => Build("01_GraphDistance", "Graph distance",
            "Choose a source and inspect normalised distance rings across the topology.",
            "GraphDistance", pulse: false, directionalStrength: 0f);

        public static void BuildFieldComposition() => Build("02_FieldComposition", "Field composition",
            "Combine a graph pulse with optional directional force through the shared solver.",
            "FieldComposition", pulse: true, directionalStrength: 0f);

        public static void BuildDebugInspection() => Build("03_DebugInspection", "Debug inspection",
            "Compare live deformation, graph metadata, curvature, and rest topology.",
            "DebugInspection", pulse: true, directionalStrength: 4f);

        /// <param name="mode">The controller's <c>SceneMode</c>, by name (the enum is private).</param>
        private static void Build(string file, string title, string subtitle, string mode,
            bool pulse, float directionalStrength)
        {
            Scene scene = NewScene();
            GameObject host = IcosphereRig($"Phase 3 - {title}", $"Icosphere - {title}",
                cameraDistance: 5.2f, LightRotation, frequency: 4, simulation: true, audioListener: true);
            host.AddComponent<GeometryDebugOverlay>();
            Panel(host, Uxml);
            var controller = host.AddComponent<Phase3SceneController>();
            Set(controller,
                ("sceneTitle", title),
                ("sceneSubtitle", subtitle),
                ("fieldSettings.fieldsEnabled", true),
                ("fieldSettings.graphSourceVertex", 20),
                ("fieldSettings.pulseEnabled", pulse),
                ("fieldSettings.pulseAmplitude", 24f),
                ("fieldSettings.pulseWidth", 0.16f),
                ("fieldSettings.pulseFrequency", 0.65f),
                ("fieldSettings.pulseWeight", 1f),
                ("fieldSettings.directionalEnabled", directionalStrength > 0f),
                ("fieldSettings.directionalStrength", directionalStrength),
                ("fieldSettings.directionalDirection", Vector3.up),
                ("fieldSettings.directionalWeight", 1f));
            SetEnumName(controller, "sceneMode", mode);
            host.SetActive(true);
            Save(scene, $"{Folder}/{file}");
        }
    }
}
