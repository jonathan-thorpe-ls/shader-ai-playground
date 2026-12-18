using System;
using System.Collections.Generic;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    /// <summary>
    /// A hub in memory, for tests and for scenes that run with no hub (plan §5.7): it speaks the
    /// protocol to clients over <see cref="LoopbackTransport"/>s, holds feeds the test makes, and
    /// does what the real hub does with hello, pings, subscriptions, declarations, events sent
    /// on writable feeds, snapshot requests and commands. Nothing moves until <see cref="Pump"/>
    /// is called: what a test sees depends only on what it did.
    /// <para>
    /// It does not filter state by path patterns: a subscriber gets the records it is given.
    /// </para>
    /// </summary>
    public sealed class ScriptedHub : ILinkTransportFactory
    {
        public sealed class Feed
        {
            public ushort Id;
            public string Name;
            public LinkFeedKind Kind;
            public bool On = true, CommandsOn = true, Writable, TakesCommands;
            public uint Publisher;
            public uint Sequence;
            public byte[] LastTime;
            public ulong Revision;
            public List<LinkRecord> Snapshot;
        }

        private sealed class Peer
        {
            public LoopbackTransport Transport;
            public ILinkTransportHandler Handler;
            public bool Opened, Greeted, Closed, CloseDelivered;
            public string CloseReason = "closed";
            public uint Id;
            public string Name = string.Empty;
            public readonly Queue<byte[]> Inbox = new();
            public readonly Queue<byte[]> Outbox = new();
            public readonly List<LinkSubscribe> Subscriptions = new();
            public readonly HashSet<ushort> Bound = new();
            public readonly Dictionary<ushort, uint> StateSequence = new();
        }

        public struct ReceivedEvent
        {
            public ushort Feed;
            public uint Sequence;
            public TimedMidiMessage Message;
        }

        public struct ReceivedCommand
        {
            public ushort Feed;
            public uint Peer;
            public LinkCommand Command;
        }

        private readonly List<Peer> _peers = new();
        private readonly SortedDictionary<ushort, Feed> _feeds = new();
        private readonly LinkWriter _writer = new();
        private ushort _nextFeed = 1;
        private uint _nextPeer = 1;

        public ScriptedHub(IMidiClock clock = null, string name = "Scripted Hub", ulong id = 0x5C819_7ED_0001UL)
        {
            Clock = clock ?? new StopwatchMidiClock();
            Name = name;
            Id = id;
        }

        /// <summary>The hub clock: every time the hub writes is <see cref="IMidiClock.Now"/> of it.</summary>
        public IMidiClock Clock { get; }
        public string Name { get; }
        public ulong Id { get; }

        /// <summary>When set, a hello is refused with this reason (Protocol §6).</summary>
        public ushort RefuseWith;
        public bool AnswerPings = true;
        /// <summary>Gives the result of each command; when null, every command is done at once.</summary>
        public Func<ReceivedCommand, LinkCommandResult> CommandHandler;

        public readonly List<ReceivedEvent> ReceivedEvents = new();
        public readonly List<ReceivedCommand> Commands = new();
        public LinkClientStatistics LastStatistics { get; private set; }
        public int SnapshotRequests { get; private set; }
        public int Hellos { get; private set; }
        public int PeerCount => _peers.FindAll(p => p.Greeted && !p.Closed).Count;
        public IEnumerable<Feed> Feeds => _feeds.Values;

        /// <summary>The names the client gave in their hellos, of peers still connected.</summary>
        public List<string> PeerNames() => _peers.FindAll(p => p.Greeted && !p.Closed).ConvertAll(p => p.Name);

        public ILinkTransport Create(LinkHubAddress address)
        {
            LoopbackTransport t = new(this);
            return t;
        }

        internal void Register(LoopbackTransport t, ILinkTransportHandler handler) => _peers.Add(new Peer { Transport = t, Handler = handler });

        internal void FromClient(LoopbackTransport t, ReadOnlySpan<byte> frame)
        {
            Peer p = _peers.Find(x => x.Transport == t);
            if (p != null && !p.Closed) p.Inbox.Enqueue(frame.ToArray());
        }

        internal void CloseFromClient(LoopbackTransport t)
        {
            Peer p = _peers.Find(x => x.Transport == t);
            if (p != null) p.Closed = true;
        }

        // ------------------------------------------------------------------ feeds

        public Feed AddFeed(string name, LinkFeedKind kind, bool writable = false, bool takesCommands = false)
        {
            Feed f = new() { Id = _nextFeed++, Name = name, Kind = kind, Writable = writable, TakesCommands = takesCommands };
            _feeds[f.Id] = f;
            foreach (Peer p in Live()) Bind(p, f, true);
            return f;
        }

        public Feed FindFeed(string name)
        {
            foreach (Feed f in _feeds.Values)
                if (f.Name == name)
                    return f;
            return null;
        }

        public void RemoveFeed(Feed f)
        {
            if (!_feeds.Remove(f.Id)) return;
            foreach (Peer p in Live())
            {
                p.Bound.Remove(f.Id);
                SendEntry(p, f, LinkFeedFlags.Removed);
            }
        }

        public void Switch(Feed f, bool on, bool? commandsOn = null)
        {
            bool was = f.On;
            f.On = on;
            if (commandsOn.HasValue) f.CommandsOn = commandsOn.Value;
            byte flags = (byte)((f.On ? LinkFeedFlags.On : 0) | (f.CommandsOn && f.TakesCommands ? LinkFeedFlags.CommandsOn : 0));
            foreach (Peer p in Live())
            {
                // A hub's output tells every peer, since any may send on it (Protocol §8).
                if (!f.Writable && !p.Bound.Contains(f.Id)) continue;
                Send(p, new LinkFrame(LinkKind.FeedSwitched, new LinkFeedSwitched { Flags = flags }, f.Id));
                if (on && !was && f.Kind == LinkFeedKind.State) SendSnapshot(p, f);
            }
            if (on && !was) f.Sequence = 0;
        }

        // ------------------------------------------------------------------ publishing

        /// <summary>Sends messages on an events feed, each with its own time, in one frame.</summary>
        public void PublishEvents(Feed f, ReadOnlySpan<TimedMidiMessage> messages)
        {
            if (!f.On || messages.Length == 0) return;
            long baseTime = messages[0].Time;
            _writer.Header(LinkKind.Events, f.Id, f.Sequence++);
            _writer.I64(baseTime);
            foreach (TimedMidiMessage m in messages)
            {
                _writer.U32((uint)Math.Max(0, m.Time - baseTime));
                _writer.U32(m.Message.Word0);
                if (LinkEventRecord.WordCount(m.Message.Word0) > 1) _writer.U32(m.Message.Word1);
            }
            byte[] bytes = _writer.ToArray();
            foreach (Peer p in Live())
                if (p.Bound.Contains(f.Id))
                    p.Outbox.Enqueue(bytes);
        }

        public void PublishEvents(Feed f, long time, params MidiMessage[] messages)
        {
            TimedMidiMessage[] timed = new TimedMidiMessage[messages.Length];
            for (int i = 0; i < messages.Length; i++) timed[i] = new TimedMidiMessage(time, messages[i]);
            PublishEvents(f, timed);
        }

        /// <summary>Sends raw bytes as a frame to every subscriber of a feed (for records of unusual types).</summary>
        public void PublishRaw(Feed f, byte[] frame)
        {
            foreach (Peer p in Live())
                if (p.Bound.Contains(f.Id))
                    p.Outbox.Enqueue(frame);
        }

        /// <summary>The next frame of a feed will skip a number: a frame lost (Protocol §3).</summary>
        public void SkipSequence(Feed f) => f.Sequence++;

        /// <summary>The next state frame of a feed to each client will skip a number.</summary>
        public void SkipStateSequence(Feed f)
        {
            foreach (Peer p in Live()) NextStateSequence(p, f.Id);
        }

        public void PublishTime(Feed f, params LinkSegment[] segments)
        {
            LinkTimeFrame t = new();
            t.Segments.AddRange(segments);
            f.LastTime = LinkFrames.Encode(new LinkFrame(LinkKind.Time, t, f.Id, 0));
            if (!f.On) return;
            byte[] bytes = (byte[])f.LastTime.Clone();
            uint seq = f.Sequence++;
            bytes[4] = (byte)seq;
            bytes[5] = (byte)(seq >> 8);
            bytes[6] = (byte)(seq >> 16);
            bytes[7] = (byte)(seq >> 24);
            foreach (Peer p in Live())
                if (p.Bound.Contains(f.Id))
                    p.Outbox.Enqueue(bytes);
        }

        /// <summary>Replaces a state feed's tree and sends it to every subscriber.</summary>
        public void PublishSnapshot(Feed f, ulong revision, params LinkRecord[] records)
        {
            f.Revision = revision;
            f.Snapshot = new List<LinkRecord>(records);
            if (!f.On) return;
            foreach (Peer p in Live())
                if (p.Bound.Contains(f.Id))
                    SendSnapshot(p, f);
        }

        /// <summary>Sends one step of changes; the hub's copy of the tree is the snapshot records followed by these.</summary>
        public void PublishChanges(Feed f, ulong revision, params LinkRecord[] records)
        {
            f.Revision = revision;
            (f.Snapshot ??= new List<LinkRecord>()).AddRange(records);
            if (!f.On) return;
            LinkStateFrame s = new() { Revision = revision };
            s.Records.AddRange(records);
            foreach (Peer p in Live())
                if (p.Bound.Contains(f.Id))
                    Send(p, new LinkFrame(LinkKind.Changes, s, f.Id, NextStateSequence(p, f.Id)));
        }

        private void SendSnapshot(Peer p, Feed f)
        {
            if (f.Snapshot == null) return;
            LinkStateFrame s = new() { Revision = f.Revision };
            s.Records.AddRange(f.Snapshot);
            Send(p, new LinkFrame(LinkKind.Snapshot, s, f.Id, NextStateSequence(p, f.Id)));
        }

        private static uint NextStateSequence(Peer p, ushort feed)
        {
            p.StateSequence.TryGetValue(feed, out uint n);
            p.StateSequence[feed] = n + 1;
            return n;
        }

        /// <summary>Answers a command later, when <see cref="CommandHandler"/> returned null for it.</summary>
        public void Answer(ReceivedCommand command, LinkCommandStatus status, LinkCommandReason reason = LinkCommandReason.None, string text = "")
        {
            Peer p = _peers.Find(x => x.Id == command.Peer);
            if (p == null || p.Closed) return;
            Send(p, new LinkFrame(LinkKind.CommandResult, new LinkCommandResult { Number = command.Command.Number, Status = status, Reason = reason, Text = text }, command.Feed));
        }

        // ------------------------------------------------------------------ connections

        /// <summary>Closes every connection, as a hub that went away: clients see the connection lost.</summary>
        public void DropAll(string reason = "dropped")
        {
            foreach (Peer p in _peers)
            {
                if (p.Closed) continue;
                p.Closed = true;
                p.CloseReason = reason;
            }
        }

        /// <summary>Sends a goodbye to every client and closes.</summary>
        public void Stop()
        {
            foreach (Peer p in Live()) Send(p, new LinkFrame(LinkKind.Goodbye, new LinkReason { Reason = LinkGoodbyeReason.HubStopping, Text = "stopping" }));
            Pump();
            DropAll("the hub stopped");
            Pump();
        }

        /// <summary>Delivers everything, both ways, until nothing is left to do.</summary>
        public void Pump()
        {
            for (int round = 0; round < 64; round++)
            {
                bool worked = false;
                for (int i = 0; i < _peers.Count; i++)
                {
                    Peer p = _peers[i];
                    if (p.Closed)
                    {
                        if (!p.CloseDelivered)
                        {
                            p.CloseDelivered = true;
                            p.Transport.MarkClosed();
                            p.Handler.OnClosed(p.CloseReason);
                            worked = true;
                        }
                        continue;
                    }
                    if (!p.Opened)
                    {
                        p.Opened = true;
                        p.Transport.MarkOpen();
                        p.Handler.OnOpen();
                        worked = true;
                    }
                    while (p.Inbox.Count > 0 && !p.Closed)
                    {
                        OnFrame(p, p.Inbox.Dequeue());
                        worked = true;
                    }
                    while (p.Outbox.Count > 0 && !p.Closed)
                    {
                        p.Handler.OnFrame(p.Outbox.Dequeue());
                        worked = true;
                    }
                }
                _peers.RemoveAll(x => x.CloseDelivered);
                if (!worked) return;
            }
        }

        private IEnumerable<Peer> Live()
        {
            foreach (Peer p in _peers)
                if (p.Greeted && !p.Closed)
                    yield return p;
        }

        private void Send(Peer p, LinkFrame frame) => p.Outbox.Enqueue(LinkFrames.Encode(frame));

        private void OnFrame(Peer p, byte[] bytes)
        {
            if (!LinkHeader.TryRead(bytes, out LinkHeader h)) return;
            if (!p.Greeted)
            {
                if (h.Kind != LinkKind.Hello || !LinkFrames.TryDecode(bytes, out LinkFrame hf) || hf.Body is not LinkHello hello)
                {
                    Refuse(p, LinkRefuseReason.NotHello, "the first frame must be hello");
                    return;
                }
                Hellos++;
                if (hello.Major != LinkProtocol.Major)
                {
                    Refuse(p, LinkRefuseReason.Version, "another major version");
                    return;
                }
                if (RefuseWith != 0)
                {
                    Refuse(p, RefuseWith, "refused by the test");
                    return;
                }
                p.Greeted = true;
                p.Id = _nextPeer++;
                p.Name = hello.Name;
                Send(p, new LinkFrame(LinkKind.Welcome, new LinkWelcome { Major = LinkProtocol.Major, Minor = LinkProtocol.Minor, HubId = Id, PeerId = p.Id, HubTime = Clock.Now, HubName = Name }));
                LinkFeedList list = new() { Mode = 0 };
                foreach (Feed f in _feeds.Values) list.Entries.Add(EntryFor(p, f, 0));
                Send(p, new LinkFrame(LinkKind.FeedList, list));
                return;
            }
            if (h.Kind == LinkKind.Ping)
            {
                if (AnswerPings && bytes.Length >= 16)
                {
                    LinkPong pong = new() { PeerTime = BitConverter.ToInt64(bytes, 8), HubTime = Clock.Now };
                    Send(p, new LinkFrame(LinkKind.Pong, pong));
                }
                return;
            }
            if (h.Kind == LinkKind.Events)
            {
                if (_feeds.TryGetValue(h.Feed, out Feed f) && f.Writable && f.On && LinkFrames.TryDecode(bytes, out LinkFrame ef) && ef.Body is LinkEvents ev)
                    foreach (LinkEventRecord r in ev.Records)
                        ReceivedEvents.Add(new ReceivedEvent { Feed = h.Feed, Sequence = h.Sequence, Message = new TimedMidiMessage(ev.BaseTime + r.Offset, new MidiMessage(r.W0, r.W1)) });
                return;
            }
            if (!LinkFrames.TryDecode(bytes, out LinkFrame frame)) return;
            switch (frame.Body)
            {
                case LinkReason _ when h.Kind == LinkKind.Goodbye:
                    p.Closed = true;
                    p.CloseReason = "the client said goodbye";
                    break;
                case LinkClientStatistics s:
                    LastStatistics = s;
                    break;
                case LinkSubscribe s:
                    p.Subscriptions.RemoveAll(x => x.Pattern == s.Pattern);
                    p.Subscriptions.Add(s);
                    foreach (Feed f in _feeds.Values) Bind(p, f, false);
                    break;
                case LinkUnsubscribe u:
                    p.Subscriptions.RemoveAll(x => x.Pattern == u.Pattern);
                    foreach (Feed f in _feeds.Values) Bind(p, f, false);
                    break;
                case LinkSnapshotRequest _:
                    SnapshotRequests++;
                    if (_feeds.TryGetValue(h.Feed, out Feed sf) && p.Bound.Contains(sf.Id) && sf.On) SendSnapshot(p, sf);
                    break;
                case LinkDeclare d:
                {
                    Feed existing = FindFeed(d.Name);
                    if (existing == null)
                    {
                        existing = new Feed { Id = _nextFeed++, Name = d.Name, Kind = d.Kind, Publisher = p.Id, TakesCommands = (d.Flags & LinkFeedFlags.TakesCommands) != 0 };
                        _feeds[existing.Id] = existing;
                        foreach (Peer o in Live())
                            if (o != p)
                                Bind(o, existing, true);
                    }
                    SendEntry(p, existing, 0);
                    break;
                }
                case LinkCommand c:
                {
                    ReceivedCommand rc = new() { Feed = h.Feed, Peer = p.Id, Command = c };
                    Commands.Add(rc);
                    if (!_feeds.TryGetValue(h.Feed, out Feed f) || f.Kind != LinkFeedKind.State)
                    {
                        Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.NoPublisher, "no such feed");
                        break;
                    }
                    if (!f.CommandsOn || !f.TakesCommands)
                    {
                        Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.CommandsOff, "commands are off");
                        break;
                    }
                    if (CommandHandler == null)
                    {
                        Answer(rc, LinkCommandStatus.Done);
                        break;
                    }
                    LinkCommandResult result = CommandHandler(rc);
                    if (result != null) Answer(rc, result.Status, result.Reason, result.Text);
                    break;
                }
            }
        }

        private void Refuse(Peer p, ushort reason, string text)
        {
            Send(p, new LinkFrame(LinkKind.Refuse, new LinkReason { Reason = reason, Text = text }));
            // Deliver the refusal before the close.
            while (p.Outbox.Count > 0) p.Handler.OnFrame(p.Outbox.Dequeue());
            p.Closed = true;
            p.CloseReason = "refused";
        }

        private LinkFeedEntry EntryFor(Peer p, Feed f, byte extra)
        {
            byte flags = extra;
            if (f.On) flags |= LinkFeedFlags.On;
            if (f.CommandsOn && f.TakesCommands) flags |= LinkFeedFlags.CommandsOn;
            if (f.TakesCommands) flags |= LinkFeedFlags.TakesCommands;
            if (f.Writable) flags |= LinkFeedFlags.Writable;
            if (p.Bound.Contains(f.Id)) flags |= LinkFeedFlags.Subscribed;
            if (f.Publisher != 0 && f.Publisher == p.Id) flags |= LinkFeedFlags.Yours;
            return new LinkFeedEntry { Id = f.Id, Kind = f.Kind, Flags = flags, Publisher = f.Publisher, Name = f.Name };
        }

        private void SendEntry(Peer p, Feed f, byte extra)
        {
            LinkFeedList list = new() { Mode = 1 };
            list.Entries.Add(EntryFor(p, f, extra));
            Send(p, new LinkFrame(LinkKind.FeedList, list));
        }

        /// <summary>Makes a peer's subscriptions hold for a feed; announces a feed that is new.</summary>
        private void Bind(Peer p, Feed f, bool isNew)
        {
            bool wanted = f.Publisher != p.Id && p.Subscriptions.Exists(s => LinkPatterns.Matches(s.Pattern, f.Name));
            bool bound = p.Bound.Contains(f.Id);
            if (wanted && !bound)
            {
                p.Bound.Add(f.Id);
                p.StateSequence.Remove(f.Id);
                SendEntry(p, f, 0);
                if (f.On)
                {
                    if (f.Kind == LinkFeedKind.Time && f.LastTime != null) p.Outbox.Enqueue(f.LastTime);
                    if (f.Kind == LinkFeedKind.State) SendSnapshot(p, f);
                }
            }
            else if (!wanted && bound)
            {
                p.Bound.Remove(f.Id);
                SendEntry(p, f, 0);
            }
            else if (isNew)
            {
                SendEntry(p, f, 0);
            }
        }
    }

    /// <summary>A transport in memory to a <see cref="ScriptedHub"/>; frames move when the hub is pumped.</summary>
    public sealed class LoopbackTransport : ILinkTransport
    {
        private readonly ScriptedHub _hub;
        private bool _open, _closed, _registered;

        internal LoopbackTransport(ScriptedHub hub) => _hub = hub;

        public bool IsOpen => _open && !_closed;

        public void Open(ILinkTransportHandler handler)
        {
            if (_registered) throw new InvalidOperationException("A transport is opened once.");
            _registered = true;
            _hub.Register(this, handler);
        }

        public bool Send(ReadOnlySpan<byte> frame)
        {
            if (!_registered || _closed) return false;
            _hub.FromClient(this, frame);
            return true;
        }

        public void Close()
        {
            if (_closed) return;
            _closed = true;
            _hub.CloseFromClient(this);
        }

        internal void MarkOpen() => _open = true;
        internal void MarkClosed() => _open = false;

        public void Dispose() => Close();
    }
}
