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
    /// The Play Mode tests of Control Channels Phase 3 (plan §5.6, M9): each scene plays ten
    /// seconds with no warning and no problem on any hub, source, pool, operation or target, and
    /// does what it shows (streams on its channels; the wheel of scene 4 turns; scene 7 sees
    /// double taps). A capture of each is written to <c>Temp/ControlChannelsScenes</c>. The
    /// precise checks are the scene tests' (Edit Mode, a manual clock).
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase3PlayModeTests
    {
        private const string Folder = "Assets/Scenes/ControlChannels/Phase3";
        private const string ResultFolder = "Temp/ControlChannelsScenes";

        private static readonly string[] Names =
            { "1 Touch Pads", "2 Gates", "3 Groups And Kill Zone", "4 Drag And Torque", "5 Deform", "6 Hands", "7 Double Tap" };

        private static readonly Dictionary<string, float> CaptureAt = new()
        {
            { "1 Touch Pads", 3.1f }, { "2 Gates", 2.2f }, { "3 Groups And Kill Zone", 4.3f }, { "4 Drag And Torque", 3.5f },
            { "5 Deform", 4.1f }, { "6 Hands", 3.3f }, { "7 Double Tap", 1.65f },
        };

        private static IEnumerable<TestCaseData> Scenes() => Names.Select(name => new TestCaseData(name).Returns(null));

        private static IEnumerator Load(string name)
        {
#if UNITY_EDITOR
            string path = $"{Folder}/{name}.unity";
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 3/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private static void AssertNoProblems()
        {
            foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>())
                Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
            foreach (ChannelOperation operation in Object.FindObjectsByType<ChannelOperation>())
                Assert.That(operation.Problems, Is.Empty, () => $"{operation}: {string.Join("\n", operation.Problems)}");
            foreach (StreamPool pool in Object.FindObjectsByType<StreamPool>())
                Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (TouchSource source in Object.FindObjectsByType<TouchSource>())
                Assert.That(source.Problem, Is.Null, source.name);
            foreach (StreamSignals signals in Object.FindObjectsByType<StreamSignals>(FindObjectsInactive.Include))
                Assert.That(signals.Problems, Is.Empty, () => string.Join("\n", signals.Problems));
            foreach (ControlSignalTarget target in Object.FindObjectsByType<ControlSignalTarget>(FindObjectsInactive.Include))
                Assert.That(target.Problems, Is.Empty, () => $"{target.name}: {string.Join("\n", target.Problems)}");
        }

        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator Scene_PlaysTenSeconds_WithoutWarnings(string name)
        {
            List<string> messages = new();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) messages.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Listen;
            try
            {
                yield return Load(name);
                yield return null;
                Rigidbody wheel = name == "4 Drag And Torque" ? GameObject.Find("Wheel").GetComponent<Rigidbody>() : null;
                float fastest = 0f;
                float start = Time.realtimeSinceStartup, end = start + 10f;
                int frames = 0;
                bool captured = false;
                while (Time.realtimeSinceStartup < end)
                {
                    if (!captured && Time.realtimeSinceStartup - start >= CaptureAt[name])
                    {
                        Capture(Camera.main, $"{ResultFolder}/Phase3 {name}.png");
                        captured = true;
                    }
                    if (wheel != null) fastest = Mathf.Max(fastest, Mathf.Abs(wheel.angularVelocity.y));
                    frames++;
                    yield return null;
                }
                AssertNoProblems();
                ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
                List<string> lines = new();
                for (int i = 0; i < hub.ChannelCount; i++)
                {
                    ControlChannel channel = hub.GetChannel(i);
                    Assert.That(channel.Counters.Begun, Is.GreaterThan(0), $"streams on '{channel.Name}'");
                    lines.Add(ChannelStatusOverlay.LineOf(channel, true));
                }
                if (wheel != null)
                {
                    Assert.That(fastest, Is.GreaterThan(0.1f), "the wheel turned");
                    lines.Add($"wheel up to {fastest:F2} rad/s");
                }
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"Phase 3 {name}\t{frames} frames in 10 s\t{string.Join(" || ", lines)}\n");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }
            Assert.That(messages, Is.Empty, () => string.Join("\n", messages));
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
