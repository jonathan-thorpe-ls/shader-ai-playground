using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Signals;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.Signals;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ControlChannels.PlayModeTests
{
    /// <summary>
    /// The scenes of Control Channels Phase 2 in Play Mode (plan §5.10, M10): each plays ten
    /// seconds with no warning or error in the Console and no problem on any component (scene 7's
    /// target says on purpose that a ninth stream is not seen), and leaves a capture of its camera
    /// in <c>Temp/ControlChannelsScenes</c>. Scene 6 also checks that no target evaluates on a
    /// free object.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase2PlayModeTests
    {
        private const string Folder = "Assets/Scenes/ControlChannels/Phase2";
        private const string ResultFolder = "Temp/ControlChannelsScenes";

        private static readonly string[] Names =
            { "1 Map", "2 Envelopes", "3 Smooth", "4 Merge Split Limit", "5 Summary Graph", "6 Stream Graphs", "7 Strand Lanes" };

        /// <summary>When each scene is captured, in seconds after it starts: a moment that shows it at work.</summary>
        private static readonly Dictionary<string, float> CaptureAt = new()
        {
            { "1 Map", 2.2f }, { "2 Envelopes", 1.6f }, { "3 Smooth", 1.2f }, { "4 Merge Split Limit", 0.9f },
            { "5 Summary Graph", 2.5f }, { "6 Stream Graphs", 4.9f }, { "7 Strand Lanes", 2.6f },
        };

        private static IEnumerable<TestCaseData> Scenes() => Names.Select(name => new TestCaseData(name).Returns(null));

        private static IEnumerator Load(string name)
        {
#if UNITY_EDITOR
            string path = $"{Folder}/{name}.unity";
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 2/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private static void AssertNoProblems(string name)
        {
            foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>())
                Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
            foreach (ChannelOperation operation in Object.FindObjectsByType<ChannelOperation>())
                Assert.That(operation.Problems, Is.Empty, () => $"{operation}: {string.Join("\n", operation.Problems)}");
            foreach (StreamPool pool in Object.FindObjectsByType<StreamPool>())
                Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (ChannelSequencer sequencer in Object.FindObjectsByType<ChannelSequencer>())
                Assert.That(sequencer.Problem, Is.Null, sequencer.name);
            foreach (PointerChannelSource source in Object.FindObjectsByType<PointerChannelSource>())
                Assert.That(source.Problem, Is.Null, source.name);
            foreach (StreamSignals signals in Object.FindObjectsByType<StreamSignals>(FindObjectsInactive.Include))
                Assert.That(signals.Problems, Is.Empty, () => string.Join("\n", signals.Problems));
            bool lanes = name == "7 Strand Lanes";
            foreach (ControlSignalTarget target in Object.FindObjectsByType<ControlSignalTarget>(FindObjectsInactive.Include))
            {
                // Scene 7 shows on purpose the problem of a stream beyond the strands read.
                IEnumerable<string> problems = lanes ? target.Problems.Where(p => !p.Contains("it is not seen")) : target.Problems;
                Assert.That(problems, Is.Empty, () => $"{target.name}: {string.Join("\n", target.Problems)}");
            }
        }

        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator Scene_PlaysTenSeconds_WithoutWarnings(string name)
        {
            List<string> messages = new();
            void Listen(string message, string stack, LogType type)
            {
                // Scene 7 shows on purpose a stream beyond the strands read; Control Signals logs the problem it reports.
                bool expected = name == "7 Strand Lanes" && type == LogType.Warning && message.Contains("it is not seen");
                if (type != LogType.Log && !expected) messages.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Listen;
            List<string> lanesProblems = new();
            try
            {
                yield return Load(name);
                yield return null;
                float start = Time.realtimeSinceStartup, end = start + 10f;
                int frames = 0;
                bool captured = false;
                while (Time.realtimeSinceStartup < end)
                {
                    if (!captured && Time.realtimeSinceStartup - start >= CaptureAt[name])
                    {
                        Capture(Camera.main, $"{ResultFolder}/Phase2 {name}.png");
                        captured = true;
                    }
                    frames++;
                    yield return null;
                }
                AssertNoProblems(name);
                ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
                long begun = 0;
                List<string> lines = new();
                for (int i = 0; i < hub.ChannelCount; i++)
                {
                    ControlChannel channel = hub.GetChannel(i);
                    begun += channel.Counters.Begun;
                    lines.Add(ChannelStatusOverlay.LineOf(channel, true));
                }
                Assert.That(begun, Is.GreaterThan(0), "streams were played");
                if (name == "7 Strand Lanes")
                    lanesProblems.AddRange(Object.FindAnyObjectByType<ControlSignalTarget>().Problems);
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"Phase 2 {name}\t{frames} frames in 10 s\t{string.Join(" || ", lines)}\n");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }
            Assert.That(messages, Is.Empty, () => string.Join("\n", messages));
            if (name == "7 Strand Lanes")
                Assert.That(lanesProblems.Any(p => p.StartsWith("Channel Signals:")), Is.True,
                    "the target says a ninth stream is not seen");
        }

        /// <summary>
        /// Scene 6 (K3's open question): a target evaluates once per frame on each object in use,
        /// and never on a free one, which the pool deactivates.
        /// </summary>
        [UnityTest]
        public IEnumerator StreamGraphs_NoTargetEvaluatesOnAFreeObject()
        {
            yield return Load("6 Stream Graphs");
            yield return null;
            StreamPool pool = Object.FindAnyObjectByType<StreamPool>();
            Dictionary<ControlSignalTarget, int> counts = new();
            int frames = 0, freeChecks = 0, usedChecks = 0, peak = 0;
            float end = Time.realtimeSinceStartup + 9f; // past 6.5 s: wave B begins at 4 s and every stream of it ends by 6.8 s
            while (Time.realtimeSinceStartup < end)
            {
                ControlSignalTarget[] targets = pool.GetComponentsInChildren<ControlSignalTarget>(true);
                foreach (ControlSignalTarget target in targets)
                    counts[target] = target.EvaluationCount;
                yield return null;
                frames++;
                peak = Mathf.Max(peak, pool.InUse);
                foreach (ControlSignalTarget target in targets)
                {
                    int added = target.EvaluationCount - counts[target];
                    StreamSignals signals = target.GetComponent<StreamSignals>();
                    if (!target.gameObject.activeInHierarchy && !signals.HasStream)
                    {
                        Assert.That(added, Is.Zero, $"{target.name}: free, and evaluated");
                        freeChecks++;
                    }
                    else if (target.gameObject.activeInHierarchy && signals.HasStream)
                    {
                        Assert.That(added, Is.LessThanOrEqualTo(1), $"{target.name}: once per frame");
                        usedChecks++;
                    }
                }
            }
            Directory.CreateDirectory(ResultFolder);
            File.AppendAllText($"{ResultFolder}/playmode.txt",
                $"Phase 2 6 Stream Graphs (free objects)\t{frames} frames\t{pool.Made} objects made, peak {peak} in use\t" +
                $"{freeChecks} free-object frames, none evaluated\t{usedChecks} object frames in use\n");
            Assert.That(peak, Is.EqualTo(40), "the forty streams of wave B");
            Assert.That(freeChecks, Is.GreaterThan(100), "free objects were seen");
            Assert.That(usedChecks, Is.GreaterThan(1000));
        }

        private static void Capture(Camera camera, string path)
        {
            if (camera == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            const int width = 1600, height = 900;
            RenderTexture texture = new(width, height, 24);
            RenderTexture previous = camera.targetTexture;
            camera.targetTexture = texture;
            camera.Render();
            camera.targetTexture = previous;
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D image = new(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = active;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            texture.Release();
            Object.Destroy(texture);
        }
    }
}
