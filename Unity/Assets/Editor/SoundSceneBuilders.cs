// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M2).
using System;
using Sonosthesia.Sound.Demos;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Midi;
using Sonosthesia.Sound.Probe;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Sonosthesia.Sound.Editor;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// Builds the demo scenes of the SoundSynthesis project from nothing (phase 3, M2), through
    /// Editor calls only, and saves each over its file (its .meta, and so its GUID, is kept). Each
    /// builder is idempotent: run twice, it gives the same scene. A change to a scene is made here
    /// and the scene rebuilt, never by editing the scene (phase 3 plan, rule 7).
    /// <c>SampleScene</c> is not built.
    /// </summary>
    public static partial class SoundSceneBuilders
    {
        public const string SceneFolder = SoundFolders.Scenes + "/";
        const string ScreenPanelSettings = "Assets/UI/ScreenPanelSettings.asset";
        const string WorldPanelSettings = "Assets/UI/WorldPanelSettings.asset";
        const string CompactPanelSettings = "Assets/UI/CompactPanelSettings.asset";
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uxml";
        const string CompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthCompact.uxml";
        const string KeyboardUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SynthKeyboard.uxml";
        const string GalleryUxml = "Assets/UI/Gallery/ControlGallery.uxml";
        /// <summary>The subtractive synth's factory patches: six of phases 1 and 2, then six more of phase 5 (M14), tagged with a category.</summary>
        const string FactoryPatchNames = "Init,LadderBass,SlowPad,PulseLead,NoisePluck,TouchLead,SubBass,SoftKeys,WidePad,SweepLead,ResonantSweep,NoiseWash";
        const string BandUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SynthBand.uxml";
        /// <summary>The starting patch of the VoiceSwarm scene (phase 4, M8).</summary>
        public const string VoiceSwarmPatch = "SlowPad";
        const string TouchSurfaceUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveTouchSurface.uxml";
        const string TouchSurfaceCompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveTouchSurfaceCompact.uxml";
        /// <summary>The starting patch of the TouchSurface scene (phase 4, M10).</summary>
        public const string TouchSurfacePatch = "TouchLead";
        /// <summary>The resonator's factory patches, one per body (phase 4, M13) and six more (phase 5, M14), and its starting patch in the TouchSurface scene (M14).</summary>
        const string ResonatorPatchNames = "SteelString,WoodenBar,BronzePlate,SmallGlass,LongTube,DryBlock,LowGong,BrightChime,DullStone";
        public const string ResonatorTouchPatch = "SteelString";
        /// <summary>The starting patch of the ScrapeTable scene (phase 4, M15): the bar on the table.</summary>
        public const string ScrapeTablePatch = "WoodenBar";
        const string ScrapeTableBandUxml = SceneFolder + "Demos/ScrapeTableBand.uxml";
        /// <summary>The phone layouts of the two bands (phase 5, M16, plan §5.13): the environment kit's compact band frame.</summary>
        const string ScrapeTableBandCompactUxml = SceneFolder + "Demos/ScrapeTableBandCompact.uxml";
        const string VoiceSwarmBandCompactUxml = SceneFolder + "Demos/VoiceSwarmBandCompact.uxml";
        const string WavetablePanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthPanel.uxml";
        const string WavetableCompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthCompact.uxml";
        /// <summary>The wavetable synth's factory patches (phase 5, M11; 24 more in M14), in the preset bar's order, and the starting patch of WavetablePlay (M13).</summary>
        public const string WavetablePatchNames = "GlassLead,VowelPad,DeepGrowl,SlowDrift,StepSweep,CombWash,BellPluck,MetalHit," +
            "SubPulse,FoldBass,RingBass,GlassChoir,DriftStrings,NoisePad,SoftPluck,DrawbarPluck,BitPluck,ReedLead,SyncLead,HollowLead," +
            "VowelSteps,LoopBells,GateStorm,DeepHum,HollowWind,RingDrone,WoodKnock,DeepTom,NoiseSnap,CrushRain,FeedbackChoir,MetalSwarm";
        public const string WavetablePlayPatch = "GlassLead";
        /// <summary>The wavetable instrument's starting patch in the TouchSurface scene (phase 5, M15): a lead that is polyphonic (Glass Lead is legato, so two touches would share one voice), quick to start and held.</summary>
        public const string WavetableTouchPatch = "SyncLead";

        static Color DarkBackground => new Color(0.08f, 0.09f, 0.11f, 1f);

        /// <summary>The scenes, in the order of the menu, with their builders.</summary>
        public static (string name, Action build)[] Scenes() => new (string, Action)[]
        {
            ("SynthPlay", BuildSynthPlay),
            ("SynthWorldSpace", BuildSynthWorldSpace),
            ("ControlGallery", BuildControlGallery),
            ("SubtractiveSynth", BuildSubtractiveSynth),
            ("Probe", BuildProbe),
            ("VoiceSwarm", BuildVoiceSwarm),
            ("TouchSurface", BuildTouchSurface),
            ("ScrapeTable", BuildScrapeTable),
            ("WavetablePlay", BuildWavetablePlay),
            ("Drift", BuildDrift),
            ("Orbits", BuildOrbits),
            ("Storm", BuildStorm),
            ("ShapePlay", BuildShapePlay),
            ("EffectBench", BuildEffectBench),
            ("SemiModularPlay", BuildSemiModularPlay),
        };

        public static string ScenePath(string name) => SoundFolders.Scene(name);

        /// <summary>
        /// Where a material, a physics material or a volume's profile of the demo scenes is: in the
        /// folder of the phase whose scenes use it. Its name starts with its scene's.
        /// </summary>
        static string MaterialFolder(string material)
        {
            int phase = material.StartsWith("Swarm") || material.StartsWith("Scrape") ? 4
                : material.StartsWith("Drift") || material.StartsWith("Orbits") || material.StartsWith("Storm") ? 5
                : throw new ArgumentException("No phase is given for the material " + material, nameof(material));
            return SoundFolders.Phase(phase) + "/Materials/";
        }

        /// <summary>
        /// The play scenes (phase 4, M16, D15): the scene menu's list, the same in every scene, and
        /// the scenes of the Build Settings and of the players, <c>SynthPlay</c> first.
        /// </summary>
        public static SceneMenuEntry[] MenuEntries() => new[]
        {
            new SceneMenuEntry("SynthPlay", "Synth", "The subtractive synth with its whole panel, or the phone layout: keys, presets, effects, modulation."),
            new SceneMenuEntry("WavetablePlay", "Wavetable", "The wavetable instrument with its panel: tables, envelopes, steps, macros and the factory patches."),
            new SceneMenuEntry("TouchSurface", "Touch surface", "A pad where every touch is a voice, or a scraped resonator: drag to scrape, tap to strike."),
            new SceneMenuEntry("VoiceSwarm", "Voice swarm", "Six moving bodies, each holding a voice it shapes as it moves. Watch and listen."),
            new SceneMenuEntry("ScrapeTable", "Scrape table", "Marbles dropped on a wooden bar strike it and roll on it; drag on the bar to scrape it."),
            // Phase 5 (M20, plan §5.15): the three environments.
            new SceneMenuEntry("Drift", "Drift", "Lanterns on a slow swell and a wind chime, soothing. Tap the water or a rod; slide the energy."),
            new SceneMenuEntry("Orbits", "Orbits", "Bodies circling two moving suns, each a voice; collisions ring plates. Drag a sun; slide the energy."),
            new SceneMenuEntry("Storm", "Storm", "Electrodes arcing, a hum, debris on plates, electrifying. Hold an electrode, let go; slide the energy."),
            // Phase 7 (F5).
            new SceneMenuEntry("ShapePlay", "Shape play", "A note with envelopes of its own: a touch's height is its attack, the speed of the lift its release. Play the sweep."),
            // Phase 8 (M17). Not EffectBench: it plays Assets/Music, which may not be passed on in a build.
            new SceneMenuEntry("SemiModularPlay", "Semi-modular", "Three channels of chosen modules, long envelopes and 32 patches. Hold one note and wait."),
        };

        /// <summary>The template scene: kept in the Build Settings, last and disabled, in no build (D15).</summary>
        public const string SampleScenePath = "Assets/Scenes/SampleScene.unity";

        /// <summary>The Build Settings' scenes (D15): the play scenes of <see cref="MenuEntries"/>, then <c>SampleScene</c>, disabled.</summary>
        public static EditorBuildSettingsScene[] BuildSettingsScenes()
        {
            SceneMenuEntry[] entries = MenuEntries();
            var scenes = new EditorBuildSettingsScene[entries.Length + 1];
            for (int i = 0; i < entries.Length; i++) scenes[i] = new EditorBuildSettingsScene(ScenePath(entries[i].scene), true);
            scenes[entries.Length] = new EditorBuildSettingsScene(SampleScenePath, false);
            return scenes;
        }

        /// <summary>The play scenes' paths, <c>SynthPlay</c> first, for the players.</summary>
        public static string[] PlayScenePaths()
        {
            SceneMenuEntry[] entries = MenuEntries();
            var paths = new string[entries.Length];
            for (int i = 0; i < entries.Length; i++) paths[i] = ScenePath(entries[i].scene);
            return paths;
        }

        [MenuItem("Sonosthesia/Sound/Scenes/Set Build Settings")]
        public static void SetBuildSettings()
        {
            EditorBuildSettings.scenes = BuildSettingsScenes();
            AssetDatabase.SaveAssets();
        }

        /// <summary>A scene menu beside a panel's renderer, listing <see cref="MenuEntries"/> (phase 4, M16).</summary>
        static SceneMenu AddSceneMenu(GameObject panel)
        {
            var menu = panel.AddComponent<SceneMenu>();
            menu.entries = new System.Collections.Generic.List<SceneMenuEntry>(MenuEntries());
            return menu;
        }

        /// <summary>
        /// A band's layout chooser (phase 5, M16): its own document at the screen panel's scale on a
        /// desktop, the compact one at a constant physical size on a phone.
        /// </summary>
        static SynthLayoutChooser AddBandChooser(GameObject band, string fullUxml, string compactUxml)
        {
            var chooser = band.AddComponent<SynthLayoutChooser>();
            chooser.layout = SynthLayout.Auto;
            chooser.fullDocument = Load<VisualTreeAsset>(fullUxml);
            chooser.fullSettings = Load<PanelSettings>(ScreenPanelSettings);
            chooser.compactDocument = Load<VisualTreeAsset>(compactUxml);
            chooser.compactSettings = EnsureCompactPanelSettings();
            return chooser;
        }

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
            AddSceneMenu(panel);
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

        /// <summary>
        /// The wavetable synth with its generated panel (phase 5, M13, plan §5.11): the factory
        /// table set, the eight factory patches, the on-screen keys, the computer keyboard and
        /// MIDI; the full panel at 1920 x 1080, or the phone layout, chosen as in SynthPlay.
        /// </summary>
        [MenuItem("Sonosthesia/Sound/Scenes/WavetablePlay")]
        public static void BuildWavetablePlay()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            WavetableSynthGenerator synth = Wavetable("Wavetable Synth", WavetablePlayPatch, inputs: true);

            var panel = new GameObject("Wavetable Panel");
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(WavetablePanelUxml);
            panel.AddComponent<WavetableSynthPanel>().synth = synth;
            var chooser = panel.AddComponent<SynthLayoutChooser>();
            chooser.layout = SynthLayout.Auto;
            chooser.fullDocument = Load<VisualTreeAsset>(WavetablePanelUxml);
            chooser.fullSettings = Load<PanelSettings>(ScreenPanelSettings);
            chooser.compactDocument = Load<VisualTreeAsset>(WavetableCompactUxml);
            chooser.compactSettings = EnsureCompactPanelSettings();
            AddSceneMenu(panel);
            Save(scene, "WavetablePlay");
        }

        /// <summary>The semi-modular instrument's factory patches (phase 8, M15 and M16), in the preset bar's order.</summary>
        public const string SemiModularPatchNames = "IronRope,RollingFloor,TarPit,UnderIce,ColdWire,PaperReed,SmallVoice,TornSilk," +
            "BurningField,FarHarbour,LongEvening,MovingFrost,BellJar,ClayHarp,SparkGap,WireAndWater," +
            "ClockworkRain,MachineSong,TideTable,WalkingVoices,BreathingCave,GlassWeather,PowerStation,SlowMetal," +
            "GravelHit,IronDrop,SkinDrum,WoodenSteps,BrokenRadio,DeepSignal,RisingSwarm,WaterSpirits";
        public const string SemiModularPlayPatch = "FarHarbour";
        const string SemiModularPanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SemiModularSynthPanel.uxml";

        /// <summary>
        /// The semi-modular instrument with its panel (sound phase 8, M15): the factory tables and
        /// samples, the factory patches, the on-screen keys, the computer keyboard and MIDI, at
        /// 1920 x 1080. Its panel has no phone layout.
        /// </summary>
        [MenuItem("Sonosthesia/Sound/Scenes/SemiModularPlay")]
        public static void BuildSemiModularPlay()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            SemiModularSynthGenerator synth = SemiModular("Semi-Modular Synth", SemiModularPlayPatch, inputs: true);

            var panel = new GameObject("Semi-Modular Panel");
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(SemiModularPanelUxml);
            panel.AddComponent<SemiModularSynthPanel>().synth = synth;
            AddSceneMenu(panel);
            Save(scene, "SemiModularPlay");
        }

        /// <summary>The semi-modular instrument on an audio source with the factory tables, samples and patches; with the computer keyboard and MIDI when <paramref name="inputs"/>.</summary>
        static SemiModularSynthGenerator SemiModular(string name, string patch, bool inputs)
        {
            WavetableSet tables = FactoryWavetables.CreateAsset();
            SampleSet samples = FactorySamples.CreateAsset();
            var go = new GameObject(name);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SemiModularSynthGenerator>();
            synth.tables = tables;
            synth.samples = samples;
            synth.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.SemiModularPatches + "/" + patch + ".json").text);
            if (inputs)
            {
                go.AddComponent<ComputerKeyboardInput>().synth = synth;
                go.AddComponent<MidiSynthInput>().synth = synth;
            }
            var presets = go.AddComponent<SynthPresets>();
            presets.factoryPatches.Clear();
            foreach (string p in SemiModularPatchNames.Split(','))
                presets.factoryPatches.Add(Load<TextAsset>(SoundFolders.SemiModularPatches + "/" + p + ".json"));
            return synth;
        }

        /// <summary>The wavetable instrument on an audio source with the factory set and its 32 patches; with the computer keyboard and MIDI when <paramref name="inputs"/>.</summary>
        static WavetableSynthGenerator Wavetable(string name, string patch, bool inputs)
        {
            WavetableSet tables = Sonosthesia.Sound.Editor.FactoryWavetables.CreateAsset();
            var go = new GameObject(name);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.tables = tables;
            synth.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.WavetablePatches + "/" + patch + ".json").text);
            if (inputs)
            {
                go.AddComponent<ComputerKeyboardInput>().synth = synth;
                go.AddComponent<MidiSynthInput>().synth = synth;
            }
            var presets = go.AddComponent<SynthPresets>();
            presets.factoryPatches.Clear();
            foreach (string p in WavetablePatchNames.Split(','))
                presets.factoryPatches.Add(Load<TextAsset>(SoundFolders.WavetablePatches + "/" + p + ".json"));
            return synth;
        }

        /// <summary>The factory patches of the effects (sound phase 8, M7), in the preset bar's order, from the gentlest to the strangest.</summary>
        public const string EffectPatchNames = "SoftGlue,WideChorus,SlowPhase,MetalSweep,DottedEchoes,BrightPlate,DeepHall,SungChord,LongPipe,StruckMetal,HighHalo,FrozenCloud";
        const string EffectBenchUxml = SceneFolder + "Demos/EffectBench.uxml";
        const string MusicFolder = "Assets/Music/";

        /// <summary>The factory patches of the effects, as presets of <paramref name="effects"/>.</summary>
        static SynthPresets EffectPresets(EffectHostBase effects)
        {
            var presets = effects.gameObject.AddComponent<SynthPresets>();
            presets.host = effects;
            presets.factoryPatches.Clear();
            foreach (string p in EffectPatchNames.Split(','))
                presets.factoryPatches.Add(Load<TextAsset>(SoundFolders.EffectPatches + "/" + p + ".json"));
            return presets;
        }

        /// <summary>
        /// EffectBench (sound phase 8, M7): a chain of effects on a track, a stem or the wavetable
        /// instrument, with a bypass and the twelve presets. Not in the scene menu, nor in the builds: it
        /// holds music that is not free to pass on (Assets/Music/README.md).
        /// </summary>
        [MenuItem("Sonosthesia/Sound/Scenes/EffectBench")]
        public static void BuildEffectBench()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            var go = new GameObject("Bench");
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.playOnEnable = false;
            synth.tables = FactoryWavetables.CreateAsset();
            var sequence = go.AddComponent<SequenceSynthInput>();
            sequence.synth = synth;
            sequence.enabled = false;
            var effects = go.AddComponent<SoundEffects>();
            effects.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.EffectPatches + "/BrightPlate.json").text);
            EffectPresets(effects);

            var panel = new GameObject("Effects Panel");
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(EffectBenchUxml);
            panel.AddComponent<EffectsPanel>().effects = effects;
            var bench = panel.AddComponent<EffectBench>();
            bench.effects = effects;
            bench.synth = synth;
            bench.sequence = sequence;
            BenchSource Clip(string label, string file, float start) => new BenchSource { label = label, clip = Load<AudioClip>(MusicFolder + file), startSeconds = start };
            BenchSource Patch(string label, string patch) => new BenchSource { label = label, patch = Load<TextAsset>(SoundFolders.WavetablePatches + "/" + patch + ".json") };
            bench.sources = new System.Collections.Generic.List<BenchSource>
            {
                Clip("Track", "Kepler/kepler.mp3", 40f),
                Clip("Drums", "Wrenched/ES_Wrenched STEMS DRUMS.mp3", 45f),
                Clip("Melody", "Anubis/Anubis STEMS MELODY.mp3", 45f),
                Patch("Pluck", "SoftPluck"),
                Patch("Lead", "SyncLead"),
                Patch("Pad", "DriftStrings"),
            };
            AddSceneMenu(panel);
            Save(scene, "EffectBench");
        }

        /// <summary>The ShapePlay scene's patch (sound phase 6, D11): polyphonic, quick and held, so that every factor is heard both ways.</summary>
        public const string ShapePlayPatch = "SyncLead";
        const string ShapePlayUxml = SceneFolder + "Demos/ShapePlay.uxml";
        /// <summary>The amount of the route ShapePlay's patch adds from velocity to envelope 4's attack: a whole velocity is −2 octaves.</summary>
        public const float ShapePlayVelocityToAttack = -1f / 3f;

        /// <summary>
        /// ShapePlay (sound phase 6, M8, D11): the wavetable instrument on keys of the scene's own,
        /// where a touch's height sets the attack and the speed of the lift the release, a sweep of
        /// one stage factor, and the patch's amplitude envelope beside the last note's. The patch is
        /// a copy of Sync Lead in the scene, with a route from velocity to the attack (D12: no factory
        /// patch changes), which the computer keyboard and MIDI play. Not in the scene menu (D11).
        /// </summary>
        [MenuItem("Sonosthesia/Sound/Scenes/ShapePlay")]
        public static void BuildShapePlay()
        {
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            WavetableSynthGenerator synth = Wavetable("Wavetable Synth", ShapePlayPatch, inputs: true);
            SynthPatch patch = synth.initialPatch;
            patch.name = patch.name + " (shape)";
            float[] values = patch.ResolveWavetable();
            int route = -1;
            for (int r = 0; r < WavetableParameters.Routes && route < 0; r++)
                if ((int)values[(int)WavetableParameters.RouteSource(r)] == (int)WavetableSource.None) route = r;
            if (route < 0) throw new InvalidOperationException(ShapePlayPatch + " has no free route");
            WavetableParam source = WavetableParameters.RouteSource(route);
            patch.SetEntry(source.ToString(), (float)WavetableSource.Velocity);
            patch.SetEntry((source + 2).ToString(), (float)WavetableParameters.StageDestination(3, StageFactor.Attack));
            patch.SetEntry((source + 3).ToString(), ShapePlayVelocityToAttack);

            var panel = new GameObject("ShapePlay");
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(ShapePlayUxml);
            panel.AddComponent<Sonosthesia.Sound.Demos.ShapePlay>().synth = synth;
            AddSceneMenu(panel);
            Save(scene, "ShapePlay");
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


        [MenuItem("Sonosthesia/Sound/Scenes/TouchSurface")]
        public static void BuildTouchSurface()
        {
            // Phase 4, M10 (plan §5.5): a pad under the band, every touch a voice; on a phone the
            // compact document under CompactPanelSettings, on a desktop the same at 1920 x 1080.
            Scene scene = NewScene();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            SubtractiveSynthGenerator synth = Synth("Synth", presets: true, sequence: false);
            synth.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.Patches + "/" + TouchSurfacePatch + ".json").text);
            // Phase 4, M14 (plan §5.7): the resonator beside the synth; the band's switch gives the pad to one of them.
            ResonatorGenerator resonator = Resonator("Resonator");
            resonator.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.Patches + "/" + ResonatorTouchPatch + ".json").text);
            GameObject panel = Panel("Touch Surface", ScreenPanelSettings, TouchSurfaceUxml, synth, showKeyboard: false, Vector3.zero, Quaternion.identity, Vector3.one, null);
            panel.GetComponent<SubtractiveSynthPanel>().title = "Touch surface";
            // Phase 5, M15 (plan §5.12): the wavetable instrument too, with no keyboard or MIDI input of its own (the synth has them).
            WavetableSynthGenerator wavetable = Wavetable("Wavetable Synth", WavetableTouchPatch, inputs: false);
            panel.GetComponent<SubtractiveSynthPanel>().resonator = resonator;
            panel.GetComponent<SubtractiveSynthPanel>().wavetable = wavetable;
            var chooser = panel.AddComponent<SynthLayoutChooser>();
            chooser.layout = SynthLayout.Auto;
            chooser.fullDocument = Load<VisualTreeAsset>(TouchSurfaceUxml);
            chooser.fullSettings = Load<PanelSettings>(ScreenPanelSettings);
            chooser.compactDocument = Load<VisualTreeAsset>(TouchSurfaceCompactUxml);
            chooser.compactSettings = EnsureCompactPanelSettings();
            AddSceneMenu(panel);
            Save(scene, "TouchSurface");
        }
        [MenuItem("Sonosthesia/Sound/Scenes/VoiceSwarm")]
        public static void BuildVoiceSwarm()
        {
            // Phase 4, M8 (plan §5.5): six bodies, each holding a voice it streams offsets to, and
            // what comes back from the synth on them; a band of the panel's theme along the top.
            Scene scene = NewScene();
            var camera = Camera(new Vector3(0f, 0.1f, -6.2f), Quaternion.identity, DarkBackground, listener: true);
            camera.fieldOfView = 50f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.23f, 0.26f);
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(40f, -30f, 0f));
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.None;

            Material bodyMaterial = EnsureMaterial("SwarmBody", "Universal Render Pipeline/Lit", new Color(0.5f, 0.5f, 0.5f), emission: true);
            Material barMaterial = EnsureMaterial("SwarmBar", "Universal Render Pipeline/Lit", new Color(0.4f, 0.4f, 0.45f), emission: true);
            Material ringMaterial = EnsureMaterial("SwarmRing", "Universal Render Pipeline/Particles/Unlit", Color.white, emission: false);

            SubtractiveSynthGenerator synth = Synth("Synth", presets: true, sequence: false);
            synth.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.Patches + "/" + VoiceSwarmPatch + ".json").text);
            var state = synth.gameObject.AddComponent<NoteSynthState>();
            state.bands = true;
            var swarm = synth.gameObject.AddComponent<VoiceSwarm>();
            swarm.synth = synth;
            swarm.state = state;
            swarm.boxCentre = Vector3.zero;

            var bodies = new GameObject("Bodies").transform;
            var rings = new GameObject("Rings").transform;
            for (int i = 0; i < VoiceSwarmTrajectory.Voices; i++)
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                body.name = "Body " + i;
                UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(bodies, false);
                body.transform.localPosition = swarm.boxCentre + (Vector3)VoiceSwarmTrajectory.Position(i, 0.0);
                body.transform.localScale = Vector3.one * swarm.bodyDiameter;
                var bodyRenderer = body.GetComponent<MeshRenderer>();
                bodyRenderer.sharedMaterial = bodyMaterial;
                bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                swarm.bodies[i] = body.transform;

                var ringObject = new GameObject("Ring " + i);
                ringObject.transform.SetParent(rings, false);
                ringObject.transform.localPosition = body.transform.localPosition;
                var ring = ringObject.AddComponent<LineRenderer>();
                ring.useWorldSpace = false;
                ring.loop = true;
                const int points = 48;
                ring.positionCount = points;
                for (int p = 0; p < points; p++)
                {
                    float a = 2f * Mathf.PI * p / points;
                    ring.SetPosition(p, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
                }
                ring.widthMultiplier = 0.05f;
                ring.sharedMaterial = ringMaterial;
                ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ring.receiveShadows = false;
                ring.enabled = false;
                swarm.rings[i] = ring;
            }

            // The bars stand on a line behind the box; each grows from its base (VoiceSwarm sets its height).
            var bars = new GameObject("Bars").transform;
            bars.localPosition = new Vector3(0f, -2.6f, 3.2f);
            for (int b = 0; b < Dsp.BandEnergyMeter.Bands; b++)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "Band " + b;
                UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.transform.SetParent(bars, false);
                bar.transform.localPosition = new Vector3(-3.85f + 1.1f * b, 0.01f, 0f);
                bar.transform.localScale = new Vector3(0.8f, 0.02f, 0.4f);
                var barRenderer = bar.GetComponent<MeshRenderer>();
                barRenderer.sharedMaterial = barMaterial;
                barRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                swarm.bars[b] = bar.transform;
            }

            GameObject band = Panel("Synth Band", ScreenPanelSettings, BandUxml, synth, showKeyboard: false, Vector3.zero, Quaternion.identity, Vector3.one, null);
            band.GetComponent<SubtractiveSynthPanel>().title = "Voice swarm";
            // Phase 5, M16: a phone band of its own, so Back no longer needs to open the list (phase 4's stopgap).
            AddBandChooser(band, BandUxml, VoiceSwarmBandCompactUxml);
            AddSceneMenu(band);
            Save(scene, "VoiceSwarm");
        }

        [MenuItem("Sonosthesia/Sound/Scenes/ScrapeTable")]
        public static void BuildScrapeTable()
        {
            // Phase 4, M15 (plan §5.7): a bar on a table under a camera looking down at an angle;
            // pointers on the bar scrape it, marbles dropped on it strike it and, resting, scrape it.
            Scene scene = NewScene();
            var camera = Camera(new Vector3(0f, 0.85f, -1.15f), Quaternion.LookRotation(new Vector3(0f, -0.81f, 1.2f)), DarkBackground, listener: true);
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.05f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.25f, 0.26f, 0.29f);
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(55f, -30f, 0f));
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;

            Material tableMaterial = EnsureMaterial("ScrapeTable", "Universal Render Pipeline/Lit", new Color(0.23f, 0.17f, 0.12f), emission: false);
            Material barMaterial = EnsureMaterial("ScrapeBar", "Universal Render Pipeline/Lit", new Color(0.72f, 0.55f, 0.33f), emission: false);
            Material marbleMaterial = EnsureMaterial("ScrapeMarble", "Universal Render Pipeline/Lit", new Color(0.75f, 0.8f, 0.9f), emission: true);
            Material markMaterial = EnsureMaterial("ScrapeMark", "Universal Render Pipeline/Lit", new Color(1f, 0.7f, 0.25f), emission: true);
            Material waveMaterial = EnsureMaterial("ScrapeWave", "Universal Render Pipeline/Particles/Unlit", new Color(0.3f, 0.7f, 1f), emission: false);
            Material bandMaterial = EnsureMaterial("SwarmBar", "Universal Render Pipeline/Lit", new Color(0.4f, 0.4f, 0.45f), emission: true);
            PhysicsMaterial barPhysics = EnsurePhysicsMaterial("ScrapeBar", bounciness: 0.4f, friction: 0.35f);
            PhysicsMaterial marblePhysics = EnsurePhysicsMaterial("ScrapeMarble", bounciness: 0.4f, friction: 0.3f);

            GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Table";
            table.transform.SetLocalPositionAndRotation(new Vector3(0f, -0.03f, 0f), Quaternion.identity);
            table.transform.localScale = new Vector3(2.4f, 0.06f, 1.4f);
            table.GetComponent<MeshRenderer>().sharedMaterial = tableMaterial;

            GameObject barObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barObject.name = "Bar";
            barObject.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.02f, 0f), Quaternion.identity);
            barObject.transform.localScale = new Vector3(1.2f, 0.04f, 0.1f);
            barObject.GetComponent<MeshRenderer>().sharedMaterial = barMaterial;
            var bar = barObject.GetComponent<BoxCollider>();
            bar.sharedMaterial = barPhysics;

            GameObject marbleObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marbleObject.name = "Marble Template";
            marbleObject.transform.SetLocalPositionAndRotation(new Vector3(0f, 1f, 0f), Quaternion.identity);
            marbleObject.transform.localScale = Vector3.one * 0.024f;
            marbleObject.GetComponent<MeshRenderer>().sharedMaterial = marbleMaterial;
            marbleObject.GetComponent<SphereCollider>().sharedMaterial = marblePhysics;
            var body = marbleObject.AddComponent<Rigidbody>();
            body.mass = 0.01f;
            // PhysX has no rolling resistance: damping the spin stands in for it, so a rolling
            // marble slows to rest in a few seconds instead of rolling off the bar's end.
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var marble = marbleObject.AddComponent<ScrapeMarble>();
            marbleObject.SetActive(false);
            var marbles = new GameObject("Marbles").transform;

            var waveObject = new GameObject("Wave");
            var wave = waveObject.AddComponent<LineRenderer>();
            wave.useWorldSpace = true;
            wave.positionCount = ScrapeTable.WavePoints;
            wave.widthMultiplier = 0.006f;
            wave.sharedMaterial = waveMaterial;
            wave.startColor = wave.endColor = new Color(0.3f, 0.7f, 1f);
            wave.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            wave.receiveShadows = false;

            var marks = new GameObject("Pointer Marks").transform;
            var markTransforms = new Transform[ScrapeTable.MaxPointers];
            for (int i = 0; i < markTransforms.Length; i++)
            {
                GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mark.name = "Mark " + i;
                UnityEngine.Object.DestroyImmediate(mark.GetComponent<Collider>());
                mark.transform.SetParent(marks, false);
                mark.transform.localScale = Vector3.one * 0.02f;
                var markRenderer = mark.GetComponent<MeshRenderer>();
                markRenderer.sharedMaterial = markMaterial;
                markRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mark.SetActive(false);
                markTransforms[i] = mark.transform;
            }

            // The band energies on a line behind the bar; each grows from its base (ScrapeTable sets its height).
            var bands = new GameObject("Bars").transform;
            bands.localPosition = new Vector3(0f, 0f, 0.45f);
            var bandTransforms = new Transform[Dsp.BandEnergyMeter.Bands];
            for (int b = 0; b < bandTransforms.Length; b++)
            {
                GameObject band = GameObject.CreatePrimitive(PrimitiveType.Cube);
                band.name = "Band " + b;
                UnityEngine.Object.DestroyImmediate(band.GetComponent<Collider>());
                band.transform.SetParent(bands, false);
                band.transform.localPosition = new Vector3(-0.77f + 0.22f * b, 0.0025f, 0f);
                band.transform.localScale = new Vector3(0.16f, 0.005f, 0.08f);
                var bandRenderer = band.GetComponent<MeshRenderer>();
                bandRenderer.sharedMaterial = bandMaterial;
                bandRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bandTransforms[b] = band.transform;
            }

            ResonatorGenerator resonator = Resonator("Resonator");
            resonator.initialPatch = SynthPatch.FromJson(Load<TextAsset>(SoundFolders.Patches + "/" + ScrapeTablePatch + ".json").text);
            var state = resonator.gameObject.AddComponent<ResonatorState>();
            state.bands = true;

            var bandObject = new GameObject("Scrape Band");
            var bandRendererPanel = bandObject.AddComponent<PanelRenderer>();
            bandRendererPanel.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            bandRendererPanel.visualTreeAsset = Load<VisualTreeAsset>(ScrapeTableBandUxml);
            var panel = bandObject.AddComponent<ResonatorPanel>();
            panel.resonator = resonator;
            panel.title = "Scrape table";
            AddBandChooser(bandObject, ScrapeTableBandUxml, ScrapeTableBandCompactUxml);
            AddSceneMenu(bandObject);

            var scrape = resonator.gameObject.AddComponent<ScrapeTable>();
            scrape.resonator = resonator;
            scrape.state = state;
            scrape.bar = bar;
            scrape.sceneCamera = camera;
            scrape.band = panel;
            scrape.marbleTemplate = marble;
            scrape.marbleParent = marbles;
            scrape.waveLine = wave;
            scrape.bars = bandTransforms;
            scrape.pointerMarks = markTransforms;
            Save(scene, "ScrapeTable");
        }

        /// <summary>A physics material of the demo scenes, in <see cref="MaterialFolder"/>: created when missing, set to these values whenever a scene that uses it is built.</summary>
        static PhysicsMaterial EnsurePhysicsMaterial(string name, float bounciness, float friction)
        {
            string path = MaterialFolder(name) + name + ".physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                System.IO.Directory.CreateDirectory(MaterialFolder(name));
                material = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(material, path);
            }
            material.bounciness = bounciness;
            material.dynamicFriction = friction;
            material.staticFriction = friction;
            material.bounceCombine = PhysicsMaterialCombine.Average;
            material.frictionCombine = PhysicsMaterialCombine.Average;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>
        /// A material of the demo scenes, in <see cref="MaterialFolder"/>: created when missing, and
        /// set to the given shader and colour whenever a scene that uses it is built. Per-object
        /// colours are set by the scene's script through property blocks.
        /// </summary>
        static Material EnsureMaterial(string name, string shaderName, Color colour, bool emission)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Missing shader " + shaderName);
            string path = MaterialFolder(name) + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                System.IO.Directory.CreateDirectory(MaterialFolder(name));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.name = name;
            material.SetColor("_BaseColor", colour);
            if (emission)
            {
                // URP checks a material each time it is loaded and keeps _EMISSION on only when its
                // GI flags hold RealtimeDirectEmission (BaseShaderGUI.SetMaterialKeywords). With the
                // flags at None the keyword went at the next load, and the glow the scenes write
                // through property blocks never showed (found in phase 5, M17; the Control Channels
                // builders met the same, ControlChannelsDemoUtility.Lit).
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission
                                                   | MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
                material.SetColor("_EmissionColor", Color.black);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static Scene NewScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("A modified scene was not saved.");
            return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Save(Scene scene, string name)
        {
            System.IO.Directory.CreateDirectory(SoundFolders.Phase(SoundFolders.ScenePhase(name)));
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
            go.AddComponent<ComputerKeyboardInput>().synth = synth;
            go.AddComponent<MidiSynthInput>().synth = synth;
            if (presets)
            {
                var library = go.AddComponent<SynthPresets>();
                string[] names = FactoryPatchNames.Split(',');
                library.factoryPatches.Clear();
                foreach (string patch in names) library.factoryPatches.Add(Load<TextAsset>(SoundFolders.Patches + "/" + patch + ".json"));
            }
            return synth;
        }

        /// <summary>A resonator on an audio source, with its presets (the three factory patches).</summary>
        static ResonatorGenerator Resonator(string name)
        {
            var go = new GameObject(name);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            var library = go.AddComponent<SynthPresets>();
            library.factoryPatches.Clear();
            foreach (string patch in ResonatorPatchNames.Split(',')) library.factoryPatches.Add(Load<TextAsset>(SoundFolders.Patches + "/" + patch + ".json"));
            return resonator;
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
