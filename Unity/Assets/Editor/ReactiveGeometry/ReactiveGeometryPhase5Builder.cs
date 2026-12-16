using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 5 scenes (path deformation, Demos §7): a torus-knot tube of 64 × 12 bound
    /// to its path, with path and vertex deformers on the host (<c>01</c>) or on objects of their
    /// own (<c>02</c>). No panel. Camera, light and objects sit at the scene root, as saved; the
    /// value the saved files kept from before the rework is not written (D11).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase5Builder
    {
        private const string Folder = "Phase5";
        private const string Menu = MenuRoot + "Phase 5/";

        private static readonly Vector3 CameraPosition = new(0f, 2f, -5.5f);
        private static readonly Quaternion CameraRotation = new(0.173503f, 0f, 0f, 0.98483336f);

        /// <summary>Euler (50, -30, 0), as saved.</summary>
        private static readonly Quaternion LightRotation = new(0.408217937f, -0.234569728f, 0.109381661f, 0.8754261f);

        [MenuItem(Menu + "Create Path And Vertex Deformers")]
        private static void PathAndVertexDeformersMenu() { if (ConfirmReplaceOpenScenes()) BuildPathAndVertexDeformers(); }

        [MenuItem(Menu + "Create Spatial Deformer Sources")]
        private static void SpatialDeformerSourcesMenu() { if (ConfirmReplaceOpenScenes()) BuildSpatialDeformerSources(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildPathAndVertexDeformers();
            BuildSpatialDeformerSources();
        }

        /// <summary>Bend, wave and normal offset, all on the host and acting on the whole knot.</summary>
        public static void BuildPathAndVertexDeformers()
        {
            Scene scene = NewScene();
            Rig();
            ProceduralMeshRenderer host = Knot("Phase 5 Knot");
            GameObject knot = host.gameObject;
            Set(knot.AddComponent<PathBendDeformer>(), ("target", host));
            Set(knot.AddComponent<DynamicPathWaveDeformer>(), ("target", host));
            Set(knot.AddComponent<VertexNormalOffsetDeformer>(), ("target", host), ("amplitude", 0.06f));
            knot.SetActive(true);
            Save(scene, $"{Folder}/01_PathAndVertexDeformers");
        }

        /// <summary>Four deformers on objects of their own, each acting within its falloff.</summary>
        public static void BuildSpatialDeformerSources()
        {
            Scene scene = NewScene();
            Rig();
            ProceduralMeshRenderer host = Knot("Phase 5 Spatial Knot");
            host.gameObject.SetActive(true);

            Set(Child(null, "Path Bend Source", new Vector3(-1.2f, 0.2f, 0f)).AddComponent<PathBendDeformer>(),
                ("target", host),
                ("angle", 45f),
                ("spatialSource.enabled", true),
                ("spatialSource.innerRadius", 0.35f),
                ("spatialSource.outerRadius", 1.6f));
            Set(Child(null, "Dynamic Path Wave Source", new Vector3(1.2f, 0.3f, 0f)).AddComponent<DynamicPathWaveDeformer>(),
                ("target", host),
                ("spatialSource.enabled", true),
                ("spatialSource.innerRadius", 0.25f),
                ("spatialSource.outerRadius", 1.8f));
            Set(Child(null, "Vertex Normal Source", new Vector3(0f, -0.8f, 1.2f)).AddComponent<VertexNormalOffsetDeformer>(),
                ("target", host),
                ("amplitude", 0.08f),
                ("spatialSource.enabled", true),
                ("spatialSource.innerRadius", 0.2f),
                ("spatialSource.outerRadius", 1.1f));
            Set(Child(null, "Path Noise Source", new Vector3(0f, 1f, -1f)).AddComponent<PathNoiseDeformer>(),
                ("target", host),
                ("amplitude", 0.12f));
            Save(scene, $"{Folder}/02_SpatialDeformerSources");
        }

        private static void Rig()
        {
            SceneCamera(CameraPosition, CameraRotation, audioListener: true);
            DirectionalLight(null, LightRotation, 1f);
        }

        /// <summary>
        /// The knot of both scenes at the origin: a (2, 3) torus knot of radius 1.4 and minor
        /// radius 0.45, swept as a tube of radius 0.16 with 64 × 12 segments. Returns it on an
        /// <b>inactive</b> object.
        /// </summary>
        private static ProceduralMeshRenderer Knot(string name)
        {
            GameObject gameObject = Child(null, name);
            gameObject.SetActive(false);
            var settings = new ParametricGeneratorSettings { type = ParametricGeometryType.TorusKnotTube };
            settings.settings.uSegments = 64;
            settings.settings.vSegments = 12;
            settings.settings.radius = 1.4f;
            settings.settings.minorRadius = 0.45f;
            settings.settings.tubeRadius = 0.16f;
            return Host(gameObject, settings);
        }
    }
}
