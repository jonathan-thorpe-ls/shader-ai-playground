using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 6 scene (trees, Demos §8): a tree of the Medium preset with its path
    /// overlay, a turbulence deformer and an attractor. No panel. Objects first, then camera and
    /// light, at the scene root, as saved. The deformers are written under their present names
    /// and the value the saved file kept from before the rework is not written (D11).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase6Builder
    {
        private const string Folder = "Phase6";
        private const string Menu = MenuRoot + "Phase 6/";

        private static readonly Vector3 CameraPosition = new(7f, 4f, -8f);
        private static readonly Quaternion CameraRotation = new(0.08691821f, -0.3502072f, 0.0326582268f, 0.9320588f);
        private static readonly Quaternion LightRotation = new(0.3303661f, -0.24321036f, 0.08852133f, 0.9076734f);
        private static readonly Color TreeColour = new(0.2f, 0.55f, 0.32f, 1f);

        [MenuItem(Menu + "Create Branch Graphs")]
        private static void BranchGraphsMenu() { if (ConfirmReplaceOpenScenes()) BuildBranchGraphs(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll() => BuildBranchGraphs();

        /// <summary>21 branches (Medium preset), at most 64 branches and 512 path samples.</summary>
        public static void BuildBranchGraphs()
        {
            Scene scene = NewScene();

            GameObject tree = Child(null, "Phase 6 Branch Graph");
            tree.SetActive(false);
            BranchGenerationSettings branches = BranchTreePresets.Medium;
            branches.maximumBranches = 64;
            branches.maximumPathSamples = 512;
            ProceduralMeshRenderer host = Host(tree, new BranchTreeGeneratorSettings { settings = branches });
            Set(host, ("color", TreeColour));
            tree.AddComponent<PathDebugOverlay>();
            tree.SetActive(true);

            Set(Child(null, "Branch Turbulence").AddComponent<PathTurbulenceDeformer>(),
                ("target", host),
                ("spatialSource.outerRadius", 4f));
            Set(Child(null, "Branch Attractor", new Vector3(2f, 3f, 1f)).AddComponent<PathAttractorDeformer>(),
                ("target", host),
                ("spatialSource.outerRadius", 4f));

            SceneCamera(CameraPosition, CameraRotation, audioListener: true);
            DirectionalLight(null, LightRotation, 1f);
            Save(scene, $"{Folder}/01_BranchGraphs");
        }
    }
}
