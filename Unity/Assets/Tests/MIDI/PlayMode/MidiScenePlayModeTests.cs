using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Midi.Channels;
using Sonosthesia.Midi.Demos;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Midi.PlayModeTests
{
    /// <summary>
    /// Each MIDI Phase 1 scene played for one loop of its pattern (8 s) in Play Mode, as it is
    /// shipped: its pattern plays (no port is named), notes or messages arrive, nothing warns.
    /// Writes the frames that allocated, a reading per scene and a capture of its camera to
    /// <c>Temp/MidiScenes</c>. The Editor's own threads allocate about 3.5 KB/s, which the
    /// recorder counts too, so allocation is reported here, not asserted: the scene tests assert
    /// 0 bytes for the scripts.
    /// </summary>
    public sealed class MidiScenePlayModeTests
    {
        private const string Folder = "Assets/Scenes/MIDI/Phase1";
        private const string ResultFolder = "Temp/MidiScenes";

        private static readonly string[] Names = { "1 Monitor", "2 MPE Notes", "3 Notes As Streams", "4 Pad To Notes", "5 Through" };

        private static IEnumerable<TestCaseData> Scenes() => Names.Select(name => new TestCaseData(name).Returns(null));

        private static IEnumerator Load(string name)
        {
#if UNITY_EDITOR
            string path = $"{Folder}/{name}.unity";
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/MIDI/Phase 1/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator Scene_PlaysOneLoop_WithoutWarnings(string name)
        {
            List<string> messages = new();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) messages.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Listen;
            string reading;
            int frames = 0, allocating = 0;
            try
            {
                yield return Load(name);
                yield return null;
                yield return null;
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                float end = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    frames++;
                    if (recorder.LastValue > 0) allocating++;
                }

                foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>())
                    Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
                foreach (MidiNoteSource source in Object.FindObjectsByType<MidiNoteSource>())
                    Assert.That(source.Problem, Is.Null, source.name);
                foreach (MidiNoteOutput output in Object.FindObjectsByType<MidiNoteOutput>())
                    Assert.That(output.Problem, Is.Null, output.name);

                long gathered = Object.FindObjectsByType<MidiInputComponent>().Sum(i => i.Gathered);
                long sent = Object.FindObjectsByType<MidiOutputMonitor>().Sum(m => m.Total);
                long read = Object.FindObjectsByType<MidiKeysDisplay>().Sum(k => k.Read);
                long begun = 0;
                foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>())
                    for (int i = 0; i < hub.ChannelCount; i++) begun += hub.GetChannel(i).Counters.Begun;
                MpeNoteDisplay mpe = Object.FindAnyObjectByType<MpeNoteDisplay>();
                long decoded = mpe != null ? mpe.Decoder.Begun : 0;
                reading = $"{name}\t{frames} frames in 8 s\t{allocating} allocating\tgathered {gathered}\tsent {sent}\t" +
                          $"keys read {read}\tstreams begun {begun}\tnotes decoded {decoded}";
                Assert.That(gathered + sent, Is.GreaterThan(0), "MIDI moved");
                if (name.StartsWith("1")) Assert.That(read, Is.GreaterThan(0));
                if (name.StartsWith("2")) Assert.That(decoded, Is.GreaterThanOrEqualTo(6));
                if (name.StartsWith("3") || name.StartsWith("5")) Assert.That(begun, Is.GreaterThanOrEqualTo(6));
                if (name.StartsWith("4")) Assert.That(sent, Is.GreaterThan(0));

                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt", reading + "\n");
                Capture(Camera.main, $"{ResultFolder}/{name}.png");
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
