using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// A hub in memory, for tests (plan §5.7): it speaks the
    /// protocol to clients over <see cref="LoopbackTransport"/>s, holds feeds the test makes, and
    /// does what the real hub does with hello, pings, subscriptions, declarations, events sent
    /// on writable feeds, snapshot requests and commands. Nothing moves until <see cref="Pump"/>
    /// is called: what a test sees depends only on what it did.
    /// <para>
    /// It does not filter state by path patterns: a subscriber gets the records it is given.
    /// </para>
    /// </summary>
    public sealed class ScriptedHub : ILinkPumpedTransports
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
            /// <summary>For a channel feed: what its owner declared, and the hub's last demand.</summary>
            public LinkChannelDescription Channel;
            public LinkDemand Demand;
            /// <summary>The name of the peer that declared it, empty for the hub's own.</summary>
            public string Owner = string.Empty;
            internal uint NextIn;
            internal bool HasIn;
            /// <summary>For a channel feed: the streams its owner has begun and not ended.</summary>
            public readonly HashSet<uint> LiveStreams = new();
        }

        /// <summary>A peer that is only listed in <c>hub/state</c>, for scenes and tests: a workstation or a tool that is not there.</summary>
        public sealed class ListedPeer
        {
            public uint Id;
            public string Name = string.Empty, Application = string.Empty, Address = "listed", Version = $"{LinkProtocol.Major}.{LinkProtocol.Minor}";
            public byte Kind;
            public readonly List<KeyValuePair<string, string>> About = new();
            public readonly List<(string name, byte access, string schema)> Channels = new();
        }

        /// <summary>A note output listed in <c>hub/state</c> (Channels.md §4, §8.2), for scenes and tests: the scripted hub plays nothing, the test says what sounds.</summary>
        public sealed class ListedNoteOutput
        {
            public string Name = string.Empty, Port = string.Empty, Mode = "mpe", Errors = string.Empty;
            public bool Bound = true;
            /// <summary>The hub's own delay of a contact to its bytes, in microseconds: the notes measured, their median, 99th percentile and worst.</summary>
            public long DelayCount, DelayMedian, DelayP99, DelayWorst;
            /// <summary>The keys sounding; written in order, each once, as the hub does.</summary>
            public readonly List<int> Keys = new();
        }

        /// <summary>
        /// A route as a function (plan §5.8): each record of <see cref="From"/> mapped, or dropped
        /// when it gives null, into <see cref="To"/>; or, since Link Phase 4 M8, worked by a
        /// <see cref="ILinkRouteWork"/> (a mapping graph), which numbers its own streams.
        /// </summary>
        public sealed class Route
        {
            public string Name = string.Empty;
            public bool On = true;
            public Feed From, To;
            /// <summary>What <c>hub/state</c> tells of its graph since 0.4, and what the call <c>graph</c> gives; a test sets them. With no text the call is refused, as for a route whose schemas are not known.</summary>
            public string Warnings = string.Empty, GraphText;
            public long Revision = 1;
            public Func<LinkStreamRecord, LinkStreamRecord> Map;
            public ILinkRouteWork Work;
            internal readonly Dictionary<uint, uint> Numbers = new();
        }

        public struct ReceivedStreams
        {
            public ushort Feed;
            public uint Sequence;
            public LinkStreams Streams;
        }

        private sealed class Peer
        {
            public LoopbackTransport Transport;
            public ILinkTransportHandler Handler;
            public bool Opened, Greeted, Closed, CloseDelivered;
            public string CloseReason = "closed";
            public uint Id;
            public string Name = string.Empty;
            public byte Kind;
            public string Application = string.Empty, Version = string.Empty;
            public long Since;
            public List<KeyValuePair<string, string>> About = new();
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
        private uint _nextStream = 1;
        private readonly List<Route> _routes = new();
        private readonly List<ListedPeer> _listed = new();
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
        public readonly List<ReceivedStreams> Streams = new();
        public LinkClientStatistics LastStatistics { get; private set; }
        public int SnapshotRequests { get; private set; }
        public int Hellos { get; private set; }
        public int PeerCount => _peers.FindAll(p => p.Greeted && !p.Closed).Count;
        public IEnumerable<Feed> Feeds => _feeds.Values;

        /// <summary>The names the client gave in their hellos, of peers still connected.</summary>
        public List<string> PeerNames() => _peers.FindAll(p => p.Greeted && !p.Closed).ConvertAll(p => p.Name);

        /// <summary>A connected peer's kind from its hello, or -1 when there is none of that name.</summary>
        public int KindOf(string peerName)
        {
            Peer p = _peers.Find(x => x.Greeted && !x.Closed && x.Name == peerName);
            return p == null ? -1 : p.Kind;
        }

        /// <summary>A connected peer's last description, or null.</summary>
        public List<KeyValuePair<string, string>> DescriptionOf(string peerName) => _peers.Find(x => x.Greeted && !x.Closed && x.Name == peerName)?.About;

        /// <summary>The ids of the connected peers, by name.</summary>
        public uint PeerIdOf(string peerName) => _peers.Find(x => x.Greeted && !x.Closed && x.Name == peerName)?.Id ?? 0;

        // ------------------------------------------------------------------ hub/state

        /// <summary>The hub's own state feed (Channels.md §4), published at each pump while set; null until <see cref="PublishesHubState"/>.</summary>
        public Feed HubState { get; private set; }

        /// <summary>The name of the hub session <c>hub/state</c> shows.</summary>
        public string SessionName = "Untitled";
        /// <summary>Takes the graphs that tools send to its routes (Channels.md §4.1), as the switch of the hub's window.</summary>
        public bool AcceptsGraphs;
        /// <summary>Why it refuses a graph that is sent, as the hub does one with an error; null when it takes it.</summary>
        public string RefusesGraph;

        public bool PublishesHubState
        {
            get => HubState != null;
            set
            {
                if (!value || HubState != null) return;
                HubState = AddFeed("hub/state", LinkFeedKind.State, takesCommands: true);
                HubState.Snapshot = new List<LinkRecord>();
            }
        }

        /// <summary>Lists a peer in <c>hub/state</c> that is not connected; returns it to add channels and pairs.</summary>
        public ListedPeer AddListedPeer(string name, byte kind, string application = "")
        {
            ListedPeer p = new() { Id = 1000 + (uint)_listed.Count, Name = name, Kind = kind, Application = application };
            _listed.Add(p);
            return p;
        }

        public void RemoveListedPeer(ListedPeer p) => _listed.Remove(p);

        private readonly List<ListedNoteOutput> _noteOutputs = new();

        /// <summary>Lists a note output in <c>hub/state</c>; set its keys to say what it sounds.</summary>
        public ListedNoteOutput AddNoteOutput(string name, string port, string mode = "mpe")
        {
            ListedNoteOutput o = new() { Name = name, Port = port, Mode = mode };
            _noteOutputs.Add(o);
            return o;
        }

        public void RemoveNoteOutput(ListedNoteOutput o) => _noteOutputs.Remove(o);

        private readonly Dictionary<string, (uint id, LinkValue value)> _stateNodes = new();
        private uint _nextNode = 1;

        private static string KindText(byte kind) => kind switch { 1 => "engine", 2 => "workstation", 3 => "tool", _ => "other" };
        private static string AccessText(byte access) => (access & 3) switch { 1 => "r", 2 => "w", _ => "rw" };
        private static string Segment(string s) => string.IsNullOrEmpty(s) ? "-" : s.Replace('/', '-');

        /// <summary>Publishes what changed in the hub's tree since the last time, as the hub's <c>TreeWriter</c> does.</summary>
        public void PublishHubState()
        {
            if (HubState == null) return;
            SortedDictionary<string, LinkValue> leaves = new(StringComparer.Ordinal)
            {
                ["hub/name"] = LinkValue.Of(Name),
                ["hub/id"] = LinkValue.Of(Id.ToString("x16")),
                ["hub/version"] = LinkValue.Of($"{LinkProtocol.Major}.{LinkProtocol.Minor}"),
                ["hub/address"] = LinkValue.Of("scripted"),
                ["hub/session"] = LinkValue.Of(SessionName),
                ["hub/accepts-graphs"] = LinkValue.Of(AcceptsGraphs)
            };
            foreach (Peer p in Live())
            {
                string b = $"peers/{p.Id}";
                leaves[b + "/name"] = LinkValue.Of(p.Name);
                leaves[b + "/application"] = LinkValue.Of(p.Application);
                leaves[b + "/kind"] = LinkValue.Of(KindText(p.Kind));
                leaves[b + "/version"] = LinkValue.Of(p.Version);
                leaves[b + "/address"] = LinkValue.Of("scripted");
                leaves[b + "/since"] = LinkValue.Of(p.Since);
                foreach (KeyValuePair<string, string> a in p.About) leaves[$"{b}/about/{Segment(a.Key)}"] = LinkValue.Of(a.Value);
            }
            foreach (ListedPeer p in _listed)
            {
                string b = $"peers/{p.Id}";
                leaves[b + "/name"] = LinkValue.Of(p.Name);
                leaves[b + "/application"] = LinkValue.Of(p.Application);
                leaves[b + "/kind"] = LinkValue.Of(KindText(p.Kind));
                leaves[b + "/version"] = LinkValue.Of(p.Version);
                leaves[b + "/address"] = LinkValue.Of(p.Address);
                leaves[b + "/since"] = LinkValue.Of(0L);
                foreach (KeyValuePair<string, string> a in p.About) leaves[$"{b}/about/{Segment(a.Key)}"] = LinkValue.Of(a.Value);
                foreach ((string name, byte access, string schema) c in p.Channels)
                {
                    string cb = $"{b}/channels/{Segment(c.name)}";
                    leaves[cb + "/access"] = LinkValue.Of(AccessText(c.access));
                    leaves[cb + "/schema"] = LinkValue.Of(c.schema);
                    leaves[cb + "/on"] = LinkValue.Of(true);
                    leaves[cb + "/wanted"] = LinkValue.Of(false);
                    leaves[cb + "/rate"] = LinkValue.Of(100L);
                    leaves[cb + "/streams"] = LinkValue.Of(0L);
                }
            }
            foreach (Feed f in _feeds.Values)
            {
                if (f.Channel == null) continue;
                string channel = f.Name.Substring(f.Name.LastIndexOf('/') + 1);
                string cb = $"peers/{f.Publisher}/channels/{Segment(channel)}";
                leaves[cb + "/access"] = LinkValue.Of(AccessText(f.Channel.Access));
                leaves[cb + "/schema"] = LinkValue.Of(f.Channel.Schema);
                leaves[cb + "/on"] = LinkValue.Of(f.On);
                leaves[cb + "/wanted"] = LinkValue.Of(f.Demand != null && f.Demand.Wanted);
                leaves[cb + "/rate"] = LinkValue.Of((long)(f.Demand?.Rate ?? 100));
                leaves[cb + "/streams"] = LinkValue.Of((long)f.LiveStreams.Count);
            }
            foreach (Route r in _routes)
            {
                string rb = $"routes/{Segment(r.Name)}";
                bool bound = _feeds.ContainsValue(r.From) && _feeds.ContainsValue(r.To);
                leaves[rb + "/on"] = LinkValue.Of(r.On);
                leaves[rb + "/bound"] = LinkValue.Of(bound);
                leaves[rb + "/from"] = LinkValue.Of($"{r.From.Owner}/{r.From.Name.Substring(r.From.Name.LastIndexOf('/') + 1)}");
                leaves[rb + "/to"] = LinkValue.Of($"{r.To.Owner}/{r.To.Name.Substring(r.To.Name.LastIndexOf('/') + 1)}");
                leaves[rb + "/errors"] = LinkValue.Of(bound ? "" : "missing-channel: an end is not shared");
                leaves[rb + "/warnings"] = LinkValue.Of(r.Warnings);
                leaves[rb + "/revision"] = LinkValue.Of(r.Revision);
                leaves[rb + "/streams"] = LinkValue.Of((long)r.Numbers.Count);
            }
            foreach (ListedNoteOutput o in _noteOutputs)
            {
                string nb = $"notes/{Segment(o.Name)}";
                List<int> keys = new(o.Keys);
                keys.Sort();
                leaves[nb + "/port"] = LinkValue.Of(o.Port);
                leaves[nb + "/mode"] = LinkValue.Of(o.Mode);
                leaves[nb + "/bound"] = LinkValue.Of(o.Bound);
                leaves[nb + "/errors"] = LinkValue.Of(o.Errors);
                leaves[nb + "/sounding"] = LinkValue.Of((long)keys.Count);
                leaves[nb + "/keys"] = LinkValue.Of(string.Join(" ", keys.Distinct()));
                leaves[nb + "/delay/count"] = LinkValue.Of(o.DelayCount);
                leaves[nb + "/delay/median"] = LinkValue.Of(o.DelayMedian);
                leaves[nb + "/delay/p99"] = LinkValue.Of(o.DelayP99);
                leaves[nb + "/delay/worst"] = LinkValue.Of(o.DelayWorst);
            }
            List<LinkRecord> records = DiffTree(leaves);
            if (records.Count > 0) PublishChanges(HubState, HubState.Revision + 1, records.ToArray());
        }

        private List<LinkRecord> DiffTree(SortedDictionary<string, LinkValue> leaves)
        {
            Dictionary<string, LinkValue> want = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, LinkValue> l in leaves)
            {
                for (int i = l.Key.IndexOf('/'); i >= 0; i = l.Key.IndexOf('/', i + 1))
                    want.TryAdd(l.Key.Substring(0, i), LinkValue.Nothing);
                want[l.Key] = l.Value;
            }
            List<LinkRecord> records = new();
            List<string> gone = new();
            foreach (string path in _stateNodes.Keys)
                if (!want.ContainsKey(path))
                    gone.Add(path);
            foreach (string path in gone)
            {
                int i = path.LastIndexOf('/');
                if (i < 0 || !gone.Contains(path.Substring(0, i))) records.Add(LinkRecord.Remove(_stateNodes[path].id));
            }
            foreach (string path in gone) _stateNodes.Remove(path);
            List<string> ordered = new(want.Keys);
            ordered.Sort((a, b) =>
            {
                string[] x = a.Split('/'), y = b.Split('/');
                for (int k = 0; k < Math.Min(x.Length, y.Length); k++)
                {
                    int c = string.CompareOrdinal(x[k], y[k]);
                    if (c != 0) return c;
                }
                return x.Length.CompareTo(y.Length);
            });
            foreach (string path in ordered)
            {
                LinkValue value = want[path];
                if (_stateNodes.TryGetValue(path, out (uint id, LinkValue value) node))
                {
                    if (!node.value.Equals(value))
                    {
                        _stateNodes[path] = (node.id, value);
                        records.Add(LinkRecord.Set(node.id, value));
                    }
                    continue;
                }
                int i = path.LastIndexOf('/');
                uint parent = i < 0 ? 0 : _stateNodes[path.Substring(0, i)].id;
                uint id = _nextNode++;
                records.Add(LinkRecord.Declare(id, parent, i < 0 ? path : path.Substring(i + 1)));
                if (!value.IsNothing) records.Add(LinkRecord.Set(id, value));
                // A route takes two actions (Channels.md §4.1).
                if (path.StartsWith("routes/", StringComparison.Ordinal) && path.IndexOf('/', 7) < 0) records.Add(LinkRecord.ActionsOf(id, "graph", "set-graph"));
                _stateNodes[path] = (id, value);
            }
            return records;
        }

        // ------------------------------------------------------------------ channels

        /// <summary>The channel feed <c>channel/&lt;owner&gt;/&lt;channel&gt;</c>, or null.</summary>
        public Feed FindChannel(string owner, string channel) => FindFeed($"channel/{owner.Replace('/', '-')}/{channel}");

        /// <summary>Sends a channel's owner a demand: wanted or not, the rate, the fields by index (Protocol §16.2).</summary>
        public void Demand(Feed f, bool wanted, byte rate = 100, params int[] fields)
        {
            if (f.Channel == null) return;
            int n = f.Channel.Fields.Count;
            byte[] mask = new byte[(n + 7) / 8];
            foreach (int i in fields)
                if (i >= 0 && i < n)
                    mask[i / 8] |= (byte)(1 << (i % 8));
            f.Demand = new LinkDemand { Wanted = wanted, Rate = rate, Mask = wanted ? mask : Array.Empty<byte>() };
            Peer owner = _peers.Find(x => x.Id == f.Publisher && x.Greeted && !x.Closed);
            if (owner != null) Send(owner, new LinkFrame(LinkKind.Demand, f.Demand, f.Id));
        }

        /// <summary>A demand of every field of a channel.</summary>
        public void DemandAll(Feed f, byte rate = 100)
        {
            if (f.Channel == null) return;
            int[] all = new int[f.Channel.Fields.Count];
            for (int i = 0; i < all.Length; i++) all[i] = i;
            Demand(f, true, rate, all);
        }

        /// <summary>
        /// Routes the streams of one channel feed into another, through a function on each
        /// record (null keeps it as it is). The hub numbers the destination's streams. The source
        /// is demanded every field, unless the test demands otherwise afterwards.
        /// </summary>
        public Route AddRoute(Feed from, Feed to, Func<LinkStreamRecord, LinkStreamRecord> map = null, string name = null)
        {
            Route r = new() { From = from, To = to, Map = map, Name = name ?? $"route {_routes.Count + 1}" };
            _routes.Add(r);
            DemandAll(from);
            return r;
        }

        /// <summary>
        /// Routes the streams of one channel feed into another through a work of its own, a
        /// mapping graph for one (Link Phase 4 M8): it is given each body of streams, and ticked
        /// at each <see cref="Pump"/> on the hub's clock.
        /// </summary>
        public Route AddRoute(Feed from, Feed to, ILinkRouteWork work, string name = null)
        {
            Route r = new() { From = from, To = to, Work = work, Name = name ?? $"route {_routes.Count + 1}" };
            _routes.Add(r);
            DemandAll(from);
            return r;
        }

        /// <summary>Ticks every route worked by an <see cref="ILinkRouteWork"/> at the hub clock's time; <see cref="Pump"/> does it first.</summary>
        public void TickRoutes()
        {
            long now = Clock.Now;
            foreach (Route r in _routes)
            {
                if (r.Work == null || !r.On) continue;
                LinkStreams o = new() { BaseTime = now };
                r.Work.OnTick(now, o);
                if (o.Records.Count > 0) SendStreams(r.To, o);
            }
        }

        private void EndWork(Route r, byte reason)
        {
            LinkStreams o = new() { BaseTime = Clock.Now };
            r.Work.EndAll(Clock.Now, reason, o);
            if (o.Records.Count > 0) SendStreams(r.To, o);
        }

        public void RemoveRoute(Route r)
        {
            if (!_routes.Remove(r)) return;
            if (r.Work != null)
            {
                EndWork(r, LinkEndReason.Reset);
                return;
            }
            // Its streams end with reset.
            LinkStreams s = new() { BaseTime = Clock.Now };
            foreach (uint n in r.Numbers.Values) s.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.End, Stream = n, Reason = LinkEndReason.Reset });
            r.Numbers.Clear();
            if (s.Records.Count > 0) SendStreams(r.To, s);
        }

        /// <summary>Sends streams to a writable channel's owner, with the feed's next number.</summary>
        public void SendStreams(Feed to, LinkStreams streams)
        {
            Peer owner = _peers.Find(x => x.Id == to.Publisher && x.Greeted && !x.Closed);
            if (owner == null || !to.On) return;
            Send(owner, new LinkFrame(LinkKind.Streams, streams, to.Id, to.Sequence++));
        }

        private void OnStreams(Peer p, LinkHeader h, LinkStreams st)
        {
            if (!_feeds.TryGetValue(h.Feed, out Feed f) || f.Publisher != p.Id || f.Channel == null) return;
            bool gap = f.HasIn && h.Sequence != f.NextIn;
            f.HasIn = true;
            f.NextIn = h.Sequence + 1;
            Streams.Add(new ReceivedStreams { Feed = h.Feed, Sequence = h.Sequence, Streams = st });
            if (gap) f.LiveStreams.Clear();
            foreach (LinkStreamRecord rec in st.Records)
            {
                if (rec.Kind == LinkStreamKind.Begin) f.LiveStreams.Add(rec.Stream);
                else if (rec.Kind == LinkStreamKind.End) f.LiveStreams.Remove(rec.Stream);
            }
            foreach (Route r in _routes)
            {
                if (r.From != f) continue;
                if (r.Work != null)
                {
                    if (gap) EndWork(r, LinkEndReason.SourceLost);
                    LinkStreams w = new() { BaseTime = st.BaseTime };
                    r.Work.OnStreams(st, w);
                    if (w.Records.Count > 0) SendStreams(r.To, w);
                    continue;
                }
                LinkStreams o = new() { BaseTime = st.BaseTime };
                if (gap)
                {
                    foreach (uint n in r.Numbers.Values) o.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.End, Stream = n, Reason = LinkEndReason.SourceLost });
                    r.Numbers.Clear();
                }
                foreach (LinkStreamRecord rec in st.Records)
                {
                    LinkStreamRecord m = r.Map == null ? rec : r.Map(rec);
                    if (m == null) continue;
                    if (rec.Kind == LinkStreamKind.Begin) r.Numbers[rec.Stream] = _nextStream++;
                    if (!r.Numbers.TryGetValue(rec.Stream, out uint number)) continue;
                    if (rec.Kind == LinkStreamKind.End) r.Numbers.Remove(rec.Stream);
                    o.Records.Add(new LinkStreamRecord { Kind = m.Kind, Stream = number, Offset = rec.Offset, Reason = m.Reason, Fields = m.Fields });
                }
                if (o.Records.Count > 0) SendStreams(r.To, o);
            }
        }

        /// <summary>A peer's channel feeds go with it; the routes that read them end their streams, source lost.</summary>
        private void RemoveChannelsOf(Peer p)
        {
            List<Feed> gone = new();
            foreach (Feed f in _feeds.Values)
                if (f.Channel != null && f.Publisher == p.Id)
                    gone.Add(f);
            foreach (Feed f in gone)
            {
                foreach (Route r in _routes)
                {
                    if (r.From == f && r.Work != null)
                    {
                        EndWork(r, LinkEndReason.SourceLost);
                        continue;
                    }
                    if (r.From != f || r.Numbers.Count == 0) continue;
                    LinkStreams s = new() { BaseTime = Clock.Now };
                    foreach (uint n in r.Numbers.Values) s.Records.Add(new LinkStreamRecord { Kind = LinkStreamKind.End, Stream = n, Reason = LinkEndReason.SourceLost });
                    r.Numbers.Clear();
                    SendStreams(r.To, s);
                }
                RemoveFeed(f);
            }
        }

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
                // A channel's owner is told too (Protocol §16.1).
                if (!f.Writable && !p.Bound.Contains(f.Id) && !(f.Channel != null && f.Publisher == p.Id)) continue;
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
        public void Answer(ReceivedCommand command, LinkCommandStatus status, LinkCommandReason reason = LinkCommandReason.None, string text = "", LinkValue value = default)
        {
            Peer p = _peers.Find(x => x.Id == command.Peer);
            if (p == null || p.Closed) return;
            Send(p, new LinkFrame(LinkKind.CommandResult, new LinkCommandResult { Number = command.Command.Number, Status = status, Reason = reason, Text = text, Value = value }, command.Feed));
        }

        /// <summary>A command on <c>hub/state</c>, as the hub answers it (Channels.md §4.1): nothing is set, and a route gives its graph.</summary>
        private void AnswerHubState(ReceivedCommand rc)
        {
            string path = null;
            foreach (KeyValuePair<string, (uint id, LinkValue value)> n in _stateNodes)
                if (n.Value.id == rc.Command.Node)
                    path = n.Key;
            if (path == null) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.NoSuchNode, "no such node");
            else if (!rc.Command.IsCall) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.ReadOnly, "hub/state is read-only");
            else if (_routes.Find(r => path == $"routes/{Segment(r.Name)}") is not Route route || rc.Command.Action is not ("graph" or "set-graph"))
                Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.NoSuchAction, "no such action");
            else if (rc.Command.Action == "set-graph") TakeGraph(rc, route);
            else if (route.GraphText == null) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.Other, "the route's schemas are not known yet");
            else Answer(rc, LinkCommandStatus.Done, value: LinkValue.Of(route.GraphText));
        }

        /// <summary>The call <c>set-graph</c>, with the hub's refusals but those of the graph itself, which it does not work: <see cref="RefusesGraph"/> stands for them.</summary>
        private void TakeGraph(ReceivedCommand rc, Route route)
        {
            List<LinkValue> a = rc.Command.Arguments;
            if (_peers.Find(p => p.Id == rc.Peer)?.Kind != LinkPeerKind.Tool) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.Other, "only a tool may send a graph");
            else if (!AcceptsGraphs) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.CommandsOff, "the hub does not accept graphs from tools");
            else if (a.Count != 2 || a[0].Type != LinkValueType.Text || a[1].Type != LinkValueType.Int) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.BadValue, "set-graph takes a graph file and the revision it replaces");
            else if (a[1].AsLong != route.Revision) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.Other, "the route's graph was changed in the hub meanwhile: get it first");
            else if (RefusesGraph != null) Answer(rc, LinkCommandStatus.Refused, LinkCommandReason.Other, RefusesGraph);
            else
            {
                route.GraphText = a[0].AsText;
                route.Revision++;
                Answer(rc, LinkCommandStatus.Done, value: LinkValue.Of(route.Revision));
            }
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
            if (HubState != null) PublishHubState();
            TickRoutes();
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
                            if (p.Greeted) RemoveChannelsOf(p);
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
                p.Kind = (byte)Math.Max(0, hello.PeerKind);
                p.Application = hello.Application ?? string.Empty;
                p.Version = $"{hello.Major}.{hello.Minor}";
                p.Since = Clock.Now;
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
                case LinkDeclare d when d.Kind == LinkFeedKind.Channel:
                {
                    string[] parts = d.Name.Split('/');
                    string owner = string.IsNullOrEmpty(p.Name) ? "-" : p.Name.Replace('/', '-');
                    bool valid = parts.Length == 3 && parts[0] == "channel" && parts[1] == owner && owner != "hub" && parts[2].Length > 0 && d.Channel != null && d.Channel.IsValid;
                    if (!valid)
                    {
                        LinkFeedList refused = new() { Mode = 1 };
                        refused.Entries.Add(new LinkFeedEntry { Id = 0, Kind = LinkFeedKind.Channel, Flags = LinkFeedFlags.Removed, Name = d.Name });
                        Send(p, new LinkFrame(LinkKind.FeedList, refused));
                        break;
                    }
                    Feed existing = FindFeed(d.Name);
                    if (existing == null)
                    {
                        existing = new Feed { Id = _nextFeed++, Name = d.Name, Kind = LinkFeedKind.Channel, Publisher = p.Id, Channel = d.Channel, Owner = p.Name };
                        _feeds[existing.Id] = existing;
                        foreach (Peer o in Live())
                            if (o != p)
                                SendEntry(o, existing, 0);
                        SendEntry(p, existing, 0);
                        Demand(existing, false);
                        // A route given before the channel was there reads it now.
                        foreach (Route r in _routes)
                            if (r.From == existing)
                                DemandAll(existing);
                        break;
                    }
                    SendEntry(p, existing, 0);
                    break;
                }
                case LinkDescribe dd:
                    p.About = new List<KeyValuePair<string, string>>(dd.Pairs);
                    break;
                case LinkWithdraw _:
                    if (_feeds.TryGetValue(h.Feed, out Feed wf) && wf.Publisher == p.Id) RemoveFeed(wf);
                    break;
                case LinkStreams st:
                    OnStreams(p, h, st);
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
                    if (f == HubState)
                    {
                        AnswerHubState(rc);
                        break;
                    }
                    if (CommandHandler == null)
                    {
                        Answer(rc, LinkCommandStatus.Done);
                        break;
                    }
                    LinkCommandResult result = CommandHandler(rc);
                    if (result != null) Answer(rc, result.Status, result.Reason, result.Text, result.Value);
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
            // A subscribe binds no channel feed (Protocol §16).
            bool wanted = f.Publisher != p.Id && f.Kind != LinkFeedKind.Channel && p.Subscriptions.Exists(s => LinkPatterns.Matches(s.Pattern, f.Name));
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

    /// <summary>
    /// The work of a route of the scripted hub that is not a function of each record: a mapping
    /// graph (Link Phase 4 M8), which keeps streams of its own, numbers them and lets them outlive
    /// their source. Times are microseconds on the hub's clock.
    /// </summary>
    public interface ILinkRouteWork
    {
        /// <summary>A body of streams of the source feed; the records it gives go into <paramref name="output"/>.</summary>
        void OnStreams(LinkStreams input, LinkStreams output);

        /// <summary>Time passed: a graph of time is worked out, when its tick is due.</summary>
        void OnTick(long now, LinkStreams output);

        /// <summary>Every stream ends, with this reason: the route was removed, or its source lost.</summary>
        void EndAll(long now, byte reason, LinkStreams output);
    }
}
