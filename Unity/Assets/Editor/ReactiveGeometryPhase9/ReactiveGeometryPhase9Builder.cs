using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 9 scenes (touches seen and heard, plan §5.9) and the scene <c>Sweep</c>
    /// that the capacity sweep's frame-rate pass plays (§5.3). It uses the Phase 8 builder's rig,
    /// membrane and materials, and like it has no assembly definition (D22): it writes Shader
    /// Graphs with <c>ShaderGraphWriter</c>, which is in <c>Assembly-CSharp-Editor</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static partial class ReactiveGeometryPhase9Builder
    {
        public const string Folder = "Phase9";
        private const string Menu = MenuRoot + "Phase 9/";

        /// <summary>Not a demo and not in the catalogue: the scene of the sweep's frame-rate pass.</summary>
        public const string SweepScene = Folder + "/Sweep";
        public const string ShadingBenchScene = Folder + "/01_ShadingBench";
        private const string MaterialFolder = SceneRoot + "/" + Folder + "/Materials";
        /// <summary>The membrane's material as Phase 8 drew it: no knee (plan R6), one face.</summary>
        public const string Phase8MembranePath = MaterialFolder + "/BenchPhase8Membrane.mat";

        /// <summary>
        /// The shading bench test's three surfaces (plan §5.1) and where each pair stands: the one
        /// drawn as Phase 8 drew it at −X, the remedied one at +X, both at Z, a row per surface.
        /// </summary>
        public static readonly (string Name, float Z, float X)[] BenchSurfaces =
        {
            ("Icosphere", 0f, 1.7f),
            ("Torus", 3f, 1.8f),
            ("Plane", 5.8f, 1.6f)
        };

        /// <summary>
        /// The bench's strike gain: half the contact default, as Phase 8's <c>03_ContactAcrossSurfaces</c>
        /// has it for meshes finer than the swarm's. The surfaces move about 0.13 at most at this
        /// gain and at the default alike (the solver's limit is 0.35): the wave's force sets it.
        /// </summary>
        public const float BenchStrikeGain = 0.025f;
        /// <summary>
        /// The bench's glow gain and limit: a strike's brightness of 8, four times the contact
        /// default's, so the glow reads under the low light, and the left side's clipping shows.
        /// </summary>
        public const float BenchGlowGain = 160f;
        public const float BenchGlowLimit = 8f;

        /// <summary>
        /// The frequency of the bench's icospheres and of the chimes' membrane: 10,242 vertices, four
        /// times those of Phase 8's swarm, so a ripple spans more edges.
        /// </summary>
        public const int FineFrequency = 32;

        /// <summary>
        /// The speed of the dent's wave on a mesh of <see cref="FineFrequency"/>, and on the bench's
        /// torus: just under what the explicit wave carries there at two sub-steps (1.13). The
        /// default, 1.2, is above it: the component would warn and slow it.
        /// </summary>
        public const float FineSpeed = 1.1f;

        /// <summary>The speed of both waves on the bench's plane, whose edges are shorter (it carries 0.41).</summary>
        public const float BenchPlaneSpeed = 0.4f;

        [MenuItem(Menu + "Create Shading Bench Scene")]
        private static void ShadingBenchMenu() { if (ConfirmReplaceOpenScenes()) BuildShadingBench(); }

        [MenuItem(Menu + "Create Sweep Scene")]
        private static void SweepMenu() { if (ConfirmReplaceOpenScenes()) BuildSweep(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            BuildShadingBench();
            BuildSweep();
            BuildSoundScenes();
        }

        /// <summary>
        /// The membranes of the shading bench (plan §5.9) side by side, struck together from code by
        /// <see cref="ShadingBenchStriker"/>: on the left as Phase 8 drew them (no footprint, no
        /// bending, no knee, one face; the fault of R1 is fixed in the wave for both), on the right
        /// with the remedies the Phase 8 scenes now have. The icospheres in front, the planes and the
        /// tori behind. The camera's anti-aliasing and the tone mapper are the scene's, so both sides
        /// have them. Under a low light, which shows a fault in the normals as a band of shade.
        /// </summary>
        public static void BuildShadingBench()
        {
            Scene scene = NewScene();
            Material phase8 = Phase8MembraneMaterial();
            ReactiveGeometryPhase8Builder.Rig(new Vector3(0f, 5.4f, -3.4f), new Vector3(44f, 0f, 0f));
            Light light = Object.FindAnyObjectByType<Light>();
            light.transform.rotation = Quaternion.Euler(22f, -35f, 0f);
            light.intensity = 0.8f;

            var waves = new List<SurfaceWave>();
            var vertices = new List<int>();
            foreach ((string shape, float z, float x) in BenchSurfaces)
            {
                int vertex = -1;
                foreach (bool remedied in new[] { false, true })
                {
                    string name = $"{(remedied ? "Remedied" : "Phase 8")} {shape}";
                    Vector3 position = new(remedied ? x : -x, 0f, z);
                    ProceduralMeshRenderer host = ReactiveGeometryPhase8Builder.Membrane(name, position, BenchGenerator(shape), "Membrane");
                    Object.DestroyImmediate(host.GetComponent<ContactSurface>());
                    SurfaceWave wave = host.GetComponent<SurfaceWave>();
                    SurfaceWaveSettings settings = wave.Settings;
                    settings.deformation.speed = shape == "Plane" ? BenchPlaneSpeed : FineSpeed;
                    if (shape == "Plane") settings.glow.speed = BenchPlaneSpeed;
                    if (!remedied)
                    {
                        settings.footprintRings = 0;
                        settings.bending = 0f;
                        host.Material = phase8;
                    }
                    wave.Settings = settings;
                    host.gameObject.SetActive(true);
                    if (vertex < 0) vertex = BenchVertex(host, shape);
                    waves.Add(wave);
                    vertices.Add(vertex);
                }
            }
            ShadingBenchStriker striker = Root("Shading Bench Striker").AddComponent<ShadingBenchStriker>();
            striker.Waves = waves.ToArray();
            striker.Interval = 1f;
            striker.Vertices = vertices.ToArray();
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            surface.strikeGain = BenchStrikeGain;
            surface.glowGain = BenchGlowGain;
            surface.glowLimit = BenchGlowLimit;
            striker.Surface = surface;
            Save(scene, ShadingBenchScene);
        }

        private static GeometryGeneratorSettings BenchGenerator(string shape)
        {
            if (shape == "Icosphere")
                return new IcosphereGeneratorSettings { frequency = FineFrequency, radius = 1f };
            ParametricGeneratorSettings settings = new()
            {
                type = shape == "Plane" ? ParametricGeometryType.Plane : ParametricGeometryType.Torus
            };
            // 256 by 128 is the most the generator takes.
            settings.settings.uSegments = shape == "Plane" ? 200 : 256;
            settings.settings.vSegments = shape == "Plane" ? 128 : 50;
            return settings;
        }

        /// <summary>
        /// The vertex struck: on the icosphere the one facing the camera and the light, on the plane
        /// the one nearest a point just off its centre (as the bench test does), on the torus the one
        /// on top of the tube's near side. Read once from the generated rest positions.
        /// </summary>
        private static int BenchVertex(ProceduralMeshRenderer host, string shape)
        {
            if (!host.IsGenerated) host.Generate();
            GraphicsBuffer buffer = host.Resource.Attributes.Require(AttributeIds.RestPosition).Buffer;
            var rest = new Vector3[buffer.count * buffer.stride / (3 * sizeof(float))];
            buffer.GetData(rest);
            Bounds bounds = new(rest[0], Vector3.zero);
            foreach (Vector3 p in rest) bounds.Encapsulate(p);
            Vector3 c = bounds.center, e = bounds.extents;
            Vector3 point = shape switch
            {
                "Icosphere" => new Vector3(-0.25f, 0.55f, -0.8f).normalized * e.x,
                "Plane" => c + Vector3.Scale(bounds.size, new Vector3(0.08f, 0f, 0.06f)),
                _ => c + new Vector3(0.2f * e.x, e.y, -(e.z - e.y))
            };
            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < rest.Length; i++)
            {
                float d = (rest[i] - point).sqrMagnitude;
                if (d < best) { best = d; nearest = i; }
            }
            return nearest;
        }

        /// <summary>The Phase 8 membrane's material with the knee too far to act (its old look).</summary>
        private static Material Phase8MembraneMaterial()
        {
            Material material = new(ReactiveGeometryPhase8Builder.SurfaceMaterial("Membrane")) { name = "BenchPhase8Membrane" };
            material.SetFloat("_KneeStart", 1000f);
            material.SetFloat("_KneeLimit", 2000f);
            System.IO.Directory.CreateDirectory(MaterialFolder);
            if (AssetDatabase.LoadAssetAtPath<Material>(Phase8MembranePath) != null)
                AssetDatabase.DeleteAsset(Phase8MembranePath);
            AssetDatabase.CreateAsset(material, Phase8MembranePath);
            return material;
        }

        /// <summary>
        /// The membrane of Phase 8's swarm with the swarm of the geometry pass (the sphere set's
        /// defaults, seed 7, a launch of 1) and <see cref="CapacitySweepRunner"/>, which changes
        /// the icosphere's frequency and the sphere count between points.
        /// </summary>
        public static void BuildSweep()
        {
            Scene scene = NewScene();
            ReactiveGeometryPhase8Builder.Rig(new Vector3(0f, 1.1f, -3.6f), new Vector3(15f, 0f, 0f));
            ProceduralMeshRenderer host = ReactiveGeometryPhase8Builder.Membrane("Sweep Membrane", Vector3.zero,
                new IcosphereGeneratorSettings { frequency = 16, radius = 1f }, "Membrane");
            ContactSphereSet set = Child(host.transform, "Sweep Swarm").AddComponent<ContactSphereSet>();
            set.Count = 16;
            set.Seed = 7;
            set.Launch = 1f;
            set.Material = ReactiveGeometryPhase8Builder.SphereMaterial;
            ContactSurface surface = host.GetComponent<ContactSurface>();
            surface.Capacity = 16;
            host.gameObject.SetActive(true);
            CapacitySweepRunner runner = Root("Capacity Sweep Runner").AddComponent<CapacitySweepRunner>();
            runner.Host = host;
            runner.Surface = surface;
            runner.Set = set;
            Save(scene, SweepScene);
        }
    }
}
