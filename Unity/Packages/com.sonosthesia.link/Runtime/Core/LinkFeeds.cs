using System;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    /// <summary>
    /// One subscription of a client (Protocol §8): a feed name or pattern, and what the client
    /// does with the frames of the feeds it matches. The client calls the methods marked
    /// "receiving thread" on the thread that reads the socket; they must not block or allocate.
    /// </summary>
    public abstract class LinkFeedSink
    {
        protected LinkFeedSink(LinkClient client, string pattern)
        {
            Client = client;
            Pattern = pattern;
        }

        public LinkClient Client { get; }

        /// <summary>The name or pattern subscribed to.</summary>
        public string Pattern { get; }

        public abstract LinkFeedKind Kind { get; }

        /// <summary>The path patterns sent with the subscription (state feeds); empty for everything.</summary>
        public virtual IReadOnlyList<string> Paths => Array.Empty<string>();

        /// <summary>The id of the last feed bound to this subscription, 0 when none is.</summary>
        public ushort FeedId { get; internal set; }

        /// <summary>True when a feed is bound, switched on, and the connection is up.</summary>
        public bool IsBound { get; internal set; }

        public bool IsDisposed { get; private set; }

        /// <summary>Receiving thread: the records of an events frame.</summary>
        internal virtual void OnEvents(ushort feed, long baseTime, ReadOnlySpan<byte> records, long hubNow) { }

        /// <summary>Receiving thread: the segments of a time frame.</summary>
        internal virtual void OnTime(ReadOnlySpan<LinkSegment> segments) { }

        /// <summary>Main thread: a snapshot or changes frame.</summary>
        internal virtual void OnState(LinkFrame frame) { }

        /// <summary>Receiving thread or main thread: what was held may be incomplete (a gap, a switch off, the feed gone, the connection lost).</summary>
        internal virtual void OnInterrupted() { }

        /// <summary>Ends the subscription.</summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Client.Remove(this);
        }
    }

    /// <summary>
    /// The events of the feeds a pattern matches, as an input of the MIDI section (Design §13.4):
    /// times on the hub clock, read once per frame on the main thread, or taken on the receiving
    /// thread through <see cref="IMidiThreadInput"/>. A ring made at set-up holds what arrived
    /// between two reads; when it is full, the latest messages are dropped and counted.
    /// </summary>
    public sealed class LinkEventsFeed : LinkFeedSink, IMidiInput, IMidiThreadInput
    {
        private readonly TimedMidiMessage[] _ring;
        private int _head, _count;
        private readonly object _lock = new();
        private IMidiReceiver[] _receivers = Array.Empty<IMidiReceiver>();
        private long _interruptions;

        internal LinkEventsFeed(LinkClient client, string pattern, int capacity) : base(client, pattern)
        {
            _ring = new TimedMidiMessage[Math.Max(16, capacity)];
        }

        public override LinkFeedKind Kind => LinkFeedKind.Events;
        public string Name => Pattern;
        public IMidiClock Clock => Client.HubClock;
        public long Interruptions => Interlocked.Read(ref _interruptions);

        /// <summary>Messages received, and dropped because the ring was full.</summary>
        public long Received { get; private set; }
        public long Overflowed { get; private set; }

        /// <summary>Records skipped: UMP messages of three or four words, which the MIDI section does not carry, and utility messages.</summary>
        public long Skipped { get; private set; }

        public int Capacity => _ring.Length;

        internal override void OnEvents(ushort feed, long baseTime, ReadOnlySpan<byte> records, long hubNow)
        {
            LinkReader r = new(records);
            IMidiReceiver[] receivers = _receivers;
            while (r.Remaining > 0)
            {
                if (!LinkEventRecord.TryRead(ref r, out LinkEventRecord rec)) break;
                int type = (int)(rec.W0 >> 28);
                if (rec.Length > 2 || type == 0)
                {
                    Skipped++;
                    continue;
                }
                TimedMidiMessage m = new(baseTime + rec.Offset, new MidiMessage(rec.W0, rec.Length > 1 ? rec.W1 : 0));
                Client.ArrivalAges.Add(hubNow - m.Time);
                lock (_lock)
                {
                    Received++;
                    if (_count == _ring.Length)
                    {
                        Overflowed++;
                    }
                    else
                    {
                        _ring[(_head + _count) % _ring.Length] = m;
                        _count++;
                    }
                }
                for (int i = 0; i < receivers.Length; i++) receivers[i].Receive(in m);
            }
        }

        internal override void OnInterrupted() => Interlocked.Increment(ref _interruptions);

        public int Read(Span<TimedMidiMessage> destination)
        {
            int n;
            lock (_lock)
            {
                n = Math.Min(destination.Length, _count);
                for (int i = 0; i < n; i++)
                {
                    destination[i] = _ring[_head];
                    _head = (_head + 1) % _ring.Length;
                }
                _count -= n;
            }
            if (n > 0)
            {
                long now = Client.HubClock.Now;
                for (int i = 0; i < n; i++) Client.ApplicationAges.Add(now - destination[i].Time);
            }
            return n;
        }

        public void AddReceiver(IMidiReceiver receiver)
        {
            lock (_lock)
            {
                IMidiReceiver[] next = new IMidiReceiver[_receivers.Length + 1];
                Array.Copy(_receivers, next, _receivers.Length);
                next[_receivers.Length] = receiver;
                _receivers = next;
            }
        }

        public void RemoveReceiver(IMidiReceiver receiver)
        {
            lock (_lock)
            {
                int i = Array.IndexOf(_receivers, receiver);
                if (i < 0) return;
                IMidiReceiver[] next = new IMidiReceiver[_receivers.Length - 1];
                Array.Copy(_receivers, 0, next, 0, i);
                Array.Copy(_receivers, i + 1, next, i, _receivers.Length - i - 1);
                _receivers = next;
            }
        }
    }

    /// <summary>
    /// The musical time of a time feed (Design §8, Protocol §10): the segments received, merged.
    /// Read on the main thread with the hub clock's time; merging on the receiving thread
    /// allocates nothing.
    /// </summary>
    public sealed class LinkTimeFeed : LinkFeedSink
    {
        private readonly LinkTimeline _timeline = new();
        private readonly object _lock = new();
        private long _frames;

        internal LinkTimeFeed(LinkClient client, string pattern) : base(client, pattern) { }

        public override LinkFeedKind Kind => LinkFeedKind.Time;

        /// <summary>Time frames received; changes when the timeline does.</summary>
        public long Frames => Interlocked.Read(ref _frames);

        public long Jumps
        {
            get { lock (_lock) return _timeline.Jumps; }
        }

        /// <summary>True once a frame came, until the feed is switched off, goes, or the connection is lost.</summary>
        public bool IsCurrent { get; private set; }

        internal override void OnTime(ReadOnlySpan<LinkSegment> segments)
        {
            lock (_lock)
            {
                _timeline.Merge(segments);
                _timeline.Forget(Client.HubClock.Now - 1_000_000);
            }
            IsCurrent = true;
            Interlocked.Increment(ref _frames);
        }

        internal override void OnInterrupted() => IsCurrent = false;

        /// <summary>The segment that holds at a hub time.</summary>
        public bool TryGetSegment(long hubTime, out LinkSegment segment)
        {
            lock (_lock) return _timeline.TryAt(hubTime, out segment);
        }

        /// <summary>The first segment announced after a hub time: a change known before it happens.</summary>
        public bool TryGetNext(long hubTime, out LinkSegment segment)
        {
            lock (_lock) return _timeline.TryNextAfter(hubTime, out segment);
        }

        /// <summary>Copies the segments known, oldest first; returns how many.</summary>
        public int CopySegments(Span<LinkSegment> destination)
        {
            lock (_lock)
            {
                int n = Math.Min(destination.Length, _timeline.Count);
                for (int i = 0; i < n; i++) destination[i] = _timeline[i];
                return n;
            }
        }
    }

    /// <summary>A node of a state mirror (Protocol §11).</summary>
    public sealed class LinkStateNode
    {
        internal readonly List<LinkStateNode> ChildList = new();

        internal LinkStateNode(uint id, LinkStateNode parent, string name)
        {
            Id = id;
            Parent = parent;
            Name = name ?? string.Empty;
            if (parent == null) Path = string.Empty;
            else if (parent.Parent == null) Path = Name;
            else Path = parent.Path + "/" + Name;
        }

        public uint Id { get; }
        public LinkStateNode Parent { get; }
        public string Name { get; }
        public string Path { get; }
        public LinkValue Value { get; internal set; }
        public IReadOnlyList<string> Actions { get; internal set; } = Array.Empty<string>();
        public IReadOnlyList<LinkStateNode> Children => ChildList;

        /// <summary>The child of that name, or null.</summary>
        public LinkStateNode Child(string name)
        {
            foreach (LinkStateNode c in ChildList)
                if (c.Name == name)
                    return c;
            return null;
        }

        public override string ToString() => $"{Path} = {Value}";
    }

    /// <summary>
    /// A mirror of the part of a state feed that was subscribed to (Design §13.5): a tree of
    /// nodes by id and by path, applied on the main thread when the client drains. It is
    /// changed only by what the hub sends; <see cref="Set"/> and <see cref="Call"/> send
    /// commands, and their effect comes back as changes (Design §9.2).
    /// </summary>
    public sealed class LinkStateFeed : LinkFeedSink
    {
        private readonly string[] _paths;
        private readonly Dictionary<uint, LinkStateNode> _byId = new();
        private readonly Dictionary<string, LinkStateNode> _byPath = new();
        private readonly List<LinkStateNode> _removed = new();

        internal LinkStateFeed(LinkClient client, string name, string[] paths) : base(client, name)
        {
            _paths = paths ?? Array.Empty<string>();
            Root = new LinkStateNode(0, null, string.Empty);
            _byId[0] = Root;
        }

        public override LinkFeedKind Kind => LinkFeedKind.State;
        public override IReadOnlyList<string> Paths => _paths;

        public LinkStateNode Root { get; }

        /// <summary>The revision of the last frame applied.</summary>
        public ulong Revision { get; private set; }

        /// <summary>True when a snapshot was applied and nothing has interrupted the feed since.</summary>
        public bool IsCurrent { get; private set; }

        public int Snapshots { get; private set; }
        public int Steps { get; private set; }
        public int NodeCount => _byId.Count - 1;

        /// <summary>Main thread: a node's value changed (or it was declared with one).</summary>
        public event Action<LinkStateNode> ValueChanged;

        /// <summary>Main thread: nodes came or went, or a snapshot replaced the tree.</summary>
        public event Action<LinkStateFeed> TreeChanged;

        /// <summary>Main thread: a frame was applied.</summary>
        public event Action<LinkStateFeed> Applied;

        private volatile bool _interrupted;

        internal override void OnInterrupted() => _interrupted = true;

        public LinkStateNode Find(string path) => path != null && _byPath.TryGetValue(path, out LinkStateNode n) ? n : null;

        public LinkStateNode Find(uint id) => _byId.TryGetValue(id, out LinkStateNode n) ? n : null;

        public bool TryGetValue(string path, out LinkValue value)
        {
            LinkStateNode n = Find(path);
            value = n?.Value ?? default;
            return n != null;
        }

        /// <summary>Every node whose path matches a pattern, in no order.</summary>
        public void FindAll(string pattern, List<LinkStateNode> into)
        {
            foreach (LinkStateNode n in _byId.Values)
                if (n.Id != 0 && LinkPatterns.Matches(pattern, n.Path))
                    into.Add(n);
        }

        /// <summary>Sends a set command for a path (Protocol §12). False when the path is unknown or the client cannot send.</summary>
        public bool Set(string path, LinkValue value, Action<LinkCommandResult> done = null)
        {
            LinkStateNode n = Find(path);
            if (n == null)
            {
                done?.Invoke(new LinkCommandResult { Status = LinkCommandStatus.Refused, Reason = LinkCommandReason.NoSuchNode, Text = "not in the mirror" });
                return false;
            }
            return Client.SendCommand(this, new LinkCommand { Node = n.Id, Value = value }, done);
        }

        /// <summary>Sends a call command for a path (Protocol §12).</summary>
        public bool Call(string path, string action, Action<LinkCommandResult> done = null, params LinkValue[] arguments)
        {
            LinkStateNode n = Find(path);
            if (n == null)
            {
                done?.Invoke(new LinkCommandResult { Status = LinkCommandStatus.Refused, Reason = LinkCommandReason.NoSuchNode, Text = "not in the mirror" });
                return false;
            }
            LinkCommand c = new() { Node = n.Id, IsCall = true, Action = action ?? string.Empty };
            if (arguments != null) c.Arguments.AddRange(arguments);
            return Client.SendCommand(this, c, done);
        }

        internal override void OnState(LinkFrame frame)
        {
            if (frame.Body is not LinkStateFrame s) return;
            bool snapshot = frame.Kind == LinkKind.Snapshot;
            bool tree = false;
            if (snapshot)
            {
                Clear();
                tree = true;
                Snapshots++;
                IsCurrent = true;
                _interrupted = false;
            }
            else
            {
                Steps++;
                if (_interrupted) IsCurrent = false;
            }
            Revision = s.Revision;
            foreach (LinkRecord r in s.Records)
            {
                switch (r.Kind)
                {
                    case LinkRecordKind.Declare:
                    {
                        if (_byId.ContainsKey(r.Id)) RemoveNode(_byId[r.Id]);
                        LinkStateNode parent = Find(r.Parent);
                        if (parent == null) break;
                        LinkStateNode node = new(r.Id, parent, r.Name);
                        parent.ChildList.Add(node);
                        _byId[r.Id] = node;
                        _byPath[node.Path] = node;
                        tree = true;
                        break;
                    }
                    case LinkRecordKind.Set:
                    {
                        LinkStateNode node = Find(r.Id);
                        if (node == null || node.Id == 0) break;
                        node.Value = r.Value;
                        ValueChanged?.Invoke(node);
                        break;
                    }
                    case LinkRecordKind.Remove:
                    {
                        LinkStateNode node = Find(r.Id);
                        if (node == null || node.Id == 0) break;
                        RemoveNode(node);
                        tree = true;
                        break;
                    }
                    case LinkRecordKind.Actions:
                    {
                        LinkStateNode node = Find(r.Id);
                        if (node != null) node.Actions = r.Actions ?? Array.Empty<string>();
                        break;
                    }
                }
            }
            if (tree) TreeChanged?.Invoke(this);
            Applied?.Invoke(this);
        }

        private void RemoveNode(LinkStateNode node)
        {
            _removed.Clear();
            Collect(node, _removed);
            foreach (LinkStateNode n in _removed)
            {
                _byId.Remove(n.Id);
                if (_byPath.TryGetValue(n.Path, out LinkStateNode p) && p == n) _byPath.Remove(n.Path);
            }
            node.Parent?.ChildList.Remove(node);
        }

        private static void Collect(LinkStateNode node, List<LinkStateNode> into)
        {
            into.Add(node);
            foreach (LinkStateNode c in node.ChildList) Collect(c, into);
        }

        private void Clear()
        {
            Root.ChildList.Clear();
            _byId.Clear();
            _byPath.Clear();
            _byId[0] = Root;
        }

        /// <summary>Main thread, when the connection was lost or the feed went: the mirror keeps its tree and says it is stale.</summary>
        internal void MarkStale()
        {
            _interrupted = true;
            IsCurrent = false;
        }
    }

    /// <summary>
    /// A feed the client sends MIDI on (Protocol §9): a hub's MIDI output (<c>midi/out/...</c>,
    /// flag Writable), or a feed the client declared. An output of the MIDI section, on the hub
    /// clock. Sending allocates nothing.
    /// </summary>
    public sealed class LinkEventsOutput : IMidiOutput, IDisposable
    {
        private readonly MidiSoundingNotes _sounding = new();
        internal int FeedsVersion = -1;
        internal ushort Feed;
        internal uint Sequence;
        internal bool On;

        internal LinkEventsOutput(LinkClient client, string feedName)
        {
            Client = client;
            Name = feedName;
        }

        public LinkClient Client { get; }
        public string Name { get; }
        public IMidiClock Clock => Client.HubClock;

        /// <summary>Messages sent, and messages not sent because the feed was missing, off or the connection down.</summary>
        public long Sent { get; internal set; }
        public long Unsent { get; internal set; }

        /// <summary>The feed's id when one is known; 0 otherwise. Main thread.</summary>
        public ushort FeedId
        {
            get
            {
                Client.ResolveOutput(this);
                return Feed;
            }
        }

        /// <summary>True when the feed is known and on: what is sent now is sent. Main thread.</summary>
        public bool IsOpen
        {
            get
            {
                Client.ResolveOutput(this);
                return Feed != 0 && On && Client.IsConnected;
            }
        }

        public void Send(in TimedMidiMessage message)
        {
            if (Client.SendEvent(this, in message)) _sounding.Track(message.Message);
        }

        public void Silence()
        {
            long now = Client.HubClock.Now;
            while (_sounding.TryTakeNoteOff(out MidiMessage off))
            {
                TimedMidiMessage m = new(now, off);
                Client.SendEvent(this, in m);
            }
        }

        public int Sounding => _sounding.Count;

        public void Dispose() => Silence();
    }

    /// <summary>The hub clock as the client knows it: its own clock minus the offset (Design §7).</summary>
    public sealed class LinkHubClock : IMidiClock
    {
        private readonly LinkClient _client;
        internal LinkHubClock(LinkClient client) => _client = client;
        public long Now => _client.LocalClock.Now - _client.Offset;
    }
}
