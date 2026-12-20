using Sonosthesia.ReactiveGeometry.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 8 scenes (contact, Demos §10): spheres simulated on the GPU that touch a
    /// membrane, each touch a pulse of deformation and a spread of glow over the surface. The
    /// surfaces' material reads the glow channel as emission and the spheres' material flashes
    /// when a sphere strikes; both are Shader Graphs written by <see cref="ShaderGraphWriter"/>,
    /// which is why this builder has no assembly definition (D17). No collider, no rigidbody.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase8Builder
    {
        public const string Folder = "Phase8";
        private const string Menu = MenuRoot + "Phase 8/";
        private const string MaterialFolder = SceneRoot + "/" + Folder + "/Materials";
        public const string GlowGraphPath = MaterialFolder + "/ContactGlow.shadergraph";
        public const string SphereGraphPath = MaterialFolder + "/ContactSphere.shadergraph";
        public const string GlowChannel = "Glow";

        public const string SwarmScene = Folder + "/01_SphereSwarm";
        public const string PropertiesScene = Folder + "/02_TouchProperties";
        public const string SurfacesScene = Folder + "/03_ContactAcrossSurfaces";
        public const string ProbeScene = Folder + "/04_DrivenProbe";

        [MenuItem(Menu + "Create Sphere Swarm")]
        private static void SwarmMenu() { if (ConfirmReplaceOpenScenes()) BuildSphereSwarm(); }

        [MenuItem(Menu + "Create Touch Properties")]
        private static void PropertiesMenu() { if (ConfirmReplaceOpenScenes()) BuildTouchProperties(); }

        [MenuItem(Menu + "Create Contact Across Surfaces")]
        private static void SurfacesMenu() { if (ConfirmReplaceOpenScenes()) BuildContactAcrossSurfaces(); }

        [MenuItem(Menu + "Create Driven Probe")]
        private static void ProbeMenu() { if (ConfirmReplaceOpenScenes()) BuildDrivenProbe(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            CreateMaterials();
            BuildSphereSwarm();
            BuildTouchProperties();
            BuildContactAcrossSurfaces();
            BuildDrivenProbe();
        }

        // ---- Materials

        /// <summary>The surface: a dark base, the glow channel (vertex colour) as emission.</summary>
        public static Shader CreateGlowGraph()
        {
            System.IO.Directory.CreateDirectory(MaterialFolder);
            ShaderGraphWriter graph = new("Sonosthesia/Reactive Geometry/Contact Glow");
            object baseColor = graph.Color("Base Color", "_BaseColor", new Color(0.05f, 0.07f, 0.12f), false, -600f, -200f);
            graph.Connect(baseColor, null, graph.SurfaceBlock("BaseColor"), null);
            object smoothness = graph.Float("Smoothness", "_Smoothness", 0.6f, -600f, -80f);
            graph.Connect(smoothness, null, graph.SurfaceBlock("Smoothness"), null);
            ShaderGraphWriter.Port glow = new(graph.Node("VertexColorNode", -900f, 120f), "Out");
            ShaderGraphWriter.Port intensity = graph.FloatPort("Glow Intensity", "_GlowIntensity", 3f, -900f, 300f);
            graph.Connect(graph.Multiply(glow, intensity, -500f, 160f), graph.SurfaceBlock("Emission"), null);
            return graph.Write(GlowGraphPath);
        }

        /// <summary>
        /// The spheres: their colour (vertex colour) as base colour, and an emission flash that
        /// fades over a third of a second from each strike (alpha is the seconds since the strike).
        /// </summary>
        public static Shader CreateSphereGraph()
        {
            System.IO.Directory.CreateDirectory(MaterialFolder);
            ShaderGraphWriter graph = new("Sonosthesia/Reactive Geometry/Contact Sphere");
            object vertexColor = graph.Node("VertexColorNode", -1100f, 0f);
            ShaderGraphWriter.Port colour = new(vertexColor, "Out");
            graph.Connect(colour, graph.SurfaceBlock("BaseColor"), null);
            graph.Connect(graph.Constant(0.7f, -400f, -120f), graph.SurfaceBlock("Smoothness"), null);
            ShaderGraphWriter.Port since = graph.DynamicChannel("A", -1100f, 300f);
            ShaderGraphWriter.Port rate = graph.FloatPort("Flash Rate", "_FlashRate", 3f, -1100f, 420f);
            ShaderGraphWriter.Port fade = graph.Op("SaturateNode", -500f, 320f, "Out",
                ("In", graph.OneMinus(graph.Multiply(since, rate, -800f, 340f), -650f, 340f)));
            ShaderGraphWriter.Port flash = graph.Multiply(colour, fade, -350f, 200f);
            ShaderGraphWriter.Port base0 = graph.Multiply(colour, graph.Constant(0.15f, -500f, 100f), -350f, 60f);
            ShaderGraphWriter.Port intensity = graph.FloatPort("Flash Intensity", "_FlashIntensity", 4f, -350f, 420f);
            graph.Connect(graph.Add(base0, graph.Multiply(flash, intensity, -200f, 260f), -60f, 140f),
                graph.SurfaceBlock("Emission"), null);
            return graph.Write(SphereGraphPath);
        }

        public static void CreateMaterials()
        {
            Shader glow = CreateGlowGraph();
            Shader sphere = CreateSphereGraph();
            SurfaceMaterial("Membrane", glow, new Color(0.05f, 0.07f, 0.12f), 3f);
            SurfaceMaterial("Crisp", glow, new Color(0.04f, 0.08f, 0.10f), 3f);
            SurfaceMaterial("Heavy", glow, new Color(0.09f, 0.06f, 0.05f), 3f);
            SurfaceMaterial("Lasting", glow, new Color(0.06f, 0.05f, 0.10f), 4f);
            Material spheres = new(sphere) { name = "ContactSphere" };
            WriteMaterial(spheres, $"{MaterialFolder}/ContactSphere.mat");
        }

        private static void SurfaceMaterial(string name, Shader shader, Color baseColor, float intensity)
        {
            Material material = new(shader) { name = $"Contact{name}" };
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_GlowIntensity", intensity);
            WriteMaterial(material, $"{MaterialFolder}/Contact{name}.mat");
        }

        private static void WriteMaterial(Material material, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
                AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(material, path);
        }

        private static Material SurfaceMaterial(string name) => Load<Material>($"{MaterialFolder}/Contact{name}.mat");
        private static Material SphereMaterial => Load<Material>($"{MaterialFolder}/ContactSphere.mat");

        // ---- Scenes

        /// <summary>An icosphere membrane of frequency 16 and 32 spheres drawn to it.</summary>
        public static void BuildSphereSwarm()
        {
            Scene scene = NewScene();
            Rig(new Vector3(0f, 1.1f, -3.6f), new Vector3(15f, 0f, 0f));
            ProceduralMeshRenderer host = Membrane("Contact Membrane", Vector3.zero,
                new IcosphereGeneratorSettings { frequency = 16, radius = 1f }, "Membrane");
            ContactSphereSet set = Set(host, "Sphere Swarm", Vector3.zero, 32, 7);
            set.ShellRadius = 1.7f;
            set.Range = 0.7f;
            host.gameObject.SetActive(true);
            Save(scene, SwarmScene);
        }

        /// <summary>
        /// Three flat membranes with different surfaces, each struck over and over by the same three
        /// kinds of sphere, bouncing in place under gravity with a launch speed.
        /// </summary>
        public static void BuildTouchProperties()
        {
            Scene scene = NewScene();
            Rig(new Vector3(0f, 3.1f, -5.6f), new Vector3(30f, 0f, 0f));
            (string Name, string Material, Vector3 Position, SurfaceWaveSettings Wave, ContactSurfaceSettings Surface)[] surfaces =
            {
                ("Crisp Membrane", "Crisp", new Vector3(-2.5f, 0f, 0f),
                    Wave(new SurfaceWaveLayer(1.6f, 0.6f, 0.5f, 0.002f), new SurfaceWaveLayer(1.0f, 8f, 16f, 0.002f), 60f),
                    Surface(0.025f, 0.9f, 20f, 3f)),
                ("Heavy Membrane", "Heavy", new Vector3(0f, 0f, 0f),
                    Wave(new SurfaceWaveLayer(0.7f, 2.5f, 1f, 0.004f), new SurfaceWaveLayer(0.5f, 5f, 6.25f, 0.002f), 90f),
                    Surface(0.03f, 0.5f, 15f, 3f)),
                ("Lasting Membrane", "Lasting", new Vector3(2.5f, 0f, 0f),
                    Wave(new SurfaceWaveLayer(1.2f, 1.2f, 0.5f, 0.002f), new SurfaceWaveLayer(0.45f, 1.2f, 0.36f, 0.002f), 60f),
                    Surface(0.025f, 0.8f, 12f, 6f))
            };
            foreach ((string name, string material, Vector3 position, SurfaceWaveSettings wave, ContactSurfaceSettings surface) in surfaces)
            {
                ParametricGeneratorSettings plane = new() { type = ParametricGeometryType.Plane };
                plane.settings.uSegments = 32;
                plane.settings.vSegments = 32;
                ProceduralMeshRenderer host = Membrane(name, position, plane, material);
                host.GetComponent<SurfaceWave>().Settings = wave;
                host.GetComponent<ContactSurface>().Settings = surface;
                Bouncer(host, "Small Hard Light", new Vector3(-0.55f, 0.7f, 0f), 0.045f, 0.4f, 0f, new Color(0.3f, 0.85f, 1f));
                Bouncer(host, "Between", new Vector3(0f, 0.7f, 0f), 0.075f, 1f, 0.5f, new Color(1f, 0.35f, 0.85f));
                Bouncer(host, "Large Soft Heavy", new Vector3(0.55f, 0.7f, 0f), 0.11f, 2f, 1f, new Color(1f, 0.55f, 0.15f));
                host.gameObject.SetActive(true);
            }
            Save(scene, PropertiesScene);
        }

        /// <summary>A torus, a Möbius strip, a sine surface and a cylinder, each with a few spheres.</summary>
        public static void BuildContactAcrossSurfaces()
        {
            Scene scene = NewScene();
            Rig(new Vector3(0f, 3.6f, -8.8f), new Vector3(22f, 0f, 0f));
            (ParametricGeometryType Type, string Name, Vector3 Position, int U, int V)[] surfaces =
            {
                (ParametricGeometryType.Torus, "Contact Torus", new Vector3(-4.8f, 0f, 0f), 72, 24),
                (ParametricGeometryType.Mobius, "Contact Mobius", new Vector3(-1.6f, 0f, 0f), 96, 12),
                (ParametricGeometryType.Sine, "Contact Sine", new Vector3(1.6f, 0f, 0f), 40, 40),
                (ParametricGeometryType.Cylinder, "Contact Cylinder", new Vector3(4.8f, 0f, 0f), 64, 16),
            };
            uint seed = 11;
            foreach ((ParametricGeometryType type, string name, Vector3 position, int u, int v) in surfaces)
            {
                ParametricGeneratorSettings settings = new() { type = type };
                settings.settings.uSegments = u;
                settings.settings.vSegments = v;
                ProceduralMeshRenderer host = Membrane(name, position, settings, "Membrane");
                // Half the default strike: these meshes are finer than the swarm's icosphere, and at
                // the default the wave's force reached the solver's displacement limit.
                host.GetComponent<ContactSurface>().Settings = Surface(0.025f, 0.8f, 20f, 3f);
                ContactSphereSet set = Set(host, "Spheres", Vector3.zero, 10, seed++);
                set.ShellRadius = 1.8f;
                set.Range = 0.8f;
                host.gameObject.SetActive(true);
            }
            Save(scene, SurfacesScene);
        }

        /// <summary>A plane and a probe that a script moves round a loop of touches.</summary>
        public static void BuildDrivenProbe()
        {
            Scene scene = NewScene();
            Rig(new Vector3(0f, 2.2f, -3.2f), new Vector3(35f, 0f, 0f));
            ParametricGeneratorSettings plane = new() { type = ParametricGeometryType.Plane };
            plane.settings.uSegments = 40;
            plane.settings.vSegments = 40;
            ProceduralMeshRenderer host = Membrane("Probe Membrane", Vector3.zero, plane, "Membrane");
            host.GetComponent<ContactSurface>().Settings = Surface(0.03f, 0.8f, 20f, 3f);
            // Settled between touches (a critically damped deformation, about 0.7 s) and a glow that
            // stays long enough to see where the probe touched (about 0.8 s).
            host.GetComponent<SurfaceWave>().Settings = Wave(
                new SurfaceWaveLayer(1.2f, 3f, 2.25f, 0.002f), new SurfaceWaveLayer(0.6f, 2.5f, 1.5625f, 0.002f), 60f);
            host.gameObject.SetActive(true);

            GameObject probeObject = Child(null, "Probe", new Vector3(-0.5f, 0.5f, -0.4f));
            ContactProbe probe = probeObject.AddComponent<ContactProbe>();
            probe.Radius = 0.08f;
            probe.Mass = 1f;
            probe.Softness = 0.4f;
            probe.Colour = new Color(0.4f, 1f, 0.6f);
            probe.Material = SphereMaterial;
            probe.Surface = host.GetComponent<ContactSurface>();
            probeObject.AddComponent<ContactProbePath>();
            Save(scene, ProbeScene);
        }

        // ---- Parts

        private static void Rig(Vector3 cameraPosition, Vector3 cameraEuler)
        {
            Camera camera = SceneCamera(cameraPosition, Quaternion.Euler(cameraEuler), audioListener: false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            DirectionalLight(null, Quaternion.Euler(50f, -30f, 0f), 0.9f);
        }

        /// <summary>
        /// A simulated host with the glow channel, the surface wave, its channel effect and a contact
        /// surface, on an <b>inactive</b> object: add its sets, then activate it.
        /// </summary>
        private static ProceduralMeshRenderer Membrane(string name, Vector3 position, GeometryGeneratorSettings generator, string material)
        {
            GameObject gameObject = Child(null, name, position);
            gameObject.SetActive(false);
            ProceduralMeshRenderer host = Host(gameObject, generator);
            host.SimulationEnabled = true;
            host.SetDynamicChannels(new[] { new ChannelDeclaration(GlowChannel, ChannelSlot.Color, 0, 3) });
            host.Material = SurfaceMaterial(material);
            // Two sub-steps: at one, the default speeds are above the stable speed of these meshes
            // at the host's fixed step (the component warns), and the wave would be slowed.
            SurfaceWave wave = gameObject.AddComponent<SurfaceWave>();
            SurfaceWaveSettings waveSettings = wave.Settings;
            waveSettings.subSteps = 2;
            wave.Settings = waveSettings;
            SurfaceWaveChannelEffect effect = gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = GlowChannel;
            effect.Blend = ChannelBlend.Replace;
            gameObject.AddComponent<ContactSurface>();
            return host;
        }

        private static ContactSphereSet Set(ProceduralMeshRenderer host, string name, Vector3 localPosition, int count, uint seed)
        {
            ContactSphereSet set = Child(host.transform, name, localPosition).AddComponent<ContactSphereSet>();
            set.Count = count;
            set.Seed = seed;
            set.Material = SphereMaterial;
            // Each strike throws a sphere off and the attraction brings it back, about a second
            // later: separate strikes rather than spheres pressed onto the surface, hopping.
            set.Attraction = 2f;
            set.Launch = 1.2f;
            set.Turbulence = 2f;
            set.Drag = 0.3f;
            return set;
        }

        /// <summary>One sphere that drops from its transform and bounces in place for ever (gravity and a launch speed).</summary>
        private static void Bouncer(ProceduralMeshRenderer host, string name, Vector3 localPosition,
            float radius, float mass, float softness, Color colour)
        {
            ContactSphereSet set = Set(host, name, localPosition, 1, 1);
            set.ShellRadius = 0f;
            set.Radius = new Vector2(radius, radius);
            set.Mass = new Vector2(mass, mass);
            set.Softness = new Vector2(softness, softness);
            set.Bounciness = new Vector2(0.9f, 0.9f);
            set.ColourA = colour;
            set.ColourB = colour;
            set.Range = 1f;
            // Drawn to its own transform as well as down: a bounce off a tilted membrane does not
            // carry it away.
            set.Attraction = 3f;
            set.AttractToPoint = true;
            set.Gravity = new Vector3(0f, -9.81f, 0f);
            set.Drag = 0f;
            set.Turbulence = 0f;
            set.Launch = 2.4f;
        }

        private static SurfaceWaveSettings Wave(SurfaceWaveLayer deformation, SurfaceWaveLayer glow, float force) => new()
        {
            deformation = deformation,
            glow = glow,
            forceGain = force,
            subSteps = 2
        };

        private static ContactSurfaceSettings Surface(float strikeGain, float restitution, float glowGain, float contactScale)
        {
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            surface.strikeGain = strikeGain;
            surface.restitution = restitution;
            surface.glowGain = glowGain;
            surface.contactScale = contactScale;
            return surface;
        }
    }
}
