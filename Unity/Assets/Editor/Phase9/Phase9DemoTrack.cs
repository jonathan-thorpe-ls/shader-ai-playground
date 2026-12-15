using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// The real track the Phase 9 demo scenes play (D1 to D8, P1 to P7):
    /// an analysis and its audio, copied from the music folder into
    /// <see cref="Folder"/>, which git ignores. Real tracks are never
    /// committed. Both files take fixed GUIDs, written into their .meta
    /// files before the copy, so the shared Timeline and the scenes refer
    /// to the same assets on every machine, whatever track was imported.
    /// </summary>
    public static class Phase9DemoTrack
    {
        public const string Root = TestScenes + "/ControlSignalsPhase9";
        public const string Folder = Root + "/Track";
        public const string AnalysisPath = Folder + "/DemoTrack.xas";
        public const string AudioName = "DemoTrack";

        // Fixed, made up once for this purpose. Change them only together with every generated scene.
        public const string AnalysisGuid = "5a0c9e2f7d3b4f6e9a1c8b7d6e5f4a90";
        public const string AudioGuid = "5a0c9e2f7d3b4f6e9a1c8b7d6e5f4a91";

        private static readonly string[] AudioExtensions = { ".mp3", ".wav", ".ogg" };
        private const string DefaultTrack = "Anubis/Anubis.xas";
        private const string MenuImport = MenuRoot + "Phase 9/Import Demo Track (Anubis)";

        /// <summary><c>XAS2_MEASUREMENT_FOLDER</c> when set, else <c>../../music</c> beside the repository, as <c>Xas2CostMeasurements</c> finds it.</summary>
        public static string MusicFolder
        {
            get
            {
                string folder = Environment.GetEnvironmentVariable("XAS2_MEASUREMENT_FOLDER");
                return string.IsNullOrEmpty(folder)
                    ? Path.GetFullPath(Path.Combine(Application.dataPath, "../../../music"))
                    : folder;
            }
        }

        [MenuItem(MenuImport)]
        public static void ImportDefault()
        {
            string path = Path.Combine(MusicFolder, DefaultTrack);
            if (!File.Exists(path))
                throw new FileNotFoundException($"No demo track at '{path}'. Set XAS2_MEASUREMENT_FOLDER or use Import Demo Track....", path);
            Import(path);
        }

        [MenuItem(MenuRoot + "Phase 9/Import Demo Track...")]
        public static void ImportChosen()
        {
            string path = EditorUtility.OpenFilePanel("XAS version 2 analysis (its audio file of the same name beside it)", MusicFolder, "xas");
            if (!string.IsNullOrEmpty(path))
                Import(path);
        }

        /// <summary>Copies an analysis and the audio file of the same name beside it under fixed names and GUIDs.</summary>
        public static void Import(string xasPath)
        {
            if (Xas2File.Probe(xasPath) != Xas2Probe.Version2)
                throw new InvalidDataException($"'{xasPath}' is not an XAS version 2 file.");
            string audioSource = null;
            foreach (string extension in AudioExtensions)
            {
                string candidate = Path.ChangeExtension(xasPath, extension);
                if (File.Exists(candidate))
                {
                    audioSource = candidate;
                    break;
                }
            }
            if (audioSource == null)
                throw new FileNotFoundException($"No audio file (mp3, wav or ogg) named like '{xasPath}' beside it.");

            EnsureFolder(Folder);
            string folder = Path.GetFullPath(Folder);
            // Whatever track was there before goes, its .meta files with it.
            foreach (string old in Directory.GetFiles(folder))
                File.Delete(old);

            string analysisTarget = Path.GetFullPath(AnalysisPath);
            string audioTarget = Path.Combine(folder, AudioName + Path.GetExtension(audioSource).ToLowerInvariant());
            WriteMeta(analysisTarget, AnalysisGuid);
            WriteMeta(audioTarget, AudioGuid);
            File.Copy(xasPath, analysisTarget, true);
            File.Copy(audioSource, audioTarget, true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string analysisGuid = AssetDatabase.AssetPathToGUID(AnalysisPath);
            string audioPath = Folder + "/" + Path.GetFileName(audioTarget);
            string audioGuid = AssetDatabase.AssetPathToGUID(audioPath);
            if (analysisGuid != AnalysisGuid || audioGuid != AudioGuid)
                Debug.LogError($"The demo track's GUIDs were not kept: analysis {analysisGuid}, audio {audioGuid}.");
            Load(out Xas2Analysis analysis, out AudioClip clip);
            Debug.Log($"Phase 9 demo track: '{Path.GetFileName(xasPath)}' ({analysis.Duration:0.0} s, " +
                      $"{analysis.File.Catalogue.SignalCount} signals) and '{Path.GetFileName(audioSource)}' ({clip.length:0.0} s).");
        }

        private static void WriteMeta(string assetPath, string guid) =>
            File.WriteAllText(assetPath + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");

        public static bool IsImported =>
            AssetDatabase.LoadAssetAtPath<Xas2Analysis>(AnalysisPath) != null && LoadAudio() != null;

        private static AudioClip LoadAudio()
        {
            string path = AssetDatabase.GUIDToAssetPath(AudioGuid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        /// <summary>The imported analysis and audio, or an exception that says how to import them.</summary>
        public static void Load(out Xas2Analysis analysis, out AudioClip audio)
        {
            analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(AnalysisPath);
            audio = LoadAudio();
            if (analysis == null || audio == null)
                throw new InvalidOperationException($"Import a demo track first (menu {MenuImport}).");
            if (!analysis.IsValid)
                throw new InvalidOperationException($"{AnalysisPath} does not open: {analysis.Error}");
        }

        /// <summary>True when the file has a continuous signal or event stream of this name.</summary>
        public static bool Has(Xas2Catalogue catalogue, string signal) =>
            catalogue.TryGetComponent(signal, out _) || catalogue.TryGetEvents(signal, out _);

        /// <summary>The stems of the file, from the components named &lt;stem&gt;.loudness.</summary>
        public static List<string> Stems(Xas2Catalogue catalogue)
        {
            var stems = new List<string>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
            {
                if (!component.Name.EndsWith(".loudness", StringComparison.Ordinal))
                    continue;
                string stem = component.Name.Substring(0, component.Name.Length - ".loudness".Length);
                if (stem != "mix" && stem.IndexOf('.') < 0)
                    stems.Add(stem);
            }
            return stems;
        }

        /// <summary>The labels of an event stream, or none.</summary>
        public static string[] Labels(Xas2Catalogue catalogue, string stream) =>
            catalogue.TryGetEvents(stream, out Xas2EventStreamInfo info) ? info.Labels : Array.Empty<string>();
    }
}
