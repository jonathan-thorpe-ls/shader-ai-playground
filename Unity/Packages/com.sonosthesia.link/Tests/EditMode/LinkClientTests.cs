using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>The client against the scripted hub over a transport in memory (plan §5.7).</summary>
    public class LinkClientTests
    {
        private ManualMidiClock _clock;
        private ScriptedHub _hub;
        private LinkClient _client;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualMidiClock(10_000_000);
            _hub = new ScriptedHub(_clock);
            _client = new LinkClient(new LinkClientSettings { Name = "Test" }, _hub, _clock);
        }

        [TearDown]
        public void TearDown() => _client.Dispose();

        /// <summary>Pumps the hub and moves the client on, a few times, as frames would.</summary>
        private void Step(int times = 3, double seconds = 0.0)
        {
            for (int i = 0; i < times; i++)
            {
                _hub.Pump();
                _client.Update();
                _hub.Pump();
                if (seconds > 0) _clock.Advance(seconds);
            }
        }

        private void Connect()
        {
            _client.ConnectTo(new LinkHubAddress("scripted"));
            Step();
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
        }

        private static int ReadAll(IMidiInput input, List<TimedMidiMessage> into)
        {
            Span<TimedMidiMessage> buffer = stackalloc TimedMidiMessage[64];
            int n = input.Read(buffer);
            for (int i = 0; i < n; i++) into.Add(buffer[i]);
            return n;
        }

        [Test]
        public void ConnectsWithHelloAndWelcome()
        {
            List<LinkConnectionState> states = new();
            _client.StateChanged += states.Add;
            Connect();
            Assert.That(states, Is.EqualTo(new[] { LinkConnectionState.Connecting, LinkConnectionState.Greeting, LinkConnectionState.Connected }));
            Assert.That(_client.HubName, Is.EqualTo("Scripted Hub"));
            Assert.That(_client.PeerId, Is.EqualTo(1));
            Assert.That(_hub.PeerNames(), Is.EqualTo(new[] { "Test" }));
            Assert.That(_client.HasOffset, Is.True, "the first ping is sent with the welcome");
            Assert.That(_client.Offset, Is.EqualTo(0), "same clock on both sides");
        }

        [Test]
        public void ReadsTheFeedList()
        {
            _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            _hub.AddFeed("midi/out/Synth", LinkFeedKind.Events, writable: true);
            Connect();
            List<LinkFeedEntry> feeds = new();
            _client.CopyFeeds(feeds);
            Assert.That(feeds.ConvertAll(f => f.Name), Is.EquivalentTo(new[] { "midi/in/Keys", "midi/out/Synth" }));
            Assert.That(_client.TryGetFeed("midi/out/Synth", out LinkFeedEntry e), Is.True);
            Assert.That(e.Flags & LinkFeedFlags.Writable, Is.Not.Zero);
        }

        [Test]
        public void ANoteFromTheHubArrivesWithItsTime()
        {
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/*");
            Connect();
            Step();
            Assert.That(input.IsBound, Is.True);
            _hub.PublishEvents(keys, _clock.Now - 2000, MidiMessage.NoteOn(0, 60, 100));
            Step(1);
            List<TimedMidiMessage> got = new();
            Assert.That(ReadAll(input, got), Is.EqualTo(1));
            Assert.That(got[0].Message.IsNoteStart, Is.True);
            Assert.That(got[0].Message.Key, Is.EqualTo(60));
            Assert.That(got[0].Time, Is.EqualTo(_clock.Now - 2000));
            Assert.That(input.Clock.Now, Is.EqualTo(_clock.Now));
            Assert.That(_client.ArrivalAges.Total, Is.EqualTo(1));
        }

        [Test]
        public void SubscribingBeforeTheFeedExistsBindsItLater()
        {
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/*");
            Connect();
            Assert.That(input.IsBound, Is.False);
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Late", LinkFeedKind.Events);
            Step();
            Assert.That(input.IsBound, Is.True);
            _hub.PublishEvents(keys, _clock.Now, MidiMessage.NoteOn(0, 64, 90));
            Step(1);
            Assert.That(ReadAll(input, new List<TimedMidiMessage>()), Is.EqualTo(1));
        }

        [Test]
        public void ThreeAndFourWordMessagesAndUtilityAreSkipped()
        {
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/Keys");
            Connect();
            Step();
            byte[] fixture = LinkFixtures.Bytes("events/mixed-and-skipped");
            fixture[2] = (byte)keys.Id;
            fixture[4] = 0;
            _hub.PublishRaw(keys, fixture);
            Step(1);
            List<TimedMidiMessage> got = new();
            Assert.That(ReadAll(input, got), Is.EqualTo(2), "real time and sysex");
            Assert.That(input.Skipped, Is.EqualTo(1));
            Assert.That(got[0].Message.Kind, Is.EqualTo(MidiMessageKind.SystemRealTime));
            Assert.That(got[1].Message.Kind, Is.EqualTo(MidiMessageKind.SysEx));
            Assert.That(got[1].Time, Is.EqualTo(2_000_020));
        }

        [Test]
        public void AGapInterruptsTheInput()
        {
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/Keys");
            Connect();
            Step();
            _hub.PublishEvents(keys, _clock.Now, MidiMessage.NoteOn(0, 60, 100));
            Step(1);
            long before = input.Interruptions;
            _hub.SkipSequence(keys);
            _hub.PublishEvents(keys, _clock.Now, MidiMessage.NoteOff(0, 60));
            Step(1);
            Assert.That(input.Interruptions, Is.EqualTo(before + 1));
            Assert.That(_client.Gaps, Is.EqualTo(1));
        }

        [Test]
        public void SwitchingOffARemovingTheFeedAndLosingTheConnectionInterrupt()
        {
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/Keys");
            Connect();
            Step();
            long n = input.Interruptions;
            _hub.Switch(keys, false);
            Step(1);
            Assert.That(input.Interruptions, Is.EqualTo(++n), "switched off");
            Assert.That(input.IsBound, Is.False);
            _hub.Switch(keys, true);
            Step(1);
            Assert.That(input.IsBound, Is.True);
            _hub.PublishEvents(keys, _clock.Now, MidiMessage.NoteOn(0, 60, 100));
            Step(1);
            Assert.That(input.Interruptions, Is.EqualTo(n), "the sequence starts again after a switch on");
            _hub.RemoveFeed(keys);
            Step(1);
            Assert.That(input.Interruptions, Is.EqualTo(++n), "removed");
            _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            Step();
            _hub.DropAll();
            Step(1);
            Assert.That(input.Interruptions, Is.EqualTo(++n), "connection lost");
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Waiting));
        }

        [Test]
        public void ReconnectsAndSubscribesAgain()
        {
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            LinkEventsFeed input = _client.SubscribeEvents("midi/in/Keys");
            Connect();
            _hub.DropAll();
            Step(1);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Waiting));
            Step(20, 0.1);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
            Assert.That(_client.Connections, Is.EqualTo(2));
            Assert.That(input.IsBound, Is.True);
            _hub.PublishEvents(keys, _clock.Now, MidiMessage.NoteOn(0, 61, 100));
            Step(1);
            Assert.That(ReadAll(input, new List<TimedMidiMessage>()), Is.EqualTo(1));
        }

        [Test]
        public void TheRetryDelayGrows()
        {
            _hub.RefuseWith = LinkRefuseReason.Full;
            _client.ConnectTo(new LinkHubAddress("scripted"));
            Step(1);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Waiting));
            Assert.That(_client.LastProblem, Does.Contain("refused by the test"));
            int hellos = _hub.Hellos;
            // 0.5 s, then 1 s, then 2 s: in 1.4 s only the first retry happens.
            for (int i = 0; i < 14; i++) Step(1, 0.1);
            Assert.That(_hub.Hellos, Is.EqualTo(hellos + 1));
            for (int i = 0; i < 10; i++) Step(1, 0.1);
            Assert.That(_hub.Hellos, Is.EqualTo(hellos + 2));
        }

        [Test]
        public void TheOffsetComesFromTheShortestRoundTrip()
        {
            ManualMidiClock hubClock = new(5_000_000);
            ScriptedHub hub = new(hubClock);
            using LinkClient client = new(new LinkClientSettings(), hub, _clock);
            client.ConnectTo(new LinkHubAddress("x"));
            for (int i = 0; i < 4; i++)
            {
                hub.Pump();
                client.Update();
            }
            Assert.That(client.IsConnected, Is.True);
            // Our clock is 10 s, the hub's 5 s, and no time passes in a round trip.
            Assert.That(client.Offset, Is.EqualTo(5_000_000));
            Assert.That(client.HubClock.Now, Is.EqualTo(5_000_000));
        }

        [Test]
        public void SendsMidiOnAWritableFeed()
        {
            ScriptedHub.Feed synth = _hub.AddFeed("midi/out/Synth", LinkFeedKind.Events, writable: true);
            LinkEventsOutput output = _client.OpenOutput("midi/out/Synth");
            output.Send(new TimedMidiMessage(0, MidiMessage.NoteOn(0, 60, 100)));
            Assert.That(output.Unsent, Is.EqualTo(1), "not connected yet");
            Connect();
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(0, 60, 100)));
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(1, 62, 100)));
            Assert.That(output.Sounding, Is.EqualTo(2));
            output.Silence();
            _hub.Pump();
            Assert.That(_hub.ReceivedEvents.Count, Is.EqualTo(4));
            Assert.That(_hub.ReceivedEvents[0].Feed, Is.EqualTo(synth.Id));
            Assert.That(_hub.ReceivedEvents[0].Message.Message.Key, Is.EqualTo(60));
            Assert.That(_hub.ReceivedEvents[2].Message.Message.IsNoteEnd, Is.True);
            Assert.That(_hub.ReceivedEvents.ConvertAll(e => e.Sequence), Is.EqualTo(new uint[] { 0, 1, 2, 3 }));
        }

        [Test]
        public void AnOutputNamedByAPatternSendsOnTheFirstWritableMatch()
        {
            _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            ScriptedHub.Feed first = _hub.AddFeed("midi/out/A", LinkFeedKind.Events, writable: true);
            _hub.AddFeed("midi/out/B", LinkFeedKind.Events, writable: true);
            LinkEventsOutput output = _client.OpenOutput("midi/out/*");
            Connect();
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(0, 60, 100)));
            _hub.Pump();
            Assert.That(output.FeedId, Is.EqualTo(first.Id));
            Assert.That(_hub.ReceivedEvents.Count, Is.EqualTo(1));
            Assert.That(_hub.ReceivedEvents[0].Feed, Is.EqualTo(first.Id));
            // The first goes: the next match takes over, from sequence 0.
            _hub.RemoveFeed(first);
            Step();
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOff(0, 60)));
            _hub.Pump();
            Assert.That(_hub.ReceivedEvents.Count, Is.EqualTo(2));
            Assert.That(_hub.ReceivedEvents[1].Feed, Is.EqualTo(_hub.FindFeed("midi/out/B").Id));
            Assert.That(_hub.ReceivedEvents[1].Sequence, Is.EqualTo(0u));
            // A pattern matches no input feed.
            LinkEventsOutput none = _client.OpenOutput("midi/in/*");
            none.Send(new TimedMidiMessage(none.Clock.Now, MidiMessage.NoteOn(0, 1, 1)));
            Assert.That(none.Unsent, Is.EqualTo(1));
        }

        [Test]
        public void AnOutputSwitchedOffSendsNothingUntilItIsOnAgain()
        {
            ScriptedHub.Feed synth = _hub.AddFeed("midi/out/Synth", LinkFeedKind.Events, writable: true);
            LinkEventsOutput output = _client.OpenOutput("midi/out/*");
            Connect();
            Assert.That(output.IsOpen, Is.True, "open before anything is sent");
            Assert.That(output.FeedId, Is.EqualTo(synth.Id));
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(0, 60, 100)));
            Assert.That(output.IsOpen, Is.True);
            _hub.Pump();
            _hub.Switch(synth, false);
            Step();
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(0, 62, 100)));
            Assert.That(output.IsOpen, Is.False, "told of the switch, though not subscribed");
            Assert.That(output.FeedId, Is.EqualTo(synth.Id), "the pattern keeps its feed while it is off");
            Assert.That(output.Unsent, Is.EqualTo(1));
            _hub.Switch(synth, true);
            Step();
            output.Send(new TimedMidiMessage(output.Clock.Now, MidiMessage.NoteOn(0, 64, 100)));
            _hub.Pump();
            Assert.That(_hub.ReceivedEvents.ConvertAll(e => e.Message.Message.Key), Is.EqualTo(new[] { 60, 64 }));
            Assert.That(_hub.ReceivedEvents[1].Sequence, Is.EqualTo(0u), "on again: its numbers start again");
        }

        [Test]
        public void FollowsATimeFeedWithAChangeAnnounced()
        {
            ScriptedHub.Feed time = _hub.AddFeed("live/time", LinkFeedKind.Time);
            long now = _clock.Now;
            _hub.PublishTime(time,
                new LinkSegment(now, 16.0, 120.0, 0.0, 4, 4, LinkSegmentFlags.Playing),
                new LinkSegment(now + 8_000_000, 32.0, 90.0, 32.0, 3, 4, LinkSegmentFlags.Playing));
            LinkTimeFeed feed = _client.SubscribeTime("live/time");
            Connect();
            Step();
            Assert.That(feed.IsCurrent, Is.True, "a late subscriber gets the last frame");
            Assert.That(feed.TryGetSegment(now + 1_000_000, out LinkSegment s), Is.True);
            Assert.That(s.BeatAt(now + 1_000_000), Is.EqualTo(18.0).Within(1e-9));
            Assert.That(feed.TryGetNext(now + 1_000_000, out LinkSegment next), Is.True);
            Assert.That(next.Tempo, Is.EqualTo(90.0));
            Assert.That(feed.TryGetSegment(now + 9_000_000, out LinkSegment later), Is.True);
            Assert.That(later.Numerator, Is.EqualTo(3));
        }

        private static LinkRecord[] Session() => new[]
        {
            LinkRecord.Declare(1, 0, "tempo"), LinkRecord.Set(1, LinkValue.Of(120.0)),
            LinkRecord.Declare(2, 0, "tracks"),
            LinkRecord.Declare(3, 2, "0"), LinkRecord.ActionsOf(3, "stop"),
            LinkRecord.Declare(4, 3, "name"), LinkRecord.Set(4, LinkValue.Of("Drums")),
            LinkRecord.Declare(5, 3, "mute"), LinkRecord.Set(5, LinkValue.Of(false))
        };

        [Test]
        public void MirrorsAStateFeed()
        {
            ScriptedHub.Feed state = _hub.AddFeed("live/state", LinkFeedKind.State, takesCommands: true);
            _hub.PublishSnapshot(state, 1, Session());
            LinkStateFeed mirror = _client.SubscribeState("live/state", "tracks/**");
            List<string> changed = new();
            mirror.ValueChanged += n => changed.Add(n.Path);
            Connect();
            Step();
            Assert.That(mirror.IsCurrent, Is.True);
            Assert.That(mirror.Find("tracks/0/name").Value.AsText, Is.EqualTo("Drums"));
            Assert.That(mirror.Find("tempo").Value.AsDouble, Is.EqualTo(120.0));
            Assert.That(mirror.Find("tracks/0").Actions, Is.EqualTo(new[] { "stop" }));
            changed.Clear();
            _hub.PublishChanges(state, 2, LinkRecord.Set(5, LinkValue.Of(true)), LinkRecord.Declare(6, 3, "arm"));
            Step(1);
            Assert.That(changed, Is.EqualTo(new[] { "tracks/0/mute" }));
            Assert.That(mirror.Find("tracks/0/arm"), Is.Not.Null);
            Assert.That(mirror.Revision, Is.EqualTo(2));
            _hub.PublishChanges(state, 3, LinkRecord.Remove(3));
            Step(1);
            Assert.That(mirror.Find("tracks/0/name"), Is.Null, "a removal takes the subtree");
            Assert.That(mirror.NodeCount, Is.EqualTo(2));
        }

        [Test]
        public void AStateGapAsksForASnapshot()
        {
            ScriptedHub.Feed state = _hub.AddFeed("live/state", LinkFeedKind.State);
            _hub.PublishSnapshot(state, 1, Session());
            LinkStateFeed mirror = _client.SubscribeState("live/state");
            Connect();
            Step();
            int snapshots = mirror.Snapshots;
            _hub.PublishChanges(state, 2, LinkRecord.Set(5, LinkValue.Of(true)));
            Step(1);
            Assert.That(mirror.Snapshots, Is.EqualTo(snapshots), "no gap yet");
            // A frame lost on the way: the next one's number skips one.
            _hub.SkipStateSequence(state);
            _hub.PublishChanges(state, 4, LinkRecord.Set(1, LinkValue.Of(100.0)));
            Step(2);
            Assert.That(_hub.SnapshotRequests, Is.EqualTo(1));
            Assert.That(mirror.Snapshots, Is.EqualTo(snapshots + 1));
            Assert.That(mirror.Find("tempo").Value.AsDouble, Is.EqualTo(100.0));
            Assert.That(mirror.IsCurrent, Is.True);
        }

        [Test]
        public void SendsCommandsAndGetsTheirResults()
        {
            ScriptedHub.Feed state = _hub.AddFeed("live/state", LinkFeedKind.State, takesCommands: true);
            _hub.PublishSnapshot(state, 1, Session());
            _hub.CommandHandler = c => c.Command.IsCall && c.Command.Action != "stop"
                ? new LinkCommandResult { Status = LinkCommandStatus.Refused, Reason = LinkCommandReason.NoSuchAction, Text = "no such action" }
                : new LinkCommandResult { Status = LinkCommandStatus.Done };
            LinkStateFeed mirror = _client.SubscribeState("live/state");
            Connect();
            Step();
            List<LinkCommandResult> results = new();
            Assert.That(mirror.Set("tracks/0/mute", LinkValue.Of(true), results.Add), Is.True);
            Assert.That(mirror.Call("tracks/0", "stop", results.Add), Is.True);
            Assert.That(mirror.Call("tracks/0", "explode", results.Add), Is.True);
            Assert.That(mirror.Set("nowhere", LinkValue.Of(1L), results.Add), Is.False);
            Step(1);
            Assert.That(results.Count, Is.EqualTo(4));
            Assert.That(results[0].Reason, Is.EqualTo(LinkCommandReason.NoSuchNode), "the unknown path is refused at once");
            Assert.That(results[1].Status, Is.EqualTo(LinkCommandStatus.Done));
            Assert.That(results[2].Status, Is.EqualTo(LinkCommandStatus.Done));
            Assert.That(results[3].Reason, Is.EqualTo(LinkCommandReason.NoSuchAction));
            Assert.That(_hub.Commands[0].Command.Node, Is.EqualTo(5));
            Assert.That(mirror.Find("tracks/0/mute").Value.AsBool, Is.False, "the mirror changes only when the hub says so");
            Assert.That(_client.PendingCommands, Is.EqualTo(0));
        }

        [Test]
        public void CommandsOffAreRefusedAndLostCommandsAreTold()
        {
            ScriptedHub.Feed state = _hub.AddFeed("live/state", LinkFeedKind.State, takesCommands: true);
            _hub.PublishSnapshot(state, 1, Session());
            LinkStateFeed mirror = _client.SubscribeState("live/state");
            Connect();
            Step();
            _hub.Switch(state, true, false);
            Step(1);
            List<LinkCommandResult> results = new();
            mirror.Set("tempo", LinkValue.Of(90.0), results.Add);
            Step(1);
            Assert.That(results[0].Reason, Is.EqualTo(LinkCommandReason.CommandsOff));
            _hub.CommandHandler = _ => null; // the source does not answer
            _hub.Switch(state, true, true);
            Step(1);
            mirror.Set("tempo", LinkValue.Of(90.0), results.Add);
            _hub.DropAll();
            Step(1);
            Assert.That(results[1].Status, Is.EqualTo(LinkCommandStatus.Lost));
            Assert.That(mirror.IsCurrent, Is.False, "the mirror is stale");
        }

        [Test]
        public void SendsStatisticsEachSecond()
        {
            Connect();
            Step(30, 0.05);
            Assert.That(_hub.LastStatistics, Is.Not.Null);
            Assert.That(_hub.LastStatistics.RoundTrip.Count, Is.GreaterThan(0));
        }

        [Test]
        public void FindsAHubByNameThroughABrowser()
        {
            FixedHubBrowser browser = new();
            _client.ConnectToHub("Studio", browser);
            Step(1);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Browsing));
            browser.Hubs.Add(new LinkHubInfo { Name = "Other", Address = new LinkHubAddress("1.2.3.4") });
            Step(1);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Browsing));
            browser.Hubs.Add(new LinkHubInfo { Name = "Studio", Address = new LinkHubAddress("5.6.7.8") });
            Step(3);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected));
            Assert.That(_client.CurrentAddress.Value.Host, Is.EqualTo("5.6.7.8"));
        }

        // ------------------------------------------------------------------ the first hub found (Protocol §13)

        /// <summary>Transports that open the scripted hub for the hosts given, and refuse any other as a machine with no hub does.</summary>
        private sealed class HostsOnly : ILinkTransportFactory
        {
            private readonly ScriptedHub _hub;
            public readonly HashSet<string> Hosts = new();
            public readonly List<string> Asked = new();

            public HostsOnly(ScriptedHub hub, params string[] hosts)
            {
                _hub = hub;
                foreach (string h in hosts) Hosts.Add(h);
            }

            public ILinkTransport Create(LinkHubAddress address)
            {
                Asked.Add($"{address.Host}:{address.Port}");
                return Hosts.Contains(address.Host) ? _hub.Create(address) : new Refused();
            }

            private sealed class Refused : ILinkTransport
            {
                public bool IsOpen => false;
                public void Open(ILinkTransportHandler handler) => handler.OnClosed("connection refused");
                public bool Send(System.ReadOnlySpan<byte> frame) => false;
                public void Close() { }
                public void Dispose() { }
            }
        }

        [Test]
        public void TheFirstFoundIsTheHubOfThisMachineWhenItAnswersFirst()
        {
            HostsOnly machines = new(_hub, "127.0.0.1", "5.6.7.8");
            _client.Transports = machines;
            FixedHubBrowser browser = new();
            _client.ConnectToHub("", browser);
            Step(2);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
            Assert.That(_client.Found, Is.EqualTo(LinkHubFound.OnThisMachine));
            Assert.That(_client.CurrentAddress.Value, Is.EqualTo(new LinkHubAddress("127.0.0.1")));
            browser.Hubs.Add(new LinkHubInfo { Name = "Studio", Address = new LinkHubAddress("5.6.7.8") });
            Step(5);
            Assert.That(_client.CurrentAddress.Value.Host, Is.EqualTo("127.0.0.1"), "a hub found later does not take the client away");
            Assert.That(_client.Connections, Is.EqualTo(1));
        }

        [Test]
        public void AHubFoundByBrowsingBeforeTheWelcomeIsTakenInstead()
        {
            HostsOnly machines = new(_hub, "127.0.0.1", "5.6.7.8");
            _client.Transports = machines;
            FixedHubBrowser browser = new();
            _client.ConnectToHub("", browser);
            _client.Update();
            _hub.Pump();   // the welcome of this machine's hub has arrived and is not read yet
            browser.Hubs.Add(new LinkHubInfo { Name = "Studio", Address = new LinkHubAddress("5.6.7.8") });
            _client.Update();
            Step(3);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
            Assert.That(_client.CurrentAddress.Value.Host, Is.EqualTo("5.6.7.8"));
            Assert.That(_client.Found, Is.EqualTo(LinkHubFound.OnTheNetwork));
            Assert.That(_hub.PeerCount, Is.EqualTo(1), "the connection to this machine was dropped");
        }

        [Test]
        public void WithNoHubAnywhereItSaysSoAndLooksAgainEveryTwoSeconds()
        {
            HostsOnly machines = new(_hub);
            _client.Transports = machines;
            _client.ConnectToHub("", new FixedHubBrowser());
            Step(2);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Browsing));
            Assert.That(_client.Found, Is.EqualTo(LinkHubFound.Not));
            Assert.That(_client.LastProblem, Does.Contain("127.0.0.1:47400"));
            Step(100, 0.05);
            Assert.That(machines.Asked, Has.Count.InRange(3, 4), "at once, then every two seconds");
            machines.Hosts.Add("127.0.0.1");
            Step(50, 0.05);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), "a hub started later is found");
            Assert.That(_client.LastProblem, Is.Empty);
            _hub.DropAll();
            Step(1);
            Assert.That(_client.Found, Is.EqualTo(LinkHubFound.Not));
            Step(60, 0.05);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), "and again once it was lost");
        }

        [Test]
        public void AHubOfTheNetworkThatFailsDoesNotHideTheOneHere()
        {
            HostsOnly machines = new(_hub, "127.0.0.1");
            _client.Transports = machines;
            FixedHubBrowser browser = new();
            browser.Hubs.Add(new LinkHubInfo { Name = "Stale", Address = new LinkHubAddress("5.6.7.8") });
            _client.ConnectToHub("", browser);
            Step(60, 0.05);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
            Assert.That(_client.Found, Is.EqualTo(LinkHubFound.OnThisMachine));
        }

        [Test]
        public void AClientGivenANameDoesNotLookOnThisMachine()
        {
            HostsOnly machines = new(_hub, "127.0.0.1");
            _client.Transports = machines;
            _client.ConnectToHub("Studio", new FixedHubBrowser());
            Step(100, 0.05);
            Assert.That(machines.Asked, Is.Empty);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Browsing));
        }

        [Test]
        public void ARoutesGraphIsAskedForAndNothingElseIsTaken()
        {
            _hub.PublishesHubState = true;
            LinkChannelDescription channel = new() { Access = LinkAccess.Both, Schema = "s", Streams = 4 };
            Connect();
            _client.ShareChannel("a", channel);
            _client.ShareChannel("b", channel);
            Step();
            ScriptedHub.Route route = _hub.AddRoute(_hub.FindChannel(_client.Settings.Name, "a"), _hub.FindChannel(_client.Settings.Name, "b"), name: "a to b");
            route.GraphText = "{\"format\":\"sonosthesia-link-graph\"}";
            LinkStateFeed state = _client.SubscribeState("hub/state");
            Step(3);
            List<LinkCommandResult> results = new();
            state.Call("routes/a to b", "graph", results.Add);
            state.Call("routes/a to b", "wobble", results.Add);
            state.Set("routes/a to b/on", LinkValue.Of(false), results.Add);
            Step(3);
            Assert.That(results.ConvertAll(r => r.Status), Is.EqualTo(new[] { LinkCommandStatus.Done, LinkCommandStatus.Refused, LinkCommandStatus.Refused }));
            Assert.That(results[0].Value.AsText, Is.EqualTo(route.GraphText));
            Assert.That(results[1].Reason, Is.EqualTo(LinkCommandReason.NoSuchAction));
            Assert.That(results[2].Reason, Is.EqualTo(LinkCommandReason.ReadOnly));
        }

        [Test]
        public void DisconnectSaysGoodbyeAndStaysIdle()
        {
            Connect();
            _client.Disconnect();
            Step();
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Idle));
            Assert.That(_hub.PeerCount, Is.EqualTo(0));
        }
    }
}
