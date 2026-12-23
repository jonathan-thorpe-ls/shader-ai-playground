using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ControlChannels.PlayModeTests
{
    /// <summary>
    /// The Play Mode test of Control Channels Phase 7 (plan §5.5, M3): scene
    /// <c>1 Pitched Targets</c> plays ten seconds with no warning and no problem; every stream of
    /// its three channels, the strikes of the falling balls included, carries the pitch of the
    /// target its <c>source</c> names, and every target is met. A capture is written to
    /// <c>Temp/ControlChannelsScenes</c>, the readings to its <c>playmode.txt</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase7PlayModeTests
    {
        private const string ResultFolder = "Temp/ControlChannelsScenes";
        private const string Path7 = "Assets/Scenes/ControlChannels/Phase7/1 Pitched Targets.unity";
        private static readonly string[] Channels = { "pads", "keys", "bars" };

        /// <summary>What a channel's streams carried: per stream, the endpoint its source names and its pitch.</summary>
        private sealed class Seen
        {
            public readonly Dictionary<StreamId, (int Source, float Pitch)> Streams = new();
        }

        private static void Read(ControlChannel channel, Seen seen)
        {
            ChannelFieldHandle source = channel.Schema.GetHandle("source");
            ChannelFieldHandle pitch = channel.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch);
            foreach (int strand in channel.ActiveStrands)
            {
                StreamView view = channel.View(strand);
                if (!seen.Streams.ContainsKey(view.Id))
                    seen.Streams[view.Id] = (view.GetId(source), view.GetFloat(pitch));
            }
        }

        [UnityTest]
        public IEnumerator PitchedTargets_PlaysTenSeconds_EachContactWithThePitchOfWhatItMet()
        {
            List<string> messages = new();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) messages.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Listen;
            List<string> lines = new();
            try
            {
#if UNITY_EDITOR
                if (!File.Exists(Path7))
                    Assert.Ignore($"{Path7} has not been generated: run Sonosthesia/Control Channels/Phase 7/Create All.");
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Path7,
                    new LoadSceneParameters(LoadSceneMode.Single));
#else
                Assert.Ignore("Needs the Editor to load the scene by path.");
#endif
                yield return null;
                ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
                ControlChannel[] channels = Channels.Select(name => hub.TryGetChannel(name, out ControlChannel c) ? c : null).ToArray();
                Assert.That(channels, Has.None.Null, () => string.Join("\n", hub.Problems));
                Seen[] seen = channels.Select(_ => new Seen()).ToArray();
                float start = Time.realtimeSinceStartup, end = start + 10f;
                int frames = 0;
                bool captured = false;
                while (Time.realtimeSinceStartup < end)
                {
                    if (!captured && Time.realtimeSinceStartup - start >= 3.15f)
                    {
                        Capture(Camera.main, $"{ResultFolder}/Phase7 1 Pitched Targets.png");
                        captured = true;
                    }
                    for (int i = 0; i < channels.Length; i++) Read(channels[i], seen[i]);
                    frames++;
                    yield return null;
                }

                Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
                foreach (StreamPool pool in Object.FindObjectsByType<StreamPool>())
                    Assert.That(pool.Problem, Is.Null, pool.name);
                foreach (PointerChannelSource source in Object.FindObjectsByType<PointerChannelSource>())
                    Assert.That((source.Problem, source.Defaulted), Is.EqualTo(((string)null, 0L)), source.name);
                foreach (TouchSource source in Object.FindObjectsByType<TouchSource>())
                    Assert.That((source.Problem, source.Defaulted), Is.EqualTo(((string)null, 0L)), source.name);
                foreach (CollisionChannelSource source in Object.FindObjectsByType<CollisionChannelSource>())
                    Assert.That((source.Problem, source.Defaulted), Is.EqualTo(((string)null, 0L)), source.name);

                for (int i = 0; i < channels.Length; i++)
                {
                    ControlChannel channel = channels[i];
                    Assert.That(seen[i].Streams.Count, Is.GreaterThanOrEqualTo(5), $"'{channel.Name}': streams");
                    int wrong = 0;
                    foreach ((int source, float pitch) in seen[i].Streams.Values)
                    {
                        Assert.That(InteractionEndpoints.TryGet(source, out InteractionEndpoint endpoint), Is.True, $"'{channel.Name}': endpoint {source}");
                        if (pitch != endpoint.GetComponent<ContactPitch>().Pitch) wrong++;
                    }
                    Assert.That(wrong, Is.Zero, $"'{channel.Name}': streams whose pitch is not their target's");
                    int targets = seen[i].Streams.Values.Select(s => s.Source).Distinct().Count();
                    Assert.That(targets, Is.EqualTo(5), $"'{channel.Name}': every target met");
                    lines.Add($"{ChannelStatusOverlay.LineOf(channel, true)}; pitches {string.Join(" ", seen[i].Streams.Values.Select(s => s.Pitch.ToString("0.#")).Distinct().OrderBy(p => p))}");
                }
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"Phase 7 1 Pitched Targets\t{frames} frames in 10 s\t{string.Join(" || ", lines)}\n");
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
