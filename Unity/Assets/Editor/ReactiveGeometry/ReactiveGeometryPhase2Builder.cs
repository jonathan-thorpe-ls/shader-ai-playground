using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 2 scenes (simulation): one simulated icosphere with the Phase 2 panel and
    /// <see cref="Phase2SceneController"/>, which holds the impulse (Demos §4).
    /// <c>02_NeighbourPropagation</c> is built at frequency 2, so that the propagation can be
    /// followed vertex by vertex (D11; it was saved at 4).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase2Builder
    {
        private const string Folder = "Phase2";
        private const string Uxml = SceneRoot + "/Phase2/Phase2Controls.uxml";
        private const string Menu = MenuRoot + "Phase 2/";

        /// <summary>Euler (45, -30, 0), as saved.</summary>
        private static readonly Quaternion LightRotation = new(0.369643837f, -0.239117622f, 0.09904577f, 0.892399132f);

        [MenuItem(Menu + "Create Rest And Recovery")]
        private static void RestAndRecoveryMenu() { if (ConfirmReplaceOpenScenes()) BuildRestAndRecovery(); }

        [MenuItem(Menu + "Create Neighbour Propagation")]
        private static void NeighbourPropagationMenu() { if (ConfirmReplaceOpenScenes()) BuildNeighbourPropagation(); }

        [MenuItem(Menu + "Create Stability Stress")]
        private static void StabilityStressMenu() { if (ConfirmReplaceOpenScenes()) BuildStabilityStress(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildRestAndRecovery();
            BuildNeighbourPropagation();
            BuildStabilityStress();
        }

        public static void BuildRestAndRecovery() => Build("01_RestAndRecovery", "Rest and Recovery",
            "Rest and recovery",
            "Apply one impulse, inspect the neighbour response, and verify a clean reset.",
            frequency: 4, impulseVertex: 0, impulseMagnitude: 8f, repeat: false,
            Phase2SceneController.Preset.Nominal);

        public static void BuildNeighbourPropagation() => Build("02_NeighbourPropagation", "Neighbour Propagation",
            "Neighbour propagation",
            "Use a coarse topology to watch one local impulse propagate through graph neighbours.",
            frequency: 2, impulseVertex: 20, impulseMagnitude: 6f, repeat: false,
            Phase2SceneController.Preset.Nominal);

        public static void BuildStabilityStress() => Build("03_StabilityStress", "Stability Stress",
            "Stability stress",
            "Exercise repeated impulses and compare gentle, nominal, and maximum presets.",
            frequency: 4, impulseVertex: 0, impulseMagnitude: 6f, repeat: true,
            Phase2SceneController.Preset.Maximum);

        private static void Build(
            string file, string name, string title, string subtitle, int frequency,
            int impulseVertex, float impulseMagnitude, bool repeat, Phase2SceneController.Preset preset)
        {
            Scene scene = NewScene();
            GameObject host = IcosphereRig($"Phase 2 - {name}", $"Icosphere - {name}",
                cameraDistance: 4.5f, LightRotation, frequency, simulation: true, audioListener: false);
            Panel(host, Uxml);
            var controller = host.AddComponent<Phase2SceneController>();
            // As saved: the controller comes before the panel it requires.
            ComponentUtility.MoveComponentUp(controller);
            Set(controller,
                ("impulseVertex", impulseVertex),
                ("impulseDirection", Vector3.up),
                ("impulseMagnitude", impulseMagnitude),
                ("repeatImpulses", repeat),
                ("repeatInterval", 0.75f),
                ("initialPreset", preset),
                ("sceneTitle", title),
                ("sceneSubtitle", subtitle));
            host.SetActive(true);
            Save(scene, $"{Folder}/{file}");
        }
    }
}
