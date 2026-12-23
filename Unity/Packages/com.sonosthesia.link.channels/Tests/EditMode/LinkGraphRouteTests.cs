using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Tests;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// The scripted hub taking a graph (Link Phase 4 M8): a route between two shared channels
    /// worked by <see cref="LinkGraphRoute"/>, the hub's engine ported, so that a scene tested
    /// without the hub sees what a graph in the hub would send, ticks and tails included.
    /// </summary>
    public sealed class LinkGraphRouteTests
    {
        private ShareRig _rig;

        [TearDown]
        public void TearDown() => _rig?.Dispose();

        private ShareRig Connected()
        {
            _rig = new ShareRig(new LinkChannelShares.Row("pad", LinkShareAccess.Readable, ""), new LinkChannelShares.Row("guest", LinkShareAccess.Writable, ""));
            _rig.Frames(3);
            Assert.That(_rig.Connection.Client.State, Is.EqualTo(LinkConnectionState.Connected), _rig.Connection.Client.LastProblem);
            return _rig;
        }

        private const string Doubled = @"{
          ""nodes"": [
            { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""destination"", ""type"": ""destination"" },
            { ""id"": ""twice"", ""type"": ""multiply"", ""inputs"": { ""b"": 2 } }
          ],
          ""wires"": [
            { ""from"": ""source.pressure"", ""to"": ""twice.a"" }, { ""from"": ""twice.value"", ""to"": ""destination.pressure"" },
            { ""from"": ""source.position"", ""to"": ""destination.position"" }
          ]
        }";

        private const string Released = @"{
          ""nodes"": [
            { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""destination"", ""type"": ""destination"" },
            { ""id"": ""env"", ""type"": ""trackedEnvelope"", ""options"": { ""attack"": 0.02, ""decay"": 0.02, ""sustain"": 1, ""release"": 0.2 } }
          ],
          ""wires"": [ { ""from"": ""source.pressure"", ""to"": ""env.amplitude"" }, { ""from"": ""env.value"", ""to"": ""destination.pressure"" } ]
        }";

        [Test]
        public void ARouteByAGraphWritesWhatTheGraphGives()
        {
            ShareRig rig = Connected();
            LinkGraphRoute route = LinkGraphRoute.Add(rig.Hub, rig.Feed("pad"), rig.Feed("guest"), LinkGraph.Parse(Doubled));
            Assert.That(route.Run.Errors(), Is.Empty);
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad"), guest = rig.Channel("guest");
            ChannelFieldHandle pressure = pad.Schema.GetHandle("pressure");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                id = w.Begin();
                w.Set(id, pressure, 0.25f);
            });
            rig.Frames(3);
            Assert.That(guest.InUse, Is.EqualTo(1));
            StreamView v = guest.View(guest.ActiveStrands[0]);
            Assert.That(v.GetFloat(guest.Schema.GetHandle("pressure")), Is.EqualTo(0.5f));
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.Set(id, pressure, 0.375f));
            rig.Frames(2);
            Assert.That(guest.View(guest.ActiveStrands[0]).GetFloat(guest.Schema.GetHandle("pressure")), Is.EqualTo(0.75f));
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.End(id));
            rig.Frames(3);
            Assert.That(guest.LiveCount, Is.Zero, "the end went through the route");
            Assert.That(route.Run.Counters.Begun, Is.EqualTo(1));
            Assert.That(route.Run.Counters.Ended, Is.EqualTo(1));
        }

        [Test]
        public void AHoldingGraphKeepsItsStreamThroughTheReleaseOnTheHubsTicks()
        {
            ShareRig rig = Connected();
            LinkGraphRoute route = LinkGraphRoute.Add(rig.Hub, rig.Feed("pad"), rig.Feed("guest"), LinkGraph.Parse(Released), new LinkGraphRouteSettings { Tick = 100 });
            Assert.That(route.Run.Errors(), Is.Empty);
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad"), guest = rig.Channel("guest");
            ChannelFieldHandle pressure = pad.Schema.GetHandle("pressure"), outPressure = guest.Schema.GetHandle("pressure");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                id = w.Begin();
                w.Set(id, pressure, 0.8f);
            });
            rig.Frames(10);
            Assert.That(guest.View(guest.ActiveStrands[0]).GetFloat(outPressure), Is.EqualTo(0.8f).Within(1e-5f), "attack and decay over, at the sustain");
            double ended = rig.Time + 1.0 / 60.0;
            rig.Frame(ended, () => w.End(id));
            List<float> levels = new();
            double gone = double.NaN;
            for (int i = 0; i < 40 && double.IsNaN(gone); i++)
            {
                rig.Frames(1);
                if (guest.LiveCount == 0) gone = rig.Time;
                else levels.Add(guest.View(guest.ActiveStrands[0]).GetFloat(outPressure));
            }
            Assert.That(gone - ended, Is.InRange(0.2 - 1e-6, 0.2 + 3 / 60.0), "the stream outlived its source by the release");
            Assert.That(levels.Count, Is.GreaterThan(8));
            Assert.That(levels.Zip(levels.Skip(1), (a, b) => b <= a).All(x => x), Is.True, "the level falls through the release");
            Assert.That(levels.Last(), Is.LessThan(0.2f));
        }

        [Test]
        public void RemovingTheRouteEndsWhatItWrote()
        {
            ShareRig rig = Connected();
            LinkGraphRoute work = new(LinkGraph.Parse(Doubled), rig.Feed("pad").Channel, rig.Feed("guest").Channel);
            ScriptedHub.Route route = rig.Hub.AddRoute(rig.Feed("pad"), rig.Feed("guest"), work, "doubled");
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad"), guest = rig.Channel("guest");
            ChannelWriter w = pad.CreateWriter(this);
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.Begin());
            rig.Frames(3);
            Assert.That(guest.LiveCount, Is.EqualTo(1));
            rig.Hub.RemoveRoute(route);
            rig.Frames(3);
            Assert.That(guest.LiveCount, Is.Zero);
        }
    }
}
