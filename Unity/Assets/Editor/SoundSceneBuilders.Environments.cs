// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13 and §5.14, M17: the environments' builders).

using System.Collections.Generic;
using Sonosthesia.Sound.Demos;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Sonosthesia.Sound.Editor;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// The environments of phase 5 (plan §5.14), built from the kit of §5.13: a listener rig, the
    /// emitters, a director whose moods are written here from a table, the band and a night
    /// volume. The moods' numbers are starting values for the owner to tune (plan §7).
    /// </summary>
    public static partial class SoundSceneBuilders
    {
        const string EnvironmentBandUxml = SceneFolder + "Demos/EnvironmentBand.uxml";
        const string EnvironmentBandCompactUxml = SceneFolder + "Demos/EnvironmentBandCompact.uxml";

        static TextAsset WavetablePatch(string name) => Load<TextAsset>(SoundFolders.WavetablePatches + "/" + name + ".json");
        static TextAsset ResonatorPatch(string name) => Load<TextAsset>(SoundFolders.Patches + "/" + name + ".json");

        /// <summary>The camera on its rig, with the listener, post-processing on (for the bloom).</summary>
        static ListenerRig EnvironmentRig(Color background, Vector3 centre, Vector2 radii, float height, float lookHeight)
        {
            Camera camera = Camera(new Vector3(centre.x, height, centre.z - radii.y), Quaternion.identity, background, listener: true);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 120f;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var rig = camera.gameObject.AddComponent<ListenerRig>();
            rig.centre = centre;
            rig.radii = radii;
            rig.height = height;
            rig.lookHeight = lookHeight;
            return rig;
        }

        /// <summary>A global volume with bloom, its profile in <see cref="MaterialFolder"/> (created when missing, set whenever built).</summary>
        static void NightVolume(string name, float intensity, float threshold, float scatter)
        {
            string path = MaterialFolder(name) + name + "Volume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                System.IO.Directory.CreateDirectory(MaterialFolder(name));
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(true);
                bloom.name = "Bloom";
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }
            bloom.active = true;
            bloom.intensity.Override(intensity);
            bloom.threshold.Override(threshold);
            bloom.scatter.Override(scatter);
            EditorUtility.SetDirty(bloom);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);

            var go = new GameObject(name + " Volume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static void Night(Color ambient, Color fog, float fogDensity, Color moon, float moonIntensity, Vector3 moonEuler)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            // No sky: reflections of the default skybox would light the water grey.
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.reflectionIntensity = 0f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = fogDensity;
            var go = new GameObject("Moon");
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(moonEuler));
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = moon;
            light.intensity = moonIntensity;
            light.shadows = LightShadows.None;
        }

        /// <summary>What an emitter starts with: its patch in a mood, without the reverb, which the scene shares.</summary>
        static SynthPatch DryPatch(EnvironmentMood mood, string role) => EnvironmentReverb.TakeFrom(SynthPatch.FromJson(mood.PatchFor(role).text)).patch;

        /// <summary>The generator <typeparamref name="T"/> on its own audio source on <paramref name="go"/>, as an emitter of <paramref name="role"/>.</summary>
        static SoundEmitter AddEmitter<T>(GameObject go, string role, SynthPatch patch) where T : SynthGeneratorBase
        {
            go.AddComponent<AudioSource>().playOnAwake = false;
            T generator = go.AddComponent<T>();
            switch (generator)
            {
                case WavetableSynthGenerator w:
                    w.tables = Sonosthesia.Sound.Editor.FactoryWavetables.CreateAsset();
                    if (patch != null) w.initialPatch = patch;
                    break;
                case ResonatorGenerator r:
                    if (patch != null) r.initialPatch = patch;
                    break;
                case SubtractiveSynthGenerator s:
                    if (patch != null) s.initialPatch = patch;
                    break;
            }
            var emitter = go.AddComponent<SoundEmitter>();
            emitter.generator = generator;
            emitter.role = role;
            return emitter;
        }

        /// <summary>
        /// The one reverb of an environment (phase 8 plan §5.8): a bus, and a send to it on each
        /// emitter, at the level the first mood's patch asks for. A send adds nothing with distance: the
        /// patches' own reverbs were heard from where their emitters are, and the balance is theirs.
        /// </summary>
        static void AddSharedReverb(EnvironmentDirector director)
        {
            EnvironmentMood first = director.moods[0];
            var bus = new GameObject("Reverb").AddComponent<SoundBus>();
            first.TryValue(EnvironmentReverb.DecayValue, 0f, out float decay);
            first.TryValue(EnvironmentReverb.DampingValue, 0f, out float damping);
            EnvironmentReverb.SetUp(bus, decay, damping);
            director.bus = bus;
            foreach (SoundEmitter emitter in director.emitters)
            {
                var send = emitter.gameObject.AddComponent<SoundSend>();
                send.bus = bus;
                send.farLevelDb = 0f;
                send.levelDb = EnvironmentReverb.TakeFrom(SynthPatch.FromJson(first.PatchFor(emitter.role).text)).sendDb;
            }
        }

        /// <summary>The band of an environment: the full document on a desktop, the compact one on a phone, the scene menu.</summary>
        static EnvironmentBand AddEnvironmentBand(string title, EnvironmentDirector director, ListenerRig rig, MonoBehaviour touch)
        {
            var go = new GameObject("Environment Band");
            go.SetActive(false);
            var renderer = go.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(EnvironmentBandUxml);
            AddBandChooser(go, EnvironmentBandUxml, EnvironmentBandCompactUxml);
            var band = go.AddComponent<EnvironmentBand>();
            band.title = title;
            band.director = director;
            band.rig = rig;
            band.sceneCamera = rig.GetComponent<Camera>();
            band.touch = touch;
            AddSceneMenu(go);
            go.SetActive(true);
            return band;
        }

        static EnvironmentMood Mood(string name, int root, int[] scale, Color[] palette, RolePatch[] patches, MoodValue[] values, MoodMacro[] macros) =>
            new EnvironmentMood
            {
                name = name, root = root, scale = scale, palette = palette,
                patches = new List<RolePatch>(patches), values = new List<MoodValue>(values), macros = new List<MoodMacro>(macros),
            };

        static MoodValue Constant(string name, float value) => new MoodValue(name, value, value);

        // ---------------------------------------------------------------- Drift

        /// <summary>The roles of Drift's emitters.</summary>
        public const string DriftLanternRole = "lantern", DriftChimeRole = "chime";
        public const int DriftLanterns = 5, DriftRods = 6;
        public const float DriftChimeTop = 3f, DriftRodLength = 0.8f, DriftRodRadius = 0.025f, DriftRingRadius = 0.22f;
        public const float DriftClapperRadius = 0.07f, DriftClapperLength = 0.5f;

        /// <summary>
        /// Drift's three moods (plan §5.14): Calm patches only, from the factory sets' tags. Values:
        /// the swell's amplitude (m), the wind (a share of <c>Drift.windScale</c>), the current
        /// (m/s), the lanterns' degrees of the scale and the first rod's.
        /// </summary>
        public static EnvironmentMood[] DriftMoods() => new[]
        {
            Mood("Dusk", 50, new[] { 0, 2, 4, 7, 9 },
                new[] { new Color(1f, 0.55f, 0.2f), new Color(1f, 0.3f, 0.42f), new Color(1f, 0.7f, 0.4f) },
                new[] { new RolePatch(DriftLanternRole, WavetablePatch("VowelPad")), new RolePatch(DriftChimeRole, ResonatorPatch("WoodenBar")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 4f), Constant(EnvironmentReverb.DampingValue, 0.3f),
                        new MoodValue(Drift.SwellValue, 0.03f, 0.35f), new MoodValue(Drift.WindValue, 0f, 1f), new MoodValue(Drift.CurrentValue, 0.03f, 0.25f),
                        Constant(Drift.LanternLowValue, 3f), Constant(Drift.LanternHighValue, 8f), Constant(Drift.ChimeDegreeValue, 5f) },
                new[] { new MoodMacro(DriftLanternRole, "Macro3", 0.1f, 0.7f) }),
            Mood("Glass", 52, new[] { 0, 2, 4, 7, 9 },
                new[] { new Color(0.4f, 0.8f, 1f), new Color(0.8f, 0.7f, 1f), new Color(0.7f, 0.9f, 1f) },
                new[] { new RolePatch(DriftLanternRole, WavetablePatch("GlassChoir")), new RolePatch(DriftChimeRole, ResonatorPatch("BrightChime")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 5f), Constant(EnvironmentReverb.DampingValue, 0.3f),
                        new MoodValue(Drift.SwellValue, 0.03f, 0.3f), new MoodValue(Drift.WindValue, 0f, 1f), new MoodValue(Drift.CurrentValue, 0.03f, 0.2f),
                        Constant(Drift.LanternLowValue, 5f), Constant(Drift.LanternHighValue, 10f), Constant(Drift.ChimeDegreeValue, 8f) },
                new[] { new MoodMacro(DriftLanternRole, "Macro3", 0.2f, 0.75f) }),
            Mood("Deep", 38, new[] { 0, 3, 5, 7, 10 },
                new[] { new Color(0.15f, 0.3f, 1f), new Color(0.1f, 0.8f, 0.6f), new Color(0.4f, 0.5f, 0.8f) },
                new[] { new RolePatch(DriftLanternRole, WavetablePatch("DeepGrowl")), new RolePatch(DriftChimeRole, ResonatorPatch("DullStone")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 1.5f), Constant(EnvironmentReverb.DampingValue, 0f),
                        new MoodValue(Drift.SwellValue, 0.05f, 0.45f), new MoodValue(Drift.WindValue, 0f, 0.6f), new MoodValue(Drift.CurrentValue, 0.02f, 0.2f),
                        Constant(Drift.LanternLowValue, 0f), Constant(Drift.LanternHighValue, 4f), Constant(Drift.ChimeDegreeValue, 5f) },
                new[] { new MoodMacro(DriftLanternRole, "Macro1", 0.15f, 0.6f) }),
        };

        [MenuItem("Sonosthesia/Sound/Scenes/Drift")]
        public static void BuildDrift()
        {
            Scene scene = NewScene();
            var background = new Color(0.01f, 0.015f, 0.035f);
            ListenerRig rig = EnvironmentRig(background, Vector3.zero, new Vector2(7f, 5f), 2f, 1f);
            Night(new Color(0.05f, 0.06f, 0.1f), new Color(0.02f, 0.03f, 0.06f), 0.035f, new Color(0.6f, 0.7f, 1f), 0.25f, new Vector3(35f, -40f, 0f));
            NightVolume("Drift", 1.4f, 0.9f, 0.7f);

            Material waterMaterial = EnsureMaterial("DriftWater", "Universal Render Pipeline/Lit", new Color(0.02f, 0.04f, 0.07f), emission: false);
            waterMaterial.SetFloat("_Smoothness", 0.92f);
            EditorUtility.SetDirty(waterMaterial);
            Material lanternMaterial = EnsureMaterial("DriftLantern", "Universal Render Pipeline/Lit", new Color(0.15f, 0.12f, 0.1f), emission: true);
            Material rodMaterial = EnsureMaterial("DriftRod", "Universal Render Pipeline/Lit", new Color(0.55f, 0.45f, 0.35f), emission: true);
            Material frameMaterial = EnsureMaterial("DriftFrame", "Universal Render Pipeline/Lit", new Color(0.12f, 0.1f, 0.09f), emission: false);
            Material ringMaterial = EnsureMaterial("DriftRing", "Universal Render Pipeline/Particles/Unlit", new Color(0.6f, 0.8f, 1f), emission: false);
            PhysicsMaterial rodPhysics = EnsurePhysicsMaterial("DriftRod", bounciness: 0.3f, friction: 0.2f);
            AssetDatabase.SaveAssets();

            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            UnityEngine.Object.DestroyImmediate(water.GetComponent<Collider>()); // the lanterns float by force; nothing rests on the water
            water.transform.localScale = new Vector3(1.4f, 1f, 1.4f);
            water.GetComponent<MeshRenderer>().sharedMaterial = waterMaterial;

            var directorObject = new GameObject("Director");
            var director = directorObject.AddComponent<EnvironmentDirector>();
            director.moods = new List<EnvironmentMood>(DriftMoods());
            director.energy = 0.5f;
            var drift = directorObject.AddComponent<Drift>();
            drift.director = director;
            EnvironmentMood first = director.moods[0];

            var lanterns = new GameObject("Lanterns").transform;
            for (int i = 0; i < DriftLanterns; i++)
            {
                GameObject l = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                l.name = "Lantern " + i;
                l.transform.SetParent(lanterns, false);
                float a = 2f * Mathf.PI * i / DriftLanterns;
                l.transform.localPosition = new Vector3(2.6f * Mathf.Cos(a), 0.1f, 2.6f * Mathf.Sin(a));
                l.transform.localScale = Vector3.one * 0.3f;
                var r = l.GetComponent<MeshRenderer>();
                r.sharedMaterial = lanternMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                var body = l.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                SoundEmitter emitter = AddEmitter<WavetableSynthGenerator>(l, DriftLanternRole, DryPatch(first, DriftLanternRole));
                var lantern = l.AddComponent<DriftLantern>();
                lantern.emitter = emitter;
                lantern.glow = r;
                drift.lanterns.Add(lantern);
                director.emitters.Add(emitter);
            }

            var chime = new GameObject("Chime").transform;
            chime.localPosition = new Vector3(0f, DriftChimeTop, 0f);
            GameObject disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "Frame";
            UnityEngine.Object.DestroyImmediate(disk.GetComponent<Collider>());
            disk.transform.SetParent(chime, false);
            disk.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            disk.transform.localScale = new Vector3(0.62f, 0.015f, 0.62f);
            disk.GetComponent<MeshRenderer>().sharedMaterial = frameMaterial;
            GameObject rope = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rope.name = "Rope";
            UnityEngine.Object.DestroyImmediate(rope.GetComponent<Collider>());
            rope.transform.SetParent(chime, false);
            rope.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            rope.transform.localScale = new Vector3(0.015f, 1f, 0.015f);
            rope.GetComponent<MeshRenderer>().sharedMaterial = frameMaterial;

            for (int i = 0; i < DriftRods; i++)
            {
                GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                rod.name = "Rod " + i;
                rod.transform.SetParent(chime, false);
                float a = 2f * Mathf.PI * i / DriftRods;
                var top = new Vector3(DriftRingRadius * Mathf.Cos(a), 0f, DriftRingRadius * Mathf.Sin(a));
                rod.transform.localPosition = top - new Vector3(0f, DriftRodLength * 0.5f, 0f);
                rod.transform.localScale = new Vector3(2f * DriftRodRadius, DriftRodLength * 0.5f, 2f * DriftRodRadius);
                rod.GetComponent<MeshRenderer>().sharedMaterial = rodMaterial;
                rod.GetComponent<CapsuleCollider>().sharedMaterial = rodPhysics;
                var body = rod.AddComponent<Rigidbody>();
                body.mass = 0.3f;
                body.linearDamping = 0.05f;
                body.angularDamping = 0.4f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var joint = rod.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = new Vector3(0f, 1f, 0f); // the capsule's top, in its local units
                joint.connectedAnchor = chime.TransformPoint(top);
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = ConfigurableJointMotion.Limited;
                joint.angularYMotion = ConfigurableJointMotion.Locked;
                joint.angularZMotion = ConfigurableJointMotion.Limited;
                joint.lowAngularXLimit = new SoftJointLimit { limit = -35f };
                joint.highAngularXLimit = new SoftJointLimit { limit = 35f };
                joint.angularZLimit = new SoftJointLimit { limit = 35f };
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                SoundEmitter emitter = AddEmitter<ResonatorGenerator>(rod, DriftChimeRole, DryPatch(first, DriftChimeRole));
                rod.AddComponent<ResonatorState>();
                var chimeRod = rod.AddComponent<ChimeRod>();
                chimeRod.emitter = emitter;
                chimeRod.scene = drift;
                chimeRod.index = i;
                drift.rods.Add(chimeRod);
                director.emitters.Add(emitter);
            }

            GameObject clapper = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            clapper.name = "Clapper";
            clapper.transform.SetParent(chime, false);
            clapper.transform.localPosition = new Vector3(0f, -DriftClapperLength, 0f);
            clapper.transform.localScale = Vector3.one * (2f * DriftClapperRadius);
            clapper.GetComponent<MeshRenderer>().sharedMaterial = frameMaterial;
            clapper.GetComponent<SphereCollider>().sharedMaterial = rodPhysics;
            var clapperBody = clapper.AddComponent<Rigidbody>();
            clapperBody.mass = 0.5f;
            clapperBody.linearDamping = 0.1f;
            clapperBody.angularDamping = 0.5f;
            clapperBody.interpolation = RigidbodyInterpolation.Interpolate;
            clapperBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var clapperJoint = clapper.AddComponent<ConfigurableJoint>();
            clapperJoint.autoConfigureConnectedAnchor = false;
            clapperJoint.anchor = new Vector3(0f, DriftClapperLength / (2f * DriftClapperRadius), 0f);
            clapperJoint.connectedAnchor = chime.position;
            clapperJoint.xMotion = clapperJoint.yMotion = clapperJoint.zMotion = ConfigurableJointMotion.Locked;
            clapperJoint.projectionMode = JointProjectionMode.PositionAndRotation;
            drift.clapper = clapperBody;

            var ringsRoot = new GameObject("Rings").transform;
            var rings = new LineRenderer[4];
            for (int i = 0; i < rings.Length; i++)
            {
                var go = new GameObject("Ring " + i);
                go.transform.SetParent(ringsRoot, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.loop = true;
                line.positionCount = Drift.RingPoints;
                line.widthMultiplier = 0.03f;
                line.sharedMaterial = ringMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                rings[i] = line;
            }
            drift.rings = rings;

            AddSharedReverb(director);
            AddEnvironmentBand("Drift", director, rig, drift);
            Save(scene, "Drift");
        }

        // ---------------------------------------------------------------- Orbits

        /// <summary>The roles of Orbits' emitters.</summary>
        public const string OrbitsBodyRole = "body", OrbitsImpactRole = "impact";
        public const int OrbitsBodies = 8, OrbitsImpacts = 2;
        public const float OrbitsPlaneHeight = 1f, OrbitsBodyRadius = 0.15f;

        /// <summary>
        /// Orbits' three moods (plan §5.14): Tidal (a free glissando on vowel tables, Flowing),
        /// Clockwork (the scale's steps, a step modulator at one tempo, Flowing), Ember (low growls
        /// through the drive, Charged). Values: the attraction (m³/s²), the radius of the bodies' rings
        /// round their home attractor (m; each body's is 0.6 to 1.4 of it), their speed as a share of
        /// the circular speed there, how far the pitch keeps to the scale (0 free, 1 on its
        /// steps), the tempo of the step modulators (0: the patch's own rate), the first body's
        /// degree.
        /// </summary>
        public static EnvironmentMood[] OrbitsMoods() => new[]
        {
            Mood("Tidal", 50, new[] { 0, 2, 3, 5, 7, 9, 10 },
                new[] { new Color(0.3f, 0.6f, 1f), new Color(0.4f, 1f, 0.85f), new Color(0.85f, 0.92f, 1f) },
                new[] { new RolePatch(OrbitsBodyRole, WavetablePatch("FeedbackChoir")), new RolePatch(OrbitsImpactRole, ResonatorPatch("BronzePlate")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 5f), Constant(EnvironmentReverb.DampingValue, 0.3f),
                        new MoodValue(Orbits.AttractionValue, 0.8f, 3f), new MoodValue(Orbits.RadiusValue, 2.2f, 0.9f), new MoodValue(Orbits.SpeedValue, 0.9f, 1.1f),
                        Constant(Orbits.StepsValue, 0f), Constant(Orbits.TempoValue, 0f), Constant(Orbits.DegreeValue, 0f) },
                new[] { new MoodMacro(OrbitsBodyRole, "Macro2", 0.2f, 0.8f) }),
            Mood("Clockwork", 57, new[] { 0, 2, 4, 7, 9 },
                new[] { new Color(1f, 0.75f, 0.3f), new Color(1f, 0.95f, 0.6f), new Color(1f, 0.85f, 0.5f) },
                new[] { new RolePatch(OrbitsBodyRole, WavetablePatch("StepSweep")), new RolePatch(OrbitsImpactRole, ResonatorPatch("BronzePlate")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 4f), Constant(EnvironmentReverb.DampingValue, 0f),
                        new MoodValue(Orbits.AttractionValue, 1f, 3.5f), new MoodValue(Orbits.RadiusValue, 2f, 0.85f), new MoodValue(Orbits.SpeedValue, 0.9f, 1.1f),
                        Constant(Orbits.StepsValue, 1f), Constant(Orbits.TempoValue, 96f), Constant(Orbits.DegreeValue, 0f) },
                new[] { new MoodMacro(OrbitsBodyRole, "Macro1", 0.3f, 0.8f) }),
            Mood("Ember", 33, new[] { 0, 3, 5, 7, 10 },
                new[] { new Color(1f, 0.25f, 0.1f), new Color(1f, 0.6f, 0.15f), new Color(1f, 0.4f, 0.2f) },
                new[] { new RolePatch(OrbitsBodyRole, WavetablePatch("RingBass")), new RolePatch(OrbitsImpactRole, ResonatorPatch("LowGong")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 6f), Constant(EnvironmentReverb.DampingValue, 0f),
                        new MoodValue(Orbits.AttractionValue, 1.2f, 4f), new MoodValue(Orbits.RadiusValue, 1.9f, 0.8f), new MoodValue(Orbits.SpeedValue, 0.9f, 1.15f),
                        Constant(Orbits.StepsValue, 0.4f), Constant(Orbits.TempoValue, 0f), Constant(Orbits.DegreeValue, 0f) },
                new[] { new MoodMacro(OrbitsBodyRole, "Macro2", 0.2f, 0.7f) }),
        };

        [MenuItem("Sonosthesia/Sound/Scenes/Orbits")]
        public static void BuildOrbits()
        {
            Scene scene = NewScene();
            var background = new Color(0.01f, 0.01f, 0.025f);
            ListenerRig rig = EnvironmentRig(background, new Vector3(0f, OrbitsPlaneHeight, 0f), new Vector2(5.5f, 4.5f), 7f, OrbitsPlaneHeight);
            Night(new Color(0.04f, 0.04f, 0.07f), new Color(0.01f, 0.01f, 0.03f), 0.02f, new Color(0.7f, 0.75f, 1f), 0.2f, new Vector3(50f, -30f, 0f));
            NightVolume("Orbits", 1.1f, 0.9f, 0.6f);

            Material bodyMaterial = EnsureMaterial("OrbitsBody", "Universal Render Pipeline/Lit", new Color(0.1f, 0.1f, 0.12f), emission: true);
            Material attractorMaterial = EnsureMaterial("OrbitsAttractor", "Universal Render Pipeline/Lit", new Color(0.05f, 0.05f, 0.05f), emission: true);
            Material flashMaterial = EnsureMaterial("OrbitsFlash", "Universal Render Pipeline/Lit", new Color(0.02f, 0.02f, 0.02f), emission: true);
            Material trailMaterial = EnsureMaterial("OrbitsTrail", "Universal Render Pipeline/Particles/Unlit", Color.white, emission: false);
            PhysicsMaterial bodyPhysics = EnsurePhysicsMaterial("OrbitsBody", bounciness: 0.6f, friction: 0f);
            AssetDatabase.SaveAssets();

            var directorObject = new GameObject("Director");
            var director = directorObject.AddComponent<EnvironmentDirector>();
            director.moods = new List<EnvironmentMood>(OrbitsMoods());
            director.energy = 0.5f;
            var orbits = directorObject.AddComponent<Orbits>();
            orbits.director = director;
            orbits.planeHeight = OrbitsPlaneHeight;
            EnvironmentMood first = director.moods[0];

            var attractorRoot = new GameObject("Attractors").transform;
            orbits.attractors = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject a = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                a.name = "Attractor " + i;
                UnityEngine.Object.DestroyImmediate(a.GetComponent<Collider>());
                a.transform.SetParent(attractorRoot, false);
                a.transform.position = orbits.AttractorPath(i, 0.0);
                a.transform.localScale = Vector3.one * 0.5f;
                var r = a.GetComponent<MeshRenderer>();
                r.sharedMaterial = attractorMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                orbits.attractors[i] = a.transform;
            }

            var bodyRoot = new GameObject("Bodies").transform;
            float startRadius = first.values.Find(v => v.name == Orbits.RadiusValue).At(0.5f);
            for (int i = 0; i < OrbitsBodies; i++)
            {
                GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "Body " + i;
                b.transform.SetParent(bodyRoot, false);
                // On its ring round its home attractor (Orbits.HomeOf, Orbits.Spread), the bodies of a home spread round it.
                int homes = orbits.attractors.Length, slot = i / homes, perHome = (OrbitsBodies + homes - 1) / homes;
                float radius = startRadius * (perHome > 1 ? 0.6f + 0.8f * slot / (perHome - 1) : 1f);
                float a = 2.4f * slot + Mathf.PI * (i % homes);
                b.transform.position = orbits.attractors[i % homes].position + new Vector3(radius * Mathf.Cos(a), 0f, radius * Mathf.Sin(a));
                b.transform.localScale = Vector3.one * (2f * OrbitsBodyRadius);
                var r = b.GetComponent<MeshRenderer>();
                r.sharedMaterial = bodyMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                b.GetComponent<SphereCollider>().sharedMaterial = bodyPhysics;
                var body = b.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.useGravity = false;
                body.linearDamping = 0f;
                body.angularDamping = 0.5f;
                body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var trail = b.AddComponent<TrailRenderer>();
                trail.time = 1.2f;
                trail.minVertexDistance = 0.05f;
                trail.widthMultiplier = 0.03f;
                trail.sharedMaterial = trailMaterial;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                SoundEmitter emitter = AddEmitter<WavetableSynthGenerator>(b, OrbitsBodyRole, DryPatch(first, OrbitsBodyRole));
                var orbitBody = b.AddComponent<OrbitBody>();
                orbitBody.emitter = emitter;
                orbitBody.trail = trail;
                orbitBody.glow = r;
                orbitBody.scene = orbits;
                orbitBody.index = i;
                orbits.bodies.Add(orbitBody);
                director.emitters.Add(emitter);
            }

            var impactRoot = new GameObject("Impacts").transform;
            for (int i = 0; i < OrbitsImpacts; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Impact " + i;
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(impactRoot, false);
                go.transform.position = new Vector3(i == 0 ? -1f : 1f, OrbitsPlaneHeight, 0f);
                go.transform.localScale = Vector3.one * 0.45f;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = flashMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.enabled = false;
                SoundEmitter emitter = AddEmitter<ResonatorGenerator>(go, OrbitsImpactRole, DryPatch(first, OrbitsImpactRole));
                go.AddComponent<ResonatorState>();
                var impact = go.AddComponent<OrbitImpact>();
                impact.emitter = emitter;
                impact.glow = r;
                orbits.impacts.Add(impact);
                director.emitters.Add(emitter);
            }

            AddSharedReverb(director);
            AddEnvironmentBand("Orbits", director, rig, orbits);
            Save(scene, "Orbits");
        }

        // ---------------------------------------------------------------- Storm

        /// <summary>The roles of Storm's emitters.</summary>
        public const string StormArcRole = "arc", StormHumRole = "hum", StormPlateRole = "plate";
        public const int StormElectrodes = 6, StormArcs = 4, StormHangingPlates = 3, StormBalls = 12;
        public const float StormFloorRadius = 4.4f;

        /// <summary>
        /// Storm's three moods (plan §5.14): Static (sparse crackle and glassy ticks, Flowing
        /// patches), Coil (arcs on the scale, gated by a step modulator at the tempo, Charged),
        /// Overload (dense, low and driven, Charged). Values: the charge each electrode gathers per
        /// second, the sum of two charges at which they discharge, how far the arcs' pitch keeps to
        /// the scale (0 free, 1 on its steps), the tempo of the arcs' step modulators (0: the
        /// patch's own rate).
        /// </summary>
        public static EnvironmentMood[] StormMoods() => new[]
        {
            Mood("Static", 64, new[] { 0, 2, 4, 7, 9 },
                new[] { new Color(0.6f, 0.85f, 1f), new Color(0.9f, 0.85f, 1f), new Color(0.5f, 0.75f, 1f) },
                new[] { new RolePatch(StormArcRole, WavetablePatch("GlassLead")), new RolePatch(StormHumRole, WavetablePatch("DeepHum")), new RolePatch(StormPlateRole, ResonatorPatch("SmallGlass")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 5f), Constant(EnvironmentReverb.DampingValue, 0.2f),
                        new MoodValue(Storm.ChargeRateValue, 0.0012f, 0.5f), new MoodValue(Storm.ThresholdValue, 0.25f, 0.7f),
                        Constant(Storm.StepsValue, 0f), Constant(Storm.TempoValue, 0f) },
                new[] { new MoodMacro(StormArcRole, "Macro1", 0.2f, 0.7f) }),
            Mood("Coil", 57, new[] { 0, 3, 5, 7, 10 },
                new[] { new Color(0.7f, 0.4f, 1f), new Color(1f, 0.45f, 0.9f), new Color(0.75f, 0.5f, 1f) },
                new[] { new RolePatch(StormArcRole, WavetablePatch("GateStorm")), new RolePatch(StormHumRole, WavetablePatch("RingDrone")), new RolePatch(StormPlateRole, ResonatorPatch("BronzePlate")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 3f), Constant(EnvironmentReverb.DampingValue, 0.2f),
                        new MoodValue(Storm.ChargeRateValue, 0.0015f, 1f), new MoodValue(Storm.ThresholdValue, 0.3f, 1f),
                        Constant(Storm.StepsValue, 1f), Constant(Storm.TempoValue, 120f) },
                new[] { new MoodMacro(StormArcRole, "Macro3", 0.2f, 0.8f) }),
            Mood("Overload", 36, new[] { 0, 1, 3, 5, 7, 8, 10 },
                new[] { new Color(1f, 0.5f, 0.15f), new Color(1f, 0.9f, 0.7f), new Color(1f, 0.6f, 0.3f) },
                new[] { new RolePatch(StormArcRole, WavetablePatch("MetalSwarm")), new RolePatch(StormHumRole, WavetablePatch("NoisePad")), new RolePatch(StormPlateRole, ResonatorPatch("LowGong")) },
                new[] { Constant(EnvironmentReverb.DecayValue, 3.5f), Constant(EnvironmentReverb.DampingValue, 0.3f),
                        new MoodValue(Storm.ChargeRateValue, 0.002f, 1.4f), new MoodValue(Storm.ThresholdValue, 0.3f, 1f),
                        Constant(Storm.StepsValue, 0.3f), Constant(Storm.TempoValue, 0f) },
                new[] { new MoodMacro(StormArcRole, "Macro4", 0.2f, 0.8f) }),
        };

        [MenuItem("Sonosthesia/Sound/Scenes/Storm")]
        public static void BuildStorm()
        {
            Scene scene = NewScene();
            var background = new Color(0.01f, 0.01f, 0.02f);
            ListenerRig rig = EnvironmentRig(background, new Vector3(0f, 1f, 0f), new Vector2(8f, 6.5f), 4.5f, 0.8f);
            Night(new Color(0.05f, 0.05f, 0.08f), new Color(0.01f, 0.01f, 0.03f), 0.02f, new Color(0.7f, 0.75f, 1f), 0.25f, new Vector3(55f, -30f, 0f));
            NightVolume("Storm", 1.3f, 0.9f, 0.7f);

            Material postMaterial = EnsureMaterial("StormPost", "Universal Render Pipeline/Lit", new Color(0.12f, 0.12f, 0.14f), emission: false);
            Material tipMaterial = EnsureMaterial("StormTip", "Universal Render Pipeline/Lit", new Color(0.15f, 0.15f, 0.18f), emission: true);
            Material plateMaterial = EnsureMaterial("StormPlate", "Universal Render Pipeline/Lit", new Color(0.3f, 0.3f, 0.32f), emission: true);
            Material floorMaterial = EnsureMaterial("StormFloor", "Universal Render Pipeline/Lit", new Color(0.08f, 0.08f, 0.09f), emission: true);
            Material ballMaterial = EnsureMaterial("StormBall", "Universal Render Pipeline/Lit", new Color(0.6f, 0.6f, 0.65f), emission: false);
            Material arcMaterial = EnsureMaterial("StormArc", "Universal Render Pipeline/Particles/Unlit", Color.white, emission: false);
            PhysicsMaterial ballPhysics = EnsurePhysicsMaterial("StormBall", bounciness: 0.25f, friction: 0.3f);
            PhysicsMaterial platePhysics = EnsurePhysicsMaterial("StormPlate", bounciness: 0.3f, friction: 0.4f);
            AssetDatabase.SaveAssets();

            var directorObject = new GameObject("Director");
            var director = directorObject.AddComponent<EnvironmentDirector>();
            director.moods = new List<EnvironmentMood>(StormMoods());
            director.energy = 0.5f;
            var storm = directorObject.AddComponent<Storm>();
            storm.director = director;
            storm.floorRadius = StormFloorRadius;
            EnvironmentMood first = director.moods[0];

            // The floor plate, and an invisible rim that keeps the debris on it.
            var stage = new GameObject("Stage").transform;
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor Plate";
            floor.transform.SetParent(stage, false);
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(2f * StormFloorRadius, 0.2f, 2f * StormFloorRadius);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;
            floor.GetComponent<BoxCollider>().sharedMaterial = platePhysics;
            for (int i = 0; i < 16; i++)
            {
                float a = 2f * Mathf.PI * i / 16f;
                var rim = new GameObject("Rim " + i);
                rim.transform.SetParent(stage, false);
                rim.transform.position = new Vector3((StormFloorRadius + 0.3f) * Mathf.Cos(a), 0.6f, (StormFloorRadius + 0.3f) * Mathf.Sin(a));
                rim.transform.rotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                var box = rim.AddComponent<BoxCollider>();
                box.size = new Vector3(0.2f, 1.2f, 2f * Mathf.PI * (StormFloorRadius + 0.3f) / 16f + 0.2f);
                box.sharedMaterial = platePhysics;
            }

            // Six electrodes of alternate polarity on a ring, at radii and heights that differ, so the arcs' lengths do.
            var electrodeRoot = new GameObject("Electrodes").transform;
            storm.electrodes = new StormElectrode[StormElectrodes];
            float[] radii = { 3.0f, 2.6f, 3.3f, 2.8f, 3.2f, 2.5f };
            float[] heights = { 1.6f, 1.9f, 1.4f, 2.0f, 1.7f, 1.5f };
            for (int i = 0; i < StormElectrodes; i++)
            {
                float a = 2f * Mathf.PI * i / StormElectrodes;
                var root = new GameObject("Electrode " + i);
                root.transform.SetParent(electrodeRoot, false);
                root.transform.position = new Vector3(radii[i] * Mathf.Cos(a), 0f, radii[i] * Mathf.Sin(a));
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Post";
                post.transform.SetParent(root.transform, false);
                post.transform.localPosition = new Vector3(0f, heights[i] / 2f, 0f);
                post.transform.localScale = new Vector3(0.08f, heights[i] / 2f, 0.08f);
                post.GetComponent<MeshRenderer>().sharedMaterial = postMaterial;
                GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                tip.name = "Tip";
                UnityEngine.Object.DestroyImmediate(tip.GetComponent<Collider>());
                tip.transform.SetParent(root.transform, false);
                tip.transform.localPosition = new Vector3(0f, heights[i], 0f);
                tip.transform.localScale = Vector3.one * 0.24f;
                var tipRenderer = tip.GetComponent<MeshRenderer>();
                tipRenderer.sharedMaterial = tipMaterial;
                tipRenderer.shadowCastingMode = ShadowCastingMode.Off;
                var electrode = root.AddComponent<StormElectrode>();
                electrode.top = tip.transform;
                electrode.glow = tipRenderer;
                electrode.polarity = i % 2 == 0 ? 1 : -1;
                storm.electrodes[i] = electrode;
            }

            // The pool of arc emitters, each with its line.
            var arcRoot = new GameObject("Arcs").transform;
            for (int i = 0; i < StormArcs; i++)
            {
                var go = new GameObject("Arc " + i);
                go.transform.SetParent(arcRoot, false);
                go.transform.position = new Vector3(0f, 1.5f, 0f);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 16;
                line.widthMultiplier = 0.03f;
                line.numCapVertices = 2;
                line.sharedMaterial = arcMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                SoundEmitter emitter = AddEmitter<WavetableSynthGenerator>(go, StormArcRole, DryPatch(first, StormArcRole));
                go.AddComponent<NoteSynthState>();
                var arc = go.AddComponent<StormArc>();
                arc.emitter = emitter;
                arc.line = line;
                storm.arcs.Add(arc);
                director.emitters.Add(emitter);
            }

            // The hum at the centre; its bands light the electrodes.
            var humObject = new GameObject("Hum");
            humObject.transform.position = new Vector3(0f, 0.6f, 0f);
            SoundEmitter hum = AddEmitter<WavetableSynthGenerator>(humObject, StormHumRole, DryPatch(first, StormHumRole));
            var humState = humObject.AddComponent<NoteSynthState>();
            humState.bands = true;
            storm.hum = hum;
            storm.humState = humState;
            director.emitters.Add(hum);

            // Three plates hung inside the ring, in front of electrodes 0, 2 and 4 and low (to 5 cm off
            // the floor): a discharge throws the balls away from the foot of its ends, so the balls
            // thrown from electrodes 3, 5 and 1 fly or roll into them. And the floor: four resonators.
            var plateRoot = new GameObject("Plates").transform;
            for (int i = 0; i < StormHangingPlates; i++)
            {
                float a = 2f * Mathf.PI * (2 * i) / StormElectrodes;
                Vector3 at = new Vector3(1.5f * Mathf.Cos(a), 0.5f, 1.5f * Mathf.Sin(a));
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = "Plate " + i;
                plate.transform.SetParent(plateRoot, false);
                plate.transform.position = at;
                plate.transform.rotation = Quaternion.LookRotation(new Vector3(-at.x, 0f, -at.z));
                plate.transform.localScale = new Vector3(1.8f, 0.9f, 0.06f);
                var r = plate.GetComponent<MeshRenderer>();
                r.sharedMaterial = plateMaterial;
                var box = plate.GetComponent<BoxCollider>();
                box.sharedMaterial = platePhysics;
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "Bar";
                UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.transform.SetParent(plate.transform, false);
                bar.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                bar.transform.localScale = new Vector3(1.1f, 0.05f, 1.5f);
                bar.GetComponent<MeshRenderer>().sharedMaterial = postMaterial;
                AddPlate(storm, director, plate, box, r, false, first);
            }
            AddPlate(storm, director, floor, floor.GetComponent<BoxCollider>(), floor.GetComponent<MeshRenderer>(), true, first);

            // Twelve steel balls near the centre.
            var ballRoot = new GameObject("Debris").transform;
            for (int i = 0; i < StormBalls; i++)
            {
                float a = 2.4f * i, r = 0.4f + 1.1f * i / (StormBalls - 1);
                GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "Ball " + i;
                b.transform.SetParent(ballRoot, false);
                b.transform.position = new Vector3(r * Mathf.Cos(a), 0.1f, r * Mathf.Sin(a));
                b.transform.localScale = Vector3.one * 0.2f;
                b.GetComponent<MeshRenderer>().sharedMaterial = ballMaterial;
                b.GetComponent<SphereCollider>().sharedMaterial = ballPhysics;
                var body = b.AddComponent<Rigidbody>();
                body.mass = 0.3f;
                body.linearDamping = 0.05f;
                body.angularDamping = 0.2f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var ball = b.AddComponent<StormBall>();
                ball.scene = storm;
                ball.index = i;
                storm.balls.Add(ball);
            }

            AddSharedReverb(director);
            AddEnvironmentBand("Storm", director, rig, storm);
            Save(scene, "Storm");
        }

        static void AddPlate(Storm storm, EnvironmentDirector director, GameObject go, Collider surface, Renderer glow, bool isFloor, EnvironmentMood first)
        {
            SoundEmitter emitter = AddEmitter<ResonatorGenerator>(go, StormPlateRole, DryPatch(first, StormPlateRole));
            go.AddComponent<ResonatorState>();
            var plate = go.AddComponent<StormPlate>();
            plate.emitter = emitter;
            plate.surface = surface;
            plate.glow = glow;
            plate.floor = isFloor;
            storm.plates.Add(plate);
            director.emitters.Add(emitter);
        }
    }
}
