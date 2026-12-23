using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Tests;
using Sonosthesia.Link.UI;
using Sonosthesia.Midi;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase3Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The scene tests of Link Phase 3 (plan §5.9). Each opens its scene additively, gives its
    /// connection a scripted hub that publishes <c>hub/state</c>, and drives it frame by frame as
    /// Play Mode would, on a manual clock. Captures go to <c>Temp/LinkScenes</c>. A scene that has
    /// not been generated, or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class LinkPhase3SceneTests
    {
        private const float Frame = 1f / 60f;
        public const string CaptureFolder = "Temp/LinkScenes";

        private Scene _scene;
        private readonly List<Object> _made = new();
        private ScriptedHub _hub;
        private ManualMidiClock _clock;
        private LinkConnection _connection;
        private LinkConnection[] _connections = new LinkConnection[0];
        private ControlChannelHub _channels;
        private ControlChannelHub[] _hubs = new ControlChannelHub[0];
        private double _time;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Open(string name)
        {
            string path = Builder.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Link/Phase 3/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        /// <summary>Gives the scene's connection a scripted hub on a manual clock, and connects it.</summary>
        private void UseScriptedHub()
        {
            _time = 10.0;
            _clock = new ManualMidiClock(MidiTime.FromSeconds(_time));
            _connections = All<LinkConnection>();
            Assert.That(_connections, Is.Not.Empty);
            _connection = _connections[0];
            _hub = new ScriptedHub(_clock, "Studio Hub") { PublishesHubState = true, SessionName = "Shared Channels" };
            foreach (LinkConnection c in _connections)
            {
                c.LocalClock = _clock;
                c.PumpedTransports = _hub;
                c.ConnectInEditMode = true;
                c.Restart();
            }
            _hubs = All<ControlChannelHub>();
            _channels = _hubs.FirstOrDefault();
            foreach (ControlChannelHub h in _hubs)
            {
                Assert.That(h.Problems, Is.Empty, () => string.Join("\n", h.Problems));
                h.ClockMode = ChannelClockMode.Manual;
                h.ManualTime = _time;
            }
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target;
            }
        }

        /// <summary>One frame, in the order Play Mode gives.</summary>
        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _time += Frame;
                _clock.Now = MidiTime.FromSeconds(_time);
                foreach (ControlChannelHub h in _hubs) h.ManualTime = _time;
                foreach (LinkActorMover mover in All<LinkActorMover>()) mover.Place(_time);
                foreach (LinkConnection c in _connections) c.Tick();
                foreach (LinkChannelShares shares in All<LinkChannelShares>()) shares.Tick();
                foreach (PointerChannelSource source in All<PointerChannelSource>()) source.Tick();
                foreach (TouchSource source in All<TouchSource>()) source.Tick();
                foreach (StreamPool pool in All<StreamPool>()) pool.Refresh();
                foreach (ControlChannelHub h in _hubs) h.StepManual(_time);
                foreach (LinkHubPanel panel in All<LinkHubPanel>()) panel.Refresh();
                foreach (LinkPeerObjects objects in All<LinkPeerObjects>()) objects.Refresh();
                foreach (LinkSoundingKeys sounding in All<LinkSoundingKeys>()) sounding.Refresh();
            }
        }

        private void RunFor(double seconds) => Step((int)System.Math.Round(seconds / Frame));

        /// <summary>The panel's root: the renderer's when it made one in Edit Mode, else the document bound by the test.</summary>
        private VisualElement PanelRoot(LinkHubPanel panel)
        {
            if (panel.Root == null)
            {
                VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Builder.Document);
                panel.Bind(tree.CloneTree());
            }
            return panel.Root;
        }

        public static string Capture(Camera camera, string name, int width = 1600, int height = 900)
        {
            Directory.CreateDirectory(CaptureFolder);
            string path = Path.Combine(CaptureFolder, name + ".png");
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
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(texture);
            return path;
        }

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void EachSceneIsWholeAndConnectsToTheScriptedHub(string name)
        {
            Open(name);
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
                Assert.That(behaviour, Is.Not.Null, "a missing script");
            Assert.That(One<LinkSceneStatus>().Caption, Does.StartWith(name));
            foreach (LinkConnection connection in All<LinkConnection>())
            {
                Assert.That(connection.Hub, Is.EqualTo(LinkConnection.HubChoice.FirstFound), "the first hub found, unless set");
                Assert.That(connection.ConnectInEditMode, Is.False, "Edit Mode makes no connection unless told");
            }
            LinkHubPanel panel = One<LinkHubPanel>();
            PanelRenderer renderer = panel.GetComponent<PanelRenderer>();
            Assert.That(renderer.panelSettings, Is.Not.Null);
            Assert.That(renderer.panelSettings.themeStyleSheet, Is.Not.Null, "the Link theme");
            Assert.That(renderer.visualTreeAsset, Is.Not.Null);
            UseScriptedHub();
            Step(4);
            foreach (LinkConnection c in _connections)
                Assert.That(c.Client.IsConnected, Is.True, c.Client.LastProblem);
            Assert.That(One<LinkHubDirectory>().IsCurrent, Is.True, "hub/state read");
        }

        // ------------------------------------------------------------------ 1 Hub Directory

        [Test]
        public void HubDirectory_ShowsEveryPeerBothWays()
        {
            Open(Builder.HubDirectory);
            UseScriptedHub();
            ScriptedHub.ListedPeer live = _hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11.3");
            live.About.Add(new("product", "Ableton Live"));
            live.About.Add(new("product.version", "11.3.43"));
            live.About.Add(new("platform", "macOS"));
            live.Channels.Add(("macros", LinkAccess.Readable, "lights"));
            ScriptedHub.ListedPeer probe = _hub.AddListedPeer("link-probe", LinkPeerKind.Tool, "link-probe 0.2");
            probe.Channels.Add(("pad", LinkAccess.Readable, "pad"));
            probe.Channels.Add(("guest", LinkAccess.Writable, "pad"));
            Step(4);
            Assert.That(_connection.Client.IsConnected, Is.True);

            LinkHubDirectory directory = One<LinkHubDirectory>();
            Assert.That(directory.Peers.Select(p => p.Name), Is.EquivalentTo(new[] { Builder.DirectoryClient, "Live", "link-probe" }));
            LinkPeerInfo self = directory.View.Self;
            Assert.That((self.Name, self.Kind, self.AboutOf("engine"), self.AboutOf("scene")), Is.EqualTo((Builder.DirectoryClient, "engine", "Unity", Builder.HubDirectory)));

            LinkHubPanel panel = One<LinkHubPanel>();
            VisualElement root = PanelRoot(panel);
            panel.Refresh();
            Assert.That(root.Q<Label>("hub-name").text, Is.EqualTo("Studio Hub"));
            Assert.That(root.Q("peers").childCount, Is.EqualTo(3));

            LinkPeerObjects objects = One<LinkPeerObjects>();
            Assert.That(objects.MarkerCount, Is.EqualTo(3));
            Assert.That(objects.MarkerOf(_connection.Client.PeerId).IsSelf, Is.True);
            Assert.That(objects.Markers.Single(m => m.PeerName == "link-probe").ChannelCount, Is.EqualTo(2));

            int rebuilds = objects.Rebuilds, panelRebuilds = panel.Rebuilds;
            Step(30);
            Assert.That((objects.Rebuilds, panel.Rebuilds), Is.EqualTo((rebuilds, panelRebuilds)), "nothing made again while nothing changes");

            _hub.RemoveListedPeer(live);
            Step(3);
            Assert.That(objects.MarkerCount, Is.EqualTo(2));
            Assert.That(root.Q("peers").childCount, Is.EqualTo(2));
        }

        /// <summary>
        /// S5 of the plan: the scene and its panel in world space captured from the scene's camera
        /// and from a metre in front of the panel, with three peers and a route listed.
        /// </summary>
        [Test]
        public void HubDirectory_CapturesTheSceneAndThePanelFromAMetre()
        {
            Open(Builder.HubDirectory);
            UseScriptedHub();
            ScriptedHub.ListedPeer live = _hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11.3");
            live.About.Add(new("product", "Ableton Live"));
            live.About.Add(new("product.version", "11.3.43"));
            live.Channels.Add(("macros", LinkAccess.Readable, "lights"));
            ScriptedHub.ListedPeer probe = _hub.AddListedPeer("link-probe", LinkPeerKind.Tool, "link-probe 0.2");
            probe.Channels.Add(("pad", LinkAccess.Readable, "pad"));
            probe.Channels.Add(("guest", LinkAccess.Writable, "pad"));
            _connection.Client.ShareChannel("pulse", LinkChannelTests.Pad((byte)(LinkAccess.Readable | LinkAccess.Writable)));
            Step(6);
            _hub.AddRoute(_hub.FindChannel(Builder.DirectoryClient, "pulse"), _hub.FindChannel(Builder.DirectoryClient, "pulse"), name: "pulse back");
            Step(6);
            Camera camera = One<Camera>();
            string scene = Capture(camera, "Phase3 1 Hub Directory");

            LinkHubPanel panel = One<LinkHubPanel>();
            Transform p = panel.transform;
            GameObject eye = new("Metre Eye");
            _made.Add(eye);
            Camera near = eye.AddComponent<Camera>();
            near.CopyFrom(camera);
            near.targetTexture = null;
            near.fieldOfView = 60f;
            Vector3 centre = p.position + p.rotation * new Vector3(0f, -Builder.WorldPanelSize.y * Builder.WorldPanelScale * 0.005f, 0f);
            eye.transform.SetPositionAndRotation(centre - p.forward * 1f, p.rotation);
            string metre = Capture(near, "Phase3 1 Hub Directory panel at 1 m", 1600, 1600);
            TestContext.WriteLine($"captures: {scene}, {metre}");
            Assert.That(File.Exists(scene) && File.Exists(metre), Is.True);
        }

        // ------------------------------------------------------------------ 2 Shared Channels

        [Test]
        public void SharedChannels_NothingIsSentUntilARouteReadsIt()
        {
            Open(Builder.SharedChannels);
            UseScriptedHub();
            Step(4);
            LinkChannelShares shares = One<LinkChannelShares>();
            Assert.That(shares.Problem, Is.Null);
            for (int i = 0; i < shares.Count; i++) Assert.That(shares.ShareAt(i)?.Feed.IsShared, Is.True, shares.Rows[i].channel);
            ScriptedHub.Feed pad = _hub.FindChannel(Builder.SharedClient, Builder.PadChannel);
            ScriptedHub.Feed touch = _hub.FindChannel(Builder.SharedClient, Builder.TouchChannel);
            ScriptedHub.Feed guest = _hub.FindChannel(Builder.SharedClient, Builder.GuestChannel);
            Assert.That(pad != null && touch != null && guest != null, Is.True);
            RunFor(1.5);
            Assert.That(_channels.TryGetChannel(Builder.PadChannel, out ControlChannel padChannel), Is.True);
            Assert.That(padChannel.LiveCount, Is.GreaterThan(0), "the scripted fingers play the pad");
            Assert.That(_hub.Streams.Count, Is.Zero, "nothing sent: no route reads the pad");
            LinkShareStatus status = One<LinkShareStatus>();
            status.Refresh();
            Assert.That(status.Text, Does.Contain("not wanted"));
        }

        [Test]
        public void SharedChannels_TheRouteBringsEachStrokeBackBesideItself()
        {
            Open(Builder.SharedChannels);
            UseScriptedHub();
            Step(4);
            ScriptedHub.Feed pad = _hub.FindChannel(Builder.SharedClient, Builder.PadChannel);
            ScriptedHub.Feed guest = _hub.FindChannel(Builder.SharedClient, Builder.GuestChannel);
            _hub.AddRoute(pad, guest, name: Builder.BackRoute);
            RunFor(1.5);
            Assert.That(_channels.TryGetChannel(Builder.PadChannel, out ControlChannel padChannel), Is.True);
            Assert.That(_channels.TryGetChannel(Builder.GuestChannel, out ControlChannel guestChannel), Is.True);
            Assert.That(padChannel.LiveCount, Is.EqualTo(2), "two scripted fingers down");
            Assert.That(guestChannel.LiveCount, Is.EqualTo(2), "each came back");

            LinkStreamDot[] echoes = All<LinkStreamDot>().Where(d => d.isActiveAndEnabled && d.name.StartsWith("Echo Dot")).ToArray();
            LinkStreamDot[] dots = All<LinkStreamDot>().Where(d => d.isActiveAndEnabled && d.name.StartsWith("Pad Dot")).ToArray();
            Assert.That((echoes.Length, dots.Length), Is.EqualTo((2, 2)));
            foreach (LinkStreamDot echo in echoes)
            {
                Vector3 back = echo.transform.position - Builder.EchoOffset;
                float nearest = dots.Min(d => Vector3.Distance(d.transform.position, back));
                Assert.That(nearest, Is.LessThan(0.15f), "beside the stroke it copies, a frame or two behind");
                Assert.That(echo.AgeAtBegin, Is.InRange(0f, 0.1f), "its age when it came back");
            }
            LinkShareStatus status = One<LinkShareStatus>();
            status.Refresh();
            Assert.That(status.Text, Does.Contain("wanted at 100/s").And.Contain("the hub wrote 2 streams"));
            RunFor(5.0);
            Assert.That(guestChannel.LiveCount, Is.EqualTo(padChannel.LiveCount), "every end came back too");
            Capture(One<Camera>(), "Phase3 2 Shared Channels");
        }

        [Test]
        public void SharedChannels_TheTouchVolumeIsShared()
        {
            Open(Builder.SharedChannels);
            UseScriptedHub();
            Step(4);
            ScriptedHub.Feed touch = _hub.FindChannel(Builder.SharedClient, Builder.TouchChannel);
            _hub.DemandAll(touch, 30);
            Assert.That(_channels.TryGetChannel(Builder.TouchChannel, out ControlChannel touchChannel), Is.True);
            int most = 0;
            for (int i = 0; i < 600; i++)
            {
                Step();
                most = Mathf.Max(most, touchChannel.LiveCount);
            }
            Assert.That(most, Is.GreaterThan(0), "the actors cross the volume");
            Assert.That(_hub.Streams.Any(s => s.Feed == touch.Id), Is.True, "touches sent when wanted");
            LinkStreamDot[] dots = All<LinkStreamDot>().Where(d => d.name.StartsWith("Touch Dot")).ToArray();
            Assert.That(dots.Length, Is.GreaterThan(0), "touches drawn");
        }
        // ------------------------------------------------------------------ 3 Loopback Mapping

        private static int IndexOf(ChannelSchema schema, string field)
        {
            for (int i = 0; i < schema.FieldCount; i++)
                if (schema.Fields[i].Name == field)
                    return i;
            throw new System.ArgumentException($"no field {field} in {schema.Name}");
        }

        private static float[] Values(LinkStreamRecord r, int index)
        {
            foreach (LinkStreamField f in r.Fields)
                if (f.Index == index)
                    return f.Values;
            return null;
        }

        /// <summary>
        /// The mapping of the scene's session at a begin, as a function for the scripted hub (the
        /// hub's own engine runs the session itself in link-channels' scene_sessions tests): where
        /// is the point, size and tint remaps of the speed, level a curve (a square root) of the
        /// impulse. Sets are dropped: the age that shrinks a glow is the hub's to work out.
        /// </summary>
        public static System.Func<LinkStreamRecord, LinkStreamRecord> LoopbackMap()
        {
            Assert.That(ChannelSchemas.TryGet(ChannelSchemas.CollisionName, out ChannelSchema from), Is.True);
            ChannelSchema to = LinkGlowSchema.Schema;
            int point = IndexOf(from, ChannelSchemas.CollisionFields.Point);
            int speed = IndexOf(from, ChannelSchemas.CollisionFields.ApproachSpeed);
            int impulse = IndexOf(from, ChannelSchemas.CollisionFields.Impulse);
            byte where = (byte)IndexOf(to, LinkGlowSchema.Fields.Where), tint = (byte)IndexOf(to, LinkGlowSchema.Fields.Tint);
            byte level = (byte)IndexOf(to, LinkGlowSchema.Fields.Level), size = (byte)IndexOf(to, LinkGlowSchema.Fields.Size);
            return r =>
            {
                if (r.Kind == LinkStreamKind.Set) return null;
                LinkStreamRecord o = new() { Kind = r.Kind, Stream = r.Stream, Offset = r.Offset, Reason = r.Reason };
                if (r.Kind != LinkStreamKind.Begin) return o;
                float t = Mathf.Clamp01((Values(r, speed)?[0] ?? 0f) / 6f);
                float i = Mathf.Clamp01((Values(r, impulse)?[0] ?? 0f) / 2f);
                o.Fields.Add(new LinkStreamField { Index = where, Values = (float[])(Values(r, point) ?? new float[3]).Clone() });
                o.Fields.Add(new LinkStreamField { Index = tint, Values = new[] { 0.25f + 0.75f * t, 0.55f, 1f - 0.75f * t, 1f } });
                o.Fields.Add(new LinkStreamField { Index = level, Values = new[] { 0.15f + Mathf.Sqrt(i) * 0.85f } });
                o.Fields.Add(new LinkStreamField { Index = size, Values = new[] { 0.08f + 0.72f * t } });
                return o;
            };
        }

        /// <summary>A strike written into the scene's strike channel by hand: Edit Mode runs no physics.</summary>
        private StreamId Strike(ControlChannel strike, Vector3 point, float speed, float impulse)
        {
            ChannelWriter writer = strike.CreateWriter(this);
            StreamId id = writer.Begin();
            ChannelSchema schema = strike.Schema;
            Assert.That(schema.TryGetHandle(ChannelSchemas.CollisionFields.Point, out ChannelFieldHandle p), Is.True);
            Assert.That(schema.TryGetHandle(ChannelSchemas.CollisionFields.ApproachSpeed, out ChannelFieldHandle v), Is.True);
            Assert.That(schema.TryGetHandle(ChannelSchemas.CollisionFields.Impulse, out ChannelFieldHandle i), Is.True);
            writer.Set(id, p, point);
            writer.Set(id, v, speed);
            writer.Set(id, i, impulse);
            return id;
        }

        [Test]
        public void LoopbackMapping_TheRouteDrawsEachStrikeAsAGlow()
        {
            Open(Builder.LoopbackMapping);
            UseScriptedHub();
            Step(4);
            LinkChannelShares shares = One<LinkChannelShares>();
            Assert.That(shares.Problem, Is.Null);
            ScriptedHub.Feed strike = _hub.FindChannel(Builder.LoopbackClient, Builder.StrikeChannel);
            ScriptedHub.Feed glow = _hub.FindChannel(Builder.LoopbackClient, Builder.GlowChannel);
            Assert.That(strike != null && glow != null, Is.True, "both shared");
            Assert.That(strike.Channel.Schema, Is.EqualTo(ChannelSchemas.CollisionName));
            Assert.That(glow.Channel.Schema, Is.EqualTo(LinkGlowSchema.Name));
            Assert.That(_channels.TryGetChannel(Builder.StrikeChannel, out ControlChannel strikes), Is.True);
            Assert.That(_channels.TryGetChannel(Builder.GlowChannel, out ControlChannel glows), Is.True);

            StreamId first = Strike(strikes, new Vector3(-0.6f, 0f, 0.3f), 5.4f, 1.8f);
            Step(3);
            Assert.That(_hub.Streams.Count, Is.Zero, "nothing sent: no route reads the strikes");
            Assert.That(glows.LiveCount, Is.Zero);

            _hub.AddRoute(strike, glow, LoopbackMap(), Builder.LoopRoute);
            StreamId second = Strike(strikes, new Vector3(0.7f, 0f, -0.2f), 1.5f, 0.2f);
            StreamId third = Strike(strikes, new Vector3(0.1f, 0f, 0.5f), 3f, 0.5f);
            RunFor(0.2);
            Assert.That(glows.LiveCount, Is.EqualTo(3), "each strike a glow, the one live before the route too: a demand begins the streams already live");
            LinkGlowDot[] dots = All<LinkGlowDot>().Where(d => d.isActiveAndEnabled).OrderBy(d => d.Size).ToArray();
            Assert.That(dots.Length, Is.EqualTo(3));
            LinkGlowDot slow = dots[0], fast = dots[1];
            Assert.That(dots[2].Size, Is.EqualTo(0.728f).Within(1e-4f), "0.08 + 5.4/6 x 0.72");
            Assert.That(Vector3.Distance(slow.Where, new Vector3(0.7f, 0f, -0.2f)), Is.LessThan(1e-4f));
            Assert.That(slow.Size, Is.EqualTo(0.26f).Within(1e-4f), "0.08 + 1.5/6 x 0.72");
            Assert.That(fast.Size, Is.EqualTo(0.44f).Within(1e-4f), "0.08 + 3/6 x 0.72");
            Assert.That(fast.Level, Is.EqualTo(0.575f).Within(1e-4f), "0.15 + sqrt(0.5/2) x 0.85");
            Assert.That(slow.Tint.b, Is.GreaterThan(slow.Tint.r), "a slow ball cool");
            Assert.That(Vector3.Distance(slow.transform.position, slow.Where), Is.LessThan(0.01f), "drawn where it struck");
            Assert.That(slow.transform.localScale.x, Is.EqualTo(0.26f).Within(1e-4f), "as wide as its size");

            ChannelWriter writer = strikes.CreateWriter(this);
            writer.End(second);
            RunFor(0.2);
            Assert.That(glows.LiveCount, Is.EqualTo(2), "the end came back");
            Capture(One<Camera>(), "Phase3 3 Loopback Mapping");
            writer.End(first);
            writer.End(third);
            RunFor(1.5);
            Assert.That(glows.LiveCount, Is.Zero);
            LinkShareStatus status = One<LinkShareStatus>();
            status.Refresh();
            Assert.That(status.Text, Does.Contain("the hub wrote 3 streams"));
        }

        // ------------------------------------------------------------------ 5 Touch To MPE and 6 Strikes To Notes

        /// <summary>The pitches of the streams in flight in a pitched channel.</summary>
        private static float[] PitchesOf(ControlChannel pitched)
        {
            ChannelFieldHandle h = pitched.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch);
            return pitched.ActiveStrands.ToArray().Select(s => pitched.View(s).GetFloat(h)).ToArray();
        }

        private LinkSoundingKeys Sounding(string name) => All<LinkSoundingKeys>().Single(s => s.name == name);

        [Test]
        public void TouchToMpe_FingersAndPadsSendThePitchesOfWhatTheyTouch()
        {
            Open(Builder.TouchToMpe);
            UseScriptedHub();
            Step(4);
            Assert.That(One<LinkChannelShares>().Problem, Is.Null);
            ScriptedHub.Feed keys = _hub.FindChannel(Builder.TouchClient, Builder.KeysChannel);
            ScriptedHub.Feed pads = _hub.FindChannel(Builder.TouchClient, Builder.PadsChannel);
            Assert.That(keys != null && pads != null, Is.True, "keys and pads shared");
            Assert.That(keys.Channel.Schema, Is.EqualTo(ChannelSchemas.PitchedTouchName));
            Assert.That(pads.Channel.Schema, Is.EqualTo(ChannelSchemas.PitchedPointerName));
            Assert.That(All<TouchSource>().Length, Is.EqualTo(Builder.KeyPitches.Length));
            Assert.That(All<PointerChannelSource>().Length, Is.EqualTo(Builder.PadPitches.Length));
            Assert.That(All<PointerChannelSource>().All(s => s.GetComponent<Collider>() != null), Is.True, "each pad keeps its collider");
            _hub.DemandAll(keys, 30);
            _hub.DemandAll(pads, 30);
            Assert.That(_channels.TryGetChannel(Builder.KeysChannel, out ControlChannel keyChannel), Is.True);
            Assert.That(_channels.TryGetChannel(Builder.PadsChannel, out ControlChannel padChannel), Is.True);
            HashSet<float> keyPitches = new(), padPitches = new();
            for (int i = 0; i < 600; i++)
            {
                Step();
                foreach (float p in PitchesOf(keyChannel)) keyPitches.Add(p);
                foreach (float p in PitchesOf(padChannel)) padPitches.Add(p);
            }
            int[] pressed = Builder.Fingers.Select(f => Builder.KeyPitches[f.key]).ToArray();
            Assert.That(keyPitches, Is.EquivalentTo(pressed.Select(k => (float)k)), "each finger plays the pitch of the key it presses, and no other");
            Assert.That(padPitches, Is.EquivalentTo(new[] { (float)Builder.PadPitches[1], Builder.PadPitches[3] }), "the scripted strokes play the pads they press");
            Assert.That(All<TouchSource>().Sum(o => o.Defaulted) + All<PointerChannelSource>().Sum(o => o.Defaulted), Is.Zero, "every target has its pitch");
            Assert.That(_hub.Streams.Any(s => s.Feed == keys.Id) && _hub.Streams.Any(s => s.Feed == pads.Id), Is.True, "both sent when wanted");
        }

        [Test]
        public void TouchToMpe_KeysAndPadsLightAsTheHubSoundsThem()
        {
            Open(Builder.TouchToMpe);
            UseScriptedHub();
            Step(4);
            LinkSoundingKeys keysLit = Sounding("Sounding"), padsLit = Sounding("Sounding Pads");
            Assert.That(keysLit.Text, Does.Contain($"no note output '{Builder.TouchOutput}'"), "before the session is loaded");
            ScriptedHub.ListedNoteOutput output = _hub.AddNoteOutput(Builder.TouchOutput, Builder.NotesPort);
            output.Keys.AddRange(new[] { 67, 60, 51 });
            Step(4);
            Assert.That((keysLit.LitCount, padsLit.LitCount), Is.EqualTo((2, 1)));
            Assert.That(keysLit.IsLit(0) && keysLit.IsLit(4) && !keysLit.IsLit(2), Is.True, "C4 and G4");
            Assert.That(padsLit.IsLit(1), Is.True, "D#3");
            Assert.That(keysLit.Text, Does.Contain($"'{Builder.TouchOutput}' plays MPE on {Builder.NotesPort}, 3 sounding: D#3 C4 G4"));
            Capture(One<Camera>(), "Phase3 5 Touch To MPE");
            output.Keys.Clear();
            output.Bound = false;
            output.Errors = "missing-port: 'Link Notes': no output port of that name";
            Step(4);
            Assert.That((keysLit.LitCount, padsLit.LitCount), Is.EqualTo((0, 0)));
            Assert.That(keysLit.Text, Does.Contain("missing-port"));
            VisualElement root = PanelRoot(One<LinkHubPanel>());
            One<LinkHubPanel>().Refresh();
            Assert.That(root.Q("notes").childCount, Is.EqualTo(1), "the panel lists the output");
        }

        [Test]
        public void StrikesToNotes_AStrikeCarriesThePitchOfItsBar()
        {
            Open(Builder.StrikesToNotes);
            UseScriptedHub();
            Step(4);
            ScriptedHub.Feed strikes = _hub.FindChannel(Builder.StrikesClient, Builder.BarsChannel);
            Assert.That(strikes, Is.Not.Null);
            Assert.That(strikes.Channel.Schema, Is.EqualTo(ChannelSchemas.PitchedCollisionName));
            _hub.DemandAll(strikes, 30);
            CollisionChannelSource[] bars = All<CollisionChannelSource>().OrderBy(b => b.transform.position.x).ToArray();
            Assert.That(bars.Length, Is.EqualTo(Builder.BarPitches.Length));
            Assert.That(bars.All(b => b.GetComponent<Collider>() != null), Is.True, "each bar keeps its collider");
            Assert.That(_channels.TryGetChannel(Builder.BarsChannel, out ControlChannel pitched), Is.True);

            // Edit Mode runs no physics: a strike on the bar of E5 written by hand, as its source writes it.
            ChannelWriter writer = pitched.CreateWriter(this);
            StreamId id = writer.Begin();
            Assert.That(pitched.Schema.TryGetHandle(ChannelSchemas.CollisionFields.Source, out ChannelFieldHandle source), Is.True);
            Assert.That(pitched.Schema.TryGetHandle(ChannelSchemas.CollisionFields.Momentum, out ChannelFieldHandle momentum), Is.True);
            writer.SetId(id, source, InteractionEndpoint.IdOf(bars[2]));
            writer.Set(id, momentum, 1.2f);
            Assert.That(ContactPitch.TryRead(bars[2], out float pitch), Is.True, "the bar has its pitch");
            writer.Set(id, pitched.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch), pitch);
            Step(3);
            Assert.That(PitchesOf(pitched), Is.EqualTo(new[] { (float)Builder.BarPitches[2] }), "E5");
            Assert.That(_hub.Streams.Any(s => s.Feed == strikes.Id), Is.True, "sent when wanted");

            ScriptedHub.ListedNoteOutput output = _hub.AddNoteOutput(Builder.StrikesOutput, Builder.NotesPort, "plain");
            output.Keys.Add(Builder.BarPitches[2]);
            Step(4);
            LinkSoundingKeys lit = Sounding("Sounding");
            Assert.That(lit.LitCount, Is.EqualTo(1));
            Assert.That(lit.IsLit(2), Is.True);
            Assert.That(lit.Text, Does.Contain($"'{Builder.StrikesOutput}' plays MIDI on {Builder.NotesPort}, 1 sounding: E5"));
            Capture(One<Camera>(), "Phase3 6 Strikes To Notes");
            writer.End(id);
            Step(3);
            Assert.That(pitched.LiveCount, Is.Zero);
        }

        // ------------------------------------------------------------------ 4 Two Clients

        private ControlChannelHub SideHub(string client) => _hubs.Single(h => h.name == client);

        [Test]
        public void TwoClients_EachPadComesBackOnTheOtherSide()
        {
            Open(Builder.TwoClients);
            UseScriptedHub();
            Assert.That(_connections.Select(c => c.ClientName), Is.EquivalentTo(new[] { Builder.LeftClient, Builder.RightClient }));
            Assert.That(_hubs.Length, Is.EqualTo(2), "a channel hub each");
            Step(4);
            foreach (LinkConnection c in _connections) Assert.That(c.Client.IsConnected, Is.True, c.ClientName);
            ScriptedHub.Feed leftPad = _hub.FindChannel(Builder.LeftClient, Builder.PadChannel);
            ScriptedHub.Feed rightPad = _hub.FindChannel(Builder.RightClient, Builder.PadChannel);
            ScriptedHub.Feed leftGuest = _hub.FindChannel(Builder.LeftClient, Builder.GuestChannel);
            ScriptedHub.Feed rightGuest = _hub.FindChannel(Builder.RightClient, Builder.GuestChannel);
            Assert.That(leftPad != null && rightPad != null && leftGuest != null && rightGuest != null, Is.True, "each shares its own");
            _hub.AddRoute(leftPad, rightGuest, name: Builder.LeftToRight);
            _hub.AddRoute(rightPad, leftGuest, name: Builder.RightToLeft);
            RunFor(1.5);

            ControlChannelHub left = SideHub(Builder.LeftClient), right = SideHub(Builder.RightClient);
            Assert.That(left.TryGetChannel(Builder.PadChannel, out ControlChannel lp), Is.True);
            Assert.That(left.TryGetChannel(Builder.GuestChannel, out ControlChannel lg), Is.True);
            Assert.That(right.TryGetChannel(Builder.PadChannel, out ControlChannel rp), Is.True);
            Assert.That(right.TryGetChannel(Builder.GuestChannel, out ControlChannel rg), Is.True);
            Assert.That((lp.LiveCount, rp.LiveCount), Is.EqualTo((2, 2)), "two scripted fingers on each pad");
            Assert.That((rg.LiveCount, lg.LiveCount), Is.EqualTo((2, 2)), "each came back on the other side");

            // Right's guests are Left's strokes, drawn on the echo pad in front of Right.
            Vector3 shift = Builder.RightPadCentre + Builder.EchoForward - Builder.LeftPadCentre;
            LinkStreamDot[] echoes = right.GetComponentsInChildren<LinkStreamDot>().Where(d => d.name.StartsWith(Builder.RightClient + " Echo Dot")).ToArray();
            LinkStreamDot[] strokes = left.GetComponentsInChildren<LinkStreamDot>().Where(d => d.name.StartsWith(Builder.LeftClient + " Pad Dot")).ToArray();
            Assert.That((echoes.Length, strokes.Length), Is.EqualTo((2, 2)));
            foreach (LinkStreamDot echo in echoes)
            {
                Vector3 back = echo.transform.position - shift;
                Assert.That(strokes.Min(d => Vector3.Distance(d.transform.position, back)), Is.LessThan(0.15f), "beside the stroke it copies");
            }
            Capture(One<Camera>(), "Phase3 4 Two Clients");

            // Right goes: the strokes it sent to Left end, and the panel lists Left alone.
            LinkConnection rightConnection = _connections.Single(c => c.ClientName == Builder.RightClient);
            rightConnection.enabled = false;
            RunFor(0.5);
            Assert.That(lg.LiveCount, Is.Zero, "its streams ended, source lost");
            Assert.That(rg.LiveCount, Is.Zero, "and nothing more reached it");
            LinkHubDirectory directory = One<LinkHubDirectory>();
            Assert.That(directory.Peers.Select(p => p.Name), Is.EquivalentTo(new[] { Builder.LeftClient }));
        }

        // ------------------------------------------------------------------ 7 Channel Latency

        [Test]
        public void ChannelLatency_TheRowsShowTheRouteBackAndTheHubsDelay()
        {
            Open(Builder.ChannelLatency);
            UseScriptedHub();
            Step(4);
            LinkChannelLatencyView view = One<LinkChannelLatencyView>();
            view.Refresh();
            Assert.That(view.ValueText(1), Does.Contain("load the session"), "nothing back before the route");
            Assert.That(view.ValueText(3), Does.Contain($"no note output '{Builder.LatencyOutput}'"));

            ScriptedHub.Feed pad = _hub.FindChannel(Builder.LatencyClient, Builder.PadChannel);
            ScriptedHub.Feed echo = _hub.FindChannel(Builder.LatencyClient, Builder.EchoChannel);
            _hub.AddRoute(pad, echo, name: Builder.BackRoute);
            ScriptedHub.ListedNoteOutput notes = _hub.AddNoteOutput(Builder.LatencyOutput, Builder.NotesPort, "plain");
            (notes.DelayCount, notes.DelayMedian, notes.DelayP99, notes.DelayWorst) = (12, 180, 400, 520);
            RunFor(1.5);
            view.Refresh();
            Assert.That(_channels.TryGetChannel(Builder.EchoChannel, out ControlChannel echoChannel), Is.True);
            Assert.That(echoChannel.LiveCount, Is.EqualTo(2), "the two scripted fingers down came back");
            LinkDelaySummary arrival = view.Shown(1), applied = view.Shown(2), hub = view.Shown(3);
            Assert.That((arrival.Count, applied.Count), Is.EqualTo((2, 2)), "a sample each stream that came back");
            Assert.That(arrival.Worst, Is.InRange(0, 100_000));
            Assert.That(applied.Median, Is.GreaterThanOrEqualTo(arrival.Median), "applied after it arrived");
            Assert.That((hub.Count, hub.Median, hub.P99, hub.Worst), Is.EqualTo((12, 180L, 400L, 520L)), "the hub's own figure, from hub/state");
            Assert.That(view.ValueText(3), Does.StartWith("0.180 ms median, 0.400 p99, 0.520 worst (12)"));
            Capture(One<Camera>(), "Phase3 7 Channel Latency");
        }
    }
}
