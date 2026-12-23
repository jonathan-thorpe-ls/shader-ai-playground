using System.Linq;
using NUnit.Framework;
using Sonosthesia.Link.UI;
using Sonosthesia.Midi;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Tests
{
    /// <summary>The panel and the objects of the hub (plan §5.5), against the scripted hub's <c>hub/state</c>.</summary>
    public class LinkHubUITests
    {
        public const string Document = "Packages/com.sonosthesia.link/Runtime/UI/LinkHubPanel.uxml";

        private GameObject _root, _template;
        private ManualMidiClock _clock;
        private ScriptedHub _hub;
        private LinkConnection _connection;
        private LinkHubDirectory _directory;
        private double _time;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualMidiClock(0);
            _hub = new ScriptedHub(_clock, "Studio Hub") { PublishesHubState = true, SessionName = "Evening" };
            _root = new GameObject("Hub UI rig");
            _root.SetActive(false);
            _connection = _root.AddComponent<LinkConnection>();
            _connection.LocalClock = _clock;
            _connection.PumpedTransports = _hub;
            _connection.ClientName = "Scene";
            _connection.ConnectInEditMode = true;
            _directory = _root.AddComponent<LinkHubDirectory>();
            _root.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            if (_template != null) Object.DestroyImmediate(_template);
        }

        private void Frames(int count, System.Action each = null)
        {
            for (int i = 0; i < count; i++)
            {
                _time += 1.0 / 60.0;
                _clock.Now = MidiTime.FromSeconds(_time);
                _connection.Tick();
                _hub.Pump();
                each?.Invoke();
            }
        }

        private void Connected()
        {
            Frames(4);
            Assert.That(_connection.Client.State, Is.EqualTo(LinkConnectionState.Connected), _connection.Client.LastProblem);
            Assert.That(_directory.IsCurrent, Is.True);
        }

        private LinkHubPanel Panel()
        {
            GameObject o = new("Panel");
            o.transform.SetParent(_root.transform, false);
            LinkHubPanel panel = o.AddComponent<LinkHubPanel>();
            VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Document);
            Assert.That(tree, Is.Not.Null, Document);
            panel.Bind(tree.CloneTree());
            return panel;
        }

        private static string[] Texts(VisualElement e) => e.Query<Label>().ToList().Select(l => l.text).ToArray();

        [Test]
        public void ThePanelShowsTheHubPeersAndRoutes()
        {
            LinkHubPanel panel = Panel();
            Assert.That(panel.Root.Q<Label>("hub-name").text, Does.StartWith("Looking for a hub").Or.StartWith("Connected"));
            Connected();
            ScriptedHub.ListedPeer live = _hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11");
            live.Channels.Add(("macros", LinkAccess.Readable, "lights"));
            _connection.Client.ShareChannel("pad", LinkChannelTests.Pad());
            _connection.Client.ShareChannel("guest", LinkChannelTests.Pad(LinkAccess.Writable));
            Frames(3);
            _hub.AddRoute(_hub.FindChannel("Scene", "pad"), _hub.FindChannel("Scene", "guest"), name: "back");
            Frames(3);
            panel.Refresh();

            Assert.That(panel.Root.Q<Label>("hub-name").text, Is.EqualTo("Studio Hub"));
            Assert.That(panel.Root.Q<Label>("hub-detail").text, Does.Contain("session Evening").And.Contain("2 peers"));
            VisualElement peers = panel.Root.Q("peers");
            Assert.That(peers.childCount, Is.EqualTo(2));
            Assert.That(peers[0].ClassListContains("link-row--self"), Is.True);
            Assert.That(Texts(peers[0]), Does.Contain("this scene").And.Contain("pad · r · pad · wanted 100/s"));
            Assert.That(Texts(peers[1]), Does.Contain("Live").And.Contain("workstation"));
            VisualElement routes = panel.Root.Q("routes");
            Assert.That(routes.childCount, Is.EqualTo(1));
            Assert.That(Texts(routes[0]), Does.Contain("back").And.Contain("bound").And.Contain("Scene/pad  →  Scene/guest"));
            Assert.That(panel.Root.Q("notes").style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void ThePanelIsMadeAgainOnlyWhenTheHubChanges()
        {
            LinkHubPanel panel = Panel();
            Connected();
            panel.Refresh();
            int rebuilds = panel.Rebuilds;
            Frames(30, panel.Refresh);
            Assert.That(panel.Rebuilds, Is.EqualTo(rebuilds), "nothing changed");
            // The scene's side only: the scripted hub makes its whole tree again at each pump, to
            // diff it, and sends nothing when nothing changed.
            long client = AllocationProbe.SteadyAllocation(() => Quiet(null), 5);
            System.Action refresh = panel.Refresh; // made once: a method group made a delegate each window
            long withPanel = AllocationProbe.SteadyAllocation(() => Quiet(refresh), 5);
            Assert.That((client, withPanel), Is.EqualTo((0L, 0L)), "a frame where nothing changes allocates nothing in the scene (client, client and panel)");
            _hub.AddListedPeer("Godot", LinkPeerKind.Engine, "Godot 4");
            Frames(3, panel.Refresh);
            Assert.That(panel.Rebuilds, Is.EqualTo(rebuilds + 1));
            Assert.That(panel.Root.Q("peers").childCount, Is.EqualTo(2));
        }

        /// <summary>
        /// Twenty frames of the client alone, and what is given, 5 ms apart: a window of 100 ms,
        /// so that most windows hold no ping (one each 250 ms), which the scripted hub's inbox
        /// copies. The smallest of five windows is kept.
        /// </summary>
        private void Quiet(System.Action each)
        {
            for (int i = 0; i < 20; i++)
            {
                _time += 0.005;
                _clock.Now = MidiTime.FromSeconds(_time);
                _connection.Client.Update();
                each?.Invoke();
            }
        }

        private LinkPeerMarker Template()
        {
            _template = new GameObject("Peer template");
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.transform.SetParent(_template.transform, false);
            GameObject text = new("Label");
            text.transform.SetParent(_template.transform, false);
            TextMesh label = text.AddComponent<TextMesh>();
            GameObject mark = new("Self");
            mark.transform.SetParent(_template.transform, false);
            GameObject channels = new("Channels");
            channels.transform.SetParent(_template.transform, false);
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chip.transform.SetParent(_template.transform, false);
            chip.SetActive(false);
            LinkPeerMarker marker = _template.AddComponent<LinkPeerMarker>();
            marker.Configure(body.GetComponent<Renderer>(), label, mark, channels.transform, chip.GetComponent<Renderer>());
            return marker;
        }

        [Test]
        public void TheObjectsFollowThePeersAndTheirRoutes()
        {
            GameObject o = new("Objects");
            o.transform.SetParent(_root.transform, false);
            LinkPeerObjects objects = o.AddComponent<LinkPeerObjects>();
            objects.Configure(_directory, Template(), null, null, LinkPeerObjects.Layout.Row, 1.5f);
            Connected();
            _connection.Client.ShareChannel("pad", LinkChannelTests.Pad());
            _connection.Client.ShareChannel("guest", LinkChannelTests.Pad(LinkAccess.Writable));
            ScriptedHub.ListedPeer live = _hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11");
            Frames(3);
            objects.Refresh();
            Assert.That(objects.MarkerCount, Is.EqualTo(2));
            LinkPeerMarker self = objects.MarkerOf(_connection.Client.PeerId);
            Assert.That((self.PeerName, self.IsSelf, self.ChannelCount), Is.EqualTo(("Scene", true, 2)));
            Assert.That(self.Label.text, Does.StartWith("Scene"));
            Assert.That(objects.LineCount, Is.Zero);

            ScriptedHub.Route r = _hub.AddRoute(_hub.FindChannel("Scene", "pad"), _hub.FindChannel("Scene", "guest"), name: "back");
            Frames(3);
            objects.Refresh();
            Assert.That(objects.LineCount, Is.EqualTo(1), "a loop back to the same peer");
            int rebuilds = objects.Rebuilds;
            Frames(10, objects.Refresh);
            Assert.That(objects.Rebuilds, Is.EqualTo(rebuilds));

            _hub.RemoveRoute(r);
            _hub.RemoveListedPeer(live);
            Frames(3);
            objects.Refresh();
            Assert.That((objects.MarkerCount, objects.LineCount), Is.EqualTo((1, 0)));
        }
    }
}
