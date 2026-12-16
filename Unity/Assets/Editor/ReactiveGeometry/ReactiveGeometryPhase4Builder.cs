using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 4 scenes (parametric surfaces and sources, Demos §6). They have no panel:
    /// the Inspector is the interface. Camera, light and objects sit at the scene root, as they
    /// were saved. D11: the knot gets a <see cref="PathDebugOverlay"/>, and the noise target is
    /// named for what it is, a torus.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase4Builder
    {
        private const string Folder = "Phase4";
        private const string Menu = MenuRoot + "Phase 4/";

        private static readonly Vector3 CameraPosition = new(4f, 4f, -7f);
        private static readonly Quaternion CameraRotation = new(0.220600858f, -0.249892712f, 0.05858374f, 0.94098717f);

        /// <summary>Euler (45, -30, 0), as saved.</summary>
        private static readonly Quaternion LightRotation = new(0.369643837f, -0.239117622f, 0.09904577f, 0.892399132f);

        private static readonly Vector3 SourceScale = new(0.2f, 0.2f, 0.2f);

        [MenuItem(Menu + "Create Parametric Gallery")]
        private static void ParametricGalleryMenu() { if (ConfirmReplaceOpenScenes()) BuildParametricGallery(); }

        [MenuItem(Menu + "Create Knot And Frames")]
        private static void KnotAndFramesMenu() { if (ConfirmReplaceOpenScenes()) BuildKnotAndFrames(); }

        [MenuItem(Menu + "Create Noise Deformation")]
        private static void NoiseDeformationMenu() { if (ConfirmReplaceOpenScenes()) BuildNoiseDeformation(); }

        [MenuItem(Menu + "Create Impulse And Wave Sources")]
        private static void ImpulseAndWaveSourcesMenu() { if (ConfirmReplaceOpenScenes()) BuildImpulseAndWaveSources(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildParametricGallery();
            BuildKnotAndFrames();
            BuildNoiseDeformation();
            BuildImpulseAndWaveSources();
        }

        /// <summary>Seven surfaces of 16 × 8, 3.5 apart: four in front, three behind.</summary>
        public static void BuildParametricGallery()
        {
            Scene scene = NewScene();
            Rig();
            (ParametricGeometryType Type, Vector3 Position)[] surfaces =
            {
                (ParametricGeometryType.Plane, new Vector3(0f, 0f, 0f)),
                (ParametricGeometryType.Sine, new Vector3(3.5f, 0f, 0f)),
                (ParametricGeometryType.Saddle, new Vector3(7f, 0f, 0f)),
                (ParametricGeometryType.Twist, new Vector3(10.5f, 0f, 0f)),
                (ParametricGeometryType.Cylinder, new Vector3(0f, 0f, 3.5f)),
                (ParametricGeometryType.Torus, new Vector3(3.5f, 0f, 3.5f)),
                (ParametricGeometryType.Mobius, new Vector3(7f, 0f, 3.5f)),
            };
            foreach ((ParametricGeometryType type, Vector3 position) in surfaces)
                ParametricHost(type.ToString(), position, type, 16, 8).gameObject.SetActive(true);
            Save(scene, $"{Folder}/01_ParametricGallery");
        }

        /// <summary>A (2, 3) torus-knot tube of 96 × 12, with its path overlay (D11).</summary>
        public static void BuildKnotAndFrames()
        {
            Scene scene = NewScene();
            Rig();
            ProceduralMeshRenderer host = ParametricHost("Torus Knot Tube", Vector3.zero,
                ParametricGeometryType.TorusKnotTube, 96, 12);
            host.gameObject.AddComponent<PathDebugOverlay>();
            host.gameObject.SetActive(true);
            Save(scene, $"{Folder}/02_KnotAndFrames");
        }

        /// <summary>A torus of 100 × 50 pushed by a noise source 1.6 units from its centre.</summary>
        public static void BuildNoiseDeformation()
        {
            Scene scene = NewScene();
            Rig();
            ProceduralMeshRenderer target = ParametricHost("Noise Target Torus", Vector3.zero,
                ParametricGeometryType.Torus, 100, 50);
            target.gameObject.SetActive(true);

            var sourcePosition = new Vector3(1.115f, 1.141f, 0f);
            GameObject source = Marker(PrimitiveType.Sphere, "Simplex Voronoi Source", sourcePosition);
            // The source keeps its centre in the target's space; it is written as saved, so the
            // scene is right before the source's first update.
            Set(source.AddComponent<NoiseDeformationSource>(),
                ("target", target),
                ("settings.source.localCenter", sourcePosition));
            Save(scene, $"{Folder}/03_NoiseDeformation");
        }

        /// <summary>A plane of 40 × 40 with an impulse source and a wave source 1 unit above it.</summary>
        public static void BuildImpulseAndWaveSources()
        {
            Scene scene = NewScene();
            Rig();
            ProceduralMeshRenderer target = ParametricHost("Impulse Wave Grid", Vector3.zero,
                ParametricGeometryType.Plane, 40, 40);
            target.gameObject.SetActive(true);

            Set(Marker(PrimitiveType.Sphere, "Impulse Source", new Vector3(-0.65f, 1f, 0f))
                .AddComponent<ImpulseWaveSource>(), ("target", target));
            Set(Marker(PrimitiveType.Capsule, "Wave Source", new Vector3(0.65f, 1f, 0f))
                .AddComponent<ImpulseWaveSource>(), ("target", target));
            Save(scene, $"{Folder}/04_ImpulseAndWaveSources");
        }

        private static void Rig()
        {
            SceneCamera(CameraPosition, CameraRotation, audioListener: false);
            DirectionalLight(null, LightRotation, 1f);
        }

        /// <summary>
        /// A parametric host at the scene root with the generator's defaults but its type and
        /// resolution. Returns it on an <b>inactive</b> object: add its other components, then
        /// activate it.
        /// </summary>
        private static ProceduralMeshRenderer ParametricHost(
            string name, Vector3 position, ParametricGeometryType type, int uSegments, int vSegments)
        {
            GameObject gameObject = Child(null, name, position);
            gameObject.SetActive(false);
            var settings = new ParametricGeneratorSettings { type = type };
            settings.settings.uSegments = uSegments;
            settings.settings.vSegments = vSegments;
            return Host(gameObject, settings);
        }

        /// <summary>A source marker: a Unity primitive (with its collider) scaled to 0.2.</summary>
        private static GameObject Marker(PrimitiveType primitive, string name, Vector3 position)
        {
            GameObject gameObject = GameObject.CreatePrimitive(primitive);
            gameObject.name = name;
            gameObject.transform.SetPositionAndRotation(position, Quaternion.identity);
            gameObject.transform.localScale = SourceScale;
            return gameObject;
        }
    }
}
