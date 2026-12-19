using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>The directory's model read from the scripted hub's <c>hub/state</c> (plan §5.5).</summary>
    public class LinkHubViewTests
    {
        private ManualMidiClock _clock;
        private ScriptedHub _hub;
        private LinkClient _client;
        private LinkHubView _view;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualMidiClock(10_000_000);
            _hub = new ScriptedHub(_clock, "Studio Hub") { PublishesHubState = true, SessionName = "Evening" };
            _client = new LinkClient(new LinkClientSettings { Name = "Scene", Application = "Unity" }, _hub, _clock);
            _view = new LinkHubView(_client);
        }

        [TearDown]
        public void TearDown()
        {
            _view.Dispose();
            _client.Dispose();
        }

        private void Step(int times = 3)
        {
            for (int i = 0; i < times; i++)
            {
                _hub.Pump();
                _client.Update();
                _hub.Pump();
            }
        }

        private void Connect()
        {
            _client.SetDescription(new List<KeyValuePair<string, string>> { new("engine", "Unity"), new("engine.version", "6000.7.0f1"), new("mode", "editor"), new("platform", "OSXEditor") });
            _client.ConnectTo(new LinkHubAddress("scripted"));
            Step();
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
        }

        [Test]
        public void TheHubAndThisClientAreListed()
        {
            Connect();
            Assert.That(_view.IsCurrent, Is.True);
            Assert.That(_view.HubName, Is.EqualTo("Studio Hub"));
            Assert.That(_view.Version, Is.EqualTo("0.2"));
            Assert.That(_view.Session, Is.EqualTo("Evening"));
            LinkPeerInfo self = _view.Self;
            Assert.That(self, Is.Not.Null);
            Assert.That(self.IsSelf, Is.True);
            Assert.That((self.Name, self.Kind, self.Application), Is.EqualTo(("Scene", "engine", "Unity")));
            Assert.That(self.AboutOf("mode"), Is.EqualTo("editor"));
            Assert.That(self.Summary, Does.Contain("Unity 6000.7.0f1").And.Contain("editor"));
        }

        [Test]
        public void PeersComeAndGoWithTheirChannels()
        {
            Connect();
            ScriptedHub.ListedPeer live = _hub.AddListedPeer("Live", LinkPeerKind.Workstation, "Ableton Live 11");
            live.About.Add(new("product", "Ableton Live"));
            live.Channels.Add(("macros", LinkAccess.Readable, "lights"));
            LinkChannelFeed pad = _client.ShareChannel("pad", LinkChannelTests.Pad((byte)(LinkAccess.Readable | LinkAccess.Writable)));
            Step();
            Assert.That(_view.Peers.Select(p => p.Name), Is.EqualTo(new[] { "Scene", "Live" }));
            LinkPeerInfo w = _view.FindPeer("Live");
            Assert.That(w.Kind, Is.EqualTo("workstation"));
            Assert.That(w.KindCode, Is.EqualTo(LinkPeerKind.Workstation));
            Assert.That(w.Channels.Single().Name, Is.EqualTo("macros"));
            LinkChannelInfo mine = _view.Self.Channels.Single();
            Assert.That((mine.Name, mine.Access, mine.Schema, mine.Readable, mine.Writable), Is.EqualTo(("pad", "rw", "pad", true, true)));
            Assert.That(mine.Wanted, Is.False);
            _hub.DemandAll(_hub.FindChannel("Scene", "pad"), 40);
            Step();
            mine = _view.Self.Channels.Single();
            Assert.That((mine.Wanted, mine.Rate), Is.EqualTo((true, 40)));
            pad.Dispose();
            _hub.RemoveListedPeer(live);
            Step();
            Assert.That(_view.Peers.Select(p => p.Name), Is.EqualTo(new[] { "Scene" }));
            Assert.That(_view.Self.Channels, Is.Empty);
        }

        [Test]
        public void RoutesShowTheirEndsAndWhetherTheyAreBound()
        {
            Connect();
            _client.ShareChannel("pad", LinkChannelTests.Pad());
            _client.ShareChannel("guest", LinkChannelTests.Pad(LinkAccess.Writable));
            Step();
            ScriptedHub.Route r = _hub.AddRoute(_hub.FindChannel("Scene", "pad"), _hub.FindChannel("Scene", "guest"), name: "back");
            Step();
            LinkRouteInfo route = _view.Routes.Single();
            Assert.That((route.Name, route.From, route.To, route.On, route.Bound, route.Errors), Is.EqualTo(("back", "Scene/pad", "Scene/guest", true, true, "")));
            Assert.That((route.FromOwner, route.FromChannel), Is.EqualTo(("Scene", "pad")));
            _hub.RemoveRoute(r);
            Step();
            Assert.That(_view.Routes, Is.Empty);
        }

        [Test]
        public void NothingIsMadeAgainWhileNothingChanges()
        {
            Connect();
            int revision = _view.Revision;
            Step(10);
            Assert.That(_view.Revision, Is.EqualTo(revision));
            _client.SetDescription(new List<KeyValuePair<string, string>> { new("engine", "Unity"), new("mode", "play mode") });
            Step();
            Assert.That(_view.Revision, Is.GreaterThan(revision));
            Assert.That(_view.Self.AboutOf("mode"), Is.EqualTo("play mode"));
            Assert.That(_view.Self.AboutOf("platform"), Is.Empty, "a pair gone is gone");
        }

        [Test]
        public void AReconnectionListsTheClientAgain()
        {
            Connect();
            uint first = _client.PeerId;
            _hub.DropAll();
            Step();
            _clock.Advance(10);
            Step(6);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected));
            Assert.That(_client.PeerId, Is.Not.EqualTo(first));
            Assert.That(_view.Self, Is.Not.Null);
            Assert.That(_view.Peers.Count(p => p.Name == "Scene"), Is.EqualTo(1), "the first peer left the tree");
        }
    }
}
