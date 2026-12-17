using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ControlChannels.PlayModeTests
{
    /// <summary>
    /// The scenes of Control Channels Phase 1 in Play Mode (plan §5.9, M9): each plays ten seconds
    /// with no warning or error in the Console and no problem on any component, and leaves a
    /// capture of its camera in <c>Temp/ControlChannelsScenes</c>; scene 3 also counts its bursts.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelsScenePlayModeTests
    {
        private const string Folder = "Assets/Scenes/ControlChannels/Phase1";
        private const string ResultFolder = "Temp/ControlChannelsScenes";

        private static readonly string[] Names =
            { "1 Sequencer Lamps", "2 Pointer Pad", "3 Collisions", "4 Limits And Growth", "5 Listener" };

        private static IEnumerable<TestCaseData> Scenes() => Names.Select(name => new TestCaseData(name).Returns(null));

        private static string PathOf(string name) => $"{Folder}/{name}.unity";

        private static IEnumerator Load(string name)
        {
#if UNITY_EDITOR
            string path = PathOf(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 1/Create All.");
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
            foreach (StreamPool pool in Object.FindObjectsByType<StreamPool>())
                Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (ChannelSequencer sequencer in Object.FindObjectsByType<ChannelSequencer>())
                Assert.That(sequencer.Problem, Is.Null, sequencer.name);
            foreach (PointerChannelSource source in Object.FindObjectsByType<PointerChannelSource>())
                Assert.That(source.Problem, Is.Null, source.name);
            foreach (CollisionChannelSource source in Object.FindObjectsByType<CollisionChannelSource>())
                Assert.That(source.Problem, Is.Null, source.name);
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
                float end = Time.realtimeSinceStartup + 10f;
                int frames = 0;
                while (Time.realtimeSinceStartup < end)
                {
                    frames++;
                    yield return null;
                }
                AssertNoProblems();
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
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"{name}\t{frames} frames in 10 s\t{string.Join(" || ", lines)}\n");
                Capture(Camera.main, $"{ResultFolder}/{name}.png");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }
            Assert.That(messages, Is.Empty, () => string.Join("\n", messages));
        }

        [UnityTest]
        public IEnumerator Collisions_BurstsEqualCollisions_AndNoStreamLiveAfterTheBallsRest()
        {
            yield return Load("3 Collisions");
            BallDropper dropper = Object.FindAnyObjectByType<BallDropper>();
            dropper.Repeat = false;
            StreamBurst.ResetTotal();
            CollisionChannelSource source = Object.FindAnyObjectByType<CollisionChannelSource>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(hub.TryGetChannel("collision", out ControlChannel channel), Is.True);

            float limit = Time.realtimeSinceStartup + 30f;
            while (!dropper.Finished && Time.realtimeSinceStartup < limit)
                yield return null;
            Assert.That(dropper.Finished, Is.True, "every ball dropped");
            // The balls come to rest (every body asleep), then their last contacts reach the
            // maximum length of 2 s, then the tail of 0.4 s runs out.
            Rigidbody[] balls = dropper.GetComponentsInChildren<Rigidbody>(true);
            while (balls.Any(ball => ball.gameObject.activeInHierarchy && !ball.IsSleeping()) && Time.realtimeSinceStartup < limit)
                yield return null;
            Assert.That(balls.All(ball => !ball.gameObject.activeInHierarchy || ball.IsSleeping()), Is.True, "the balls came to rest");
            float rest = Time.realtimeSinceStartup + source.MaximumLength + 0.6f;
            while (Time.realtimeSinceStartup < rest)
                yield return null;

            Assert.That(source.StreamsBegun, Is.GreaterThanOrEqualTo(dropper.BallCount), "each ball hit the floor");
            Assert.That(StreamBurst.TotalBursts, Is.EqualTo(source.StreamsBegun), "a burst per collision");
            Assert.That(channel.Counters.Begun, Is.EqualTo(source.StreamsBegun));
            Assert.That(channel.LiveCount, Is.EqualTo(0), () =>
            {
                ChannelFieldHandle actor = channel.Schema.GetHandle("actor");
                ChannelFieldHandle impulse = channel.Schema.GetHandle("impulse");
                List<string> lines = new() { $"no stream live after the balls rest; {source.StreamsBegun} collisions, {source.ContactCount} contacts" };
                foreach (int strand in channel.ActiveStrands)
                {
                    StreamView view = channel.View(strand);
                    Collider other = InteractionEndpoints.TryGet(view.GetId(actor), out InteractionEndpoint endpoint) ? endpoint.GetComponent<Collider>() : null;
                    Rigidbody body = other != null ? other.attachedRigidbody : null;
                    lines.Add($"strand {strand} {view.Phase} age {view.Age:0.000} impulse {view.GetFloat(impulse):0.00} " +
                              $"{(other != null ? other.name : "?")} at {(body != null ? body.position.ToString("F3") : "-")} " +
                              $"v {(body != null ? body.linearVelocity.ToString("F3") : "-")} sleeping {(body != null && body.IsSleeping())}");
                }
                return string.Join("\n", lines);
            });
            Directory.CreateDirectory(ResultFolder);
            File.AppendAllText($"{ResultFolder}/playmode.txt",
                $"3 Collisions (once)\t{dropper.BallCount} balls\t{source.StreamsBegun} collisions\t{StreamBurst.TotalBursts} bursts\t" +
                $"{ChannelStatusOverlay.LineOf(channel, true)}\n");
        }

        /// <summary>
        /// Scene 3's scripts over a thousand physics steps simulated by the test (M10): the
        /// collision source, the hub, the pool and its handlers, with a ball lifted every 25
        /// steps so contacts keep coming. 0 bytes after a warm-up, with the profiler counter
        /// <c>GC Allocated In Frame</c>, which this test first shows to count.
        /// </summary>
        [UnityTest]
        public IEnumerator Collisions_ScriptsAllocateNothingOverAThousandPhysicsSteps()
        {
            yield return Load("3 Collisions");
            yield return null;
            BallDropper dropper = Object.FindAnyObjectByType<BallDropper>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            CollisionChannelSource source = Object.FindAnyObjectByType<CollisionChannelSource>();
            StreamPool pool = Object.FindAnyObjectByType<StreamPool>();
            Rigidbody[] balls = dropper.GetComponentsInChildren<Rigidbody>(true);
            dropper.enabled = false;
            foreach (Rigidbody ball in balls) ball.gameObject.SetActive(true);

            SimulationMode mode = Physics.simulationMode;
            bool reuse = Physics.reuseCollisionCallbacks;
            Physics.simulationMode = SimulationMode.Script;
            Physics.reuseCollisionCallbacks = true;
            try
            {
                hub.ClockMode = ChannelClockMode.Manual;
                double time = 100.0;
                int step = 0;
                System.Action steps = () =>
                {
                    for (int i = 0; i < 1000; i++, step++)
                    {
                        if (step % 25 == 0)
                        {
                            Rigidbody ball = balls[(step / 25) % balls.Length];
                            Vector3 place = new((step % 7) - 3f, 2.5f, (step % 5) - 2f);
                            ball.position = place;
                            ball.linearVelocity = Vector3.zero;
                            ball.angularVelocity = Vector3.zero;
                        }
                        time += 0.02;
                        hub.ManualTime = time;
                        Physics.Simulate(0.02f);
                        source.Tick();
                        pool.Refresh();
                        hub.StepManual(time);
                    }
                };
                Assert.That(Allocated(() => s_kept = new int[1000]), Is.GreaterThanOrEqualTo(4000), "the meter counts");
                steps(); // warm-up
                int begunBefore = source.StreamsBegun;
                long bytes = long.MaxValue;
                for (int attempt = 0; attempt < 3 && bytes > 0; attempt++)
                    bytes = System.Math.Min(bytes, Allocated(steps));
                Assert.That(source.StreamsBegun, Is.GreaterThan(begunBefore + 20), "contacts kept coming");
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"3 Collisions (allocation)\t{bytes} bytes over 1000 physics steps\t{source.StreamsBegun - begunBefore} collisions\n");
                Assert.That(bytes, Is.Zero);
            }
            finally
            {
                Physics.simulationMode = mode;
                Physics.reuseCollisionCallbacks = reuse;
            }
        }

        private static object s_kept;

        private static long Allocated(System.Action action)
        {
            using Unity.Profiling.ProfilerRecorder recorder = Unity.Profiling.ProfilerRecorder.StartNew(
                Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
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
