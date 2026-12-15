using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.ControlSignals.Showcase;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.ControlSignals.PlayModeTests
{
    /// <summary>
    /// Phase 10 (plan §11): the master scene changes views while the music plays. Ignored without
    /// the demo track or the generated scene. Writes captures and measurements to
    /// <c>Temp/Phase10Showcase</c>.
    /// </summary>
    public sealed class ShowcasePlayModeTests
    {
        public const string ScenePath = "Assets/TestScenes/ControlSignalsPhase10/Showcase.unity";
        public const string TrackPath = "Assets/TestScenes/ControlSignalsPhase9/Track/DemoTrack.xas";
        public const string ResultFolder = "Temp/Phase10Showcase";

        /// <summary>
        /// Leaves one empty scene, so that the next test does not build its objects among a view's colliders
        /// (the host makes the view's scene the active one).
        /// </summary>
        public static IEnumerator Clear()
        {
            Scene empty = SceneManager.CreateScene("Empty " + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown() => Clear();

        /// <summary>Loads the master scene and waits until its first view has faded in.</summary>
        public static IEnumerator Open(Action<ShowcaseHost> found, Action<ShowcaseHost> beforeStart = null)
        {
#if UNITY_EDITOR
            if (!File.Exists(TrackPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");
            if (!File.Exists(ScenePath))
                Assert.Ignore($"{ScenePath} has not been generated; run Sonosthesia/Control Signals/Phase 10/Create Showcase Scene.");
            AsyncOperation load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone)
                yield return null;
            ShowcaseHost host = ShowcaseHost.Current;
            Assert.That(host, Is.Not.Null, "the master scene has a Showcase Host");
            beforeStart?.Invoke(host);
            float end = Time.realtimeSinceStartup + 60f;
            while (host.ChangeCount < 1 && Time.realtimeSinceStartup < end)
                yield return null;
            Assert.That(host.ChangeCount, Is.GreaterThanOrEqualTo(1), "the first view was shown within 60 s");
            found(host);
#else
            Assert.Ignore("Needs the Editor to load scenes by path.");
            yield break;
#endif
        }

        /// <summary>The scenes loaded other than the master scene.</summary>
        public static List<Scene> ViewScenes(ShowcaseHost host)
        {
            var scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != host.gameObject.scene && scene.isLoaded)
                    scenes.Add(scene);
            }
            return scenes;
        }

        /// <summary>The difference between a view's time and the host's, across the loop.</summary>
        public static double Drift(ShowcaseHost host, ShowcaseView view)
        {
            double difference = Math.Abs(view.Director.time - host.Time);
            double duration = host.Music.duration;
            return duration > 0 ? Math.Min(difference, duration - difference) : difference;
        }

        /// <summary>Index of the catalogue entry whose scene path contains <paramref name="part"/>.</summary>
        public static int Find(ShowcaseHost host, string part)
        {
            for (int i = 0; i < host.Catalogue.Count; i++)
                if (host.Catalogue[i].ScenePath.Contains(part))
                    return i;
            Assert.Fail($"no view matches '{part}'");
            return -1;
        }

        public static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            if (image == null)
                yield break;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
        }

        /// <summary>Watches the music every frame: its time never goes back except at the loop, and it keeps playing.</summary>
        private sealed class MusicWatch
        {
            private readonly ShowcaseHost _host;
            private double _last = -1;
            public readonly List<string> Failures = new();
            public float Loudest;
            private readonly float[] _samples = new float[1024];

            public MusicWatch(ShowcaseHost host) => _host = host;

            public void Step()
            {
                double now = _host.Time;
                double duration = _host.Music.duration;
                if (_last >= 0 && now < _last && !(_last > duration - 1.0 && now < 1.0))
                    Failures.Add($"music went back from {_last:0.000} to {now:0.000}");
                if (_host.Music.state != PlayState.Playing)
                    Failures.Add($"music not playing at {now:0.000}");
                _last = now;
                AudioListener.GetOutputData(_samples, 0);
                double sum = 0;
                foreach (float sample in _samples)
                    sum += sample * sample;
                Loudest = Mathf.Max(Loudest, (float)Math.Sqrt(sum / _samples.Length));
            }
        }

        [UnityTest]
        public IEnumerator Showcase_ChangesViewsWhileTheMusicPlays()
        {
            Vector3 gravity = Physics.gravity;
            ShowcaseHost host = null;
            yield return Open(h => host = h);
            var watch = new MusicWatch(host);
            var report = new StringBuilder("view\tchange s\tmax drift ms\tdiscontinuities\tloudest\n");

            Assert.That(ViewScenes(host), Has.Count.EqualTo(1), "one view loaded after start");
            Assert.That(host.View, Is.Not.Null);
            Assert.That(host.View.Target.Problems, Is.Empty, () => string.Join("\n", host.View.Target.Problems));
            yield return Capture($"{ResultFolder}/start.png");

            string[] order = { "Display/07_", "Physics/01_", "Physics/03_", "Physics/07_" };
            bool capturedFade = false;
            string previous = host.Catalogue[host.Index].ScenePath;
            foreach (string part in order)
            {
                int index = Find(host, part);
                int changes = host.ChangeCount;
                host.Show(index);
                float end = Time.realtimeSinceStartup + 30f;
                while (host.ChangeCount == changes && Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    watch.Step();
                }
                Assert.That(host.ChangeCount, Is.GreaterThan(changes), $"{part} was shown within 30 s");
                Assert.That(host.Index, Is.EqualTo(index));
                List<Scene> views = ViewScenes(host);
                Assert.That(views, Has.Count.EqualTo(1), $"exactly one view loaded after {part}");
                Assert.That(views[0].path, Is.EqualTo(host.Catalogue[index].ScenePath));
                if (previous.Contains("Physics/03_"))
                    Assert.That(Vector3.Distance(Physics.gravity, gravity), Is.LessThan(1e-4f), "gravity is the project's after leaving P3");

                // One second of the view: its time against the music's, and its resets.
                ShowcaseView view = host.View;
                double drift = 0;
                int discontinuities = 0;
                int evaluations = view.Target.EvaluationCount;
                watch.Loudest = 0f;
                float until = Time.realtimeSinceStartup + 1f;
                bool first = true;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    watch.Step();
                    drift = Math.Max(drift, Drift(host, view));
                    if (view.Target.EvaluationCount != evaluations)
                    {
                        evaluations = view.Target.EvaluationCount;
                        if (!first && view.Target.LastHeader.IsDiscontinuous)
                            discontinuities++;
                        first = false;
                    }
                }
                Assert.That(view.Target.Problems, Is.Empty, () => string.Join("\n", view.Target.Problems));
                Assert.That(view.Audio == null || view.Audio.volume == 0f, Is.True, "the view is silent: the music plays only once");
                Assert.That(view.Camera == null || !view.Camera.enabled, Is.True, "the view's camera is off");
                Assert.That(drift, Is.LessThan(0.05), $"{part}: the view is within 50 ms of the music");
                string name = Path.GetFileNameWithoutExtension(host.Catalogue[index].ScenePath);
                yield return Capture($"{ResultFolder}/{name}.png");
                report.AppendLine($"{name}\t{host.LastChangeSeconds:0.000}\t{drift * 1000:0.0}\t{discontinuities}\t{watch.Loudest:0.000}");
#if UNITY_EDITOR
                if (!UnityEditor.EditorUtility.audioMasterMute)
                    Assert.That(watch.Loudest, Is.GreaterThan(0.001f), $"{part}: the music is heard");
#endif
                previous = host.Catalogue[index].ScenePath;
            }

            // Three requests in consecutive frames end on the last, with one view loaded. The capture of the
            // fade is taken here, so that the changes measured above do not include writing an image.
            int from = host.Index;
            int last = (from + 3) % host.Catalogue.Count;
            host.Show(from + 1);
            yield return null;
            host.Show(from + 2);
            yield return null;
            host.Show(last);
            float stop = Time.realtimeSinceStartup + 60f;
            while ((host.IsChanging || host.Index != last) && Time.realtimeSinceStartup < stop)
            {
                if (!capturedFade && host.FadeOpacity >= 1f)
                {
                    capturedFade = true;
                    yield return Capture($"{ResultFolder}/mid-fade.png");
                }
                else
                    yield return null;
                watch.Step();
            }
            report.AppendLine($"three requests: {host.LastChangeSeconds:0.000} s from the last to the end of its fade");
            Assert.That(host.IsChanging, Is.False, "the changes ended within 60 s");
            Assert.That(host.Index, Is.EqualTo(last));
            List<Scene> loaded = ViewScenes(host);
            Assert.That(loaded, Has.Count.EqualTo(1), "one view loaded after three quick requests");
            Assert.That(loaded[0].path, Is.EqualTo(host.Catalogue[last].ScenePath));
            Assert.That(host.View, Is.Not.Null);
            Assert.That(host.View.Target.Problems, Is.Empty, () => string.Join("\n", host.View.Target.Problems));

            report.AppendLine($"longest change: {host.LongestChangeSeconds:0.000} s; changes: {host.ChangeCount}");
#if UNITY_EDITOR
            report.AppendLine($"Editor audio muted: {UnityEditor.EditorUtility.audioMasterMute}");
#endif
            Directory.CreateDirectory(ResultFolder);
            File.WriteAllText($"{ResultFolder}/measurements.txt", report.ToString());
            Debug.Log(report.ToString());
            Assert.That(watch.Failures, Is.Empty, () => string.Join("\n", watch.Failures.GetRange(0, Math.Min(10, watch.Failures.Count))));
        }
    }
}
