using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>What the graphs of some Timelines ask of their XAS 2 tracks, as signal names.</summary>
    public sealed class Xas2SelectionResult
    {
        /// <summary>The signals to keep, without namespace, in ordinal order.</summary>
        public readonly SortedSet<string> Names = new(StringComparer.Ordinal);
        /// <summary>The Timelines read, by name, in the order given.</summary>
        public readonly List<string> Timelines = new();
        /// <summary>Tracks and targets that were not read, and why.</summary>
        public readonly List<string> Skipped = new();
        /// <summary>Graph inputs in a track's namespace that are not requests the track understands.</summary>
        public readonly List<string> Problems = new();
        /// <summary>Tracks whose bound graphs were read.</summary>
        public int Tracks;
    }

    /// <summary>
    /// Writes a selection (<c>.xsel.json</c>, the audio pipeline's
    /// <c>viewer/spec/export.md</c>) from the graphs that play the XAS 2
    /// tracks of chosen Timelines: the signal of every request, and the
    /// position signal of every musical unit a request uses. The pipeline or
    /// a viewer applies it to make a subset. Nothing here reads a
    /// <c>.xas</c> file: whether a file has the signals is for the tool
    /// that applies the selection to say.
    /// </summary>
    public static class Xas2SelectionWriter
    {
        public const string Format = "sonosthesia-xas-selection";
        public const int Version = 1;
        public const string Extension = ".xsel.json";
        public const string MenuPath = "Assets/Sonosthesia/Write XAS Selection...";

        /// <summary>The directors that play a Timeline: by default, those in the loaded scenes.</summary>
        public delegate IReadOnlyList<PlayableDirector> DirectorFinder(TimelineAsset timeline);

        // ---- collection ---------------------------------------------------------------

        /// <summary>
        /// Adds the signals a graph asks of one namespace. Inputs in the
        /// namespace that are not well-formed requests are appended to
        /// <paramref name="problems"/>.
        /// </summary>
        public static void AddGraph(CompiledControlGraph graph, string signalNamespace, ICollection<string> names,
            List<string> problems = null)
        {
            if (graph == null)
                return;
            var set = new Xas2RequestSet
            {
                Namespace = string.IsNullOrEmpty(signalNamespace) ? Xas2Request.DefaultNamespace : signalNamespace
            };
            set.AddGraph(graph, problems);
            for (int index = 0; index < set.Count; index++)
                set.Request(index).CollectSignals(names);
        }

        /// <summary>
        /// Reads every XAS 2 track of the Timelines, and the graph of each
        /// target a director binds to it. A track no director binds, or a
        /// target without a graph, is skipped and named in the result.
        /// </summary>
        public static Xas2SelectionResult Collect(IEnumerable<TimelineAsset> timelines, DirectorFinder directors = null)
        {
            directors ??= DirectorsInLoadedScenes;
            var result = new Xas2SelectionResult();
            foreach (TimelineAsset timeline in timelines)
            {
                if (timeline == null)
                    continue;
                result.Timelines.Add(timeline.name);
                IReadOnlyList<PlayableDirector> players = directors(timeline) ?? Array.Empty<PlayableDirector>();
                foreach (TrackAsset candidate in timeline.GetOutputTracks())
                {
                    if (candidate is not Xas2Track track)
                        continue;
                    var targets = new List<ControlSignalTarget>();
                    foreach (PlayableDirector director in players)
                        if (director != null && director.GetGenericBinding(track) is ControlSignalTarget target
                                             && !targets.Contains(target))
                            targets.Add(target);
                    string where = $"track '{track.name}' of '{timeline.name}'";
                    if (targets.Count == 0)
                    {
                        result.Skipped.Add(players.Count == 0
                            ? $"{where}: no director in the open scenes plays this Timeline, so its track is bound to nothing."
                            : $"{where} is not bound to a Control Signal Target.");
                        continue;
                    }
                    bool read = false;
                    foreach (ControlSignalTarget target in targets)
                    {
                        if (target.Graph == null)
                        {
                            result.Skipped.Add($"{where}: target '{target.name}' has no compiled graph (none assigned, or it does not compile).");
                            continue;
                        }
                        var problems = new List<string>();
                        AddGraph(target.Graph, track.SignalNamespace, result.Names, problems);
                        foreach (string problem in problems)
                            result.Problems.Add($"{where}, target '{target.name}': {problem}");
                        read = true;
                    }
                    if (read)
                        result.Tracks++;
                }
            }
            return result;
        }

        /// <summary>Every director in the loaded scenes whose Timeline is this one.</summary>
        public static IReadOnlyList<PlayableDirector> DirectorsInLoadedScenes(TimelineAsset timeline)
        {
            var found = new List<PlayableDirector>();
            if (timeline == null)
                return found;
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded)
                    continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (PlayableDirector director in root.GetComponentsInChildren<PlayableDirector>(true))
                        if (director.playableAsset == timeline)
                            found.Add(director);
            }
            return found;
        }

        // ---- the file -----------------------------------------------------------------

        /// <summary>"Written by Unity from Intro.playable and Main.playable".</summary>
        public static string Note(Xas2SelectionResult result)
        {
            var names = new List<string>();
            foreach (string timeline in result.Timelines)
                names.Add(timeline + ".playable");
            string list = names.Count <= 1 ? string.Join(string.Empty, names)
                : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
            return names.Count == 0 ? "Written by Unity" : "Written by Unity from " + list;
        }

        /// <summary>
        /// The selection as JSON: <c>keep</c> lists the names in ordinal
        /// order. <c>drop</c> and <c>musicalTime</c> are left out, so musical
        /// time keeps its default.
        /// </summary>
        public static string ToJson(IEnumerable<string> names, string note)
        {
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            var text = new StringBuilder();
            text.Append("{\n");
            text.Append("  \"format\": ").Append(Quote(Format)).Append(",\n");
            text.Append("  \"version\": ").Append(Version.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            text.Append("  \"keep\": [");
            for (int index = 0; index < sorted.Count; index++)
            {
                text.Append(index == 0 ? "\n    " : ",\n    ").Append(Quote(sorted[index]));
                if (index == sorted.Count - 1)
                    text.Append("\n  ");
            }
            text.Append("]");
            if (!string.IsNullOrEmpty(note))
                text.Append(",\n  \"note\": ").Append(Quote(note));
            text.Append("\n}\n");
            return text.ToString();
        }

        private static string Quote(string value)
        {
            var text = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            text.Append(c);
                        break;
                }
            }
            return text.Append('"').ToString();
        }

        /// <summary>
        /// Collects and writes to a path, reporting what was skipped in the
        /// Console. The file is written even when tracks were skipped.
        /// </summary>
        public static Xas2SelectionResult WriteTo(string path, IEnumerable<TimelineAsset> timelines,
            DirectorFinder directors = null)
        {
            Xas2SelectionResult result = Collect(timelines, directors);
            File.WriteAllText(path, ToJson(result.Names, Note(result)), new UTF8Encoding(false));
            foreach (string skipped in result.Skipped)
                Debug.LogWarning($"XAS selection: skipped {skipped}");
            foreach (string problem in result.Problems)
                Debug.LogWarning($"XAS selection: {problem}");
            Debug.Log($"XAS selection: {result.Names.Count} signals from {result.Tracks} track(s) of " +
                      $"{string.Join(", ", result.Timelines)} written to {path}");
            return result;
        }

        // ---- commands -----------------------------------------------------------------

        [MenuItem(MenuPath, false, 2000)]
        private static void WriteForSelectedTimelines()
        {
            TimelineAsset[] timelines = Selection.GetFiltered<TimelineAsset>(SelectionMode.Assets);
            Write(timelines);
        }

        [MenuItem(MenuPath, true)]
        private static bool CanWriteForSelectedTimelines() =>
            Selection.GetFiltered<TimelineAsset>(SelectionMode.Assets).Length > 0;

        /// <summary>
        /// Asks where to write, confirms before replacing a file, then
        /// writes. False when cancelled or when there is nothing to read.
        /// </summary>
        public static bool Write(IReadOnlyList<TimelineAsset> timelines, DirectorFinder directors = null)
        {
            if (timelines == null || timelines.Count == 0 || timelines[0] == null)
            {
                EditorUtility.DisplayDialog("Write XAS Selection", "Select one or more Timeline assets first.", "OK");
                return false;
            }
            string first = AssetDatabase.GetAssetPath(timelines[0]);
            string folder = string.IsNullOrEmpty(first) ? "Assets" : Path.GetDirectoryName(first);
            string name = (timelines.Count == 1 ? timelines[0].name : "Selection") + Extension;
            string path = EditorUtility.SaveFilePanel("Write XAS Selection", folder, name, "json");
            if (string.IsNullOrEmpty(path))
                return false;
            if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                path = path.Substring(0, path.Length - Path.GetExtension(path).Length) + Extension;
            if (File.Exists(path) && !EditorUtility.DisplayDialog("Write XAS Selection",
                    $"{Path.GetFileName(path)} exists. Replace it?\n\nHand-made additions belong in a second file: " +
                    "the pipeline's subset command takes --keep beside --selection.", "Replace", "Cancel"))
                return false;
            WriteTo(path, timelines, directors);
            string full = Path.GetFullPath(path).Replace('\\', '/');
            string project = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            if (full.StartsWith(project, StringComparison.OrdinalIgnoreCase))
                AssetDatabase.Refresh();
            return true;
        }

        /// <summary>For the clip Inspector: the Timeline on view, with the director that plays it.</summary>
        public static bool Write(TimelineAsset timeline, PlayableDirector director)
        {
            if (timeline == null)
                return Write(Array.Empty<TimelineAsset>());
            return Write(new[] { timeline }, asset =>
            {
                IReadOnlyList<PlayableDirector> inScenes = DirectorsInLoadedScenes(asset);
                if (director == null || director.playableAsset != asset)
                    return inScenes;
                var all = new List<PlayableDirector> { director };
                foreach (PlayableDirector other in inScenes)
                    if (other != director)
                        all.Add(other);
                return all;
            });
        }
    }
}
