using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sonosthesia.ControlSignals.Showcase;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// Phase 10 (plan §9): the master scene that plays the demo track's music once and shows the
    /// Phase 9 scenes one at a time as views that follow it. Writes the catalogue of views, the
    /// music's Timeline, the panel settings and the scene.
    /// </summary>
    public static class Phase10Showcase
    {
        public const string Folder = TestScenes + "/ControlSignalsPhase10";
        public const string ScenePath = Folder + "/Showcase.unity";
        public const string CataloguePath = Folder + "/ShowcaseCatalogue.asset";
        public const string MusicPath = Folder + "/ShowcaseMusic.playable";
        public const string PanelPath = Folder + "/ShowcasePanel.asset";
        public const string RuntimeFolder = "Assets/Showcase/Runtime";
        public const string TreePath = RuntimeFolder + "/Showcase.uxml";
        public const string ThemePath = RuntimeFolder + "/ShowcaseTheme.tss";

        private const string Menu = MenuRoot + "Phase 10/";

        /// <summary>The groups of views, in order, each a folder of Phase 9 scenes.</summary>
        public static readonly string[] Groups = { "Display", "Physics" };

        /// <summary>D0 plays the conformance fixture, which has no sound and another length (plan §15 row 3).</summary>
        public const string LeftOut = "00_FixtureShowcase";

        [MenuItem(Menu + "Create Showcase Scene")]
        public static void Create()
        {
            if (!Phase9DemoTrack.IsImported)
                throw new InvalidOperationException("Import the demo track first (Phase 9 > Import Demo Track (Anubis)).");
            // Titles are read from the scenes before the master scene exists: opening a scene unloads unreferenced
            // assets. From an empty scene, so that no view is the scene already open (closing it would fail).
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            List<ShowcaseCatalogue.Entry> entries = Entries();
            if (entries.Count == 0)
                throw new InvalidOperationException("No Phase 9 scenes: run Phase 9 > Create All first.");

            EnsureFolder(Folder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ShowcaseCatalogue catalogue = Catalogue(entries);
            TimelineAsset music = Music();
            PanelSettings panel = Panel();
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(TreePath)
                       ?? throw new InvalidOperationException($"{TreePath} is missing.");

            var root = new GameObject("Showcase");

            var hostObject = new GameObject("Host");
            hostObject.transform.SetParent(root.transform, false);
            PlayableDirector director = hostObject.AddComponent<PlayableDirector>();
            var source = hostObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            director.playableAsset = music;
            // The host plays it in Start, once; nothing stops, rebinds or rebuilds it afterwards.
            director.playOnAwake = false;
            director.extrapolationMode = DirectorWrapMode.Loop;
            director.timeUpdateMode = DirectorUpdateMode.DSPClock;
            foreach (PlayableBinding output in music.outputs)
                if (output.sourceObject is AudioTrack)
                    director.SetGenericBinding(output.sourceObject, source);
            var host = hostObject.AddComponent<ShowcaseHost>();

            var cameraObject = new GameObject("Camera") { tag = "MainCamera" };
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.transform.position = Phase9DemoKit.CameraPosition;
            cameraObject.transform.LookAt(Phase9DemoKit.CameraLookAt);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Phase9DemoKit.Background;
            camera.fieldOfView = Phase9DemoKit.FieldOfView;
            cameraObject.AddComponent<AudioListener>();

            var interfaceObject = new GameObject("Interface");
            interfaceObject.transform.SetParent(root.transform, false);
            var document = interfaceObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = tree;

            host.Configure(catalogue, director, camera, document);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"Phase 10 showcase: {entries.Count} views, music {music.duration:0.0} s, written to {ScenePath}.");
        }

        /// <summary>The Phase 9 scenes that play the demo track, with the titles their builders gave them.</summary>
        public static List<ShowcaseCatalogue.Entry> Entries()
        {
            var entries = new List<ShowcaseCatalogue.Entry>();
            foreach (string group in Groups)
            {
                string folder = $"{Phase9DemoKit.Root}/{group}";
                if (!Directory.Exists(folder))
                    continue;
                string[] scenes = Directory.GetFiles(folder, "*.unity");
                Array.Sort(scenes, StringComparer.Ordinal);
                foreach (string file in scenes)
                {
                    string path = file.Replace('\\', '/');
                    if (Path.GetFileNameWithoutExtension(path) == LeftOut)
                        continue;
                    entries.Add(new ShowcaseCatalogue.Entry(group, Title(path), path));
                }
            }
            return entries;
        }

        /// <summary>The text of the scene's title (Stage/Title), or its file name.</summary>
        private static string Title(string path)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    Transform title = root.transform.Find($"{Phase9DemoKit.StageGroup}/Title");
                    if (title != null && title.TryGetComponent(out TextMeshPro text) && !string.IsNullOrWhiteSpace(text.text))
                        return text.text.Trim();
                }
                return Path.GetFileNameWithoutExtension(path);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static ShowcaseCatalogue Catalogue(List<ShowcaseCatalogue.Entry> entries)
        {
            var catalogue = LoadOrCreate<ShowcaseCatalogue>(CataloguePath);
            catalogue.SetEntries(entries);
            EditorUtility.SetDirty(catalogue);
            AssetDatabase.SaveAssets();
            return catalogue;
        }

        /// <summary>The demo track's audio alone, as long as the shared Timeline so the views loop with it.</summary>
        private static TimelineAsset Music()
        {
            (_, TimelineAsset shared, AudioClip audio) = Phase9DemoKit.DemoTrack();
            TimelineAsset music = NewTimeline(MusicPath);
            AudioTrack sound = music.CreateTrack<AudioTrack>(null, "Music");
            TimelineClip clip = sound.CreateClip(audio);
            clip.start = 0;
            TimelineClip sharedClip = shared.GetRootTracks().OfType<AudioTrack>().SelectMany(track => track.GetClips()).FirstOrDefault();
            clip.duration = sharedClip?.duration ?? audio.length;
            music.durationMode = TimelineAsset.DurationMode.FixedLength;
            music.fixedDuration = shared.duration;
            EditorUtility.SetDirty(music);
            AssetDatabase.SaveAssets();
            return music;
        }

        private static PanelSettings Panel()
        {
            var panel = LoadOrCreate<PanelSettings>(PanelPath);
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath)
                                    ?? throw new InvalidOperationException($"{ThemePath} is missing.");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1600, 900);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.clearColor = false;
            EditorUtility.SetDirty(panel);
            AssetDatabase.SaveAssets();
            return panel;
        }

        /// <summary>
        /// Adds the master scene and every view to the Build Settings, after the scenes already
        /// there. Run by hand only (plan §9.6); a player build is not verified in this phase.
        /// </summary>
        [MenuItem(Menu + "Add Showcase Scenes To Build Settings")]
        public static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            var paths = new List<string> { ScenePath };
            var catalogue = AssetDatabase.LoadAssetAtPath<ShowcaseCatalogue>(CataloguePath);
            if (catalogue == null)
                throw new InvalidOperationException("Create the showcase scene first.");
            paths.AddRange(catalogue.Entries.Select(entry => entry.ScenePath));
            int added = 0;
            foreach (string path in paths)
            {
                if (scenes.Any(scene => scene.path == path))
                    continue;
                scenes.Add(new EditorBuildSettingsScene(path, true));
                added++;
            }
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"Phase 10 showcase: {added} scenes added to the Build Settings ({paths.Count} in all).");
        }
    }
}
