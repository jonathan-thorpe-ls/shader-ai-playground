using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Tests;
using Sonosthesia.Link.UI;
using Sonosthesia.Testing;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase3Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The Phase 3 scenes in Play Mode, where UI Toolkit lays out and draws its panels (plan
    /// S5): each test opens its scene, enters Play Mode itself, gives the connection a scripted
    /// hub, and captures the Game view to <c>Temp/LinkScenes</c>. The scene is left unsaved: a
    /// scene open with unsaved changes makes them ignored.
    /// </summary>
    public sealed class LinkPhase3PlayTests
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

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>Opens the scene with its connection on an address nothing answers, so that no browser starts before the scripted hub is given.</summary>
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

        private static ScriptedHub Scripted(string session)
        {
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            ScriptedHub hub = new(null, "Studio Hub") { PublishesHubState = true, SessionName = session };
            connection.PumpedTransports = hub;
            connection.Restart();
            return hub;
        }

        private static void ListPeers(ScriptedHub hub)
        {
            ScriptedHub.ListedPeer live = hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11.3");
            live.About.Add(new("product", "Ableton Live"));
            live.About.Add(new("product.version", "11.3.43"));
            live.About.Add(new("platform", "macOS"));
            live.Channels.Add(("macros", LinkAccess.Readable, "lights"));
            ScriptedHub.ListedPeer probe = hub.AddListedPeer("link-probe", LinkPeerKind.Tool, "link-probe 0.2");
            probe.About.Add(new("product", "link-probe"));
            probe.Channels.Add(("pad", LinkAccess.Readable, "pad"));
            probe.Channels.Add(("guest", LinkAccess.Writable, "pad"));
        }

        [UnityTest]
        public IEnumerator HubDirectory_ThePanelIsDrawnInTheWorldAndReadFromAMetre()
        {
            OpenQuiet(Builder.HubDirectory);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = Scripted("Evening");
            ListPeers(hub);
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            yield return Frames(20);
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            connection.Client.ShareChannel("pulse", LinkChannelTests.Pad((byte)(LinkAccess.Readable | LinkAccess.Writable)));
            yield return Frames(10);
            hub.AddRoute(hub.FindChannel(Builder.DirectoryClient, "pulse"), hub.FindChannel(Builder.DirectoryClient, "pulse"), name: "pulse back");
            yield return Frames(30);

            LinkHubPanel panel = Object.FindAnyObjectByType<LinkHubPanel>();
            Assert.That(panel.Root, Is.Not.Null, "the renderer gave the panel its document");
            Assert.That(panel.Root.Q<Label>("hub-name").text, Is.EqualTo("Studio Hub"));
            Assert.That(panel.Root.Q("peers").childCount, Is.EqualTo(3));
            LinkPeerObjects objects = Object.FindAnyObjectByType<LinkPeerObjects>();
            Assert.That((objects.MarkerCount, objects.LineCount), Is.EqualTo((3, 1)));
            yield return Capture("Phase3 1 Hub Directory (play)");

            // What a frame costs while nothing changes, and a rebuild when a peer comes.
            string report = Measure(panel, objects, hub);
            yield return Frames(5);

            // From a metre in front of the panel's middle, at a headset's field of view.
            Camera camera = Camera.main;
            Transform p = panel.transform;
            camera.transform.SetPositionAndRotation(p.position - p.forward * 1f, p.rotation); // the pivot is the panel's middle
            camera.fieldOfView = 90f;
            yield return Frames(5);
            yield return Capture("Phase3 1 Hub Directory panel at 1 m (play)");
            File.WriteAllText(Path.Combine(Folder, "S5.txt"), report);
            TestContext.WriteLine(report);
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// Scene 3 with its physics: balls fall, each contact is a strike, the scripted route maps
        /// it as the scene's session does at a begin, and a glow is drawn where it struck. Reports
        /// the speeds and impulses of the strikes, against the ranges of the session's mapping.
        /// </summary>
        [UnityTest]
        public IEnumerator LoopbackMapping_BallsFallAndTheirStrikesGlow()
        {
            OpenQuiet(Builder.LoopbackMapping);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = Scripted("Loopback Mapping");
            ListPeers(hub);
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            yield return Frames(20);
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            ScriptedHub.Feed strike = hub.FindChannel(Builder.LoopbackClient, Builder.StrikeChannel);
            ScriptedHub.Feed glow = hub.FindChannel(Builder.LoopbackClient, Builder.GlowChannel);
            Assert.That(strike != null && glow != null, Is.True);
            hub.AddRoute(strike, glow, LinkPhase3SceneTests.LoopbackMap(), Builder.LoopRoute);
            ControlChannelHub channels = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(channels.TryGetChannel(Builder.GlowChannel, out ControlChannel glows), Is.True);
            int most = 0;
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            while (Time.realtimeSinceStartup - start < 9f)
            {
                most = Mathf.Max(most, glows.LiveCount);
                if (!captured && glows.LiveCount >= 2 && Time.realtimeSinceStartup - start > 4f)
                {
                    yield return Capture("Phase3 3 Loopback Mapping (play)");
                    captured = true;
                }
                yield return null;
            }
            if (!captured) yield return Capture("Phase3 3 Loopback Mapping (play)");

            // What the strikes were, from the records the hub received.
            ChannelSchemas.TryGet(ChannelSchemas.CollisionName, out ChannelSchema schema);
            int speedIndex = -1, impulseIndex = -1;
            for (int i = 0; i < schema.FieldCount; i++)
            {
                if (schema.Fields[i].Name == ChannelSchemas.CollisionFields.ApproachSpeed) speedIndex = i;
                if (schema.Fields[i].Name == ChannelSchemas.CollisionFields.Impulse) impulseIndex = i;
            }
            var speeds = new System.Collections.Generic.List<float>();
            var impulses = new System.Collections.Generic.List<float>();
            int begins = 0;
            foreach (ScriptedHub.ReceivedStreams r in hub.Streams)
            {
                if (r.Feed != strike.Id) continue;
                foreach (LinkStreamRecord rec in r.Streams.Records)
                {
                    if (rec.Kind != LinkStreamKind.Begin) continue;
                    begins++;
                    foreach (LinkStreamField f in rec.Fields)
                    {
                        if (f.Index == speedIndex) speeds.Add(f.Values[0]);
                        if (f.Index == impulseIndex) impulses.Add(f.Values[0]);
                    }
                }
            }
            LinkBallDrop drop = Object.FindAnyObjectByType<LinkBallDrop>();
            CultureInfo c = CultureInfo.InvariantCulture;
            string report = string.Format(c,
                "Scene 3 in Play Mode, 9 s: {0} balls dropped, {1} strikes sent, at most {2} glows at once. Approach speed {3:0.00} to {4:0.00} m/s " +
                "(median {5:0.00}); impulse {6:0.000} to {7:0.000} N·s (median {8:0.000}). The session maps speed 0 to 6 and impulse 0 to 2.",
                drop.Dropped, begins, most, speeds.DefaultIfEmpty().Min(), speeds.DefaultIfEmpty().Max(), Median(speeds),
                impulses.DefaultIfEmpty().Min(), impulses.DefaultIfEmpty().Max(), Median(impulses));
            File.WriteAllText(Path.Combine(Folder, "Loopback.txt"), report);
            TestContext.WriteLine(report);
            Assert.That(drop.Dropped, Is.GreaterThanOrEqualTo(10), "a ball every 0.8 s");
            Assert.That(begins, Is.GreaterThanOrEqualTo(8), "the balls struck the floor");
            Assert.That(most, Is.GreaterThanOrEqualTo(2), "glows drawn");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>The keys a pitched channel sounds now, as a hub playing it would: the pitches of its streams, rounded.</summary>
        private static void Mirror(ControlChannel pitched, System.Collections.Generic.List<int> keys)
        {
            ChannelFieldHandle h = pitched.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch);
            foreach (int s in pitched.ActiveStrands.ToArray())
            {
                int k = Mathf.RoundToInt(pitched.View(s).GetFloat(h));
                if (!keys.Contains(k)) keys.Add(k);
            }
        }

        /// <summary>
        /// Scene 6 with physics: the balls strike the bars, and each strike the hub receives
        /// carries the pitch of the bar it struck. The scripted hub plays no MIDI; the test lists a
        /// note output that sounds what is in flight, so that the bars light as the real hub's would.
        /// </summary>
        [UnityTest]
        public IEnumerator StrikesToNotes_EachStrikeCarriesThePitchOfTheBarItStruck()
        {
            OpenQuiet(Builder.StrikesToNotes);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = Scripted("Strikes To Notes");
            ScriptedHub.ListedNoteOutput output = hub.AddNoteOutput(Builder.StrikesOutput, Builder.NotesPort, "plain");
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            yield return Frames(20);
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            ScriptedHub.Feed strikes = hub.FindChannel(Builder.StrikesClient, Builder.BarsChannel);
            Assert.That(strikes, Is.Not.Null);
            hub.DemandAll(strikes, 30);
            ControlChannelHub channels = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(channels.TryGetChannel(Builder.BarsChannel, out ControlChannel pitched), Is.True);
            LinkSoundingKeys lit = Object.FindAnyObjectByType<LinkSoundingKeys>();
            int mostLit = 0;
            bool captured = false;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 10f)
            {
                output.Keys.Clear();
                Mirror(pitched, output.Keys);
                mostLit = Mathf.Max(mostLit, lit.LitCount);
                if (!captured && lit.LitCount >= 1 && Time.realtimeSinceStartup - start > 4f)
                {
                    yield return Capture("Phase3 6 Strikes To Notes (play)");
                    captured = true;
                }
                yield return null;
            }
            if (!captured) yield return Capture("Phase3 6 Strikes To Notes (play)");

            // What the hub received: each begin's pitch and momentum.
            ChannelSchema schema = ChannelSchemas.PitchedCollision;
            int pitchIndex = -1, momentumIndex = -1;
            for (int i = 0; i < schema.FieldCount; i++)
            {
                if (schema.Fields[i].Name == ChannelSchemas.PitchedFields.Pitch) pitchIndex = i;
                if (schema.Fields[i].Name == ChannelSchemas.CollisionFields.Momentum) momentumIndex = i;
            }
            var pitches = new System.Collections.Generic.List<float>();
            var momenta = new System.Collections.Generic.List<float>();
            foreach (ScriptedHub.ReceivedStreams r in hub.Streams)
            {
                if (r.Feed != strikes.Id) continue;
                foreach (LinkStreamRecord rec in r.Streams.Records)
                {
                    if (rec.Kind != LinkStreamKind.Begin) continue;
                    foreach (LinkStreamField f in rec.Fields)
                    {
                        if (f.Index == pitchIndex) pitches.Add(f.Values[0]);
                        if (f.Index == momentumIndex) momenta.Add(f.Values[0]);
                    }
                }
            }
            LinkBallDrop drop = Object.FindAnyObjectByType<LinkBallDrop>();
            long defaulted = Object.FindObjectsByType<CollisionChannelSource>().Sum(o => o.Defaulted);
            CultureInfo c = CultureInfo.InvariantCulture;
            string report = string.Format(c,
                "Scene 6 in Play Mode, 10 s: {0} balls dropped, {1} strikes sent, on {2} bars ({3}); momentum {4:0.00} to {5:0.00} kg·m/s (median {6:0.00}); " +
                "{7} without a pitch; at most {8} bars lit. The session maps momentum 0 to 1.5 onto the velocity.",
                drop.Dropped, pitches.Count, pitches.Distinct().Count(), string.Join(" ", pitches.Distinct().OrderBy(p => p).Select(p => LinkNoteOutputInfo.KeyName(Mathf.RoundToInt(p)))),
                momenta.DefaultIfEmpty().Min(), momenta.DefaultIfEmpty().Max(), Median(momenta), defaulted, mostLit);
            File.WriteAllText(Path.Combine(Folder, "StrikesToNotes.txt"), report);
            TestContext.WriteLine(report);
            Assert.That(drop.Dropped, Is.GreaterThanOrEqualTo(10), "a ball every 0.75 s");
            Assert.That(pitches.Count, Is.GreaterThanOrEqualTo(8), "the balls struck the bars");
            Assert.That(pitches.All(p => Builder.BarPitches.Contains(Mathf.RoundToInt(p)) && Mathf.Approximately(p, Mathf.Round(p))), Is.True,
                "every strike carries the pitch of a bar: " + string.Join(" ", pitches));
            Assert.That(pitches.Distinct().Count(), Is.GreaterThanOrEqualTo(4), "the drops go round the bars");
            Assert.That(defaulted, Is.Zero, "no strike without its bar's pitch");
            Assert.That(mostLit, Is.GreaterThanOrEqualTo(1), "bars lit");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>Scene 5 in Play Mode: the fingers and the scripted strokes play, and the keys light from what the hub lists, with the panel drawn.</summary>
        [UnityTest]
        public IEnumerator TouchToMpe_TheKeysLightWithThePanelDrawn()
        {
            OpenQuiet(Builder.TouchToMpe);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = Scripted("Touch To MPE");
            ScriptedHub.ListedNoteOutput output = hub.AddNoteOutput(Builder.TouchOutput, Builder.NotesPort);
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            yield return Frames(20);
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            hub.DemandAll(hub.FindChannel(Builder.TouchClient, Builder.KeysChannel), 30);
            hub.DemandAll(hub.FindChannel(Builder.TouchClient, Builder.PadsChannel), 30);
            ControlChannelHub channels = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(channels.TryGetChannel(Builder.KeysChannel, out ControlChannel keys), Is.True);
            Assert.That(channels.TryGetChannel(Builder.PadsChannel, out ControlChannel pads), Is.True);
            LinkSoundingKeys[] lit = Object.FindObjectsByType<LinkSoundingKeys>();
            int most = 0;
            bool captured = false;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 8f)
            {
                output.Keys.Clear();
                Mirror(keys, output.Keys);
                Mirror(pads, output.Keys);
                int now = lit.Sum(l => l.LitCount);
                most = Mathf.Max(most, now);
                if (!captured && now >= 2)
                {
                    yield return Frames(3);
                    yield return Capture("Phase3 5 Touch To MPE (play)");
                    captured = true;
                }
                yield return null;
            }
            if (!captured) yield return Capture("Phase3 5 Touch To MPE (play)");
            Assert.That(most, Is.GreaterThanOrEqualTo(2), "keys or pads lit");
            LinkHubPanel panel = Object.FindAnyObjectByType<LinkHubPanel>();
            Assert.That(panel.Root.Q("notes").childCount, Is.EqualTo(1), "the panel lists the note output");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static float Median(System.Collections.Generic.List<float> v)
        {
            if (v.Count == 0) return 0f;
            float[] s = v.OrderBy(x => x).ToArray();
            return s[s.Length / 2];
        }

        /// <summary>Scene 4: two connections to one scripted hub, each pad routed to the other's guest; the panel follows Left.</summary>
        [UnityTest]
        public IEnumerator TwoClients_EachSideDrawsTheOthersStrokes()
        {
            string path = Builder.ScenePath(Builder.TwoClients);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            LinkConnection[] connections = Object.FindObjectsByType<LinkConnection>(FindObjectsInactive.Exclude);
            Assert.That(connections.Length, Is.EqualTo(2));
            foreach (LinkConnection c in connections)
            {
                c.Hub = LinkConnection.HubChoice.Address;
                c.Address = "127.0.0.1:9";
            }
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = new(null, "Studio Hub") { PublishesHubState = true, SessionName = "Two Clients" };
            connections = Object.FindObjectsByType<LinkConnection>(FindObjectsInactive.Exclude);
            foreach (LinkConnection c in connections)
            {
                c.PumpedTransports = hub;
                c.Restart();
            }
            yield return Frames(20);
            foreach (LinkConnection c in connections) Assert.That(c.Client.IsConnected, Is.True, c.ClientName + ": " + c.Client.LastProblem);
            hub.AddRoute(hub.FindChannel(Builder.LeftClient, Builder.PadChannel), hub.FindChannel(Builder.RightClient, Builder.GuestChannel), name: Builder.LeftToRight);
            hub.AddRoute(hub.FindChannel(Builder.RightClient, Builder.PadChannel), hub.FindChannel(Builder.LeftClient, Builder.GuestChannel), name: Builder.RightToLeft);
            ControlChannelHub[] hubs = Object.FindObjectsByType<ControlChannelHub>(FindObjectsInactive.Exclude);
            ControlChannel leftGuest = null, rightGuest = null;
            foreach (ControlChannelHub h in hubs)
            {
                if (h.name == Builder.LeftClient) h.TryGetChannel(Builder.GuestChannel, out leftGuest);
                if (h.name == Builder.RightClient) h.TryGetChannel(Builder.GuestChannel, out rightGuest);
            }
            Assert.That(leftGuest != null && rightGuest != null, Is.True);
            float start = Time.realtimeSinceStartup;
            while ((leftGuest.LiveCount < 2 || rightGuest.LiveCount < 2) && Time.realtimeSinceStartup - start < 4f) yield return null;
            Assert.That((leftGuest.LiveCount, rightGuest.LiveCount), Is.EqualTo((2, 2)), "each side's strokes came to the other");
            yield return Frames(20);
            LinkHubPanel panel = Object.FindAnyObjectByType<LinkHubPanel>();
            Assert.That(panel.Root, Is.Not.Null);
            Assert.That(panel.Root.Q("peers").childCount, Is.EqualTo(2), "Left and Right");
            yield return Capture("Phase3 4 Two Clients (play)");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// The delay of a route through the release hub (checkpoint 1): scene 2 with its session
        /// loaded by the real hub, each stroke's age when it came back on guest, from its begin on
        /// the pad (the share begins it at the hub's time of its source). It holds a frame of the
        /// scene each way, the hub and the sockets. Needs <c>cargo build --release -p link-hub</c>.
        /// </summary>
        [UnityTest]
        [Explicit]
        [Category(LinkProbe.Category)]
        public IEnumerator M9_TheDelayOfARouteThroughTheReleaseHub()
        {
            string session = Path.GetFullPath(Builder.SessionPath(Builder.SharedChannels));
            OpenQuiet(Builder.SharedChannels);
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, $"--no-session --hub-session \"{session}\"", name: "M9");
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            connection.Address = $"127.0.0.1:{port}";
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            connection = Object.FindAnyObjectByType<LinkConnection>();
            float start = Time.realtimeSinceStartup;
            while (!connection.Client.IsConnected && Time.realtimeSinceStartup - start < 5f) yield return null;
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            long[] ages = new long[64];
            int count = 0;
            System.Collections.Generic.Dictionary<LinkStreamDot, float> seen = new();
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 25f && count < ages.Length)
            {
                foreach (LinkStreamDot dot in Object.FindObjectsByType<LinkStreamDot>(FindObjectsInactive.Exclude))
                {
                    if (!dot.name.StartsWith("Echo Dot") || dot.AgeAtBegin <= 0f) continue;
                    if (seen.TryGetValue(dot, out float last) && Mathf.Approximately(last, dot.AgeAtBegin)) continue;
                    seen[dot] = dot.AgeAtBegin;
                    ages[count++] = (long)(dot.AgeAtBegin * 1e6);
                }
                yield return null;
            }
            yield return Capture("Phase3 2 Shared Channels (release hub)");
            string summary = hub.Summary();
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(count, Is.GreaterThanOrEqualTo(6), "strokes came back through the hub: " + summary);
            LinkProbe.Report("a stroke's age when it came back on guest through the route 'pad back' of the release hub, " +
                             $"the scene at 60 frames a second: {LinkProbe.Describe(ages, count)}");
        }

        /// <summary>
        /// M13: scene 7 against the release hub with its session for 20 seconds: the round trip, a
        /// stroke's age when it comes back through the route 'pad back' (at arrival, and when the
        /// share begins it), and the hub's own delay of a strike to its note's bytes on the port
        /// 'Link Notes', which the hub makes. Needs <c>cargo build --release -p link-hub</c>.
        /// </summary>
        [UnityTest]
        [Explicit]
        [Category(LinkProbe.Category)]
        public IEnumerator M13_TheChannelLatencySceneThroughTheReleaseHub()
        {
            string session = Path.GetFullPath(Builder.SessionPath(Builder.ChannelLatency));
            OpenQuiet(Builder.ChannelLatency);
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, $"--no-session --hub-session \"{session}\"", name: "M13");
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            connection.Address = $"127.0.0.1:{port}";
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            connection = Object.FindAnyObjectByType<LinkConnection>();
            float start = Time.realtimeSinceStartup;
            while (!connection.Client.IsConnected && Time.realtimeSinceStartup - start < 5f) yield return null;
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 20f) yield return null;
            LinkChannelLatencyView view = Object.FindAnyObjectByType<LinkChannelLatencyView>();
            view.Refresh();
            LinkDelaySummary[] rows = new LinkDelaySummary[LinkChannelLatencyView.Rows];
            for (int i = 0; i < rows.Length; i++) rows[i] = view.Shown(i);
            yield return Capture("Phase3 7 Channel Latency (release hub)");
            string summary = hub.Summary();
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(rows[1].Count, Is.GreaterThanOrEqualTo(4), "strokes came back: " + summary);
            Assert.That(rows[2].Count, Is.EqualTo(rows[1].Count), "each applied");
            Assert.That(rows[3].Count, Is.GreaterThanOrEqualTo(6), "strikes played: " + summary);
            CultureInfo c = CultureInfo.InvariantCulture;
            string Row(int i) => string.Format(c, "median {0:0.000} ms, p99 {1:0.000}, worst {2:0.000} ({3})",
                rows[i].Median / 1000.0, rows[i].P99 / 1000.0, rows[i].Worst / 1000.0, rows[i].Count);
            LinkProbe.Report("M13, scene 7 through the release hub at 60 frames a second, 20 s: " +
                             $"round trip {Row(0)}; a stroke back through 'pad back', at arrival {Row(1)}, applied {Row(2)}; " +
                             $"the hub's own delay of a strike to its bytes {Row(3)}");
        }

        /// <summary>S5: allocation in frames where nothing changes, and the cost of a rebuild.</summary>
        private static string Measure(LinkHubPanel panel, LinkPeerObjects objects, ScriptedHub hub)
        {
            // The panel and the objects alone, with nothing changed: 200 refreshes.
            long quiet = AllocationProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    panel.Refresh();
                    objects.Refresh();
                }
            }, 5);
            // A rebuild: the directory made again (the panel follows at once, through its event),
            // then the rows made again from the document, then the objects.
            LinkHubDirectory directory = Object.FindAnyObjectByType<LinkHubDirectory>();
            hub.AddListedPeer("Godot", LinkPeerKind.Engine, "Godot 4.4");
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            int revision = directory.Revision;
            for (int i = 0; i < 6 && directory.Revision == revision; i++) connection.Tick();
            Stopwatch watch = Stopwatch.StartNew();
            long bytes = AllocationProbe.AllocatedBytes(() => panel.Bind(panel.Root));
            double panelMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            long objectBytes = AllocationProbe.AllocatedBytes(() => objects.Refresh());
            double objectMs = watch.Elapsed.TotalMilliseconds;
            CultureInfo c = CultureInfo.InvariantCulture;
            return string.Format(c,
                "S5 (Play Mode, the Editor on the Mac): 200 refreshes of the panel and the objects with nothing changed allocate {0} bytes (smallest of 5). " +
                "A rebuild for a peer that came (4 peers, 1 route): the panel {1:0.000} ms and {2} bytes, the objects {3:0.000} ms and {4} bytes. " +
                "The directory changes with hub/state: at most ten times a second, its counts four.",
                quiet, panelMs, bytes, objectMs, objectBytes);
        }

        [UnityTest]
        public IEnumerator SharedChannels_TheStrokesComeBackOnTheScreen()
        {
            OpenQuiet(Builder.SharedChannels);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ScriptedHub hub = Scripted("Shared Channels");
            ListPeers(hub);
            LinkConnection connection = Object.FindAnyObjectByType<LinkConnection>();
            yield return Frames(20);
            Assert.That(connection.Client.IsConnected, Is.True, connection.Client.LastProblem);
            hub.AddRoute(hub.FindChannel(Builder.SharedClient, Builder.PadChannel), hub.FindChannel(Builder.SharedClient, Builder.GuestChannel), name: Builder.BackRoute);
            hub.DemandAll(hub.FindChannel(Builder.SharedClient, Builder.TouchChannel), 30);
            ControlChannelHub channels = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(channels.TryGetChannel(Builder.GuestChannel, out ControlChannel guest), Is.True);
            float start = Time.realtimeSinceStartup;
            Assert.That(channels.TryGetChannel(Builder.PadChannel, out ControlChannel pad), Is.True);
            int mostPad = 0, mostGuest = 0;
            while (guest.LiveCount < 2 && Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                mostPad = Mathf.Max(mostPad, pad.LiveCount);
                mostGuest = Mathf.Max(mostGuest, guest.LiveCount);
            }
            ScriptedPointerProvider provider = Object.FindAnyObjectByType<ScriptedPointerProvider>();
            Assert.That(guest.LiveCount, Is.EqualTo(2),
                $"both strokes came back (at most {mostPad} on the pad and {mostGuest} back at once; the provider {(provider != null && provider.UsingLive ? "followed a live pointer" : "played its script")})");
            yield return Frames(20);
            LinkHubPanel panel = Object.FindAnyObjectByType<LinkHubPanel>();
            Assert.That(panel.Root, Is.Not.Null);
            Assert.That(panel.Root.Q("panel").ClassListContains("link-panel--screen"), Is.True, "a column on the screen");
            yield return Capture("Phase3 2 Shared Channels (play)");
            LinkStreamDot echo = Object.FindObjectsByType<LinkStreamDot>(FindObjectsInactive.Exclude).First(d => d.name.StartsWith("Echo Dot"));
            TestContext.WriteLine($"age of a stroke that came back: {echo.AgeAtBegin * 1000f:0.0} ms");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
