using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.ControlSignals.PlayModeTests
{
    /// <summary>
    /// Phase 10 spikes V2 and V4 (plan §10), run on the generated Phase 9 scenes. Explicit: they
    /// answer a question once, and their answers are in plan §16. Each writes what it found to
    /// <c>Temp/Phase10Spikes</c>. Ignored without the demo track.
    /// </summary>
    [Explicit("Phase 10 spikes: answers are recorded in the plan.")]
    public sealed class Phase10SpikePlayModeTests
    {
        private const string Folder = "Assets/TestScenes/ControlSignalsPhase9";
        private const string TrackPath = Folder + "/Track/DemoTrack.xas";
        private const string ResultFolder = "Temp/Phase10Spikes";

        [UnityTearDown]
        public IEnumerator TearDown() => ShowcasePlayModeTests.Clear();

        private static void Write(string file, string text)
        {
            Directory.CreateDirectory(ResultFolder);
            File.WriteAllText($"{ResultFolder}/{file}", text);
            Debug.Log(text);
        }

        /// <summary>The loudest the listener heard over <paramref name="seconds"/> (RMS of 1024 samples, left channel).</summary>
        private static IEnumerator Loudness(float seconds, float[] result)
        {
            var samples = new float[1024];
            float peak = 0f;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                AudioListener.GetOutputData(samples, 0);
                double sum = 0;
                foreach (float sample in samples)
                    sum += sample * sample;
                peak = Mathf.Max(peak, (float)System.Math.Sqrt(sum / samples.Length));
            }
            result[0] = peak;
        }

        /// <summary>
        /// Spike V2 (and A1 from the other side): a display scene played on its own is heard; then is
        /// it silenced by muting its Audio Source, and by setting its director's audio output weight to 0?
        /// </summary>
        [UnityTest]
        public IEnumerator V2_MutingTheViewSilencesItsTimelineAudio()
        {
#if UNITY_EDITOR
            const string scenePath = Folder + "/Display/01_Structure.unity";
            if (!File.Exists(TrackPath) || !File.Exists(scenePath))
                Assert.Ignore("No demo track or no Phase 9 scenes.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var director = Object.FindAnyObjectByType<PlayableDirector>();
            var source = director.GetComponent<AudioSource>();
            if (director.state != PlayState.Playing)
                director.Play();
            director.time = director.duration / 3.0;

            var loudness = new float[1];
            var report = new StringBuilder();
            report.AppendLine($"Editor audio muted: {UnityEditor.EditorUtility.audioMasterMute}; listeners: {Object.FindObjectsByType<AudioListener>().Length}");
            yield return Loudness(1.5f, loudness);
            float playing = loudness[0];
            report.AppendLine($"playing: rms {playing:0.0000}");

            source.mute = true;
            yield return Loudness(1.0f, loudness);
            float muted = loudness[0];
            report.AppendLine($"source.mute = true: rms {muted:0.0000}");
            source.mute = false;

            source.volume = 0f;
            yield return Loudness(1.0f, loudness);
            float quiet = loudness[0];
            report.AppendLine($"source.volume = 0: rms {quiet:0.0000}");
            source.volume = 1f;

            yield return Loudness(1.0f, loudness);
            report.AppendLine($"restored: rms {loudness[0]:0.0000}");

            PlayableGraph graph = director.playableGraph;
            int outputs = 0;
            for (int i = 0; i < graph.GetOutputCount(); i++)
            {
                PlayableOutput output = graph.GetOutput(i);
                if (!output.IsPlayableOutputOfType<AudioPlayableOutput>())
                    continue;
                output.SetWeight(0f);
                outputs++;
            }
            yield return Loudness(1.0f, loudness);
            float weighted = loudness[0];
            report.AppendLine($"{outputs} audio output(s) at weight 0: rms {weighted:0.0000}");
            Write("V2.txt", report.ToString());

            Assert.That(playing, Is.GreaterThan(0.005f), "the scene is heard when played on its own (A1)");
            Assert.That(Mathf.Min(muted, Mathf.Min(quiet, weighted)), Is.LessThan(0.001f), "one of the ways silences it");
#else
            Assert.Ignore("Needs the Editor.");
            yield break;
#endif
        }

        /// <summary>
        /// Spike V4: each of the fifteen track scenes loaded additively and made active, then
        /// unloaded, one at a time. Load and unload times, problems on the target, gravity after.
        /// </summary>
        [UnityTest]
        public IEnumerator V4_LoadAndUnloadEachViewInTurn()
        {
#if UNITY_EDITOR
            if (!File.Exists(TrackPath))
                Assert.Ignore("No demo track.");
            var scenes = new List<string>();
            foreach (string kind in new[] { "Display", "Physics" })
            {
                string[] found = Directory.GetFiles($"{Folder}/{kind}", "*.unity");
                System.Array.Sort(found, System.StringComparer.Ordinal);
                foreach (string scene in found)
                    if (!scene.Contains("00_FixtureShowcase"))
                        scenes.Add(scene.Replace('\\', '/'));
            }
            Assert.That(scenes, Has.Count.EqualTo(15));

            // An empty scene of its own stands for the master scene; whatever an earlier test left goes.
            Scene host = SceneManager.CreateScene("Phase10SpikeHost");
            SceneManager.SetActiveScene(host);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other != host && other.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(other);
            }
            yield return null;
            Vector3 gravity = Physics.gravity;
            var report = new StringBuilder("scene\tload ms\tto 2nd frame ms\tunload ms\tproblems\tgravity after\n");
            var problems = new List<string>();
            double slowest = 0;
            foreach (string path in scenes)
            {
                var watch = Stopwatch.StartNew();
                AsyncOperation load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                    new LoadSceneParameters(LoadSceneMode.Additive));
                while (!load.isDone)
                    yield return null;
                double loaded = watch.Elapsed.TotalMilliseconds;
                Scene scene = SceneManager.GetSceneByPath(path);
                Assert.That(scene.IsValid() && scene.isLoaded, Is.True, path);
                SceneManager.SetActiveScene(scene);
                yield return null;
                yield return null;
                double ready = watch.Elapsed.TotalMilliseconds;
                slowest = System.Math.Max(slowest, ready);

                // Let it play a little so slots have written (gravity, wind).
                float end = Time.realtimeSinceStartup + 1.5f;
                while (Time.realtimeSinceStartup < end)
                    yield return null;
                ControlSignalTarget target = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                    target = target != null ? target : root.GetComponentInChildren<ControlSignalTarget>();
                Assert.That(target, Is.Not.Null, path);
                int count = target.Problems.Count;
                if (count > 0)
                    problems.Add($"{path}: {string.Join("; ", target.Problems)}");

                SceneManager.SetActiveScene(host);
                watch.Restart();
                AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
                while (!unload.isDone)
                    yield return null;
                double unloaded = watch.Elapsed.TotalMilliseconds;
                yield return null;
                report.AppendLine($"{Path.GetFileNameWithoutExtension(path)}\t{loaded:0}\t{ready:0}\t{unloaded:0}\t{count}\t{Physics.gravity}");
                Assert.That(Vector3.Distance(Physics.gravity, gravity), Is.LessThan(1e-4f), $"gravity restored after {path}");
            }
            report.AppendLine($"slowest load to second frame: {slowest:0} ms");
            Write("V4.txt", report.ToString());
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
#else
            Assert.Ignore("Needs the Editor.");
            yield break;
#endif
        }
    }
}
