using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.ProcGeo.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;
using P8 = Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryPhase8Builder;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// The Phase 9 scenes that sound (plan §5.7, §5.9): a surface's touches written to a channel by
    /// the bridge, mapped to gestures by the Virtual Instrument's gesture map, and played by the
    /// wavetable instrument through <see cref="VoicePlayer"/>. The patches' sound mappings
    /// and the gesture mapping are written as assets from <see cref="TouchScenePatches"/>.
    /// </summary>
    public static partial class ReactiveGeometryPhase9Builder
    {
        [MenuItem(Menu + "Write Mappings")]
        public static void WriteSoundAssets()
        {
            EnsureFolder(TouchScenePatches.SoundMappingFolder);
            EnsureFolder(System.IO.Path.GetDirectoryName(TouchScenePatches.MappingPath)!.Replace('\\', '/'));
            foreach (TouchPatch patch in TouchScenePatches.All)
                SaveAsset(TouchScenePatches.MakeSoundMapping(patch), TouchScenePatches.SoundMappingPath(patch));
            SaveAsset(TouchScenePatches.MakeMapping(), TouchScenePatches.MappingPath);
            AssetDatabase.SaveAssets();
        }

        [MenuItem(Menu + "Create Sound Scenes")]
        private static void SoundMenu() { if (ConfirmReplaceOpenScenes()) BuildSoundScenes(); }

        public static void BuildSoundScenes()
        {
            WriteSoundAssets();
            BuildSwarmChimes();
            BuildTouchPropertiesHeard();
            BuildProbePad();
            BuildDenseSwarm();
        }

        /// <summary>
        /// Phase 8's swarm on a finer icosphere, each strike a short metallic note: its pitch drawn at
        /// random from a major pentatonic over two octaves (R: by place, how high on the sphere it
        /// lands), its loudness from the momentum, its colour from the sphere's size, its pan from
        /// where it lands.
        /// </summary>
        public static void BuildSwarmChimes()
        {
            Scene scene = NewScene();
            P8.Rig(new Vector3(0f, 1.1f, -3.6f), new Vector3(15f, 0f, 0f));
            Listen();
            ProceduralMeshRenderer host = P8.Membrane("Chime Membrane", Vector3.zero,
                new IcosphereGeneratorSettings { frequency = FineFrequency, radius = 1f }, "Membrane");
            SurfaceWave wave = host.GetComponent<SurfaceWave>();
            SurfaceWaveSettings settings = wave.Settings;
            settings.deformation.speed = FineSpeed;
            wave.Settings = settings;
            ContactSphereSet set = P8.Set(host, "Sphere Swarm", Vector3.zero, 32, 7);
            set.ShellRadius = 1.7f;
            set.Range = 0.7f;
            host.gameObject.SetActive(true);

            ControlChannelHub hub = SoundHub("");
            (SurfaceTouchSource source, SurfaceTouchPitch pitch) = TouchSource(host, "", SurfaceTouchPitchRule.Random);
            pitch.Seed = TouchScenes.ChimeSeed;
            pitch.Axis = SurfaceTouchAxis.Y;
            Scale(pitch, TouchScenes.Pentatonic, TouchScenes.ChimeRoot, TouchScenes.ChimeSteps);
            VoicePlayer voices = Voices(hub, "", TouchPatch.Chime);
            Overlay("02 Swarm Chimes: each strike of the swarm a chime, its pitch from a pentatonic scale (R: random, or how high it lands)",
                new[] { source }, new[] { pitch }, new[] { voices }, SurfaceTouchPitchRule.Random, SurfaceTouchPitchRule.ByPlace);
            Save(scene, TouchScenes.SwarmChimes);
        }

        /// <summary>
        /// Phase 8's three membranes and three kinds of sphere, by ear as well: each membrane its own
        /// patch, each kind of sphere its own note (By set), so the same sphere on three surfaces and
        /// three spheres on one surface can be told apart.
        /// </summary>
        public static void BuildTouchPropertiesHeard()
        {
            Scene scene = NewScene();
            P8.Rig(new Vector3(0f, 3.1f, -5.6f), new Vector3(30f, 0f, 0f));
            Listen();
            (string Name, string Material, Vector3 Position, SurfaceWaveSettings Wave, ContactSurfaceSettings Surface, TouchPatch Patch)[] surfaces =
            {
                ("Crisp Membrane", "Crisp", new Vector3(-2.5f, 0f, 0f),
                    P8.Wave(new SurfaceWaveLayer(1.6f, 0.6f, 0.5f, 0.002f), new SurfaceWaveLayer(1.0f, 8f, 16f, 0.002f), 60f),
                    P8.Surface(0.025f, 0.9f, 20f, 3f), TouchPatch.Chime),
                ("Heavy Membrane", "Heavy", new Vector3(0f, 0f, 0f),
                    P8.Wave(new SurfaceWaveLayer(0.7f, 2.5f, 1f, 0.004f), new SurfaceWaveLayer(0.5f, 5f, 6.25f, 0.002f), 90f),
                    P8.Surface(0.03f, 0.5f, 15f, 3f), TouchPatch.Tom),
                ("Lasting Membrane", "Lasting", new Vector3(2.5f, 0f, 0f),
                    P8.Wave(new SurfaceWaveLayer(1.2f, 1.2f, 0.5f, 0.002f), new SurfaceWaveLayer(0.45f, 1.2f, 0.36f, 0.002f), 60f),
                    P8.Surface(0.025f, 0.8f, 12f, 6f), TouchPatch.Knock)
            };
            string[] letters = { "A", "B", "C" };
            List<SurfaceTouchSource> sources = new();
            List<SurfaceTouchPitch> pitches = new();
            List<VoicePlayer> voices = new();
            ControlChannelHub hub = SoundHub(letters);
            for (int i = 0; i < surfaces.Length; i++)
            {
                var s = surfaces[i];
                ParametricGeneratorSettings plane = new() { type = ParametricGeometryType.Plane };
                plane.settings.uSegments = 32;
                plane.settings.vSegments = 32;
                ProceduralMeshRenderer host = P8.Membrane(s.Name, s.Position, plane, s.Material);
                host.GetComponent<SurfaceWave>().Settings = s.Wave;
                host.GetComponent<ContactSurface>().Settings = s.Surface;
                // The small, hard, light sphere first: By set gives it the first (highest) note.
                P8.Bouncer(host, "Small Hard Light", new Vector3(-0.55f, 0.7f, 0f), 0.045f, 0.4f, 0f, new Color(0.3f, 0.85f, 1f));
                P8.Bouncer(host, "Between", new Vector3(0f, 0.7f, 0f), 0.075f, 1f, 0.5f, new Color(1f, 0.35f, 0.85f));
                P8.Bouncer(host, "Large Soft Heavy", new Vector3(0.55f, 0.7f, 0f), 0.11f, 2f, 1f, new Color(1f, 0.55f, 0.15f));
                host.gameObject.SetActive(true);
                (SurfaceTouchSource source, SurfaceTouchPitch pitch) = TouchSource(host, letters[i], SurfaceTouchPitchRule.BySet);
                pitch.SetScale(TouchScenes.KindNotes);
                sources.Add(source);
                pitches.Add(pitch);
                voices.Add(Voices(hub, letters[i], s.Patch));
            }
            Overlay("03 Touch Properties Heard: a patch per membrane (chime, tom, knock), a note per kind of sphere",
                sources.ToArray(), pitches.ToArray(), voices.ToArray(), SurfaceTouchPitchRule.BySet, SurfaceTouchPitchRule.Random);
            Save(scene, TouchScenes.TouchPropertiesHeard);
        }

        /// <summary>
        /// A probe on a flat membrane, striking a row of points on a steady beat so the timing can be
        /// judged; the pitch climbs a major scale by a stride of two (D: down, S: the stride, T: the
        /// time rule, M: the mouse, where the pitch comes from where it lands).
        /// </summary>
        public static void BuildProbePad()
        {
            Scene scene = NewScene();
            P8.Rig(new Vector3(0f, 2.2f, -3.2f), new Vector3(35f, 0f, 0f));
            Listen();
            ParametricGeneratorSettings plane = new() { type = ParametricGeometryType.Plane };
            plane.settings.uSegments = 40;
            plane.settings.vSegments = 40;
            ProceduralMeshRenderer host = P8.Membrane("Pad Membrane", Vector3.zero, plane, "Membrane");
            host.GetComponent<ContactSurface>().Settings = P8.Surface(0.03f, 0.8f, 20f, 3f);
            // Phase 8's probe membrane with a third of its force: a strike on the beat dents it
            // less than the probe presses, so the strike after it, a beat later, lands on a surface
            // nearly back at rest (at Phase 8's force a dent was 0.14 deep and most beats missed).
            host.GetComponent<SurfaceWave>().Settings = P8.Wave(
                new SurfaceWaveLayer(1.2f, 3f, 2.25f, 0.002f), new SurfaceWaveLayer(0.6f, 2.5f, 1.5625f, 0.002f), 20f);
            host.gameObject.SetActive(true);

            GameObject probeObject = Child(null, "Probe", new Vector3(-TouchScenes.PadHalfRow, 0.3f, 0f));
            ContactProbe probe = probeObject.AddComponent<ContactProbe>();
            probe.Radius = 0.08f;
            probe.Mass = 1f;
            probe.Softness = 0.4f;
            probe.Colour = new Color(0.4f, 1f, 0.6f);
            probe.Material = P8.SphereMaterial;
            probe.Surface = host.GetComponent<ContactSurface>();
            ProbePadBeat beat = Root("Probe Beat").AddComponent<ProbePadBeat>();
            beat.Configure(probe, host.transform, TouchScenes.PadPoints, TouchScenes.PadHalfRow, TouchScenes.PadPeriod);

            ControlChannelHub hub = SoundHub("");
            (SurfaceTouchSource source, SurfaceTouchPitch pitch) = TouchSource(host, "", SurfaceTouchPitchRule.Ascending);
            pitch.Stride = TouchScenes.PadStride;
            pitch.Axis = SurfaceTouchAxis.X;
            Scale(pitch, TouchScenes.Major, TouchScenes.PadRoot, TouchScenes.PadSteps);
            VoicePlayer voices = Voices(hub, "", TouchPatch.Knock);
            Overlay("04 Probe Pad: a probe on a beat, the pitch climbing a major scale by thirds",
                new[] { source }, new[] { pitch }, new[] { voices }, SurfaceTouchPitchRule.Ascending, SurfaceTouchPitchRule.Descending, beat);
            Save(scene, TouchScenes.ProbePad);
        }

        /// <summary>
        /// A point of the sweep's frontier with a fifth to spare (plan §5.9): the finest icosphere
        /// of the sweep and the largest swarm this machine carries on it at 100 frames a second and
        /// 5 ms of geometry, less a fifth, as the sweep measured it (the sphere set's defaults, seed
        /// 7, a launch of 1). Notes only for the strikes above an impulse, falling through a minor
        /// pentatonic scale by a stride of 3 (R: random).
        /// </summary>
        public static void BuildDenseSwarm()
        {
            Scene scene = NewScene();
            P8.Rig(new Vector3(0f, 1.1f, -3.6f), new Vector3(15f, 0f, 0f));
            Listen();
            ProceduralMeshRenderer host = P8.Membrane("Dense Membrane", Vector3.zero,
                new IcosphereGeneratorSettings { frequency = TouchScenes.DenseFrequency, radius = 1f }, "Membrane");
            ContactSphereSet set = Child(host.transform, "Dense Swarm").AddComponent<ContactSphereSet>();
            set.Count = TouchScenes.DenseSpheres;
            set.Seed = 7;
            set.Launch = 1f;
            set.Material = P8.SphereMaterial;
            // The default speeds (1.2 and 0.6) are above what the explicit wave carries on this fine
            // mesh at two sub-steps (about 0.45): the component would warn and slow it. Below that,
            // with the default damping and restoring; the cost does not depend on the speed.
            host.GetComponent<SurfaceWave>().Settings = P8.Wave(
                new SurfaceWaveLayer(0.4f, 1.2f, 0.5f, 0.002f), new SurfaceWaveLayer(0.4f, 5f, 6.25f, 0.002f), 60f);
            ContactSurface surface = host.GetComponent<ContactSurface>();
            surface.Capacity = TouchScenes.DenseSpheres;
            host.gameObject.SetActive(true);

            ControlChannelHub hub = SoundHub("");
            (SurfaceTouchSource source, SurfaceTouchPitch pitch) = TouchSource(host, "", SurfaceTouchPitchRule.Descending);
            source.SmallestImpulse = TouchScenes.DenseImpulse;
            pitch.Stride = TouchScenes.DenseStride;
            Scale(pitch, TouchScenes.DenseScale, TouchScenes.DenseRoot, TouchScenes.DenseSteps);
            VoicePlayer voices = Voices(hub, "", TouchPatch.Tom);
            Overlay($"05 Dense Swarm: {TouchScenes.DenseSpheres} spheres on {20 * TouchScenes.DenseFrequency * TouchScenes.DenseFrequency:N0} triangles; " +
                    "a note for the strongest strikes, falling through a minor pentatonic scale (R: random)",
                new[] { source }, new[] { pitch }, new[] { voices }, SurfaceTouchPitchRule.Descending, SurfaceTouchPitchRule.Random);
            Save(scene, TouchScenes.DenseSwarm);
        }

        // ---- Parts

        private static void Listen()
        {
            Camera camera = Object.FindAnyObjectByType<Camera>();
            if (camera != null && camera.GetComponent<AudioListener>() == null)
                camera.gameObject.AddComponent<AudioListener>();
        }

        /// <summary>
        /// A scene default hub (game clock) with a touch, a gesture and a voice channel for each letter. The voices have the fields that
        /// the mapping of any of the patches adds.
        /// </summary>
        private static ControlChannelHub SoundHub(params string[] letters)
        {
            List<Sonosthesia.Channels.ChannelDeclaration> rows = new();
            string added = SoundMapping.AddedFields(System.Array.ConvertAll(TouchScenePatches.All, p => Load<SoundMapping>(TouchScenePatches.SoundMappingPath(p))));
            foreach (string letter in letters)
            {
                rows.Add(new Sonosthesia.Channels.ChannelDeclaration(TouchScenes.Touches + letter, SurfaceTouchSchema.Name, "",
                    8, TouchScenes.TouchStreams, ChannelFullPolicy.StealOldest));
                rows.Add(new Sonosthesia.Channels.ChannelDeclaration(TouchScenes.Gestures + letter, GestureSchema.Name, "",
                    TouchScenes.GestureStreams, TouchScenes.GestureStreams, ChannelFullPolicy.StealOldest));
                rows.Add(new Sonosthesia.Channels.ChannelDeclaration(TouchScenes.Voices + letter, SoundVoiceSchema.Name, added,
                    TouchScenes.GestureStreams, TouchScenes.GestureStreams, ChannelFullPolicy.StealOldest));
            }
            ControlChannelHub hub = Root("Channels").AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Game, true, rows.ToArray());
            return hub;
        }

        /// <summary>The bridge's source and its pitch source, on a child of the host.</summary>
        private static (SurfaceTouchSource, SurfaceTouchPitch) TouchSource(ProceduralMeshRenderer host, string letter, SurfaceTouchPitchRule rule)
        {
            GameObject made = Child(host.transform, "Touch Source");
            SurfaceTouchPitch pitch = made.AddComponent<SurfaceTouchPitch>();
            pitch.Rule = rule;
            SurfaceTouchSource source = made.AddComponent<SurfaceTouchSource>();
            source.Surface = host.GetComponent<ContactSurface>();
            source.ChannelName = TouchScenes.Touches + letter;
            source.Pitch = pitch;
            return (source, pitch);
        }

        /// <summary>The scale from a pitch set of the instrument's library, through the scenes' adapter.</summary>
        private static void Scale(SurfaceTouchPitch pitch, string scale, float root, int steps)
        {
            PitchLibrary library = Load<PitchLibrary>(PitchLibrary.DefaultPath);
            pitch.gameObject.AddComponent<TouchScaleFromPitchSet>()
                .Configure(library, TouchScenes.Tuning, scale, root, 0, steps, pitch);
        }

        /// <summary>The gesture map (on the hub), the wavetable instrument with the patch, and the voices that play it.</summary>
        private static VoicePlayer Voices(ControlChannelHub hub, string letter, TouchPatch patch)
        {
            GestureMapping mapping = Load<GestureMapping>(TouchScenePatches.MappingPath);
            SoundMapping sound = Load<SoundMapping>(TouchScenePatches.SoundMappingPath(patch));
            GameObject mapObject = Child(hub.transform, $"Gesture Map {letter}".Trim());
            mapObject.AddComponent<GestureMap>().Configure(TouchScenes.Touches + letter, TouchScenes.Gestures + letter, mapping);
            GameObject soundObject = Child(hub.transform, $"Sound Map {letter}".Trim());
            soundObject.AddComponent<SoundMap>().Configure(TouchScenes.Gestures + letter, TouchScenes.Voices + letter, sound);

            GameObject synthObject = Root($"Wavetable Synth {patch}");
            synthObject.AddComponent<AudioSource>().playOnAwake = false;
            WavetableSynthGenerator synth = synthObject.AddComponent<WavetableSynthGenerator>();
            synth.tables = Load<WavetableSet>(TouchScenes.FactoryTables);
            synth.initialPatch = SynthPatch.FromJson(Load<TextAsset>(TouchScenePatches.PatchPath(patch)).text);
            VoicePlayer voices = synthObject.AddComponent<VoicePlayer>();
            voices.Configure(TouchScenes.Voices + letter, synth);
            return voices;
        }

        private static void Overlay(string title, SurfaceTouchSource[] sources, SurfaceTouchPitch[] pitches, VoicePlayer[] voices,
            SurfaceTouchPitchRule first, SurfaceTouchPitchRule second, ProbePadBeat beat = null) =>
            Root("Overlay").AddComponent<TouchSceneOverlay>().Configure(title, sources, pitches, voices, first, second, beat);

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        /// <summary>Saves a new asset, or copies it over the one at the path so that its GUID, and every reference to it, stays.</summary>
        private static void SaveAsset<T>(T made, string path) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(made, path);
                return;
            }
            string name = existing.name;
            EditorUtility.CopySerialized(made, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(made);
        }
    }
}
