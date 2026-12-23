using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Tests;
using Sonosthesia.Midi;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// A channel hub on a manual clock, a connection to a scripted hub on a MIDI clock that reads
    /// the same time (seconds on the channels, microseconds on the hub), and the shares.
    /// Components are made on an inactive root, set up, then enabled.
    /// </summary>
    public sealed class ShareRig : IDisposable
    {
        public const string Fields = "source:id:fixed, position:vector2, pressure, partSpeed:final";
        public const string Client = "Scene";
        public readonly GameObject Root;
        public readonly ControlChannelHub Channels;
        public readonly ManualMidiClock Clock = new(0);
        public readonly ScriptedHub Hub;
        public readonly LinkConnection Connection;
        public readonly LinkChannelShares Shares;
        public double Time;

        public ShareRig(params LinkChannelShares.Row[] rows) : this(null, rows) { }

        public ShareRig(ChannelDeclaration[] declarations, params LinkChannelShares.Row[] rows)
        {
            Hub = new ScriptedHub(Clock);
            Root = new GameObject("Share rig");
            Root.SetActive(false);
            Channels = Root.AddComponent<ControlChannelHub>();
            Channels.Configure(ChannelClockMode.Manual, false, declarations ?? new[]
            {
                new ChannelDeclaration("pad", ChannelSchemas.EmptyName, Fields, 8, 64),
                new ChannelDeclaration("guest", ChannelSchemas.EmptyName, Fields, 8, 64),
                new ChannelDeclaration("loop", ChannelSchemas.EmptyName, Fields, 8, 64)
            });
            Connection = Root.AddComponent<LinkConnection>();
            Connection.LocalClock = Clock;
            Connection.ScriptedHub = Hub;
            Connection.ClientName = Client;
            Connection.ConnectInEditMode = true;
            Shares = Root.AddComponent<LinkChannelShares>();
            Shares.Configure(Connection, rows);
            Root.SetActive(true);
        }

        public ControlChannel Channel(string name) => Channels.TryGetChannel(name, out ControlChannel c) ? c : null;
        public ScriptedHub.Feed Feed(string channel) => Hub.FindChannel(Client, channel);

        /// <summary>One frame: the clocks move, the connection and the shares run, the test writes, the channels step.</summary>
        public void Frame(double time, Action write = null)
        {
            Before(time);
            write?.Invoke();
            After(time);
        }

        /// <summary>Frames of a step; the write is given the frame's number from 0. Allocates nothing itself.</summary>
        public void Frames(int count, double step = 1.0 / 60.0, Action<int> write = null)
        {
            for (int i = 0; i < count; i++)
            {
                double time = Time + step;
                Before(time);
                write?.Invoke(i);
                After(time);
            }
        }

        private void Before(double time)
        {
            Time = time;
            Clock.Now = MidiTime.FromSeconds(time);
            Channels.ManualTime = time;
            Connection.Tick();
            Shares.Tick();
        }

        private void After(double time)
        {
            Channels.StepManual(time);
            Hub.Pump();
        }

        /// <summary>The records the hub received from a channel of the scene, in order.</summary>
        public List<LinkStreamRecord> Received(string channel)
        {
            ScriptedHub.Feed f = Feed(channel);
            return Hub.Streams.Where(s => f != null && s.Feed == f.Id).SelectMany(s => s.Streams.Records).ToList();
        }

        /// <summary>The frames the hub received from a channel, with their base times.</summary>
        public List<LinkStreams> Frames(string channel)
        {
            ScriptedHub.Feed f = Feed(channel);
            return Hub.Streams.Where(s => f != null && s.Feed == f.Id).Select(s => s.Streams).ToList();
        }

        public void Dispose() => Object.DestroyImmediate(Root);
    }

    public sealed class LinkChannelSharesTests
    {
        private ShareRig _rig;

        [TearDown]
        public void TearDown() => _rig?.Dispose();

        private static LinkChannelShares.Row Row(string channel, LinkShareAccess access, string sharedAs = "") => new(channel, access, sharedAs);

        private ShareRig Connected(params LinkChannelShares.Row[] rows)
        {
            _rig = new ShareRig(rows);
            _rig.Frames(3);
            Assert.That(_rig.Connection.Client.State, Is.EqualTo(LinkConnectionState.Connected), _rig.Connection.Client.LastProblem);
            Assert.That(_rig.Shares.Problem, Is.Null);
            return _rig;
        }

        private static float Field(LinkStreamRecord r, int index) => r.Fields.First(f => f.Index == index).Values[0];

        [Test]
        public void AReadableChannelIsDeclaredWithItsSchema()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable, "touches"));
            ScriptedHub.Feed f = rig.Feed("touches");
            Assert.That(f, Is.Not.Null);
            Assert.That(f.Channel.Access, Is.EqualTo(LinkAccess.Readable));
            Assert.That(f.Channel.Streams, Is.EqualTo(64));
            Assert.That(f.Channel.Fields.Select(x => (x.Name, x.Type, x.Mode)), Is.EqualTo(new[]
            {
                ("source", LinkFieldType.Id, LinkFieldMode.Fixed),
                ("position", LinkFieldType.Vector2, LinkFieldMode.Changing),
                ("pressure", LinkFieldType.Float, LinkFieldMode.Changing),
                ("partSpeed", LinkFieldType.Float, LinkFieldMode.Final)
            }));
            Assert.That(rig.Hub.DescriptionOf(ShareRig.Client).Any(p => p.Key == "engine" && p.Value == "Unity"), Is.True, "the connection describes itself");
            Assert.That(f.Channel.Ranges, Is.Empty, "a schema Link does not know declares no range");
        }

        [Test]
        public void AChannelOfAKnownSchemaIsDeclaredWithItsRanges()
        {
            _rig = new ShareRig(new[]
            {
                new ChannelDeclaration("touches", ChannelSchemas.PitchedTouchName, "", 8, 64)
            }, Row("touches", LinkShareAccess.Readable));
            _rig.Frames(3);
            LinkChannelDescription d = _rig.Feed("touches").Channel;
            Assert.That(d.Schema, Is.EqualTo(ChannelSchemas.PitchedTouchName));
            Assert.That(d.Ranges, Is.Not.Empty);
            foreach (LinkFieldRange r in d.Ranges)
            {
                string field = d.Fields[r.Index].Name;
                Assert.That(Sonosthesia.Link.Graph.LinkSchemaRanges.TryGet(d.Schema, field, out Sonosthesia.Link.Graph.LinkRange want), Is.True, field);
                Assert.That((r.Least, r.Most), Is.EqualTo((want.Least, want.Most)), field);
            }
            Assert.That(d.TryGetRange(d.IndexOf("pitch"), out float least, out float most), Is.True);
            Assert.That((least, most), Is.EqualTo((0f, 127f)));
            Assert.That(d.TryGetRange(d.IndexOf("speed"), out least, out most), Is.True);
            Assert.That((least, most), Is.EqualTo((0f, 2f)));
            Assert.That(d.TryGetRange(d.IndexOf("source"), out _, out _), Is.False, "an id declares none");
        }

        [Test]
        public void OutStreamsBeginSetAndEndWithTheirTimesAndFields()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            rig.Hub.DemandAll(rig.Feed("pad"));
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            ChannelFieldHandle source = pad.Schema.GetHandle("source"), position = pad.Schema.GetHandle("position"),
                pressure = pad.Schema.GetHandle("pressure"), partSpeed = pad.Schema.GetHandle("partSpeed");
            double begin = rig.Time + 1.0 / 60.0;
            rig.Frame(begin, () =>
            {
                id = w.Begin(-0.004);
                w.SetId(id, source, 7);
                w.Set(id, position, new Vector2(0.25f, 0.5f));
                w.Set(id, pressure, 0.1f);
            });
            rig.Frames(3, write: k => w.Set(id, pressure, 0.2f + 0.1f * k));
            rig.Frames(2); // nothing changes: nothing is sent
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                w.Set(id, partSpeed, 1.5f);
                w.End(id);
            });
            List<LinkStreamRecord> records = rig.Received("pad");
            Assert.That(records.Select(r => r.Kind), Is.EqualTo(new[] { LinkStreamKind.Begin, LinkStreamKind.Set, LinkStreamKind.Set, LinkStreamKind.Set, LinkStreamKind.End }));
            LinkStreamRecord b = records[0];
            Assert.That(b.Fields.Select(f => f.Index), Is.EqualTo(new[] { 0, 1, 2 }), "a begin carries the fixed and changing fields");
            Assert.That(b.Fields[1].Values, Is.EqualTo(new[] { 0.25f, 0.5f }));
            Assert.That(records.Skip(1).Take(3).Select(r => r.Fields.Single().Index), Is.All.EqualTo(2), "a set carries what changed");
            Assert.That(records.Skip(1).Take(3).Select(r => Field(r, 2)), Is.EqualTo(new[] { 0.2f, 0.3f, 0.4f }).Within(1e-6f));
            LinkStreamRecord e = records[4];
            Assert.That(e.Reason, Is.EqualTo(LinkEndReason.Released));
            Assert.That(e.Fields.Single().Index, Is.EqualTo(3), "an end carries the final fields");
            Assert.That(Field(e, 3), Is.EqualTo(1.5f));
            Assert.That(records.Select(r => r.Stream).Distinct().Count(), Is.EqualTo(1));
            // Times on the hub clock: the begin at its offset within the frame.
            List<LinkStreams> frames = rig.Frames("pad");
            long beginTime = frames[0].BaseTime + b.Offset;
            Assert.That(beginTime, Is.EqualTo(MidiTime.FromSeconds(begin - 0.004)).Within(2));
        }

        [Test]
        public void NothingTravelsUntilWantedAndStreamsInFlightBeginWhenDemanded()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            ControlChannel pad = rig.Channel("pad");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                id = w.Begin();
                w.Set(id, pad.Schema.GetHandle("pressure"), 0.5f);
            });
            rig.Frames(5, write: k => w.Set(id, pad.Schema.GetHandle("pressure"), 0.6f + 0.01f * k));
            Assert.That(rig.Received("pad"), Is.Empty, "not wanted: nothing is sent");
            rig.Hub.Demand(rig.Feed("pad"), true, 100, 2);
            rig.Frames(2);
            List<LinkStreamRecord> records = rig.Received("pad");
            Assert.That(records[0].Kind, Is.EqualTo(LinkStreamKind.Begin));
            Assert.That(records[0].Fields.Select(f => f.Index), Is.EqualTo(new[] { 2 }), "only the fields demanded");
            Assert.That(Field(records[0], 2), Is.EqualTo(0.64f).Within(1e-6f));
            rig.Hub.Demand(rig.Feed("pad"), false);
            rig.Frames(1);
            int before = rig.Received("pad").Count;
            rig.Frames(3, write: k => w.Set(id, pad.Schema.GetHandle("pressure"), 0.1f * k));
            Assert.That(rig.Received("pad").Count, Is.EqualTo(before));
        }

        [Test]
        public void OnlyTheDemandedFieldsTravel()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            rig.Hub.Demand(rig.Feed("pad"), true, 100, 0, 3);
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                id = w.Begin();
                w.SetId(id, pad.Schema.GetHandle("source"), 3);
            });
            rig.Frames(4, write: k => w.Set(id, pad.Schema.GetHandle("position"), new Vector2(k, k)));
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                w.Set(id, pad.Schema.GetHandle("partSpeed"), 2f);
                w.End(id, StreamEndReason.Killed);
            });
            List<LinkStreamRecord> records = rig.Received("pad");
            Assert.That(records.Select(r => r.Kind), Is.EqualTo(new[] { LinkStreamKind.Begin, LinkStreamKind.End }), "no field asked for changed");
            Assert.That(records[0].Fields.Select(f => f.Index), Is.EqualTo(new[] { 0 }));
            Assert.That(records[1].Reason, Is.EqualTo(LinkEndReason.Killed));
            Assert.That(Field(records[1], 3), Is.EqualTo(2f));
        }

        [TestCase(60, 30)]
        [TestCase(90, 30)]
        [TestCase(144, 30)]
        [TestCase(144, 100)]
        [TestCase(60, 100)]
        public void TheRateHoldsSetsAndTheLastValueArrives(int stepsPerSecond, int rate)
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            rig.Hub.DemandAll(rig.Feed("pad"), (byte)rate);
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad");
            ChannelFieldHandle pressure = pad.Schema.GetHandle("pressure");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            double step = 1.0 / stepsPerSecond;
            rig.Frame(rig.Time + step, () => id = w.Begin());
            const double Seconds = 3.0;
            float last = 0;
            rig.Frames((int)(Seconds * stepsPerSecond), step, k =>
            {
                last = k * 0.001f;
                w.Set(id, pressure, last);
            });
            int frames = rig.Frames("pad").Count(s => s.Records.Any(r => r.Kind == LinkStreamKind.Set));
            int expected = (int)Math.Min(rate * Seconds, stepsPerSecond * Seconds);
            Assert.That(frames, Is.LessThanOrEqualTo(expected), $"{frames} frames of sets in {Seconds} s at {stepsPerSecond} steps a second, rate {rate}");
            Assert.That(frames, Is.GreaterThanOrEqualTo(expected * 0.9), "the rate is used, not undershot");
            // Stop changing: the last value arrives.
            rig.Frames(stepsPerSecond / 2, step);
            LinkStreamRecord lastSet = rig.Received("pad").Last(r => r.Kind == LinkStreamKind.Set);
            Assert.That(Field(lastSet, 2), Is.EqualTo(last));
            Assert.That(rig.Shares.ShareAt(0).HeldSteps, rate < stepsPerSecond ? Is.GreaterThan(0) : Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void AnEndWhileSetsAreHeldSendsTheLastValuesFirst()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            rig.Hub.DemandAll(rig.Feed("pad"), 1);
            rig.Frames(1);
            ControlChannel pad = rig.Channel("pad");
            ChannelFieldHandle pressure = pad.Schema.GetHandle("pressure");
            ChannelWriter w = pad.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () => id = w.Begin());
            rig.Frames(2, write: k => w.Set(id, pressure, 0.1f * (k + 1)));
            rig.Frames(2, write: k => w.Set(id, pressure, 0.5f + 0.1f * k));
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.End(id));
            List<LinkStreamRecord> records = rig.Received("pad");
            Assert.That(records[^1].Kind, Is.EqualTo(LinkStreamKind.End));
            Assert.That(records[^2].Kind, Is.EqualTo(LinkStreamKind.Set));
            Assert.That(Field(records[^2], 2), Is.EqualTo(0.6f).Within(1e-6f));
        }

        [Test]
        public void InStreamsAreWrittenWithTheirFieldsAndEnd()
        {
            ShareRig rig = Connected(Row("guest", LinkShareAccess.Writable));
            ControlChannel guest = rig.Channel("guest");
            ScriptedHub.Feed f = rig.Feed("guest");
            Assert.That(f.Channel.Access, Is.EqualTo(LinkAccess.Writable));
            long now = rig.Clock.Now;
            rig.Hub.SendStreams(f, new LinkStreams
            {
                BaseTime = now - 2000,
                Records =
                {
                    new LinkStreamRecord { Kind = LinkStreamKind.Begin, Stream = 40, Fields = { new LinkStreamField { Index = 0, Values = new[] { 9f } }, new LinkStreamField { Index = 1, Values = new[] { 1f, 2f } } } }
                }
            });
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.EqualTo(1));
            StreamView v = guest.View(guest.ActiveStrands[0]);
            Assert.That(v.GetId(guest.Schema.GetHandle("source")), Is.EqualTo(9));
            Assert.That(v.GetVector2(guest.Schema.GetHandle("position")), Is.EqualTo(new Vector2(1, 2)));
            rig.Hub.SendStreams(f, new LinkStreams
            {
                BaseTime = rig.Clock.Now,
                Records =
                {
                    new LinkStreamRecord { Kind = LinkStreamKind.Set, Stream = 40, Fields = { new LinkStreamField { Index = 2, Values = new[] { 0.75f } } } },
                    new LinkStreamRecord { Kind = LinkStreamKind.End, Stream = 40, Reason = LinkEndReason.Killed, Fields = { new LinkStreamField { Index = 3, Values = new[] { 4f } } } }
                }
            });
            List<(float pressure, float part, StreamEndReason reason)> ends = new();
            EndProbe probe = new(guest, ends);
            guest.AddListener(probe);
            rig.Frames(1);
            guest.RemoveListener(probe);
            Assert.That(guest.LiveCount, Is.Zero);
            Assert.That(ends, Is.EqualTo(new[] { (0.75f, 4f, StreamEndReason.Killed) }));
            LinkChannelShare share = rig.Shares.ShareAt(0);
            Assert.That((share.BegunIn, share.EndedIn, share.RefusedIn, share.UnknownIn), Is.EqualTo((1L, 1L, 0L, 0L)));
        }

        private sealed class EndProbe : IChannelListener
        {
            private readonly ControlChannel _c;
            private readonly List<(float, float, StreamEndReason)> _into;
            public EndProbe(ControlChannel c, List<(float, float, StreamEndReason)> into) { _c = c; _into = into; }
            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnBegin(ControlChannel channel, int strand) { }
            public void OnFree(ControlChannel channel, int strand) { }
            public void OnStepped(ControlChannel channel) { }

            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
            {
                StreamView v = channel.View(strand);
                _into.Add((v.GetFloat(_c.Schema.GetHandle("pressure")), v.GetFloat(_c.Schema.GetHandle("partSpeed")), reason));
            }
        }

        [Test]
        public void ALossOrAGapEndsTheStreamsTheHubWrote()
        {
            ShareRig rig = Connected(Row("guest", LinkShareAccess.Writable));
            ControlChannel guest = rig.Channel("guest");
            ScriptedHub.Feed f = rig.Feed("guest");
            LinkStreams Begin(uint n) => new() { BaseTime = rig.Clock.Now, Records = { new LinkStreamRecord { Kind = LinkStreamKind.Begin, Stream = n } } };
            rig.Hub.SendStreams(f, Begin(1));
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.EqualTo(1));
            rig.Hub.SkipSequence(f);
            rig.Hub.SendStreams(f, Begin(2));
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.EqualTo(1), "the gap ended the first; the second began");
            rig.Hub.DropAll();
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.Zero, "the connection lost ends what the hub wrote");
            Assert.That(rig.Shares.ShareAt(0).LossesIn, Is.EqualTo(2));
        }

        [Test]
        public void ARefusedBeginIsCountedAndWhatFollowsIsDropped()
        {
            ShareRig rig = Connected(Row("guest", LinkShareAccess.Writable));
            ControlChannel guest = rig.Channel("guest");
            ScriptedHub.Feed f = rig.Feed("guest");
            LinkStreams s = new() { BaseTime = rig.Clock.Now };
            for (uint n = 1; n <= 70; n++) s.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.Begin, Stream = n });
            rig.Hub.SendStreams(f, s);
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.EqualTo(64), "the channel's own limit");
            LinkStreams sets = new() { BaseTime = rig.Clock.Now };
            for (uint n = 1; n <= 70; n++) sets.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.Set, Stream = n, Fields = { new LinkStreamField { Index = 2, Values = new[] { 1f } } } });
            rig.Hub.SendStreams(f, sets);
            rig.Frames(1);
            LinkChannelShare share = rig.Shares.ShareAt(0);
            Assert.That(share.RefusedIn, Is.EqualTo(6));
            Assert.That(share.StreamsIn, Is.EqualTo(64));
        }

        [Test]
        public void BothWaysTheStreamsTheHubWroteAreNotSentBack()
        {
            ShareRig rig = Connected(Row("loop", LinkShareAccess.Both));
            ScriptedHub.Feed f = rig.Feed("loop");
            Assert.That(f.Channel.Access, Is.EqualTo(LinkAccess.Readable | LinkAccess.Writable));
            rig.Hub.AddRoute(f, f, r =>
            {
                // The route writes the pressure doubled.
                LinkStreamRecord m = new() { Kind = r.Kind, Stream = r.Stream, Offset = r.Offset, Reason = r.Reason };
                foreach (LinkStreamField x in r.Fields)
                    if (x.Index == 2) m.Fields.Add(new LinkStreamField { Index = 2, Values = new[] { x.Values[0] * 2 } });
                return m;
            });
            rig.Frames(1);
            ControlChannel loop = rig.Channel("loop");
            ChannelFieldHandle pressure = loop.Schema.GetHandle("pressure");
            ChannelWriter w = loop.CreateWriter(this);
            StreamId id = default;
            rig.Frame(rig.Time + 1.0 / 60.0, () =>
            {
                id = w.Begin();
                w.Set(id, pressure, 0.25f);
            });
            rig.Frames(5);
            Assert.That(loop.LiveCount, Is.EqualTo(2), "the scene's stream and the one the hub wrote back");
            List<LinkStreamRecord> sent = rig.Received("loop");
            Assert.That(sent.Count(r => r.Kind == LinkStreamKind.Begin), Is.EqualTo(1), "only the scene's own stream went to the hub");
            float[] values = loop.ActiveStrands.ToArray().Select(s => loop.View(s).GetFloat(pressure)).OrderBy(x => x).ToArray();
            Assert.That(values, Is.EqualTo(new[] { 0.25f, 0.5f }));
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.End(id));
            rig.Frames(3);
            Assert.That(loop.LiveCount, Is.Zero, "the end went round too");
            Assert.That(rig.Received("loop").Count(r => r.Kind == LinkStreamKind.End), Is.EqualTo(1));
        }

        [Test]
        public void ProblemsAreReportedNotThrown()
        {
            _rig = new ShareRig(Row("missing", LinkShareAccess.Readable), Row("pad", LinkShareAccess.Readable, "a/b"), Row("guest", LinkShareAccess.Writable));
            _rig.Frames(3);
            Assert.That(_rig.Shares.ProblemAt(0), Does.Contain("not declared"));
            Assert.That(_rig.Shares.ProblemAt(1), Does.Contain("one segment"));
            Assert.That(_rig.Shares.ProblemAt(2), Is.Null);
            Assert.That(_rig.Shares.ShareAt(2).Feed.IsShared, Is.True);
        }

        [Test]
        public void DisablingWithdrawsAndEndsWhatTheHubWrote()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable), Row("guest", LinkShareAccess.Writable));
            ControlChannel guest = rig.Channel("guest");
            rig.Hub.SendStreams(rig.Feed("guest"), new LinkStreams { BaseTime = rig.Clock.Now, Records = { new LinkStreamRecord { Kind = LinkStreamKind.Begin, Stream = 5 } } });
            rig.Frames(1);
            Assert.That(guest.LiveCount, Is.EqualTo(1));
            rig.Shares.enabled = false;
            rig.Frames(2);
            Assert.That(guest.LiveCount, Is.Zero);
            Assert.That(rig.Feed("pad"), Is.Null);
            Assert.That(rig.Feed("guest"), Is.Null);
            rig.Shares.enabled = true;
            rig.Frames(2);
            Assert.That(rig.Feed("pad"), Is.Not.Null, "declared again");
        }

        [Test]
        public void AfterAReconnectionTheChannelsAreDeclaredAgainAndStreamsBeginWhenDemanded()
        {
            ShareRig rig = Connected(Row("pad", LinkShareAccess.Readable));
            rig.Hub.DemandAll(rig.Feed("pad"));
            ControlChannel pad = rig.Channel("pad");
            ChannelWriter w = pad.CreateWriter(this);
            rig.Frame(rig.Time + 1.0 / 60.0, () => w.Begin());
            Assert.That(rig.Received("pad").Count(r => r.Kind == LinkStreamKind.Begin), Is.EqualTo(1));
            rig.Hub.DropAll();
            rig.Frames(1);
            rig.Frames(1, 10.0); // the client waits before it connects again
            rig.Frames(4);
            Assert.That(rig.Connection.Client.State, Is.EqualTo(LinkConnectionState.Connected));
            Assert.That(rig.Feed("pad"), Is.Not.Null);
            rig.Hub.DemandAll(rig.Feed("pad"));
            rig.Frames(2);
            Assert.That(rig.Received("pad").Count(r => r.Kind == LinkStreamKind.Begin), Is.EqualTo(1), "the stream in flight begins on the new feed");
        }

        [Test]
        public void SharingAllocatesNothingOnceRunning()
        {
            _rig = new ShareRig(Row("pad", LinkShareAccess.Readable), Row("guest", LinkShareAccess.Writable));
            TapFactory tap = new(_rig.Hub);
            _rig.Connection.Client.Transports = tap;
            _rig.Connection.Restart();
            _rig.Frames(3);
            Assert.That(_rig.Connection.Client.State, Is.EqualTo(LinkConnectionState.Connected));
            _rig.Hub.DemandAll(_rig.Feed("pad"));
            _rig.Frames(2);
            LinkChannelShare pad = _rig.Shares.ShareAt(0), guest = _rig.Shares.ShareAt(1);
            Assert.That(pad.Wanted, Is.True);
            tap.Last.Tapped = true;
            ControlChannel channel = _rig.Channel("pad");
            ChannelFieldHandle pressure = channel.Schema.GetHandle("pressure"), position = channel.Schema.GetHandle("position");
            ChannelWriter w = channel.CreateWriter(this);
            const int Streams = 8, Frames = 120;
            // The hub's frames into "guest": a stream begun, set each frame, and ended, made once.
            byte[][] incoming = new byte[Frames * 4][];
            for (int k = 0; k < incoming.Length; k++)
            {
                LinkStreamRecord r = new() { Kind = (k % 20) switch { 0 => LinkStreamKind.Begin, 19 => LinkStreamKind.End, _ => LinkStreamKind.Set }, Stream = (uint)(1 + k / 20), Reason = LinkEndReason.Released };
                r.Fields.Add(new LinkStreamField { Index = 2, Values = new[] { k * 0.01f } });
                incoming[k] = LinkFrames.Encode(new LinkFrame(LinkKind.Streams, new LinkStreams { BaseTime = 0, Records = { r } }, guest.Feed.FeedId, (uint)k));
            }
            StreamId[] ids = new StreamId[Streams];
            int next = 0;
            Action<int> write = k =>
            {
                for (int s = 0; s < Streams; s++)
                {
                    if (k % 30 == s) { if (ids[s].IsValid) w.End(ids[s]); ids[s] = w.Begin(); }
                    w.Set(ids[s], pressure, k * 0.01f + s);
                    w.Set(ids[s], position, new Vector2(k, s));
                }
                tap.Last.Inject(incoming[next++]);
            };
            _rig.Frames(Frames, write: write);
            long bytes = LinkProbe.SteadyAllocation(() => _rig.Frames(Frames / 2, write: write), 2);
            Assert.That(pad.SetsOut, Is.GreaterThan(Frames));
            Assert.That(guest.BegunIn, Is.GreaterThan(3));
            Assert.That(pad.Feed.Unsent + guest.Feed.Dropped, Is.Zero);
            Assert.That(bytes, Is.EqualTo(0), $"{bytes} bytes over {Frames / 2} frames of {Streams} streams out and one in");
        }
    }

    /// <summary>Rule 3: the bridge refers to the Link client and the channels core, and to nothing else of the repository.</summary>
    public sealed class LinkChannelsDependencyTests
    {
        private static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "com.sonosthesia.link.channels"));

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references;
        }

        [Test]
        public void ThePackageListsTheLinkClientItsGraphsTheChannelsCoreAndTheInteractionPackage()
        {
            string json = File.ReadAllText(Path.Combine(Folder, "package.json"));
            Match body = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            string[] listed = Regex.Matches(body.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:").Cast<Match>().Select(m => m.Groups["name"].Value).ToArray();
            Assert.That(listed, Is.EquivalentTo(new[] { "com.sonosthesia.link", "com.sonosthesia.link.graph", "com.sonosthesia.channels", "com.sonosthesia.channels.interaction" }));
        }

        [Test]
        public void TheRuntimeAssemblyRefersToLinkItsGraphsMidiAndTheChannelsCoreOnly()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(Folder, "Runtime", "Sonosthesia.Link.Channels.asmdef")));
            string[] allowed = { "Sonosthesia.Link", "Sonosthesia.Link.Unity", "Sonosthesia.Link.Graph", "Sonosthesia.Midi", "Sonosthesia.Channels.Runtime" };
            Assert.That(d.references, Is.EquivalentTo(allowed));
            string[] referenced = typeof(LinkChannelShare).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n.StartsWith("Sonosthesia", StringComparison.Ordinal)).ToArray();
            Assert.That(referenced, Is.SubsetOf(allowed));
        }
    
        [Test]
        public void ThePitchAssemblyRefersToTheChannelsCoreAndTheInteractionPackageOnly()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(Folder, "Runtime", "Interaction", "Sonosthesia.Link.Channels.Interaction.asmdef")));
            Assert.That(d.references, Is.EquivalentTo(new[] { "Sonosthesia.Channels.Runtime", "Sonosthesia.Channels.Interaction.Runtime" }));
            string[] referenced = typeof(LinkPitchOperation).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n.StartsWith("Sonosthesia", StringComparison.Ordinal)).ToArray();
            Assert.That(referenced, Is.SubsetOf(new[] { "Sonosthesia.Channels.Runtime", "Sonosthesia.Channels.Interaction.Runtime" }));
        }
    }
}
