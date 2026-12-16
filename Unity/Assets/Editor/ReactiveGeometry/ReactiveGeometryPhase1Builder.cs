using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 1 scenes (generation): one icosphere at frequency 4, not simulated, with
    /// the Phase 1 panel and <see cref="Phase1SceneController"/> (Demos §3).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase1Builder
    {
        private const string Folder = "Phase1";
        private const string Uxml = SceneRoot + "/Phase1/Phase1Controls.uxml";
        private const string Menu = MenuRoot + "Phase 1/";

        /// <summary>Euler (50, -30, 0), as saved.</summary>
        private static readonly Quaternion LightRotation = new(0.408217937f, -0.234569728f, 0.109381661f, 0.8754261f);

        [MenuItem(Menu + "Create Icosphere Generation")]
        private static void IcosphereGenerationMenu() { if (ConfirmReplaceOpenScenes()) BuildIcosphereGeneration(); }

        [MenuItem(Menu + "Create Metadata And Topology")]
        private static void MetadataAndTopologyMenu() { if (ConfirmReplaceOpenScenes()) BuildMetadataAndTopology(); }

        [MenuItem(Menu + "Create Detail And Regeneration")]
        private static void DetailAndRegenerationMenu() { if (ConfirmReplaceOpenScenes()) BuildDetailAndRegeneration(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildIcosphereGeneration();
            BuildMetadataAndTopology();
            BuildDetailAndRegeneration();
        }

        public static void BuildIcosphereGeneration() => Build("01_IcosphereGeneration",
            "Icosphere generation",
            "Compare the geodesic base, medium, and high frequency generators.");

        public static void BuildMetadataAndTopology() => Build("02_MetadataAndTopology",
            "Metadata and topology",
            "Inspect deterministic counts for vertices, corners, edges, regions, and attributes.");

        public static void BuildDetailAndRegeneration() => Build("03_DetailAndRegeneration",
            "Detail and regeneration",
            "Stress repeated GPU regeneration and switch between all documented quality levels.");

        private static void Build(string file, string title, string subtitle)
        {
            Scene scene = NewScene();
            GameObject host = IcosphereRig($"Phase 1 - {title}", $"Icosphere - {title}",
                cameraDistance: 4.5f, LightRotation, frequency: 4, simulation: false, audioListener: true);
            Panel(host, Uxml);
            Set(host.AddComponent<Phase1SceneController>(),
                ("sceneTitle", title),
                ("sceneSubtitle", subtitle));
            host.SetActive(true);
            Save(scene, $"{Folder}/{file}");
        }
    }
}
