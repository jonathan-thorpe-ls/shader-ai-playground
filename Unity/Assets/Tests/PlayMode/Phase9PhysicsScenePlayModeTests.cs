using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ControlSignals.PlayModeTests
{
    /// <summary>
    /// Phase 9: the generated P1 Kick Shockwave scene, played for ten seconds
    /// of the demo track. Ignored when the demo track or the scene is missing
    /// (real tracks are never committed).
    /// </summary>
    public sealed class Phase9PhysicsScenePlayModeTests
    {
        private const string ScenePath = "Assets/TestScenes/ControlSignalsPhase9/Physics/01_KickShockwave.unity";
        private const string TrackPath = "Assets/TestScenes/ControlSignalsPhase9/Track/DemoTrack.xas";

        [UnityTest]
        public IEnumerator KickShockwave_ThrowsThePileWithinTenSeconds()
        {
#if UNITY_EDITOR
            if (!File.Exists(TrackPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");
            if (!File.Exists(ScenePath))
                Assert.Ignore($"{ScenePath} has not been generated; run Sonosthesia/Control Signals/Phase 9/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var target = Object.FindAnyObjectByType<ControlSignalTarget>();
            var director = Object.FindAnyObjectByType<PlayableDirector>();
            Assert.That(target, Is.Not.Null);
            Assert.That(director, Is.Not.Null);
            var bodies = new List<Rigidbody>();
            var start = new List<Vector3>();
            foreach (Rigidbody body in Object.FindObjectsByType<Rigidbody>())
            {
                bodies.Add(body);
                start.Add(body.position);
            }
            Assert.That(bodies, Has.Count.EqualTo(60));

            // The intro has almost no kicks: start at the second section, where they are dense.
            var analysis = UnityEditor.AssetDatabase.LoadAssetAtPath<Sonosthesia.Signals.Xas.Xas2Analysis>(TrackPath);
            Assert.That(analysis.File.TryGetEvents("structure.sections", out Sonosthesia.Xas.Xas2Events sections) && sections.Count > 1, Is.True);
            director.time = sections.Start[1];
            director.Evaluate();

            // Let the pile settle, then measure how far bodies travel while the track plays.
            float settle = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < settle)
                yield return null;
            for (int i = 0; i < bodies.Count; i++)
                start[i] = bodies[i].position;
            float peak = 0f;
            int thrown = 0;
            var counted = new bool[bodies.Count];
            float end = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForFixedUpdate();
                for (int i = 0; i < bodies.Count; i++)
                {
                    float rise = bodies[i].position.y - start[i].y;
                    peak = Mathf.Max(peak, rise);
                    if (!counted[i] && rise > 0.5f)
                    {
                        counted[i] = true;
                        thrown++;
                    }
                }
            }
            Assert.That(target.Problems, Is.Empty, () => string.Join("\n", target.Problems));
            Assert.That(director.time, Is.GreaterThan(sections.Start[1] + 8.0), "the director played");
            // A tenth of the pile: the count depends on how many physics steps fit in 10 s of real
            // time, which varies with the Editor's load (9 to more than 20 were seen).
            Assert.That(thrown, Is.GreaterThanOrEqualTo(6), $"bodies thrown at least half a unit up (highest rise {peak:0.00})");
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private const string Folder = "Assets/TestScenes/ControlSignalsPhase9";
        private const string ResultFolder = "Temp/Phase9PlayMode";

        private static IEnumerable<TestCaseData> Scenes()
        {
            foreach ((string kind, float seconds) in new[] { ("Display", 5f), ("Physics", 30f) })
            {
                string folder = $"{Folder}/{kind}";
                if (!Directory.Exists(folder))
                    continue;
                string[] scenes = Directory.GetFiles(folder, "*.unity");
                System.Array.Sort(scenes, System.StringComparer.Ordinal);
                foreach (string scene in scenes)
                    yield return new TestCaseData(scene.Replace('\\', '/'), seconds)
                        .SetName($"{kind}_{Path.GetFileNameWithoutExtension(scene)}").Returns(null);
            }
        }

        /// <summary>
        /// Plan M6 gate: each scene plays (physics scenes for 30 s) with no problems on its
        /// target and no errors in the Console (the test framework fails on any logged error).
        /// Writes the target's cost per evaluation and a capture of the camera to
        /// <c>Temp/Phase9PlayMode</c> for the results in plan §17.
        /// </summary>
        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator Scene_PlaysWithoutProblems(string scenePath, float seconds)
        {
#if UNITY_EDITOR
            bool fixtureScene = scenePath.Contains("00_FixtureShowcase");
            if (!fixtureScene && !File.Exists(TrackPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");
            if (!File.Exists(scenePath))
                Assert.Ignore($"{scenePath} has not been generated; run Sonosthesia/Control Signals/Phase 9/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var target = Object.FindAnyObjectByType<ControlSignalTarget>();
            var director = Object.FindAnyObjectByType<PlayableDirector>();
            Assert.That(target, Is.Not.Null);
            Assert.That(director, Is.Not.Null);
            // Start where the music is busy: a third of the way in.
            director.time = director.duration / 3.0;
            director.Evaluate();
            double from = director.time;

            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
                yield return null;
            Assert.That(target.Problems, Is.Empty, () => string.Join("\n", target.Problems));
            Assert.That(director.time, Is.Not.EqualTo(from), "the director played");

            // The target's cost per evaluation: contributors, graph and route writes.
            const int runs = 200;
            target.Evaluate();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < runs; i++)
                target.Evaluate();
            watch.Stop();
            double milliseconds = watch.Elapsed.TotalMilliseconds / runs;
            string name = Path.GetFileNameWithoutExtension(scenePath);
            Directory.CreateDirectory(ResultFolder);
            File.AppendAllText($"{ResultFolder}/measurements.txt",
                $"{name}\t{milliseconds:0.000} ms\tat {director.time:0.0} s\t{Object.FindObjectsByType<Rigidbody>().Length} bodies\n");
            Debug.Log($"{name}: target {milliseconds:0.000} ms per evaluation");
            Capture(Camera.main, $"{ResultFolder}/{name}.png");
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private static void Capture(Camera camera, string path)
        {
            if (camera == null)
                return;
            var texture = new RenderTexture(1600, 900, 24);
            RenderTexture previous = camera.targetTexture;
            camera.targetTexture = texture;
            camera.Render();
            camera.targetTexture = previous;
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = texture;
            var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            image.Apply();
            RenderTexture.active = active;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            texture.Release();
            Object.Destroy(texture);
        }
    }
}
