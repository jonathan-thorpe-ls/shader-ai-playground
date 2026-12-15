// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M2).
using System;
using Sonosthesia.Sound.Midi;
using Sonosthesia.Sound.Probe;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// Builds the demo scenes of the SoundSynthesis project from nothing (phase 3, M2), through
    /// Editor calls only, and saves each over its file (its .meta, and so its GUID, is kept). Each
    /// builder is idempotent: run twice, it gives the same scene. A change to a scene is made here
    /// and the scene rebuilt, never by editing the scene (phase 3 plan, rule 7).
    /// <c>SampleScene</c> is not built.
    /// </summary>
    public static class SoundSceneBuilders
    {
        public const string SceneFolder = "Assets/Scenes/Sound/";
        const string ScreenPanelSettings = "Assets/UI/ScreenPanelSettings.asset";
        const string WorldPanelSettings = "Assets/UI/WorldPanelSettings.asset";
        const string CompactPanelSettings = "Assets/UI/CompactPanelSettings.asset";
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uxml";
        const string CompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthCompact.uxml";
        const string KeyboardUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SynthKeyboard.uxml";
        const string GalleryUxml = "Assets/UI/Gallery/ControlGallery.uxml";
        const string FactoryPatchNames = "Init,LadderBass,SlowPad,PulseLead,NoisePluck,TouchLead";

        static Color DarkBackground => new Color(0.08f, 0.09f, 0.11f, 1f);

        /// <summary>The scenes, in the order of the menu, with their builders.</summary>
        public static (string name, Action build)[] Scenes() => new (string, Action)[]
        {
            ("SynthPlay", BuildSynthPlay),
            ("SynthWorldSpace", BuildSynthWorldSpace),
            ("ControlGallery", BuildControlGallery),
            ("SubtractiveSynth", BuildSubtractiveSynth),
            ("Probe", BuildProbe),
        };

        public static string ScenePath(string name) => SceneFolder + name + ".unity";

        [MenuItem("Sonosthesia/Sound/Scenes/Build All")]
        public static void BuildAll()
        {
            foreach (var (_, build) in Scenes()) build();
        }

        [MenuItem("Sonosthesia/Sound/Scenes/SynthPlay")]
        public static void BuildSynthPlay()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            SubtractiveSynthGenerator synth = Synth("Synth", presets: true, sequence: false);
            GameObject panel = Panel("Synth Panel", ScreenPanelSettings, PanelUxml, synth, showKeyboard: true, Vector3.zero, Quaternion.identity, Vector3.one, null);
            // Phase 3, M5: the full panel, or the compact one on a phone (D1).
            var chooser = panel.AddComponent<SynthLayoutChooser>();
            chooser.layout = SynthLayout.Auto;
            chooser.fullDocument = Load<VisualTreeAsset>(PanelUxml);
            chooser.fullSettings = Load<PanelSettings>(ScreenPanelSettings);
            chooser.compactDocument = Load<VisualTreeAsset>(CompactUxml);
            chooser.compactSettings = EnsureCompactPanelSettings();
            Save(scene, "SynthPlay");
        }

        /// <summary>
        /// The compact layout's Panel Settings (phase 3, M5): those of the screen panel, at a
        /// constant physical size where one px is 1/96 inch. Created when missing, and set to
        /// those values whenever a scene that uses it is built.
        /// </summary>
        public static PanelSettings EnsureCompactPanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(CompactPanelSettings);
            if (settings == null)
            {
                settings = UnityEngine.Object.Instantiate(Load<PanelSettings>(ScreenPanelSettings));
                AssetDatabase.CreateAsset(settings, CompactPanelSettings);
            }
            settings.name = "CompactPanelSettings";
            settings.scaleMode = PanelScaleMode.ConstantPhysicalSize;
            settings.referenceDpi = SynthCompactLayout.DesignDpi;
            settings.fallbackDpi = SynthCompactLayout.DesignDpi;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        [MenuItem("Sonosthesia/Sound/Scenes/SynthWorldSpace")]
        public static void BuildSynthWorldSpace()
        {
            Scene scene = NewScene();
            var camera = Camera(new Vector3(0f, 1.45f, -1.55f), new Quaternion(0.11863791f, 0f, 0f, 0.9929376f), DarkBackground, listener: true);
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 55f;

            var lightObject = new GameObject("Directional Light");
            lightObject.transform.SetLocalPositionAndRotation(Vector3.zero, new Quaternion(0.40821794f, -0.23456973f, 0.10938166f, 0.8754261f));
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.None;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";

            SubtractiveSynthGenerator synth = Synth("Synth", presets: true, sequence: false);
            Panel("Synth Parameter Panel", WorldPanelSettings, PanelUxml, synth, showKeyboard: false,
                new Vector3(0f, 1.3f, 0.35f), Quaternion.identity, Vector3.one * 0.1f, new Vector2(1920f, 700f));
            Panel("Synth Keyboard Panel", WorldPanelSettings, KeyboardUxml, synth, showKeyboard: true,
                new Vector3(0f, 0.85f, -0.1f), new Quaternion(0.46174863f, 0f, 0f, 0.8870109f), Vector3.one * 0.1f, new Vector2(1920f, 420f));
            Save(scene, "SynthWorldSpace");
        }

        [MenuItem("Sonosthesia/Sound/Scenes/ControlGallery")]
        public static void BuildControlGallery()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: false);
            var gallery = new GameObject("Gallery");
            var renderer = gallery.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(GalleryUxml);
            gallery.AddComponent<ControlGallery>();
            Save(scene, "ControlGallery");
        }

        [MenuItem("Sonosthesia/Sound/Scenes/SubtractiveSynth")]
        public static void BuildSubtractiveSynth()
        {
            Scene scene = NewScene();
            DefaultCamera();
            Synth("Subtractive Synth", presets: false, sequence: true);
            Save(scene, "SubtractiveSynth");
        }

        [MenuItem("Sonosthesia/Sound/Scenes/Probe")]
        public static void BuildProbe()
        {
            Scene scene = NewScene();
            DefaultCamera();
            var probeObject = new GameObject("Probe");
            var source = probeObject.AddComponent<AudioSource>();
            var probe = probeObject.AddComponent<ProbeGenerator>();
            source.generator = probe;
            source.playOnAwake = true;
            Save(scene, "Probe");
        }

        static Scene NewScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("A modified scene was not saved.");
            return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Save(Scene scene, string name)
        {
            System.IO.Directory.CreateDirectory(SceneFolder);
            if (!EditorSceneManager.SaveScene(scene, ScenePath(name)))
                throw new InvalidOperationException("Could not save " + ScenePath(name));
            Debug.Log("SoundSceneBuilders: built " + ScenePath(name));
        }

        /// <summary>Loads an asset after the scene exists: creating a scene unloads unreferenced assets.</summary>
        static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException("Missing asset " + path);
            return asset;
        }

        /// <summary>A camera as Unity's default scene makes it: skybox, at (0, 1, -10), with a listener.</summary>
        static void DefaultCamera()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.localPosition = new Vector3(0f, 1f, -10f);
            go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
        }

        static Camera Camera(Vector3 position, Quaternion rotation, Color background, bool listener)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetLocalPositionAndRotation(position, rotation);
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            if (listener) go.AddComponent<AudioListener>();
            return camera;
        }

        /// <summary>The synth object: source, generator, then its inputs, in the order the scenes have always had.</summary>
        static SubtractiveSynthGenerator Synth(string name, bool presets, bool sequence)
        {
            var go = new GameObject(name);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            if (sequence) go.AddComponent<SequenceSynthInput>().synth = synth;
            go.AddComponent<KeyboardSynthInput>().synth = synth;
            go.AddComponent<MidiSynthInput>().synth = synth;
            if (presets)
            {
                var library = go.AddComponent<SynthPresets>();
                string[] names = FactoryPatchNames.Split(',');
                library.factoryPatches.Clear();
                foreach (string patch in names) library.factoryPatches.Add(Load<TextAsset>("Assets/Patches/" + patch + ".json"));
            }
            return synth;
        }

        static GameObject Panel(string name, string settings, string uxml, SubtractiveSynthGenerator synth, bool showKeyboard,
            Vector3 position, Quaternion rotation, Vector3 scale, Vector2? worldSize)
        {
            var go = new GameObject(name);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            var renderer = go.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(settings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(uxml);
            if (worldSize.HasValue) renderer.worldSpaceSize = worldSize.Value;
            var panel = go.AddComponent<SubtractiveSynthPanel>();
            panel.synth = synth;
            panel.showKeyboard = showKeyboard;
            return go;
        }
    }
}
