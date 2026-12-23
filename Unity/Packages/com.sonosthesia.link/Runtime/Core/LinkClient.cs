using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    /// <summary>The states of a client's connection (Design §13.2).</summary>
    public enum LinkConnectionState
    {
        Idle,
        Browsing,
        Connecting,
        Greeting,
        Connected,
        Waiting
    }

    public sealed class LinkClientSettings
    {
        /// <summary>The name the hub shows for this client.</summary>
        public string Name = "Unity";
        public string Application = "Unity";
        public byte Role = LinkRole.Client;
        /// <summary>The kind the hello gives (since 0.2): a game engine, unless said otherwise.</summary>
        public byte PeerKind = LinkPeerKind.Engine;
        /// <summary>Seconds to wait for the welcome after the socket opened (Protocol §6 gives the hub five).</summary>
        public double GreetingTimeout = 5.0;
        public double PingInterval = 0.25;
        /// <summary>The first pings after the welcome come faster, so that the offset is good at once.</summary>
        public double FastPingInterval = 0.02;
        public int FastPings = 10;
        public double StatisticsInterval = 1.0;
        public double RetryMinimum = 0.5;
        public double RetryMaximum = 8.0;
        /// <summary>The pongs the offset is chosen from: the one with the shortest round trip wins.</summary>
        public int OffsetWindow = 32;
    }

    /// <summary>
    /// A connection to a hub (Design §13): the state machine of §13.2 with reconnection, the
    /// clock offset from pings, the subscriptions and what the feeds they bind receive.
    /// <para>
    /// Threads (Design §13.3): <see cref="Update"/> runs on the main thread, once a frame, before
    /// anything reads a feed. The transport's thread decodes events, time and pongs straight into
    /// the feeds, allocating nothing; frames about the connection, feed lists, state and command
    /// results are decoded there and queued for <see cref="Update"/>.
    /// </para>
    /// </summary>
    public sealed class LinkClient : IDisposable
    {
        private sealed class Route
        {
            public ushort Feed;
            public LinkFeedKind Kind;
            public string Name;
            public volatile LinkFeedSink[] Sinks = Array.Empty<LinkFeedSink>();
            public bool HasSequence;
            public uint Next;
            public volatile bool On = true;
        }

        private sealed class Session : ILinkTransportHandler
        {
            public readonly LinkClient Client;
            public readonly ILinkTransport Transport;
            public readonly byte[] Hello;
            public volatile bool Opened, Closed;
            public string CloseReason;

            public Session(LinkClient client, ILinkTransport transport, byte[] hello)
            {
                Client = client;
                Transport = transport;
                Hello = hello;
            }

            public void OnOpen()
            {
                Opened = true;
                Transport.Send(Hello);
            }

            public void OnFrame(ReadOnlySpan<byte> frame) => Client.Receive(this, frame);

            public void OnClosed(string reason)
            {
                CloseReason = reason;
                Closed = true;
            }
        }

        private struct Incoming
        {
            public Session Session;
            public LinkFrame Frame;
            public Route Route;
        }

        private struct PendingCommand
        {
            public LinkStateFeed Feed;
            public Action<LinkCommandResult> Done;
            public long SentAt;
        }

        private readonly LinkClientSettings _settings;
        private readonly object _lock = new();
        private readonly object _sendLock = new();
        private readonly object _clockLock = new();
        private readonly LinkWriter _writer = new(512);
        private readonly ConcurrentQueue<Incoming> _incoming = new();
        private readonly Dictionary<ushort, LinkFeedEntry> _feeds = new();
        private readonly List<LinkFeedSink> _sinks = new();
        private readonly Dictionary<uint, PendingCommand> _pending = new();
        private readonly List<LinkHubInfo> _found = new();
        private readonly LinkSegment[] _segments = new LinkSegment[255];
        private readonly long[] _pongRoundTrips, _pongOffsets;
        private volatile Route[] _routes = new Route[64];

        private volatile Session _session;
        private LinkConnectionState _state;
        private LinkHubAddress? _address;
        private string _hubName;
        private string _closeReason;
        private ILinkHubBrowser _browser;
        private bool _browserStarted;
        private long _deadline, _retryAt, _nextPing, _nextStatistics;
        private double _retryDelay;
        private int _pingsSent;
        private long _offset;
        private int _pongCount, _pongNext;
        private long _gaps, _gapsReported;
        private uint _commandNumber;
        private int _feedsVersion;
        private readonly List<LinkChannelFeed> _channels = new();
        private volatile LinkChannelFeed[] _channelList = Array.Empty<LinkChannelFeed>();
        private volatile LinkChannelFeed[] _channelById = new LinkChannelFeed[64];
        private readonly List<KeyValuePair<string, string>> _description = new();

        public LinkClient(LinkClientSettings settings = null, ILinkTransportFactory transports = null, IMidiClock localClock = null)
        {
            _settings = settings ?? new LinkClientSettings();
            Transports = transports ?? new WebSocketTransportFactory();
            LocalClock = localClock ?? new StopwatchMidiClock();
            HubClock = new LinkHubClock(this);
            int window = Math.Max(1, _settings.OffsetWindow);
            _pongRoundTrips = new long[window];
            _pongOffsets = new long[window];
            _retryDelay = _settings.RetryMinimum;
        }

        public LinkClientSettings Settings => _settings;

        /// <summary>Makes the transport of each connection attempt; a change holds from the next attempt.</summary>
        public ILinkTransportFactory Transports { get; set; }
        public IMidiClock LocalClock { get; private set; }

        /// <summary>
        /// For tests: the clock read from the next connection on (the system's when null). Only
        /// while idle: call <see cref="Disconnect"/> first. A connection's offset to the hub is
        /// measured again at each connection, so nothing measured with the earlier clock is kept.
        /// </summary>
        public void UseLocalClock(IMidiClock clock)
        {
            if (_state != LinkConnectionState.Idle)
                throw new InvalidOperationException("the clock of a client changes only while it is idle");
            LocalClock = clock ?? new StopwatchMidiClock();
        }
        public IMidiClock HubClock { get; }

        /// <summary>This machine's clock minus the hub's, in microseconds (Protocol §7).</summary>
        public long Offset => Interlocked.Read(ref _offset);

        /// <summary>True once a pong gave the offset on this connection.</summary>
        public bool HasOffset { get; private set; }

        public LinkConnectionState State => _state;
        public bool IsConnected => _state == LinkConnectionState.Connected;

        /// <summary>The last reason a connection failed or ended, for a person.</summary>
        public string LastProblem { get; private set; } = string.Empty;

        /// <summary>The address of the hub of the current or last attempt.</summary>
        public LinkHubAddress? CurrentAddress { get; private set; }
        public string HubName { get; private set; } = string.Empty;
        public ulong HubId { get; private set; }
        public uint PeerId { get; private set; }

        /// <summary>Connections that reached a welcome.</summary>
        public int Connections { get; private set; }
        public long FramesReceived => Interlocked.Read(ref _framesReceived);
        private long _framesReceived;
        public long Gaps => Interlocked.Read(ref _gaps);

        /// <summary>Samples of the delays of Design §7, since the last statistics report.</summary>
        public LinkDelaySamples RoundTrips { get; } = new();
        public LinkDelaySamples ArrivalAges { get; } = new(8192);
        public LinkDelaySamples ApplicationAges { get; } = new(8192);
        public LinkDelaySamples CommandDelays { get; } = new(1024);

        /// <summary>The summaries of the last report (one statistics interval).</summary>
        public LinkDelaySummary LastRoundTrip { get; private set; }
        public LinkDelaySummary LastArrival { get; private set; }
        public LinkDelaySummary LastApplication { get; private set; }
        public LinkDelaySummary LastCommand { get; private set; }

        /// <summary>Main thread, from <see cref="Update"/>.</summary>
        public event Action<LinkConnectionState> StateChanged;
        public event Action FeedsChanged;

        /// <summary>Changes whenever the feed list does.</summary>
        public int FeedsVersion => Volatile.Read(ref _feedsVersion);

        // ------------------------------------------------------------------ target

        /// <summary>Connects to a typed address, skipping discovery, and keeps reconnecting until <see cref="Disconnect"/>.</summary>
        public void ConnectTo(LinkHubAddress address)
        {
            Disconnect();
            _address = address;
            _browser = null;
            Begin(LocalClock.Now);
        }

        /// <summary>Connects to the hub of that name, or to the first found when the name is empty, through a browser.</summary>
        public void ConnectToHub(string hubName, ILinkHubBrowser browser)
        {
            Disconnect();
            _address = null;
            _hubName = hubName ?? string.Empty;
            _browser = browser ?? throw new ArgumentNullException(nameof(browser));
            Begin(LocalClock.Now);
        }

        /// <summary>Closes the connection and stays idle.</summary>
        public void Disconnect()
        {
            if (_session != null)
            {
                bool wasConnected = _state == LinkConnectionState.Connected;
                CloseSession();
                if (wasConnected) OnLost();
            }
            StopBrowser();
            _retryDelay = _settings.RetryMinimum;
            SetState(LinkConnectionState.Idle);
        }

        public void Dispose() => Disconnect();

        private void Begin(long now)
        {
            if (_address.HasValue)
            {
                StartConnecting(_address.Value, now);
            }
            else if (_browser != null)
            {
                if (!_browserStarted)
                {
                    _browser.Start();
                    _browserStarted = true;
                }
                SetState(LinkConnectionState.Browsing);
            }
            else
            {
                SetState(LinkConnectionState.Idle);
            }
        }

        private void StopBrowser()
        {
            if (_browserStarted) _browser?.Stop();
            _browserStarted = false;
        }

        private void StartConnecting(LinkHubAddress address, long now)
        {
            CurrentAddress = address;
            _closeReason = null;
            ILinkTransport transport;
            try
            {
                transport = Transports.Create(address);
            }
            catch (Exception e)
            {
                Fail(e.Message, now);
                return;
            }
            LinkWriter w = new();
            LinkFrames.Encode(new LinkFrame(LinkKind.Hello, new LinkHello { Role = _settings.Role, Name = _settings.Name, Application = _settings.Application, PeerKind = _settings.PeerKind }), w);
            _session = new Session(this, transport, w.ToArray());
            SetState(LinkConnectionState.Connecting);
            _deadline = now + Micro(_settings.GreetingTimeout) * 2;
            transport.Open(_session);
        }

        private void CloseSession()
        {
            Session s = _session;
            _session = null;
            if (s == null) return;
            if (s.Transport.IsOpen)
            {
                Span<byte> bye = stackalloc byte[LinkProtocol.HeaderSize + 3];
                bye.Clear();
                bye[0] = LinkKind.Goodbye;
                s.Transport.Send(bye);
            }
            s.Transport.Close();
        }

        private void Fail(string reason, long now)
        {
            bool wasConnected = _state == LinkConnectionState.Connected;
            CloseSession();
            if (wasConnected) OnLost();
            LastProblem = _closeReason ?? reason ?? string.Empty;
            _closeReason = null;
            _retryAt = now + Micro(_retryDelay);
            _retryDelay = Math.Min(_settings.RetryMaximum, _retryDelay * 2);
            SetState(LinkConnectionState.Waiting);
        }

        private void SetState(LinkConnectionState state)
        {
            if (_state == state) return;
            _state = state;
            StateChanged?.Invoke(state);
        }

        private static long Micro(double seconds) => (long)(seconds * 1_000_000);

        // ------------------------------------------------------------------ main thread

        /// <summary>Drains what the receiving thread queued and moves the state machine on. Main thread, once a frame.</summary>
        public void Update()
        {
            long now = LocalClock.Now;
            Session s = _session;
            if (_state == LinkConnectionState.Connecting && s != null && s.Opened && !s.Closed)
            {
                SetState(LinkConnectionState.Greeting);
                _deadline = now + Micro(_settings.GreetingTimeout);
            }
            Drain(now);
            s = _session;
            switch (_state)
            {
                case LinkConnectionState.Browsing:
                    if (_browser != null && TryPick(out LinkHubAddress found)) StartConnecting(found, now);
                    break;
                case LinkConnectionState.Connecting:
                    if (s == null || s.Closed) Fail(s?.CloseReason ?? "closed", now);
                    else if (s.Opened)
                    {
                        SetState(LinkConnectionState.Greeting);
                        _deadline = now + Micro(_settings.GreetingTimeout);
                    }
                    else if (now > _deadline) Fail("the connection took too long", now);
                    break;
                case LinkConnectionState.Greeting:
                    if (s == null || s.Closed) Fail(s?.CloseReason ?? "closed", now);
                    else if (now > _deadline) Fail("no welcome from the hub", now);
                    break;
                case LinkConnectionState.Connected:
                    if (s == null || s.Closed)
                    {
                        Fail(s?.CloseReason ?? "closed", now);
                        break;
                    }
                    if (now >= _nextPing) SendPing(now);
                    if (now >= _nextStatistics) SendStatistics(now);
                    break;
                case LinkConnectionState.Waiting:
                    if (now >= _retryAt) Begin(now);
                    break;
            }
        }

        private bool TryPick(out LinkHubAddress address)
        {
            _found.Clear();
            _browser.CopyHubs(_found);
            foreach (LinkHubInfo h in _found)
            {
                if (string.IsNullOrEmpty(_hubName) || h.Name == _hubName)
                {
                    address = h.Address;
                    return true;
                }
            }
            address = default;
            return false;
        }

        private void Drain(long now)
        {
            bool feedsChanged = false;
            while (_incoming.TryDequeue(out Incoming item))
            {
                if (item.Session != _session) continue;
                LinkFrame f = item.Frame;
                switch (f.Kind)
                {
                    case LinkKind.Welcome:
                        if (_state is LinkConnectionState.Greeting or LinkConnectionState.Connecting && f.Body is LinkWelcome w)
                            OnWelcome(w, now);
                        break;
                    case LinkKind.Refuse:
                    case LinkKind.Goodbye:
                        if (f.Body is LinkReason r)
                        {
                            _closeReason = $"{LinkKind.Name(f.Kind)} {r.Reason}: {r.Text}";
                            _session?.Transport.Close();
                        }
                        break;
                    case LinkKind.FeedList:
                    case LinkKind.FeedSwitched:
                        feedsChanged = true;
                        if (f.Kind == LinkKind.FeedSwitched && item.Route != null && !item.Route.On)
                            foreach (LinkFeedSink sink in item.Route.Sinks)
                                if (sink is LinkStateFeed state)
                                    state.MarkStale();
                        break;
                    case LinkKind.Snapshot:
                    case LinkKind.Changes:
                        if (item.Route != null)
                            foreach (LinkFeedSink sink in item.Route.Sinks)
                                if (!sink.IsDisposed)
                                    sink.OnState(f);
                        break;
                    case LinkKind.CommandResult:
                        if (f.Body is LinkCommandResult result && _pending.TryGetValue(result.Number, out PendingCommand p))
                        {
                            _pending.Remove(result.Number);
                            CommandDelays.Add(now - p.SentAt);
                            p.Done?.Invoke(result);
                        }
                        break;
                }
            }
            if (feedsChanged)
            {
                RefreshBindings();
                FeedsChanged?.Invoke();
            }
        }

        private void OnWelcome(LinkWelcome w, long now)
        {
            HubName = w.HubName;
            HubId = w.HubId;
            PeerId = w.PeerId;
            Connections++;
            _retryDelay = _settings.RetryMinimum;
            LastProblem = string.Empty;
            SetState(LinkConnectionState.Connected);
            _pingsSent = 0;
            _nextPing = now;
            _nextStatistics = now + Micro(_settings.StatisticsInterval);
            _gapsReported = Gaps;
            List<(string pattern, List<string> paths)> subscriptions = Subscriptions();
            foreach ((string pattern, List<string> paths) in subscriptions) SendSubscribe(pattern, paths);
            SendDescription();
            foreach (LinkChannelFeed c in _channels) SendDeclare(c);
            SendPing(now);
        }

        /// <summary>Main thread: a connection that had a welcome ended. Every feed is told.</summary>
        private void OnLost()
        {
            Route[] routes = _routes;
            lock (_lock)
            {
                _feeds.Clear();
                _routes = new Route[64];
                _channelById = new LinkChannelFeed[64];
                Interlocked.Increment(ref _feedsVersion);
            }
            long lostAt = HubClock.Now;
            foreach (LinkChannelFeed c in _channels)
            {
                c.FeedId = 0;
                c.ClearDemand();
                c.Lost(lostAt);
                c.OutSequence = 0;
            }
            foreach (Route route in routes)
                if (route != null)
                    foreach (LinkFeedSink sink in route.Sinks)
                        sink.OnInterrupted();
            foreach (LinkFeedSink sink in _sinks)
            {
                if (sink is LinkStateFeed state) state.MarkStale();
                sink.IsBound = false;
                sink.FeedId = 0;
            }
            HasOffset = false;
            _pongCount = 0;
            if (_pending.Count > 0)
            {
                PendingCommand[] lost = new PendingCommand[_pending.Count];
                uint[] numbers = new uint[_pending.Count];
                _pending.Values.CopyTo(lost, 0);
                _pending.Keys.CopyTo(numbers, 0);
                _pending.Clear();
                for (int i = 0; i < lost.Length; i++)
                    lost[i].Done?.Invoke(new LinkCommandResult { Number = numbers[i], Status = LinkCommandStatus.Lost, Text = "the connection was lost" });
            }
            while (_incoming.TryDequeue(out _)) { }
            FeedsChanged?.Invoke();
        }

        private void SendPing(long now)
        {
            lock (_sendLock)
            {
                _writer.Header(LinkKind.Ping);
                _writer.I64(LocalClock.Now);
                SendWriter();
            }
            _pingsSent++;
            _nextPing = now + Micro(_pingsSent < _settings.FastPings ? _settings.FastPingInterval : _settings.PingInterval);
        }

        private void SendStatistics(long now)
        {
            _nextStatistics = now + Micro(_settings.StatisticsInterval);
            LastRoundTrip = RoundTrips.Summarise(true);
            LastArrival = ArrivalAges.Summarise(true);
            LastApplication = ApplicationAges.Summarise(true);
            LastCommand = CommandDelays.Summarise(true);
            long gaps = Gaps;
            uint since = (uint)Math.Max(0, gaps - _gapsReported);
            _gapsReported = gaps;
            lock (_sendLock)
            {
                _writer.Header(LinkKind.ClientStatistics);
                _writer.I64(Offset);
                _writer.U32(since);
                WriteMeasure(LastRoundTrip.ToMeasure());
                WriteMeasure(LastArrival.ToMeasure());
                WriteMeasure(LastApplication.ToMeasure());
                SendWriter();
            }
        }

        private void WriteMeasure(LinkMeasure m)
        {
            _writer.U32(m.Count);
            _writer.I32(m.Median);
            _writer.I32(m.P99);
            _writer.I32(m.Worst);
        }

        /// <summary>Call with <see cref="_sendLock"/> held.</summary>
        private bool SendWriter()
        {
            Session s = _session;
            return s != null && s.Transport.Send(_writer.Written);
        }

        // ------------------------------------------------------------------ subscriptions

        /// <summary>Subscribes to the events of the feeds a name or pattern matches, as a MIDI input.</summary>
        public LinkEventsFeed SubscribeEvents(string pattern, int capacity = 1024) => Add(new LinkEventsFeed(this, Check(pattern), capacity));

        /// <summary>Subscribes to a time feed. Name one feed: segments of several would be merged as one.</summary>
        public LinkTimeFeed SubscribeTime(string pattern) => Add(new LinkTimeFeed(this, Check(pattern)));

        /// <summary>Subscribes to the part of a state feed that the path patterns select (all of it with none). Takes a feed name, not a pattern: commands go to one feed.</summary>
        public LinkStateFeed SubscribeState(string feedName, params string[] paths)
        {
            Check(feedName);
            if (LinkPatterns.IsPattern(feedName)) throw new ArgumentException("A state subscription names one feed.", nameof(feedName));
            return Add(new LinkStateFeed(this, feedName, paths));
        }

        /// <summary>An output to a feed the client may send events on (a hub's <c>midi/out/...</c>).</summary>
        public LinkEventsOutput OpenOutput(string feedName)
        {
            return new LinkEventsOutput(this, Check(feedName));
        }

        private static string Check(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) throw new ArgumentException("A feed name or pattern is needed.", nameof(pattern));
            return pattern;
        }

        private T Add<T>(T sink) where T : LinkFeedSink
        {
            bool newPattern;
            lock (_lock)
            {
                newPattern = !_sinks.Exists(s => s.Pattern == sink.Pattern);
                _sinks.Add(sink);
                RebindLocked();
            }
            RefreshBindings();
            if (IsConnected)
            {
                SendSubscribe(sink.Pattern, PathsOf(sink.Pattern));
                // The hub sends a snapshot when it binds a feed or the paths change; a second
                // mirror of a feed already bound with the same paths asks for one.
                if (!newPattern && sink is LinkStateFeed && sink.FeedId != 0) RequestSnapshot(sink.FeedId);
            }
            return sink;
        }

        internal void Remove(LinkFeedSink sink)
        {
            bool last;
            lock (_lock)
            {
                _sinks.Remove(sink);
                last = !_sinks.Exists(s => s.Pattern == sink.Pattern);
                RebindLocked();
            }
            sink.IsBound = false;
            if (!IsConnected) return;
            if (last) SendUnsubscribe(sink.Pattern);
            else SendSubscribe(sink.Pattern, PathsOf(sink.Pattern));
        }

        /// <summary>The union of the path patterns of the subscriptions of a pattern; empty when one wants everything.</summary>
        private List<string> PathsOf(string pattern)
        {
            List<string> paths = new();
            lock (_lock)
            {
                foreach (LinkFeedSink s in _sinks)
                {
                    if (s.Pattern != pattern) continue;
                    if (s.Paths.Count == 0) return new List<string>();
                    foreach (string p in s.Paths)
                        if (!paths.Contains(p))
                            paths.Add(p);
                }
            }
            return paths;
        }

        private List<(string, List<string>)> Subscriptions()
        {
            List<string> patterns = new();
            lock (_lock)
                foreach (LinkFeedSink s in _sinks)
                    if (!patterns.Contains(s.Pattern))
                        patterns.Add(s.Pattern);
            List<(string, List<string>)> list = new();
            foreach (string p in patterns) list.Add((p, PathsOf(p)));
            return list;
        }

        private void SendSubscribe(string pattern, List<string> paths)
        {
            lock (_sendLock)
            {
                LinkFrames.Encode(new LinkFrame(LinkKind.Subscribe, new LinkSubscribe { Pattern = pattern, Paths = paths }), _writer);
                SendWriter();
            }
        }

        private void SendUnsubscribe(string pattern)
        {
            lock (_sendLock)
            {
                _writer.Header(LinkKind.Unsubscribe);
                _writer.Str8(pattern);
                SendWriter();
            }
        }

        /// <summary>Asks the hub for a snapshot of a state feed. Any thread; allocates nothing.</summary>
        public void RequestSnapshot(ushort feed)
        {
            Span<byte> frame = stackalloc byte[LinkProtocol.HeaderSize];
            frame.Clear();
            frame[0] = LinkKind.SnapshotRequest;
            frame[2] = (byte)feed;
            frame[3] = (byte)(feed >> 8);
            _session?.Transport.Send(frame);
        }

        // ------------------------------------------------------------------ feeds

        /// <summary>Copies the feeds the hub listed, in no order.</summary>
        public void CopyFeeds(List<LinkFeedEntry> into)
        {
            lock (_lock) into.AddRange(_feeds.Values);
        }

        public bool TryGetFeed(string name, out LinkFeedEntry entry)
        {
            lock (_lock)
            {
                foreach (LinkFeedEntry e in _feeds.Values)
                {
                    if (e.Name == name)
                    {
                        entry = e;
                        return true;
                    }
                }
            }
            entry = default;
            return false;
        }

        /// <summary>
        /// The feed an output sends on: the one of that name, or for a pattern the matching feed of
        /// lowest id, whether on or off; it must be Writable (a hub's output) or Yours (declared by
        /// this client). <paramref name="on"/> says whether it may be sent on now (Protocol §8).
        /// </summary>
        private bool TryGetOutputFeed(string name, out ushort id, out bool on)
        {
            const byte sendable = LinkFeedFlags.Writable | LinkFeedFlags.Yours;
            bool pattern = LinkPatterns.IsPattern(name);
            id = 0;
            on = false;
            lock (_lock)
            {
                foreach (LinkFeedEntry e in _feeds.Values)
                {
                    if ((e.Flags & sendable) == 0 || (e.Flags & LinkFeedFlags.Removed) != 0) continue;
                    if (pattern ? !LinkPatterns.Matches(name, e.Name) : e.Name != name) continue;
                    if (id != 0 && e.Id > id) continue;
                    id = e.Id;
                    on = (e.Flags & LinkFeedFlags.On) != 0;
                    if (!pattern) break;
                }
            }
            return id != 0;
        }

        /// <summary>Main thread: sets each sink's feed id and bound flag from the routes.</summary>
        private void RefreshBindings()
        {
            Route[] routes = _routes;
            foreach (LinkFeedSink s in _sinks)
            {
                s.IsBound = false;
            }
            foreach (Route r in routes)
            {
                if (r == null) continue;
                foreach (LinkFeedSink s in r.Sinks)
                {
                    s.FeedId = r.Feed;
                    s.IsBound = r.On && IsConnected;
                }
            }
        }

        /// <summary>With <see cref="_lock"/> held: the route of every subscribed feed gets the sinks that match it.</summary>
        private void RebindLocked()
        {
            Route[] routes = _routes;
            foreach (Route r in routes)
                if (r != null)
                    r.Sinks = Matching(r.Name, r.Kind);
        }

        private LinkFeedSink[] Matching(string name, LinkFeedKind kind)
        {
            int n = 0;
            foreach (LinkFeedSink s in _sinks)
                if (s.Kind == kind && LinkPatterns.Matches(s.Pattern, name))
                    n++;
            if (n == 0) return Array.Empty<LinkFeedSink>();
            LinkFeedSink[] result = new LinkFeedSink[n];
            n = 0;
            foreach (LinkFeedSink s in _sinks)
                if (s.Kind == kind && LinkPatterns.Matches(s.Pattern, name))
                    result[n++] = s;
            return result;
        }

        /// <summary>With <see cref="_lock"/> held: one entry of a feed list.</summary>
        private void ApplyEntryLocked(LinkFeedEntry e)
        {
            if (e.Kind == LinkFeedKind.Channel) ApplyChannelEntryLocked(e);
            Route[] routes = _routes;
            Route route = e.Id < routes.Length ? routes[e.Id] : null;
            bool removed = (e.Flags & LinkFeedFlags.Removed) != 0;
            bool subscribed = !removed && (e.Flags & LinkFeedFlags.Subscribed) != 0;
            if (removed) _feeds.Remove(e.Id);
            else _feeds[e.Id] = e;
            if (!subscribed)
            {
                if (route != null)
                {
                    routes[e.Id] = null;
                    foreach (LinkFeedSink s in route.Sinks) s.OnInterrupted();
                }
                return;
            }
            if (route == null)
            {
                if (e.Id >= routes.Length)
                {
                    Route[] grown = new Route[Math.Max(routes.Length * 2, e.Id + 1)];
                    Array.Copy(routes, grown, routes.Length);
                    routes = grown;
                    _routes = grown;
                }
                route = new Route { Feed = e.Id, Kind = e.Kind, Name = e.Name };
                route.Sinks = Matching(e.Name, e.Kind);
                route.On = (e.Flags & LinkFeedFlags.On) != 0;
                Volatile.Write(ref routes[e.Id], route);
            }
            else
            {
                route.On = (e.Flags & LinkFeedFlags.On) != 0;
            }
        }

        // ------------------------------------------------------------------ receiving thread

        private void Receive(Session session, ReadOnlySpan<byte> bytes)
        {
            if (session != _session) return;
            if (!LinkHeader.TryRead(bytes, out LinkHeader h)) return;
            Interlocked.Increment(ref _framesReceived);
            ReadOnlySpan<byte> body = bytes.Slice(LinkProtocol.HeaderSize);
            switch (h.Kind)
            {
                case LinkKind.Pong:
                    if (body.Length >= 16) OnPong(body);
                    return;
                case LinkKind.Events:
                {
                    Route route = RouteOf(h.Feed);
                    if (route == null || body.Length < 8) return;
                    CheckSequence(route, h.Sequence);
                    long baseTime = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(body);
                    long now = HubClock.Now;
                    LinkFeedSink[] sinks = route.Sinks;
                    for (int i = 0; i < sinks.Length; i++) sinks[i].OnEvents(h.Feed, baseTime, body.Slice(8), now);
                    return;
                }
                case LinkKind.Streams:
                {
                    LinkChannelFeed c = ChannelOf(h.Feed);
                    if (c == null || c.IsDisposed) return;
                    if (c.HasInSequence && h.Sequence != c.NextIn)
                    {
                        Interlocked.Increment(ref _gaps);
                        c.Lost(HubClock.Now);
                    }
                    c.HasInSequence = true;
                    c.NextIn = h.Sequence + 1;
                    c.Receive(body, HubClock.Now);
                    return;
                }
                case LinkKind.Demand:
                {
                    LinkChannelFeed c = ChannelOf(h.Feed);
                    if (c == null || !LinkFrames.TryDecode(bytes, out LinkFrame df) || df.Body is not LinkDemand d) return;
                    c.SetDemand(d);
                    return;
                }
                case LinkKind.Time:
                {
                    Route route = RouteOf(h.Feed);
                    if (route == null) return;
                    CheckSequence(route, h.Sequence);
                    LinkReader r = new(body);
                    int n = r.U8();
                    for (int i = 0; i < n; i++) _segments[i] = LinkSegment.Read(ref r);
                    if (!r.Ok || n == 0) return;
                    LinkFeedSink[] sinks = route.Sinks;
                    for (int i = 0; i < sinks.Length; i++) sinks[i].OnTime(new ReadOnlySpan<LinkSegment>(_segments, 0, n));
                    return;
                }
            }
            if (!LinkFrames.TryDecode(bytes, out LinkFrame frame)) return;
            Route frameRoute = null;
            switch (h.Kind)
            {
                case LinkKind.Welcome:
                    if (frame.Body is LinkWelcome w && !HasOffset) Interlocked.Exchange(ref _offset, LocalClock.Now - w.HubTime);
                    break;
                case LinkKind.FeedList:
                    if (frame.Body is LinkFeedList list)
                    {
                        lock (_lock)
                        {
                            if (list.Mode == 0)
                            {
                                HashSet<ushort> listed = new();
                                foreach (LinkFeedEntry e in list.Entries) listed.Add(e.Id);
                                List<ushort> gone = new();
                                foreach (ushort id in _feeds.Keys)
                                    if (!listed.Contains(id))
                                        gone.Add(id);
                                foreach (ushort id in gone)
                                {
                                    LinkFeedEntry e = _feeds[id];
                                    e.Flags |= LinkFeedFlags.Removed;
                                    ApplyEntryLocked(e);
                                }
                            }
                            foreach (LinkFeedEntry e in list.Entries) ApplyEntryLocked(e);
                            Interlocked.Increment(ref _feedsVersion);
                        }
                    }
                    break;
                case LinkKind.FeedSwitched:
                    if (frame.Body is LinkFeedSwitched sw)
                    {
                        bool on = (sw.Flags & LinkFeedFlags.On) != 0;
                        lock (_lock)
                        {
                            if (_feeds.TryGetValue(h.Feed, out LinkFeedEntry e))
                            {
                                e.Flags = (byte)((e.Flags & ~(LinkFeedFlags.On | LinkFeedFlags.CommandsOn)) | (sw.Flags & (LinkFeedFlags.On | LinkFeedFlags.CommandsOn)));
                                _feeds[h.Feed] = e;
                            }
                            Interlocked.Increment(ref _feedsVersion);
                        }
                        LinkChannelFeed channel = ChannelOf(h.Feed);
                        if (channel != null)
                        {
                            bool was = channel.On;
                            channel.On = on;
                            if (was && !on)
                            {
                                // Switched off: not wanted, and what the hub wrote ends (Protocol §16.3).
                                channel.ClearDemand();
                                channel.Lost(HubClock.Now);
                            }
                            if (on && !was) channel.HasInSequence = false;
                        }
                        frameRoute = RouteOf(h.Feed);
                        if (frameRoute != null)
                        {
                            bool was = frameRoute.On;
                            frameRoute.On = on;
                            if (was && !on)
                                foreach (LinkFeedSink s in frameRoute.Sinks)
                                    s.OnInterrupted();
                            if (on && !was) frameRoute.HasSequence = false;
                        }
                    }
                    break;
                case LinkKind.Snapshot:
                case LinkKind.Changes:
                    frameRoute = RouteOf(h.Feed);
                    if (frameRoute == null) return;
                    if (h.Kind == LinkKind.Snapshot) frameRoute.HasSequence = false;
                    CheckSequence(frameRoute, h.Sequence);
                    break;
                case LinkKind.Refuse:
                case LinkKind.Goodbye:
                case LinkKind.CommandResult:
                    break;
                default:
                    return;
            }
            _incoming.Enqueue(new Incoming { Session = session, Frame = frame, Route = frameRoute });
        }

        private Route RouteOf(ushort feed)
        {
            Route[] routes = _routes;
            return feed < routes.Length ? Volatile.Read(ref routes[feed]) : null;
        }

        /// <summary>Receiving thread: a number other than the next is a gap (Protocol §3).</summary>
        private void CheckSequence(Route route, uint sequence)
        {
            if (route.HasSequence && sequence != route.Next)
            {
                Interlocked.Increment(ref _gaps);
                LinkFeedSink[] sinks = route.Sinks;
                for (int i = 0; i < sinks.Length; i++) sinks[i].OnInterrupted();
                if (route.Kind == LinkFeedKind.State) RequestSnapshot(route.Feed);
            }
            route.HasSequence = true;
            route.Next = sequence + 1;
        }

        private void OnPong(ReadOnlySpan<byte> body)
        {
            long received = LocalClock.Now;
            long sent = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(body);
            long hub = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(body.Slice(8));
            long roundTrip = received - sent;
            if (roundTrip < 0) return;
            RoundTrips.Add(roundTrip);
            long offset = (sent + received) / 2 - hub;
            lock (_clockLock)
            {
                _pongRoundTrips[_pongNext] = roundTrip;
                _pongOffsets[_pongNext] = offset;
                _pongNext = (_pongNext + 1) % _pongRoundTrips.Length;
                if (_pongCount < _pongRoundTrips.Length) _pongCount++;
                int best = 0;
                for (int i = 1; i < _pongCount; i++)
                    if (_pongRoundTrips[i] < _pongRoundTrips[best])
                        best = i;
                Interlocked.Exchange(ref _offset, _pongOffsets[best]);
            }
            HasOffset = true;
        }

        // ------------------------------------------------------------------ channels

        /// <summary>
        /// Main thread: shares a control channel with the hub as a channel feed named
        /// <c>channel/&lt;this client's name&gt;/&lt;channel&gt;</c> (Protocol §16). It is declared now
        /// when connected, and after each welcome. A description that cannot be read is refused
        /// here, with its problem on the feed.
        /// </summary>
        public LinkChannelFeed ShareChannel(string channel, LinkChannelDescription description, int capacity = 1024)
        {
            if (string.IsNullOrEmpty(channel) || channel.Contains("/")) throw new ArgumentException("A channel's name is one segment, not empty: " + channel);
            LinkChannelFeed c = new(this, channel, description, capacity);
            foreach (LinkChannelFeed other in _channels)
                if (other.Channel == channel)
                    c.Problem = $"the channel '{channel}' is already shared by this connection";
            if (!description.IsValid) c.Problem = "the channel's description cannot be read (a field without a name, repeated, or no access)";
            if (!string.IsNullOrEmpty(c.Problem)) return c;
            _channels.Add(c);
            _channelList = _channels.ToArray();
            if (IsConnected) SendDeclare(c);
            return c;
        }

        /// <summary>The channel feeds this client shares.</summary>
        public IReadOnlyList<LinkChannelFeed> Channels => _channels;

        /// <summary>The name of a channel feed of this client: <c>channel/&lt;name&gt;/&lt;channel&gt;</c>, a <c>/</c> in the name made <c>-</c>.</summary>
        public string ChannelFeedName(string channel)
        {
            string owner = string.IsNullOrEmpty(_settings.Name) ? "-" : _settings.Name.Replace('/', '-');
            return $"channel/{owner}/{channel}";
        }

        internal void RemoveChannel(LinkChannelFeed c)
        {
            if (!_channels.Remove(c)) return;
            _channelList = _channels.ToArray();
            ushort id = c.FeedId;
            if (id != 0 && IsConnected)
            {
                lock (_sendLock)
                {
                    _writer.Header(LinkKind.Withdraw, id);
                    SendWriter();
                }
            }
            lock (_lock)
            {
                LinkChannelFeed[] byId = _channelById;
                if (id < byId.Length && byId[id] == c) byId[id] = null;
            }
            c.FeedId = 0;
            c.ClearDemand();
        }

        private void SendDeclare(LinkChannelFeed c)
        {
            c.FeedName = ChannelFeedName(c.Channel);
            c.Problem = string.Empty;
            lock (_sendLock)
            {
                LinkFrames.Encode(new LinkFrame(LinkKind.Declare, new LinkDeclare { Kind = LinkFeedKind.Channel, Name = c.FeedName, Channel = c.Description }), _writer);
                SendWriter();
            }
        }

        /// <summary>
        /// Main thread: what this client says of itself (Protocol §6, <c>Link/Specs/Channels.md</c>
        /// §3), sent now when connected and after each welcome, whole. 64 pairs at most.
        /// </summary>
        public void SetDescription(IReadOnlyList<KeyValuePair<string, string>> pairs)
        {
            _description.Clear();
            for (int i = 0; i < pairs.Count && i < 64; i++) _description.Add(pairs[i]);
            if (IsConnected) SendDescription();
        }

        /// <summary>The pairs last given to <see cref="SetDescription"/>.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Description => _description;

        private void SendDescription()
        {
            if (_description.Count == 0) return;
            LinkDescribe d = new();
            d.Pairs.AddRange(_description);
            lock (_sendLock)
            {
                LinkFrames.Encode(new LinkFrame(LinkKind.Describe, d), _writer);
                SendWriter();
            }
        }

        /// <summary>Main thread: sends a channel's frame with the feed's id and its next number.</summary>
        internal bool SendChannelFrame(LinkChannelFeed c, LinkWriter frame)
        {
            ushort id = c.FeedId;
            if (id == 0 || !IsConnected) return false;
            byte[] b = frame.Buffer;
            b[2] = (byte)id;
            b[3] = (byte)(id >> 8);
            uint seq = c.OutSequence;
            b[4] = (byte)seq;
            b[5] = (byte)(seq >> 8);
            b[6] = (byte)(seq >> 16);
            b[7] = (byte)(seq >> 24);
            bool sent;
            lock (_sendLock)
            {
                Session s = _session;
                sent = s != null && s.Transport.Send(frame.Written);
            }
            if (sent) c.OutSequence++;
            return sent;
        }

        private LinkChannelFeed ChannelOf(ushort feed)
        {
            LinkChannelFeed[] byId = _channelById;
            return feed < byId.Length ? Volatile.Read(ref byId[feed]) : null;
        }

        /// <summary>With <see cref="_lock"/> held: an entry of a channel feed, which may be one of this client's.</summary>
        private void ApplyChannelEntryLocked(LinkFeedEntry e)
        {
            LinkChannelFeed c = null;
            foreach (LinkChannelFeed x in _channelList)
                if (x.FeedName == e.Name)
                    c = x;
            if (c == null) return;
            bool removed = (e.Flags & LinkFeedFlags.Removed) != 0;
            bool yours = (e.Flags & LinkFeedFlags.Yours) != 0;
            LinkChannelFeed[] byId = _channelById;
            if (removed)
            {
                if (e.Id == 0)
                {
                    c.Problem = $"the hub refused '{e.Name}': its name or its description";
                    return;
                }
                if (c.FeedId == e.Id)
                {
                    if (e.Id < byId.Length) byId[e.Id] = null;
                    c.FeedId = 0;
                    c.ClearDemand();
                    c.Lost(HubClock.Now);
                }
                return;
            }
            if (!yours)
            {
                if (c.FeedId == 0) c.Problem = $"'{e.Name}' is shared by another peer of the same name (peer {e.Publisher})";
                return;
            }
            if (e.Id >= byId.Length)
            {
                LinkChannelFeed[] grown = new LinkChannelFeed[Math.Max(byId.Length * 2, e.Id + 1)];
                Array.Copy(byId, grown, byId.Length);
                byId = grown;
                _channelById = grown;
            }
            if (c.FeedId != e.Id)
            {
                c.OutSequence = 0;
                c.HasInSequence = false;
            }
            Volatile.Write(ref byId[e.Id], c);
            c.FeedId = e.Id;
            c.On = (e.Flags & LinkFeedFlags.On) != 0;
            c.Problem = string.Empty;
        }

        // ------------------------------------------------------------------ sending

        /// <summary>Main thread: finds the output's feed again when the feeds changed since it last looked.</summary>
        internal void ResolveOutput(LinkEventsOutput output)
        {
            int version = FeedsVersion;
            if (output.FeedsVersion == version) return;
            output.FeedsVersion = version;
            TryGetOutputFeed(output.Name, out ushort id, out bool on);
            if (id != output.Feed || (on && !output.On))
            {
                // A new feed, or the same switched on again: its numbers start again (Protocol §3).
                output.Feed = id;
                output.Sequence = 0;
            }
            output.On = on;
        }

        /// <summary>Main thread: sends one message on an output's feed. False when it cannot be sent now.</summary>
        internal bool SendEvent(LinkEventsOutput output, in TimedMidiMessage message)
        {
            ResolveOutput(output);
            if (output.Feed == 0 || !output.On || !IsConnected)
            {
                output.Unsent++;
                return false;
            }
            long now = HubClock.Now;
            long time = message.Time > now ? message.Time : now;
            uint w0 = message.Message.Word0;
            int words = LinkEventRecord.WordCount(w0);
            bool sent;
            lock (_sendLock)
            {
                _writer.Header(LinkKind.Events, output.Feed, output.Sequence);
                _writer.I64(time);
                _writer.U32(0);
                _writer.U32(w0);
                if (words > 1) _writer.U32(message.Message.Word1);
                for (int i = 2; i < words; i++) _writer.U32(0);
                sent = SendWriter();
            }
            if (!sent)
            {
                output.Unsent++;
                return false;
            }
            output.Sequence++;
            output.Sent++;
            return true;
        }

        /// <summary>Main thread: sends a command to a state feed's publisher (Protocol §12).</summary>
        internal bool SendCommand(LinkStateFeed feed, LinkCommand command, Action<LinkCommandResult> done)
        {
            if (!IsConnected || feed.FeedId == 0)
            {
                done?.Invoke(new LinkCommandResult { Status = LinkCommandStatus.Lost, Text = IsConnected ? "the feed is not bound" : "not connected" });
                return false;
            }
            command.Number = ++_commandNumber;
            bool sent;
            lock (_sendLock)
            {
                LinkFrames.Encode(new LinkFrame(LinkKind.Command, command, feed.FeedId), _writer);
                sent = SendWriter();
            }
            if (!sent)
            {
                done?.Invoke(new LinkCommandResult { Number = command.Number, Status = LinkCommandStatus.Lost, Text = "could not send" });
                return false;
            }
            _pending[command.Number] = new PendingCommand { Feed = feed, Done = done, SentAt = LocalClock.Now };
            return true;
        }

        /// <summary>Commands sent that have no result yet.</summary>
        public int PendingCommands => _pending.Count;
    }
}
