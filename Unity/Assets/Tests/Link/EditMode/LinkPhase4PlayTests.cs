using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Channels.Tests;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Tests;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase4Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The Phase 4 scenes in Play Mode, as they play when opened: balls fall under physics
    /// (scene 1), the fingers move (scene 2), and the hub's route runs on the system's clock
    /// (scene 4, the scripted hub). Each test enters Play Mode itself and captures the Game view
    /// to <c>Temp/LinkScenes</c>; a scene open with unsaved changes makes them ignored.
    /// </summary>
    public sealed class LinkPhase4PlayTests
    {
        private const string Folder = LinkPhase3SceneTests.CaptureFolder;

        private static IEnumerator Capture(string name)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, name + ".png");
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int f = 0; f < 30 && !File.Exists(path); f++) yield return null;
        }

        /// <summary>Opens the scene with its connection on an address nothing answers: it plays with no hub.</summary>
        private static void OpenQuiet(string name)
        {
            string path = Builder.ScenePath(name);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            connection.Hub = LinkConnection.HubChoice.Address;
            connection.Address = "127.0.0.1:9";
        }

        private static ControlChannel Channel(string name)
        {
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(hub.TryGetChannel(name, out ControlChannel c), Is.True, name);
            return c;
        }

        [UnityTest]
        public IEnumerator StrikeEnvelopes_FallingBallsLightGlowsThatOutliveTheirStrikes()
        {
            OpenQuiet(Builder.StrikeEnvelopes);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LinkGraphMap map = Object.FindAnyObjectByType<LinkGraphMap>();
            ControlChannel strikes = Channel(Builder.StrikeChannel), glows = Channel(Builder.GlowChannel);
            int mostGlows = 0, mostStrikes = 0;
            float start = Time.time;
            bool captured = false;
            while (Time.time - start < 7f)
            {
                mostGlows = Mathf.Max(mostGlows, glows.InUse);
                mostStrikes = Mathf.Max(mostStrikes, strikes.LiveCount);
                if (!captured && glows.InUse >= 2)
                {
                    captured = true;
                    yield return Capture("Phase4 1 Strike Envelopes (play)");
                }
                yield return null;
            }
            string line = $"strikes begun {map.Begun}, glows at once at most {mostGlows}, strikes live at once at most {mostStrikes}, held {map.Holding}, let go {map.LetGo}";
            File.WriteAllText(Path.Combine(Folder, "phase4_strikes_play.txt"), line + "\n");
            TestContext.WriteLine(line);
            Assert.That(map.Begun, Is.GreaterThanOrEqualTo(5), "each ball struck the floor");
            Assert.That(mostGlows, Is.GreaterThan(mostStrikes), "glows outlive their strikes");
            Assert.That(map.GraphErrors, Is.Empty);
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [UnityTest]
        public IEnumerator TrackedTouch_TheFingersTouchAndTheTraceRises()
        {
            OpenQuiet(Builder.TrackedTouch);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LinkGraphMap map = Object.FindAnyObjectByType<LinkGraphMap>();
            LinkLevelTrace trace = Object.FindAnyObjectByType<LinkLevelTrace>();
            float start = Time.time, peak = 0f;
            bool captured = false;
            while (Time.time - start < 10f)
            {
                peak = Mathf.Max(peak, trace.Latest);
                if (!captured && trace.Latest > 0.3f)
                {
                    captured = true;
                    yield return Capture("Phase4 2 Tracked Touch (play)");
                }
                yield return null;
            }
            TestContext.WriteLine($"touches begun {map.Begun}, level peak {peak}");
            Assert.That(map.Begun, Is.GreaterThan(0), "the fingers touched");
            Assert.That(peak, Is.GreaterThan(0.2f), "the level rose");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [UnityTest]
        public IEnumerator OneGraphTwoPlaces_TheHubsEchoFollowsTheScenesOnTheSystemsClock()
        {
            OpenQuiet(Builder.OneGraphTwoPlaces);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            ScriptedHub hub = new(null, "Studio Hub") { PublishesHubState = true, SessionName = Builder.TwoPlacesClient };
            connection.PumpedTransports = hub;
            connection.Restart();
            for (int f = 0; f < 20; f++) yield return null;
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            LinkGraphFile file = Builder.ReadGraphFile(Builder.PadEchoGraph);
            ScriptedHub.Feed pad = hub.FindChannel(Builder.TwoPlacesClient, Builder.PadChannel);
            ScriptedHub.Feed echo = hub.FindChannel(Builder.TwoPlacesClient, Builder.HubEchoChannel);
            Assert.That(pad != null && echo != null, Is.True, "both shared");
            LinkGraphRoute route = LinkGraphRoute.Add(hub, pad, echo, file.Graph, new LinkGraphRouteSettings { Tick = Builder.Tick, Tail = Builder.Tail }, Builder.EchoRoute);
            LinkEchoDifference difference = Object.FindAnyObjectByType<LinkEchoDifference>();
            List<float> paired = new();
            float start = Time.time;
            bool captured = false;
            while (Time.time - start < 6.5f)
            {
                yield return null;
                if (difference.Paired > 0) paired.Add(difference.Current);
                if (!captured && difference.Paired >= 2)
                {
                    captured = true;
                    yield return Capture("Phase4 4 One Graph Two Places (play)");
                }
            }
            paired.Sort();
            float median = paired.Count > 0 ? paired[paired.Count / 2] : float.NaN;
            string line = $"hub begun {route.Run.Counters.Begun}, frames paired {paired.Count}, difference median {median.ToString("0.0000", CultureInfo.InvariantCulture)}, " +
                          $"peak {difference.Peak.ToString("0.0000", CultureInfo.InvariantCulture)}";
            File.WriteAllText(Path.Combine(Folder, "phase4_difference_play.txt"), line + "\n");
            TestContext.WriteLine(line);
            Assert.That(route.Run.Counters.Begun, Is.GreaterThan(0));
            Assert.That(paired.Count, Is.GreaterThan(60), "the two echoes paired for a second or more");
            Assert.That(median, Is.LessThan(0.03f), "the same values, but for the hub's delay");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    

        /// <summary>
        /// M11: scene 4 against the release hub with its session, 20 s at 60 frames a second: the
        /// hub works the same graph file as the scene, through the session's route, and the
        /// difference between the two echoes is read, with the hub's echo's age when it came and
        /// when the share began it. Needs <c>cargo build --release -p link-hub</c>.
        /// </summary>
        private static string Frames(LinkFrameRecorder r)
        {
            long[] bytes = new long[r.FrameCount];
            long total = 0;
            for (int i = 0; i < bytes.Length; i++) total += bytes[i] = r.Allocated[i];
            System.Array.Sort(bytes);
            if (bytes.Length == 0) return "no frame";
            return string.Format(CultureInfo.InvariantCulture, "{0} frames, {1} with none, least {2} B, median {3} B, most {4} B, {5:0} B on average",
                bytes.Length, bytes.Count(b => b == 0), bytes[0], bytes[bytes.Length / 2], bytes[^1], total / (double)bytes.Length);
        }

        [UnityTest]
        [Explicit]
        [Category(LinkProbe.Category)]
        public IEnumerator M11_OneGraphTwoPlacesThroughTheReleaseHub()
        {
            string session = Path.GetFullPath(Builder.SessionPath(Builder.OneGraphTwoPlaces));
            OpenQuiet(Builder.OneGraphTwoPlaces);
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, $"--no-session --hub-session \"{session}\"", name: "M11");
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            connection.Address = $"127.0.0.1:{port}";
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            // The Editor's own allocation in Play Mode on this machine: 5 s with the scene's objects inactive.
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            LinkFrameRecorder recorder = new GameObject("M11 frames").AddComponent<LinkFrameRecorder>();
            foreach (GameObject r in roots) r.SetActive(false);
            for (int f = 0; f < 60; f++) yield return null;
            recorder.Recording = true;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f) yield return null;
            recorder.Recording = false;
            string baseline = Frames(recorder);
            recorder.FrameCount = 0;
            foreach (GameObject r in roots) r.SetActive(true);
            connection = Object.FindAnyObjectByType<LinkConnection>();
            start = Time.realtimeSinceStartup;
            while (!connection.Client.IsConnected && Time.realtimeSinceStartup - start < 5f) yield return null;
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            LinkChannelShare echo = Object.FindAnyObjectByType<LinkChannelShares>().Find(Builder.HubEchoChannel);
            LinkEchoDifference difference = Object.FindAnyObjectByType<LinkEchoDifference>();
            List<float> paired = new();
            int frames = 0;
            for (int f = 0; f < 60; f++) yield return null;
            recorder.Recording = true;
            start = Time.realtimeSinceStartup;
            bool captured = false;
            while (Time.realtimeSinceStartup - start < 20f)
            {
                yield return null;
                frames++;
                if (difference.Paired > 0) paired.Add(difference.Current);
                if (!captured && difference.Paired >= 2)
                {
                    captured = true;
                    yield return Capture("Phase4 4 One Graph Two Places (release hub)");
                }
            }
            recorder.Recording = false;
            string playing = Frames(recorder);
            LinkDelaySummary arrival = echo.ArrivalAges.Summarise(false), applied = echo.ApplicationAges.Summarise(false);
            float peak = difference.Peak;
            string summary = hub.Summary();
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            paired.Sort();
            CultureInfo c = CultureInfo.InvariantCulture;
            float At(float q) => paired.Count > 0 ? paired[Mathf.Min(paired.Count - 1, (int)(q * paired.Count))] : float.NaN;
            string Ages(LinkDelaySummary d) => string.Format(c, "median {0:0.000} ms, p99 {1:0.000}, worst {2:0.000} ({3})",
                d.Median / 1000.0, d.P99 / 1000.0, d.Worst / 1000.0, d.Count);
            string line = string.Format(c,
                "M11, scene 4 through the release hub at 60 frames a second, 20 s ({0} frames): {1} frames paired; " +
                "difference of pressure median {2:0.0000}, 90th percentile {3:0.0000}, 99th {4:0.0000}, peak {5:0.0000}; " +
                "the hub's echo at arrival {6}, begun {7}; allocated (GC Allocated In Frame, every thread of the Editor): " +
                "the scene playing {8}; the Editor alone, the scene's objects inactive, 5 s: {9}",
                frames, paired.Count, At(0.5f), At(0.9f), At(0.99f), peak, Ages(arrival), Ages(applied), playing, baseline);
            File.WriteAllText(Path.Combine(Folder, "phase4_difference_release_hub.txt"), line + "\n");
            LinkProbe.Report(line);
            Assert.That(arrival.Count, Is.GreaterThanOrEqualTo(4), "echoes came back: " + summary);
            Assert.That(paired.Count, Is.GreaterThan(300), "the two echoes paired for five seconds or more");
            Assert.That(At(0.5f), Is.LessThan(0.03f), "the same values, but for the hub's delay");
        }
    }
}
