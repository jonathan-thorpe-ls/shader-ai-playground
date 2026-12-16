using System.Collections.Generic;
using System.Linq;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using Kit = Sonosthesia.Editor.Phase9DemoKit;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// The Phase 9 physics scenes (plan §10), P1 to P7, on the imported demo
    /// track. Forces act in Play Mode only (the slots do nothing in Edit Mode);
    /// the labels and lights still scrub. Bodies are laid out from a fixed
    /// seed without overlap. Values were tuned by eye on Anubis.
    /// </summary>
    public static class Phase9PhysicsScenes
    {
        public const string Folder = Kit.Root + "/Physics";
        private const string Menu = MenuRoot + "Phase 9/Physics/";
        private const string PlayModeNote = " Forces act in Play Mode only; labels and lights also scrub.";

        private static readonly Color Accent = new(1f, 0.55f, 0.2f);
        private static readonly Color Cool = new(0.3f, 0.7f, 1f);
        private const string BodiesGroup = "Bodies";
        private const string FieldsGroup = "Fields";

        public static void CreateAll()
        {
            KickShockwave();
            Wind();
            GravityAndStructure();
            Attractor();
            ParticleFountains();
            Springs();
            ProcGeoMembrane();
        }

        // ---- Shared pieces ------------------------------------------------------

        private static Rigidbody Body(Kit kit, string name, PrimitiveType type, Vector3 position, float size, Color colour, float mass = 1f,
            bool gravity = true)
        {
            GameObject go = Primitive(type, name, position, size);
            go.GetComponent<MeshRenderer>().sharedMaterial = kit.Material("Body " + colour.GetHashCode().ToString("x8"), colour);
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.useGravity = gravity;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            return body;
        }

        /// <summary>Bodies on a jittered grid inside a box, layer by layer from the bottom: no two overlap.</summary>
        private static List<Rigidbody> Pile(Kit kit, int count, Vector3 centre, Vector2 footprint, float size, int seed, bool gravity = true,
            float mass = 1f)
        {
            using System.IDisposable group = kit.Group(BodiesGroup, underContent: true);
            var random = new System.Random(seed);
            var bodies = new List<Rigidbody>();
            float spacing = size * 1.35f;
            int across = Mathf.Max(1, Mathf.FloorToInt(footprint.x / spacing));
            int deep = Mathf.Max(1, Mathf.FloorToInt(footprint.y / spacing));
            for (int i = 0; i < count; i++)
            {
                int layer = i / (across * deep), cell = i % (across * deep);
                float jitter = (spacing - size) * 0.4f;
                var at = new Vector3(
                    centre.x - (across - 1) * spacing * 0.5f + cell % across * spacing + (float)(random.NextDouble() - 0.5) * jitter,
                    centre.y + layer * spacing,
                    centre.z - (deep - 1) * spacing * 0.5f + cell / across * spacing + (float)(random.NextDouble() - 0.5) * jitter);
                Color colour = Color.HSVToRGB((float)random.NextDouble(), 0.55f, 0.95f);
                PrimitiveType type = random.NextDouble() < 0.5 ? PrimitiveType.Sphere : PrimitiveType.Cube;
                bodies.Add(Body(kit, $"Body {i:00}", type, at, size, Quantised(colour), mass, gravity));
            }
            return bodies;
        }

        /// <summary>A few colours only, so a pile shares a handful of materials.</summary>
        private static Color Quantised(Color colour) => new(Mathf.Round(colour.r * 4) / 4, Mathf.Round(colour.g * 4) / 4, Mathf.Round(colour.b * 4) / 4);

        /// <summary>
        /// Four walls around a box on the floor, <paramref name="size"/>.y high. Above them, up to
        /// <paramref name="glass"/>, invisible walls and a lid (colliders only) keep thrown bodies in view.
        /// Without <paramref name="front"/> the front wall is a collider only, so the camera sees in.
        /// </summary>
        private static void Walls(Kit kit, Vector3 centre, Vector3 size, Color colour, float glass = 0f, bool front = true)
        {
            using System.IDisposable group = kit.Group("Arena", underContent: true);
            Material material = kit.Material("Wall", colour);
            void Wall(string name, Vector3 at, Vector3 scale, bool visible)
            {
                GameObject wall = Primitive(PrimitiveType.Cube, name, at);
                wall.transform.localScale = scale;
                if (visible)
                    wall.GetComponent<MeshRenderer>().sharedMaterial = material;
                else
                {
                    Object.DestroyImmediate(wall.GetComponent<MeshRenderer>());
                    Object.DestroyImmediate(wall.GetComponent<MeshFilter>());
                }
            }
            void Ring(string prefix, float bottom, float height, bool visible, bool frontVisible)
            {
                float y = bottom + height * 0.5f;
                Wall(prefix + " Left", centre + new Vector3(-size.x * 0.5f, y, 0), new Vector3(0.1f, height, size.z), visible);
                Wall(prefix + " Right", centre + new Vector3(size.x * 0.5f, y, 0), new Vector3(0.1f, height, size.z), visible);
                Wall(prefix + " Back", centre + new Vector3(0, y, size.z * 0.5f), new Vector3(size.x, height, 0.1f), visible);
                Wall(prefix + " Front", centre + new Vector3(0, y, -size.z * 0.5f), new Vector3(size.x, height, 0.1f), frontVisible);
            }
            Ring("Wall", 0f, size.y, true, front);
            if (glass > size.y)
            {
                Ring("Glass", size.y, glass - size.y, false, false);
                Wall("Glass Lid", centre + new Vector3(0, glass, 0), new Vector3(size.x, 0.1f, size.z), false);
            }
        }

        private static ControlForceField Field(Kit kit, string name, Vector3 position, ControlFieldShape shape, float radius, float pulseScale,
            ControlFieldFalloff falloff = ControlFieldFalloff.Linear, Quaternion? rotation = null, Transform parent = null)
        {
            using System.IDisposable group = kit.Group(FieldsGroup, underContent: true);
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation ?? Quaternion.identity;
            ControlForceField field = go.AddComponent<ControlForceField>();
            field.Shape = shape;
            field.Radius = radius;
            field.Falloff = falloff;
            field.PulseScale = pulseScale;
            // Above the largest pile (80 in P4), so no field leaves bodies alone.
            field.MaximumBodies = 128;
            return field;
        }

        private static string Event(Kit kit, INode node, string port, string name) =>
            kit.Out(node, port, name, ControlSignalKind.Event);

        /// <summary>A material for particles: unlit, additive-looking, vertex colour.</summary>
        private static Material ParticleMaterial(Kit kit)
        {
            string path = EnsureFolder(Kit.Root + "/Materials") + "/Particles.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static ParticleSystemControlSlot Emitter(Kit kit, string name, Vector3 position, Color colour, float rate, float speed,
            float burst, bool externalForces)
        {
            using System.IDisposable group = kit.Group("Emitters", underContent: true);
            var go = new GameObject(name);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(-90, 0, 0);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.startColor = colour;
            main.startSpeed = speed;
            main.startSize = 0.12f;
            main.startLifetime = 2.5f;
            main.gravityModifier = 0.4f;
            main.maxParticles = 2000;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.15f;
            ParticleSystem.ExternalForcesModule forces = system.externalForces;
            forces.enabled = externalForces;
            // Land on the floor rather than fall through it.
            ParticleSystem.CollisionModule collision = system.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.dampen = 0.6f;
            collision.bounce = 0.2f;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMaterial(kit);
            ParticleSystemControlSlot slot = go.AddComponent<ParticleSystemControlSlot>();
            slot.Configure(system, burst);
            return slot;
        }

        private static WindZoneControlSlot WindZoneAt(Kit kit, Vector3 position, float yaw)
        {
            using System.IDisposable group = kit.Group(FieldsGroup, underContent: true);
            var go = new GameObject("Wind Zone");
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            WindZone zone = go.AddComponent<WindZone>();
            zone.mode = WindZoneMode.Directional;
            zone.windMain = 0.5f;
            zone.windTurbulence = 0.2f;
            WindZoneControlSlot slot = go.AddComponent<WindZoneControlSlot>();
            slot.Configure(zone);
            return slot;
        }

        /// <summary>The chord as a hue (D3's centre sphere): fifths when the chords have them, else the root.</summary>
        private static FromHsvNode ChordHue(Kit kit)
        {
            bool fifths = kit.HasAttribute("harmony.chords", "fifths");
            Xas2GlideNode glide = fifths
                ? kit.Glide("harmony.chords", "fifths", "1 beat", wrap: 1f, minimums: "root=0")
                : kit.Glide("harmony.chords", "root", "1 beat", wrap: 12f, minimums: "root=0");
            return fifths ? kit.Hue(glide, Xas2GlideNode.ValuePort) : kit.Hue(kit.Times(glide, Xas2GlideNode.ValuePort, 1f / 12f), "Out");
        }

        // ---- P1 -------------------------------------------------------------

        [MenuItem(Menu + "1 Kick Shockwave")]
        public static void KickShockwave()
        {
            Kit kit = Kit.Stage(Folder, "01_KickShockwave", "Kick Shockwave",
                "Each kick throws the pile from below, each snare lifts it, the strongest accents blow it apart." + PlayModeNote,
                Kit.DemoTrack);
            var centre = new Vector3(0, 0, 2f);
            Walls(kit, centre, new Vector3(9f, 1.2f, 6f), new Color(0.25f, 0.27f, 0.32f), glass: 4.4f);
            Pile(kit, 60, centre + new Vector3(0, 0.3f, 0), new Vector2(7f, 4.5f), 0.45f, 1);
            using (kit.Group("Drums"))
            if (kit.Has("kick", "drums.hits"))
            {
                string velocity = kit.HasAttribute("drums.hits", "velocity") ? "velocity" : "";
                // Wide, so the falloff is gentle across the pile; the upwards modifier lowers the
                // explosion point, which makes the push steeper but also further away. The lid keeps the
                // strongest throws in view.
                ControlForceField kick = Field(kit, "Kick Field", centre + new Vector3(0, -0.5f, 0), ControlFieldShape.Radial, 10f, 16f);
                kick.Upwards = 2f;
                kit.Route(Event(kit, kit.Events("drums.hits", velocity, "kick"), Xas2EventsNode.TriggerPort, "kick.pulse"), kick, ControlForceField.PulseSlot);
                ControlForceField lift = Field(kit, "Snare Field", centre + new Vector3(0, 0.5f, 0), ControlFieldShape.Directional, 6f, 3f,
                    ControlFieldFalloff.None, Quaternion.Euler(-90, 0, 0));
                kit.Route(Event(kit, kit.Events("drums.hits", velocity, "snare"), Xas2EventsNode.TriggerPort, "snare.pulse"), lift, ControlForceField.PulseSlot);
                kit.Flash("Kick Light", centre + new Vector3(0, 3f, -2f), Accent, kit.Punch("drums.hits", "kick", scaleBy: velocity), Xas2EnvelopeNode.ValuePort,
                    intensity: 12f, range: 12f);
                kit.ValueLabel("Counts", new Vector3(0, 4.6f, 0), "kicks {0} · snares {1}", 0.45f,
                    new TextArg(kit.Events("drums.hits", label: "kick"), Xas2EventsNode.CountPort, TextValueMode.Integer),
                    new TextArg(kit.Events("drums.hits", label: "snare"), Xas2EventsNode.CountPort, TextValueMode.Integer));
            }
            if (kit.Has("accent blast", "director.accents"))
            {
                ControlForceField blast = Field(kit, "Accent Field", centre + new Vector3(0, -0.5f, 0), ControlFieldShape.Radial, 9f, 1f);
                blast.Upwards = 2f;
                string minimums = kit.HasAttribute("director.accents", "level") ? "level=5" : "";
                var map = kit.Node<MapPayloadNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
                kit.Wire(kit.Events("director.accents", minimums: minimums), Xas2EventsNode.TriggerPort, map, "In");
                SetPort(map, "Gain", 0f);
                SetPort(map, "Offset", 9f);
                kit.Route(Event(kit, map, "Out", "accent.pulse"), blast, ControlForceField.PulseSlot);
            }
            kit.Finish();
        }

        // ---- P2 -------------------------------------------------------------

        [MenuItem(Menu + "2 Wind")]
        public static void Wind()
        {
            Kit kit = Kit.Stage(Folder, "02_Wind", "Wind",
                "Loudness is the wind's strength, noisiness its turbulence, strong accents its gusts; the chord turns it. " +
                "The same wind pushes the particles, the flags and the hanging bodies." + PlayModeNote,
                Kit.DemoTrack);
            WindZoneControlSlot wind = WindZoneAt(kit, new Vector3(0, 2, 0), 90);
            using System.IDisposable readouts = kit.Group("Readouts");

            // Strength 0..1 and its direction as an angle; both drive the zone, the cloth and a field.
            INode strength = null;
            const string strengthPort = Xas2WindowNode.ValuePort;
            if (kit.Has("wind strength", "mix.loudness"))
            {
                strength = kit.Window("mix.loudness", "400 ms");
                kit.Route(kit.Out(kit.Times(strength, strengthPort, 2.5f), "Out", "wind.main"), wind, WindZoneControlSlot.MainSlot);
                kit.ValueLabel("Wind Label", new Vector3(-5, 4.6f, 0), "wind {0:0.0}", 0.5f, new TextArg(kit.Times(strength, strengthPort, 10f), "Out"));
            }
            INode turbulence = null;
            if (kit.Has("turbulence", "mix.noisiness"))
            {
                turbulence = kit.Value("mix.noisiness");
                kit.Route(kit.Out(kit.Times(turbulence, Xas2ValueNode.ValuePort, 1.5f), "Out", "wind.turbulence"), wind, WindZoneControlSlot.TurbulenceSlot);
            }
            if (kit.Has("gusts", "director.accents"))
            {
                string minimums = kit.HasAttribute("director.accents", "level") ? "level=4" : "";
                kit.Route(kit.Out(kit.Times(kit.Punch("director.accents", minimums: minimums, decay: "1 beat"), Xas2EnvelopeNode.ValuePort, 3f), "Out",
                    "wind.pulseMagnitude"), wind, WindZoneControlSlot.PulseMagnitudeSlot);
            }
            ScaleNode yaw = null;
            if (kit.Has("wind direction", "harmony.chords") && kit.HasAttribute("harmony.chords", "fifths"))
            {
                yaw = kit.Times(kit.Glide("harmony.chords", "fifths", "1 beat", wrap: 1f, minimums: "root=0"), Xas2GlideNode.ValuePort, 360f);
                kit.Route(kit.Out(yaw, "Out", "wind.yaw"), wind, WindZoneControlSlot.YawSlot);
                kit.StreamLabel("Chord Label", new Vector3(5, 4.6f, 0), "harmony.chords", "chord {label}", size: 0.45f);
            }

            readouts.Dispose();

            // Three emitters with External Forces.
            for (int i = 0; i < 3; i++)
                Emitter(kit, $"Emitter {i}", new Vector3(-6 + i * 1.6f, 0.1f, 1.5f), Color.HSVToRGB(0.08f + i * 0.08f, 0.6f, 1f), 60, 4f, 0, true);

            // Three flags and a row of hanging bodies in a directional field.
            var flags = new List<ClothControlSlot>();
            for (int i = 0; i < 3; i++)
                flags.Add(Flag(kit, $"Flag {i}", new Vector3(-0.8f + i * 1.8f, 3.2f, 1.5f)));
            ControlForceField field = Field(kit, "Wind Field", new Vector3(5.5f, 2f, 1.5f), ControlFieldShape.Directional, 4f, 1f, ControlFieldFalloff.None);
            for (int i = 0; i < 5; i++)
                Hanging(kit, $"Hanging {i}", new Vector3(4f + i * 0.75f, 3.6f, 1.5f), 1.4f, Color.HSVToRGB(0.55f + i * 0.05f, 0.5f, 1f));

            if (strength != null && yaw != null)
            {
                // Polar (angle, radius) → (X, Z): the wind as a vector in the floor plane.
                var polar = kit.Node<PolarNode>();
                kit.Wire(yaw, "Out", polar, "Angle");
                kit.Wire(kit.Times(strength, strengthPort, 12f), "Out", polar, "Radius");
                var split = kit.Node<SplitNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector2);
                kit.Wire(polar, "Out", split, "In");
                var vector = kit.Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
                kit.Wire(split, "Y", vector, "X");
                kit.Wire(split, "X", vector, "Z");
                string cloth = kit.Out(vector, "Out", "wind.vector", type: ControlValueTypeOption.Vector3);
                foreach (ClothControlSlot flag in flags)
                    kit.Route(cloth, flag, ClothControlSlot.ExternalSlot);
                kit.Route(cloth, field, ControlForceField.DirectionSlot);
                kit.Route(kit.Out(kit.Times(strength, strengthPort, 6f), "Out", "field.strength"), field, ControlForceField.StrengthSlot);
            }
            if (turbulence != null)
            {
                string random = kit.Out(kit.Along(turbulence, Xas2ValueNode.ValuePort, new Vector3(8f, 4f, 8f)), "Out", "wind.random",
                    type: ControlValueTypeOption.Vector3);
                foreach (ClothControlSlot flag in flags)
                    kit.Route(random, flag, ClothControlSlot.RandomSlot);
            }
            kit.Finish();
        }

        /// <summary>A flag: a plane cloth pinned along its top edge, hanging from a pole.</summary>
        private static ClothControlSlot Flag(Kit kit, string name, Vector3 top)
        {
            using System.IDisposable group = kit.Group("Flags", underContent: true);
            GameObject pole = Primitive(PrimitiveType.Cylinder, name + " Pole", top + new Vector3(-0.75f, -1.6f, 0));
            pole.transform.localScale = new Vector3(0.06f, 1.6f, 0.06f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = kit.Material("Pole", new Color(0.6f, 0.6f, 0.65f));

            var go = new GameObject(name);
            go.transform.position = top + new Vector3(0, -0.5f, 0);
            go.transform.rotation = Quaternion.Euler(-90, 0, 0);
            go.transform.localScale = new Vector3(0.15f, 1f, 0.1f);
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Mesh mesh = plane.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(plane);
            SkinnedMeshRenderer renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = kit.Material(name, Color.HSVToRGB(Random(name), 0.6f, 0.95f));
            Cloth cloth = go.AddComponent<Cloth>();
            cloth.stretchingStiffness = 0.9f;
            cloth.bendingStiffness = 0.2f;
            cloth.damping = 0.1f;
            ClothSkinningCoefficient[] coefficients = cloth.coefficients;
            // The cloth's vertices are the mesh's, in the same order; the Cloth itself may not have them before it first runs.
            Vector3[] vertices = mesh.vertices;
            float top0 = float.MinValue;
            foreach (Vector3 v in vertices)
                top0 = Mathf.Max(top0, v.z);
            for (int i = 0; i < coefficients.Length; i++)
                coefficients[i].maxDistance = vertices[i].z > top0 - 0.01f ? 0f : float.MaxValue;
            cloth.coefficients = coefficients;
            return go.AddComponent<ClothControlSlot>();
        }

        private static float Random(string name) => (name.GetHashCode() & 0xffff) / 65535f;

        /// <summary>A body hanging on a spring from a point in the world, and the hook it hangs from (added to <paramref name="hooks"/>).</summary>
        private static Rigidbody Hanging(Kit kit, string name, Vector3 anchor, float length, Color colour, List<GameObject> hooks = null)
        {
            using System.IDisposable group = kit.Group(BodiesGroup, underContent: true);
            Rigidbody body = Body(kit, name, PrimitiveType.Sphere, anchor + Vector3.down * length, 0.4f, colour);
            body.linearDamping = 0.4f;
            SpringJoint spring = body.gameObject.AddComponent<SpringJoint>();
            spring.autoConfigureConnectedAnchor = false;
            spring.connectedAnchor = anchor;
            spring.anchor = Vector3.zero;
            spring.spring = 40f;
            spring.damper = 1f;
            spring.maxDistance = length;
            GameObject hook = Primitive(PrimitiveType.Cube, name + " Hook", anchor, 0.1f);
            hook.GetComponent<MeshRenderer>().sharedMaterial = kit.Material("Pole", new Color(0.6f, 0.6f, 0.65f));
            Object.DestroyImmediate(hook.GetComponent<Collider>());
            hooks?.Add(hook);
            return body;
        }

        // ---- P3 -------------------------------------------------------------

        [MenuItem(Menu + "3 Gravity and Structure")]
        public static void GravityAndStructure()
        {
            Kit kit = Kit.Stage(Folder, "03_GravityAndStructure", "Gravity and Structure",
                "Gravity weakens as a drop approaches and in breaks; the drop itself slams the bodies down." + PlayModeNote,
                Kit.DemoTrack);
            var centre = new Vector3(0, 0, 2f);
            // No front wall to see through, and a lid: the box is 4.5 high, below the caption.
            Walls(kit, centre, new Vector3(3f, 4.5f, 2.4f), new Color(0.35f, 0.45f, 0.55f), glass: 4.6f, front: false);
            Pile(kit, 40, centre + new Vector3(0, 0.3f, 0), new Vector2(2.6f, 2f), 0.4f, 3);
            ControlForceField down = Field(kit, "Drop Field", centre + new Vector3(0, 3f, 0), ControlFieldShape.Directional, 5f, 6f, ControlFieldFalloff.None,
                Quaternion.Euler(90, 0, 0));
            PhysicsWorldControlSlot world;
            using (kit.Group("World"))
                world = new GameObject("Physics World").AddComponent<PhysicsWorldControlSlot>();

            INode scale = null;
            string scalePort = "Out";
            using (kit.Group("Drops"))
            if (kit.Has("drop approach", "structure.drops"))
            {
                // 1 − the approach: gravity fades as the drop nears, and returns over a beat after it.
                Xas2ApproachNode approach = kit.Approach("structure.drops", "4 bars", "1 beat");
                scale = kit.Remap(approach, Xas2ApproachNode.ValuePort, 0, 1, 1, 0.1f);
                kit.Route(Event(kit, kit.Events("structure.drops"), Xas2EventsNode.TriggerPort, "drop.pulse"), down, ControlForceField.PulseSlot);
                kit.Bar("structure.drops approach", new Vector3(5f, 0, 0), new Color(0.95f, 0.3f, 0.5f), approach, Xas2ApproachNode.ValuePort, maxHeight: 2.5f);
            }
            using (kit.Group("Readouts"))
            if (kit.Has("break factor", "structure.roles") && kit.HasLabel("structure.roles", "break"))
            {
                var smooth = kit.Node<AttackReleaseNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float, "Attack", 1f, "Release", 1f);
                kit.Wire(kit.Segment("structure.roles", label: "break"), Xas2SegmentNode.ActivePort, smooth, "In");
                RemapNode breakFactor = kit.Remap(smooth, "Out", 0, 1, 1, 0.3f);
                if (scale != null)
                {
                    var min = kit.Node<MinNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
                    kit.Wire(scale, scalePort, min, "A");
                    kit.Wire(breakFactor, "Out", min, "B");
                    scale = min;
                }
                else
                    scale = breakFactor;
                kit.StreamLabel("Role Label", new Vector3(-5f, 4.0f, 0), "structure.roles", "role: {label}", size: 0.45f);
            }
            using (kit.Group("Readouts"))
            if (scale != null)
            {
                // Attack Release has memory: the gravity is exact only when played.
                string output = kit.Out(scale, scalePort, "gravity.scale", memory: true);
                kit.Route(output, world, PhysicsWorldControlSlot.GravityScaleSlot);
                kit.ValueLabel("Gravity Label", new Vector3(-5f, 4.6f, 0), "gravity ×{0:0.00}", 0.5f, new TextArg(scale, scalePort, step: 0.01f));
            }
            kit.Finish();
        }

        // ---- P4 -------------------------------------------------------------

        [MenuItem(Menu + "4 Attractor")]
        public static void Attractor()
        {
            Kit kit = Kit.Stage(Folder, "04_Attractor", "Attractor",
                "The bass pulls the swarm in, arousal spins it, every chord pushes it out; the centre wanders with the timbre and glows with the chord." +
                PlayModeNote,
                Kit.DemoTrack);
            var centre = new Vector3(0, 2.6f, 1.5f);
            foreach (Rigidbody body in Pile(kit, 80, centre + new Vector3(0, -1.5f, 0), new Vector2(4f, 3f), 0.22f, 4, gravity: false, mass: 0.3f))
                body.linearDamping = 1.2f;
            using System.IDisposable attractor = kit.Group("Attractor");
            var core = new GameObject("Attractor");
            core.transform.position = centre;
            GameObject glow = kit.Shape("Attractor Core", PrimitiveType.Sphere, centre, Vector3.one * 0.5f, Color.white, true);
            glow.transform.SetParent(core.transform, true);
            Object.DestroyImmediate(glow.GetComponent<Collider>());
            // The pull reaches every body with no falloff, so nothing a chord pushes out is lost.
            ControlForceField pull = Field(kit, "Pull Field", centre, ControlFieldShape.Radial, 20f, 3f, ControlFieldFalloff.None, parent: core.transform);
            ControlForceField spin = Field(kit, "Spin Field", centre, ControlFieldShape.Vortex, 7f, 0f, ControlFieldFalloff.Linear, Quaternion.Euler(-90, 0, 0),
                core.transform);

            if (kit.Has("pull", "bass.loudness"))
                kit.Route(kit.Out(kit.Remap(kit.Window("bass.loudness", "200 ms"), Xas2WindowNode.ValuePort, 0, 1, -2f, -10f), "Out", "pull.strength"), pull,
                    ControlForceField.StrengthSlot);
            if (kit.Has("spin", "mood.arousal"))
                kit.Route(kit.Out(kit.Remap(kit.Value("mood.arousal", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, -1, 1, 1f, 10f), "Out", "spin.strength"), spin,
                    ControlForceField.StrengthSlot);
            if (kit.Has("chord push", "harmony.chords"))
            {
                kit.Route(Event(kit, kit.Segment("harmony.chords"), Xas2SegmentNode.StartPort, "chord.pulse"), pull, ControlForceField.PulseSlot);
                FromHsvNode hue = ChordHue(kit);
                kit.DriveColour(glow, hue, "Color", "core.color", emissive: true, gain: 3f);
                var go = new GameObject("Chord Light");
                go.transform.SetParent(core.transform, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 8f;
                light.intensity = 6f;
                LightControlSlot slot = go.AddComponent<LightControlSlot>();
                slot.Configure(light);
                kit.Route(kit.Out(hue, "Color", "light.color", type: ControlValueTypeOption.Color), slot, LightControlSlot.ColorSlot);
                kit.StreamLabel("Chord Label", new Vector3(5f, 4.6f, 0), "harmony.chords", "chord {label}", size: 0.45f);
            }
            if (kit.Has("wander", "timbre.position"))
            {
                // timbre.position (0..1 each) − 0.5, times 3: around the centre.
                var offset = kit.Node<SubtractNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
                kit.Wire(kit.Value("timbre.position", type: ControlValueTypeOption.Vector3), Xas2ValueNode.ValuePort, offset, "A");
                SetPort(offset, "B", new Vector3(0.5f, 0.5f, 0.5f));
                kit.DrivePosition(core, kit.Times3(offset, "Out", 3f), "Out", "core.position");
            }
            attractor.Dispose();
            kit.Finish();
        }

        // ---- P5 -------------------------------------------------------------

        [MenuItem(Menu + "5 Particle Fountains")]
        public static void ParticleFountains()
        {
            Kit kit = Kit.Stage(Folder, "05_ParticleFountains", "Particle Fountains",
                "A fountain per drum class bursts on its hits by velocity; the ambient fountain follows the onset rate, its colour the chord; " +
                "the balance blows them sideways." + PlayModeNote,
                Kit.DemoTrack);
            WindZoneControlSlot wind = WindZoneAt(kit, new Vector3(0, 2, 0), 90);
            using (kit.Group("Drums"))
            if (kit.Has("drum fountains", "drums.hits"))
            {
                // The drum classes are the lanes: Label {i} gives one trigger per class, each into its fountain.
                string[] classes = Phase9DemoTrack.Labels(kit.Catalogue, "drums.hits");
                string velocity = kit.HasAttribute("drums.hits", "velocity") ? "velocity" : "";
                var fountains = new List<GameObject>();
                for (int i = 0; i < classes.Length; i++)
                {
                    float x = -6f + i * 1.8f;
                    fountains.Add(Emitter(kit, classes[i] + " fountain", new Vector3(x, 0.1f, 1f),
                        Phase9DisplayScenes.Clusters[i % Phase9DisplayScenes.Clusters.Length], 0f, 6f, 40f, true).gameObject);
                    kit.Label(classes[i], new Vector3(x, -0.3f, -1.4f), 0.28f);
                }
                kit.LaneGroup("Fountains", fountains);
                string bursts = kit.LaneOut(kit.WithLanes(kit.Events("drums.hits", velocity, "{i}"), classes), Xas2EventsNode.TriggerPort, "{i}.burst",
                    classes, classes.Select(Kit.Slug).ToArray(), ControlSignalKind.Event);
                kit.RouteLanes(bursts, fountains, ParticleSystemControlSlot.BurstSlot, classes.Select(Kit.Slug).ToArray());
            }
            // Start speed 2.5 × at most 2 keeps the fountain below the caption.
            using System.IDisposable ambientGroup = kit.Group("Ambient");
            ParticleSystemControlSlot ambient = Emitter(kit, "Ambient Fountain", new Vector3(5.5f, 0.1f, 1f), Color.white, 80f, 2.5f, 0f, true);
            if (kit.Has("ambient rate", "mix.onsets"))
                kit.Route(kit.Out(kit.Remap(kit.Rate("mix.onsets"), Xas2RateNode.ValuePort, 0, 8, 0.1f, 3f), "Out", "ambient.rate"), ambient,
                    ParticleSystemControlSlot.RateSlot);
            if (kit.Has("ambient speed", "mix.loudness"))
                kit.Route(kit.Out(kit.Remap(kit.Window("mix.loudness", "400 ms"), Xas2WindowNode.ValuePort, 0, 1, 0.5f, 2f), "Out", "ambient.speed"), ambient,
                    ParticleSystemControlSlot.SpeedSlot);
            if (kit.Has("ambient colour", "harmony.chords"))
                kit.Route(kit.Out(ChordHue(kit), "Color", "ambient.color", type: ControlValueTypeOption.Color), ambient, ParticleSystemControlSlot.ColorSlot);
            kit.Label("ambient: mix.onsets rate, loudness, chord", new Vector3(5.5f, -0.3f, -1.4f), 0.22f, width: 4f);
            if (kit.Has("balance wind", "mix.balance"))
                kit.Route(kit.Out(kit.Remap(kit.Value("mix.balance", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, -1, 1, -3f, 3f), "Out", "wind.main"), wind,
                    WindZoneControlSlot.MainSlot);
            ambientGroup.Dispose();
            kit.Finish();
        }

        // ---- P6 -------------------------------------------------------------

        [MenuItem(Menu + "6 Springs")]
        public static void Springs()
        {
            Kit kit = Kit.Stage(Folder, "06_Springs", "Springs",
                "A body per stem on a spring, pulled down by its loudness and kicked by its onsets; a rope plucked by the lead's notes, " +
                "high notes at one end and low notes at the other." + PlayModeNote,
                Kit.DemoTrack);
            // The stems are the lanes: a body each, pushed by its loudness and kicked by its onsets.
            List<string> stems = kit.Stems;
            string[] Names(IEnumerable<string> keys) => keys.Select(Kit.Slug).ToArray();
            using (kit.Group("Stems"))
            {
                var bodies = new List<GameObject>();
                var hooks = new List<GameObject>();
                for (int i = 0; i < stems.Count; i++)
                {
                    float x = -7.5f + i * 1.8f;
                    Rigidbody body = Hanging(kit, stems[i] + " body", new Vector3(x, 5f, 1f), 2f,
                        Phase9DisplayScenes.Clusters[i % Phase9DisplayScenes.Clusters.Length], hooks);
                    body.transform.localScale = Vector3.one * 0.6f;
                    body.gameObject.AddComponent<RigidbodyControlSlot>().Configure(body, Vector3.up, 4f, true);
                    bodies.Add(body.gameObject);
                    kit.Label(stems[i], new Vector3(x, -0.3f, -1.4f), 0.28f);
                }
                kit.LaneGroup("Stem Bodies", bodies);
                kit.LaneGroup("Hooks", hooks);
                List<GameObject> BodiesOf(IEnumerable<string> keys) => keys.Select(stem => bodies[stems.IndexOf(stem)]).ToList();

                List<string> loud = stems.Where(stem => kit.Has(stem + " thrust", stem + ".loudness")).ToList();
                if (loud.Count > 0)
                    kit.RouteLanes(kit.LaneOut(kit.Remap(kit.WithLanes(kit.Window("{i}.loudness", "200 ms"), loud), Xas2WindowNode.ValuePort, 0, 1, 0, -25f),
                        "Out", "{i}.thrust", loud, Names(loud)), BodiesOf(loud), RigidbodyControlSlot.ThrustSlot, Names(loud));
                // Value cannot vary by lane: one wire per choice of it.
                List<string> onsets = stems.Where(stem => kit.Has(stem + " kick", stem + ".onsets")).ToList();
                foreach ((string strength, List<string> keys) in Kit.Partition(onsets, stem => kit.HasAttribute(stem + ".onsets", "strength") ? "strength" : ""))
                    kit.RouteLanes(kit.LaneOut(kit.WithLanes(kit.Events("{i}.onsets", strength), keys), Xas2EventsNode.TriggerPort, "{i}.kick", keys,
                        Names(keys), ControlSignalKind.Event), BodiesOf(keys), RigidbodyControlSlot.KickSlot, Names(keys));
            }

            // The rope: 16 links between two posts; links 4 to 11 can be plucked.
            using System.IDisposable rope = kit.Group("Rope");
            var left = new Vector3(0f, 3.2f, 1f);
            var right = new Vector3(8.5f, 3.2f, 1f);
            Rigidbody Post(string name, Vector3 top)
            {
                GameObject post = Primitive(PrimitiveType.Cube, name, top - new Vector3(0, top.y * 0.5f, 0));
                post.transform.localScale = new Vector3(0.2f, top.y, 0.2f);
                post.GetComponent<MeshRenderer>().sharedMaterial = kit.Material("Pole", new Color(0.6f, 0.6f, 0.65f));
                Rigidbody anchor = post.AddComponent<Rigidbody>();
                anchor.isKinematic = true;
                return anchor;
            }
            Rigidbody previous = Post("Left Post", left);
            Rigidbody end = Post("Right Post", right);
            var links = new List<Rigidbody>();
            const int count = 16;
            float step = (right.x - left.x) / (count + 1);
            for (int i = 0; i < count; i++)
            {
                Rigidbody link = Body(kit, $"Link {i:00}", PrimitiveType.Sphere, left + new Vector3(step * (i + 1), 0, 0), 0.3f, new Color(0.85f, 0.85f, 0.9f),
                    0.2f);
                link.linearDamping = 0.3f;
                Join(link, previous, step);
                links.Add(link);
                previous = link;
            }
            Join(end, previous, step);

            string lead = stems.Find(s => s != "bass" && (s.Contains("voc") || s.Contains("vox") || s.Contains("melod") || s.Contains("lead") || s.Contains("sing")));
            if (lead != null && kit.Has("rope plucks", lead + ".notes", lead + ".pitch") && kit.HasAttribute(lead + ".notes", "pitch")
                && kit.Catalogue.TryGetComponent(lead + ".pitch", out Xas2ComponentInfo pitch))
            {
                // Pitch over the lead's range onto 0..7.99: the link to pluck.
                double low = pitch.HasRange ? pitch.RangeLow : 36, high = pitch.HasRange ? pitch.RangeHigh : 96;
                float gain = (float)(7.99 / (high - low));
                var map = kit.Node<MapPayloadNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
                kit.Wire(kit.Events(lead + ".notes", "pitch"), Xas2EventsNode.TriggerPort, map, "In");
                SetPort(map, "Gain", gain);
                SetPort(map, "Offset", (float)(-low * gain));
                // Eight lanes, one per plucked link; the links stay in the rope, so the route group lists them.
                string[] plucks = Kit.Range(8);
                var dispatch = kit.Node<LaneDispatchNode>(ControlLaneNode.LanesOption, "0..7", "Mode", ControlDispatchMode.ByPayload);
                kit.Wire(map, "Out", dispatch, "In");
                var plucked = new List<GameObject>();
                for (int i = 0; i < plucks.Length; i++)
                {
                    Rigidbody link = links[11 - i];
                    link.gameObject.AddComponent<RigidbodyControlSlot>().Configure(link, Vector3.up, 2.5f, false);
                    plucked.Add(link.gameObject);
                }
                kit.RouteLanes(kit.LaneOut(dispatch, "Out", "pluck.{i}", plucks, kind: ControlSignalKind.Event), plucked, RigidbodyControlSlot.KickSlot,
                    plucks);
                kit.ValueLabel("Lead Note", new Vector3(4.25f, 4.6f, 0), lead + " {0}", 0.45f,
                    new TextArg(kit.Events(lead + ".notes", "pitch"), Xas2EventsNode.PreviousValuePort, TextValueMode.NoteName));
            }
            rope.Dispose();
            kit.Finish();
        }

        private static void Join(Rigidbody body, Rigidbody to, float distance)
        {
            ConfigurableJoint joint = body.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = to;
            joint.autoConfigureConnectedAnchor = false;
            // A ball joint at the midpoint between the two attachment points (a post's top, a link's
            // centre), so each link keeps its distance and swings freely about it.
            static Vector3 Attachment(Rigidbody rigidbody) => rigidbody.isKinematic && rigidbody.name.EndsWith("Post")
                ? rigidbody.transform.TransformPoint(new Vector3(0, 0.5f, 0))
                : rigidbody.position;
            Vector3 middle = (Attachment(body) + Attachment(to)) * 0.5f;
            joint.anchor = body.transform.InverseTransformPoint(middle);
            joint.connectedAnchor = to.transform.InverseTransformPoint(middle);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.linearLimit = new SoftJointLimit { limit = distance * 0.05f };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = 400f, damper = 4f };
        }

        // ---- P7 -------------------------------------------------------------

        [MenuItem(Menu + "7 ProcGeo Membrane")]
        public static void ProcGeoMembrane()
        {
            Kit kit = Kit.Stage(Folder, "07_ProcGeoMembrane", "ProcGeo Membrane",
                "The Phase 1 membrane on the demo track: kicks strike it, snares pulse its field, arousal stiffens it, section intensity damps it.",
                Kit.DemoTrack);
            using System.IDisposable membrane = kit.Group("Membrane");
            var geometry = new GameObject("Procedural Geometry");
            geometry.transform.position = new Vector3(0, 2.4f, 1f);
            geometry.transform.localScale = Vector3.one * 2.2f;
            ProceduralMeshRenderer renderer = geometry.AddComponent<ProceduralMeshRenderer>();
            renderer.SetGeneratorSettings(new IcosphereGeneratorSettings());
            ImpulseWaveSource impulse = geometry.AddComponent<ImpulseWaveSource>();
            impulse.Configure(renderer);
            ProceduralMeshParameters parameters = geometry.AddComponent<ProceduralMeshParameters>();
            parameters.Configure(renderer, impulse);
            GeometryControlSlots slots = GeometryControlSlots.AddFor(parameters);
            GeometryFieldSettings fieldSettings = renderer.FieldSettings;
            fieldSettings.fieldsEnabled = true;
            fieldSettings.pulseEnabled = true;
            renderer.SetFieldSettings(fieldSettings);

            if (kit.Has("kick strikes", "drums.hits"))
            {
                kit.Route(Event(kit, kit.Events("drums.hits", label: "kick"), Xas2EventsNode.TriggerPort, "procgeo.impulse.trigger"), slots,
                    "procgeo.impulse.trigger");
                kit.Route(kit.Out(kit.Remap(kit.Punch("drums.hits", "snare", decay: "250 ms"), Xas2EnvelopeNode.ValuePort, 0, 1, 1f, 18f), "Out",
                    "procgeo.field.pulseAmplitude"), slots, "procgeo.field.pulseAmplitude");
            }
            if (kit.Has("stiffness", "mood.arousal"))
                kit.Route(kit.Out(kit.Remap(kit.Value("mood.arousal", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, -1, 1, 120f, 540f), "Out",
                    "procgeo.simulation.stiffness"), slots, "procgeo.simulation.stiffness");
            if (kit.Has("damping", "structure.sections") && kit.HasAttribute("structure.sections", "intensity"))
                kit.Route(kit.Out(kit.Remap(kit.Glide("structure.sections", "intensity", "1 bar"), Xas2GlideNode.ValuePort, 0, 1, 4f, 0.5f), "Out",
                    "procgeo.simulation.damping"), slots, "procgeo.simulation.damping");
            membrane.Dispose();
            using (kit.Group("Readouts"))
                kit.StreamLabel("Section Label", new Vector3(0, 5.0f, 0), "structure.sections", "section {label}", size: 0.45f);
            kit.Finish();
        }
    }
}
