using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Midi;
using Sonosthesia.Testing;

namespace Sonosthesia.Link.Tests
{
    /// <summary>A channel feed and a description against the scripted hub (Protocol §16, plan §5.3).</summary>
    public class LinkChannelTests
    {
        private ManualMidiClock _clock;
        private ScriptedHub _hub;
        private LinkClient _client;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualMidiClock(10_000_000);
            _hub = new ScriptedHub(_clock);
            _client = new LinkClient(new LinkClientSettings { Name = "Left" }, _hub, _clock);
        }

        [TearDown]
        public void TearDown() => _client.Dispose();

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
            _client.ConnectTo(new LinkHubAddress("scripted"));
            Step();
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected), _client.LastProblem);
        }

        public static LinkChannelDescription Pad(byte access = LinkAccess.Readable) => new()
        {
            Access = access,
            Streams = 16,
            Schema = "pad",
            Fields =
            {
                new LinkChannelField("source", LinkFieldType.Id, LinkFieldMode.Fixed),
                new LinkChannelField("position", LinkFieldType.Vector2, LinkFieldMode.Changing),
                new LinkChannelField("pressure", LinkFieldType.Float, LinkFieldMode.Changing),
                new LinkChannelField("partSpeed", LinkFieldType.Float, LinkFieldMode.Final)
            }
        };

        [Test]
        public void HelloSaysTheKindAndTheDescriptionFollowsTheWelcome()
        {
            _client.SetDescription(new List<KeyValuePair<string, string>> { new("engine", "Unity"), new("mode", "editor") });
            Connect();
            Assert.That(_hub.KindOf("Left"), Is.EqualTo(LinkPeerKind.Engine));
            Assert.That(_hub.DescriptionOf("Left"), Is.EqualTo(new List<KeyValuePair<string, string>> { new("engine", "Unity"), new("mode", "editor") }));
            _client.SetDescription(new List<KeyValuePair<string, string>> { new("engine", "Unity"), new("mode", "play") });
            Step();
            Assert.That(_hub.DescriptionOf("Left")[1].Value, Is.EqualTo("play"), "sent again whole when it changes");
        }

        [Test]
        public void AChannelIsDeclaredSharedAndNotWantedUntilDemanded()
        {
            LinkChannelFeed pad = _client.ShareChannel("pad", Pad());
            Assert.That(pad.IsShared, Is.False);
            Connect();
            Assert.That(pad.FeedName, Is.EqualTo("channel/Left/pad"));
            Assert.That(pad.IsShared, Is.True, pad.Problem);
            Assert.That(pad.Wanted, Is.False);
            ScriptedHub.Feed f = _hub.FindChannel("Left", "pad");
            Assert.That(f.Channel.SameAs(Pad()), Is.True);
            _hub.Demand(f, true, 50, 0, 2);
            Step();
            Assert.That(pad.Wanted, Is.True);
            Assert.That(pad.Rate, Is.EqualTo(50));
            Assert.That((pad.Asks(0), pad.Asks(1), pad.Asks(2), pad.Asks(3)), Is.EqualTo((true, false, true, false)));
            // Switched off: not wanted, whatever the demand said.
            _hub.Switch(f, false);
            Step();
            Assert.That(pad.Wanted, Is.False);
        }

        [Test]
        public void AFrameOfRecordsReachesTheHubWithItsNumbers()
        {
            LinkChannelFeed pad = _client.ShareChannel("pad", Pad());
            Connect();
            ScriptedHub.Feed f = _hub.FindChannel("Left", "pad");
            _hub.DemandAll(f);
            Step();
            long t = _client.HubClock.Now;
            pad.BeginFrame(t);
            pad.Record(LinkStreamKind.Begin, 7, t);
            pad.Field(0, stackalloc float[] { 3 });
            pad.Field(1, stackalloc float[] { 0.25f, 0.5f });
            pad.Record(LinkStreamKind.End, 7, t + 1000, LinkEndReason.Released);
            pad.Field(3, stackalloc float[] { 1.5f });
            Assert.That(pad.Send(), Is.True);
            pad.BeginFrame(t + 2000);
            pad.Record(LinkStreamKind.Begin, 8, t + 2000);
            Assert.That(pad.Send(), Is.True);
            Step();
            Assert.That(_hub.Streams.Count, Is.EqualTo(2));
            Assert.That(_hub.Streams[0].Sequence, Is.EqualTo(0));
            Assert.That(_hub.Streams[1].Sequence, Is.EqualTo(1));
            LinkStreams s = _hub.Streams[0].Streams;
            Assert.That(s.Records.Count, Is.EqualTo(2));
            Assert.That(s.Records[0].Fields[1].Values, Is.EqualTo(new[] { 0.25f, 0.5f }));
            Assert.That(s.Records[1].Offset, Is.EqualTo(1000));
            Assert.That(s.Records[1].Reason, Is.EqualTo(LinkEndReason.Released));
        }

        [Test]
        public void StreamsTheHubWritesArriveAndALossEndsThem()
        {
            LinkChannelFeed guest = _client.ShareChannel("guest", Pad(LinkAccess.Writable));
            Connect();
            ScriptedHub.Feed f = _hub.FindChannel("Left", "guest");
            LinkStreams s = new() { BaseTime = 5_000_000 };
            s.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.Begin, Stream = 1, Fields = { new LinkStreamField { Index = 2, Values = new[] { 0.5f } } } });
            s.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.Set, Stream = 1, Offset = 500, Fields = { new LinkStreamField { Index = 1, Values = new[] { 1f, 2f } } } });
            _hub.SendStreams(f, s);
            Step();
            Assert.That(guest.TakeIncoming(), Is.EqualTo(2));
            LinkChannelRecord b = guest.Incoming(0);
            Assert.That((b.Kind, b.Stream, b.Time, b.FieldCount), Is.EqualTo((LinkStreamKind.Begin, 1u, 5_000_000L, 1)));
            Assert.That(guest.FieldIndex(b, 0), Is.EqualTo(2));
            Assert.That(guest.FieldValues(b, 0).ToArray(), Is.EqualTo(new[] { 0.5f }));
            LinkChannelRecord set = guest.Incoming(1);
            Assert.That(set.Time, Is.EqualTo(5_000_500));
            Assert.That(guest.FieldValues(set, 0).ToArray(), Is.EqualTo(new[] { 1f, 2f }));
            // A frame lost: every stream the hub wrote ends.
            f.Sequence++;
            _hub.SendStreams(f, new LinkStreams { BaseTime = 6_000_000 });
            Step();
            Assert.That(guest.TakeIncoming(), Is.EqualTo(1));
            Assert.That(guest.Incoming(0).Kind, Is.EqualTo(LinkStreamKind.Lost));
            // The connection lost: the same.
            _hub.DropAll();
            Step();
            Assert.That(guest.TakeIncoming(), Is.EqualTo(1));
            Assert.That(guest.Incoming(0).Kind, Is.EqualTo(LinkStreamKind.Lost));
            Assert.That(guest.IsShared, Is.False);
        }

        [Test]
        public void ChannelsAreDeclaredAgainAfterAReconnection()
        {
            LinkChannelFeed pad = _client.ShareChannel("pad", Pad());
            _client.SetDescription(new List<KeyValuePair<string, string>> { new("engine", "Unity") });
            Connect();
            ushort first = pad.FeedId;
            _hub.DropAll();
            Step();
            Assert.That(pad.IsShared, Is.False);
            _clock.Advance(10);
            Step(6);
            Assert.That(_client.State, Is.EqualTo(LinkConnectionState.Connected));
            Assert.That(pad.IsShared, Is.True);
            Assert.That(pad.FeedId, Is.Not.EqualTo(first), "the hub removed the first with its peer");
            Assert.That(_hub.DescriptionOf("Left"), Is.Not.Null.And.Count.EqualTo(1));
        }

        [Test]
        public void AChannelRefusedOrTakenSaysWhy()
        {
            LinkClient twin = new(new LinkClientSettings { Name = "Left" }, _hub, _clock);
            try
            {
                LinkChannelFeed mine = _client.ShareChannel("pad", Pad());
                Connect();
                Assert.That(mine.IsShared, Is.True);
                LinkChannelFeed theirs = twin.ShareChannel("pad", Pad());
                twin.ConnectTo(new LinkHubAddress("scripted"));
                for (int i = 0; i < 3; i++)
                {
                    _hub.Pump();
                    twin.Update();
                    _hub.Pump();
                }
                Assert.That(theirs.IsShared, Is.False);
                Assert.That(theirs.Problem, Does.Contain("another peer"));
                LinkChannelDescription bad = Pad();
                bad.Fields.Add(new LinkChannelField("source", LinkFieldType.Float, LinkFieldMode.Fixed));
                LinkChannelFeed refused = _client.ShareChannel("bad", bad);
                Assert.That(refused.Problem, Does.Contain("cannot be read"));
            }
            finally
            {
                twin.Dispose();
            }
        }

        [Test]
        public void AChannelDisposedIsWithdrawn()
        {
            LinkChannelFeed pad = _client.ShareChannel("pad", Pad());
            Connect();
            Assert.That(_hub.FindChannel("Left", "pad"), Is.Not.Null);
            pad.Dispose();
            Step();
            Assert.That(_hub.FindChannel("Left", "pad"), Is.Null);
            Assert.That(_client.Channels, Is.Empty);
        }

        [Test]
        public void ARouteOfTheScriptedHubBringsAStreamBack()
        {
            LinkChannelFeed pad = _client.ShareChannel("pad", Pad());
            LinkChannelFeed guest = _client.ShareChannel("guest", Pad(LinkAccess.Writable));
            Connect();
            _hub.AddRoute(_hub.FindChannel("Left", "pad"), _hub.FindChannel("Left", "guest"));
            Step();
            Assert.That(pad.Wanted, Is.True);
            long t = _client.HubClock.Now;
            pad.BeginFrame(t);
            pad.Record(LinkStreamKind.Begin, 42, t);
            pad.Field(2, stackalloc float[] { 0.75f });
            pad.Send();
            Step();
            Assert.That(guest.TakeIncoming(), Is.EqualTo(1));
            LinkChannelRecord r = guest.Incoming(0);
            Assert.That(r.Kind, Is.EqualTo(LinkStreamKind.Begin));
            Assert.That(r.Stream, Is.Not.EqualTo(42u), "the hub numbers its streams");
            Assert.That(guest.FieldValues(r, 0)[0], Is.EqualTo(0.75f));
        }

        [Test]
        public void SendingAndReceivingAFrameAllocatesNothing()
        {
            TapFactory tap = new(_hub);
            using LinkClient client = new(new LinkClientSettings { Name = "Tapped" }, tap, _clock);
            LinkChannelFeed pad = client.ShareChannel("pad", Pad());
            LinkChannelFeed guest = client.ShareChannel("guest", Pad(LinkAccess.Writable));
            client.ConnectTo(new LinkHubAddress("scripted"));
            for (int i = 0; i < 3; i++)
            {
                _hub.Pump();
                client.Update();
                _hub.Pump();
            }
            _hub.DemandAll(_hub.FindChannel("Tapped", "pad"));
            _hub.Pump();
            client.Update();
            Assert.That(pad.Wanted && guest.IsShared, Is.True, pad.Problem + guest.Problem);
            // From here frames go to the tap, which keeps nothing, and come from it, made once.
            tap.Last.Tapped = true;
            const int Frames = 64;
            byte[][] incoming = new byte[Frames * 4][];
            for (int k = 0; k < incoming.Length; k++)
                incoming[k] = LinkFrames.Encode(new LinkFrame(LinkKind.Streams, new LinkStreams
                {
                    BaseTime = 1,
                    Records = { new LinkStreamRecord { Kind = LinkStreamKind.Set, Stream = 1, Fields = { new LinkStreamField { Index = 1, Values = new[] { 1f, 2f } } } } }
                }, guest.FeedId, (uint)k));
            int next = 0, read = 0;
            void Once()
            {
                long t = client.HubClock.Now;
                pad.BeginFrame(t);
                pad.Record(LinkStreamKind.Set, 1, t);
                pad.Field(1, stackalloc float[] { 0.1f, 0.2f });
                pad.Field(2, stackalloc float[] { 0.3f });
                pad.Send();
                tap.Last.Inject(incoming[next++]);
                int n = guest.TakeIncoming();
                for (int i = 0; i < n; i++)
                {
                    LinkChannelRecord r = guest.Incoming(i);
                    for (int f = 0; f < r.FieldCount; f++) read += guest.FieldValues(r, f).Length;
                }
            }
            for (int i = 0; i < Frames; i++) Once();
            long bytes = AllocationProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < Frames && next < incoming.Length; i++) Once();
            });
            Assert.That(tap.Last.Sent, Is.GreaterThanOrEqualTo(2 * Frames));
            Assert.That(read, Is.GreaterThanOrEqualTo(4 * Frames));
            Assert.That(pad.Unsent + guest.Dropped, Is.Zero);
            Assert.That(bytes, Is.EqualTo(0), $"{bytes} bytes for a frame out and a frame in, {Frames} times");
        }
    }
}
