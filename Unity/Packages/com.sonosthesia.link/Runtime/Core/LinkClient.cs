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

    /// <summary>How the hub of a connection was found (Protocol §13).</summary>
    public enum LinkHubFound
    {
        /// <summary>No hub yet.</summary>
        Not,
        /// <summary>Its address was given.</summary>
        ByAddress,
        /// <summary>By browsing, by its name.</summary>
        ByName,
        /// <summary>By browsing: the first found on the network.</summary>
        OnTheNetwork,
        /// <summary>It answered on this machine before one was found on the network.</summary>
        OnThisMachine
    }

    public sealed class LinkClientSettings
    {
        /// <summary>Where a client that takes the first hub it finds looks on its own machine (Protocol §13).</summary>
        public LinkHubAddress ThisMachine = new("127.0.0.1");
        /// <summary>Seconds between two looks on this machine while no hub is found.</summary>
        public double ThisMachineInterval = 2.0;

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
    public sealed partial class LinkClient : IDisposable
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
        // While browsing for the first hub: the next look on this machine, and an address found by
        // browsing that just failed, which waits for the look on this machine to end.
        private long _nextLocal;
        private LinkHubAddress? _failed;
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
        public bool HasOffset
        {
            get => _hasOffset;
            private set => _hasOffset = value;
        }

        // Written by the main thread and by the receiving one.
        private volatile bool _hasOffset;

        public LinkConnectionState State => _state;
        public bool IsConnected => _state == LinkConnectionState.Connected;

        /// <summary>The last reason a connection failed or ended, for a person.</summary>
        public string LastProblem { get; private set; } = string.Empty;

        /// <summary>The address of the hub of the current or last attempt.</summary>
        public LinkHubAddress? CurrentAddress { get; private set; }
        public string HubName { get; private set; } = string.Empty;

        /// <summary>How the hub of the present connection was found; <see cref="LinkHubFound.Not"/> while there is none.</summary>
        public LinkHubFound Found { get; private set; }

        /// <summary>True when the client takes the first hub it finds, and so looks on this machine too.</summary>
        public bool TakesFirstFound => !_address.HasValue && _browser != null && string.IsNullOrEmpty(_hubName);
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
            _failed = null;
            Begin(LocalClock.Now);
        }

        /// <summary>
        /// Connects to the hub of that name, through a browser; or, when the name is empty, to the
        /// first found (Protocol §13): it browses and looks on this machine at once, and a hub
        /// found by browsing before the one here has welcomed it is taken instead.
        /// </summary>
        public void ConnectToHub(string hubName, ILinkHubBrowser browser)
        {
            Disconnect();
            _address = null;
            _hubName = hubName ?? string.Empty;
            _browser = browser ?? throw new ArgumentNullException(nameof(browser));
            _failed = null;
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
            Found = LinkHubFound.Not;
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
                _nextLocal = now;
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
            if (!OpenSession(address, now, out string problem))
            {
                Fail(problem, now);
                return;
            }
            SetState(LinkConnectionState.Connecting);
        }

        private bool OpenSession(LinkHubAddress address, long now, out string problem)
        {
            CurrentAddress = address;
            _closeReason = null;
            problem = null;
            ILinkTransport transport;
            try
            {
                transport = Transports.Create(address);
            }
            catch (Exception e)
            {
                problem = e.Message;
                return false;
            }
            LinkWriter w = new();
            LinkFrames.Encode(new LinkFrame(LinkKind.Hello, new LinkHello { Role = _settings.Role, Name = _settings.Name, Application = _settings.Application, PeerKind = _settings.PeerKind }), w);
            _session = new Session(this, transport, w.ToArray());
            _deadline = now + Micro(_settings.GreetingTimeout) * 2;
            transport.Open(_session);
            return true;
        }

        /// <summary>
        /// Looks on this machine while browsing for the first hub (Protocol §13). The state stays
        /// <see cref="LinkConnectionState.Browsing"/>: the connection opened here is dropped for a
        /// hub found by browsing, until its welcome comes.
        /// </summary>
        private void LookOnThisMachine(long now)
        {
            Session s = _session;
            if (s == null)
            {
                if (now < _nextLocal) return;
                if (OpenSession(_settings.ThisMachine, now, out string problem)) return;
                NotHere(problem, now);
            }
            else if (s.Closed) NotHere(_closeReason ?? s.CloseReason, now);
            else if (now > _deadline) NotHere("no welcome", now);
        }

        private void NotHere(string reason, long now)
        {
            CloseSession();
            _failed = null;
            _nextLocal = now + Micro(_settings.ThisMachineInterval);
            LastProblem = $"No hub found on the network yet, and none at {_settings.ThisMachine.Host}:{_settings.ThisMachine.Port}" +
                          (_closeReason != null ? $" that takes this client ({_closeReason})" : string.IsNullOrEmpty(reason) ? "" : $" ({reason})") + ".";
            _closeReason = null;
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
            else if (TakesFirstFound) _failed = CurrentAddress;
            Found = LinkHubFound.Not;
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
            // Before the drain: a hub found by browsing goes before a welcome not yet read (Protocol §13).
            if (_state == LinkConnectionState.Browsing && _browser != null && TryPick(out LinkHubAddress found))
            {
                CloseSession();
                StartConnecting(found, now);
            }
            Drain(now);
            s = _session;
            switch (_state)
            {
                case LinkConnectionState.Browsing:
                    if (TakesFirstFound) LookOnThisMachine(now);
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
                // The same hub as the one that answers here, or one that just failed while this machine is asked.
                if (TakesFirstFound && _session != null && h.Address.Equals(_settings.ThisMachine)) continue;
                if (TakesFirstFound && _failed is LinkHubAddress failed && h.Address.Equals(failed)) continue;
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
                        if (_state is LinkConnectionState.Greeting or LinkConnectionState.Connecting or LinkConnectionState.Browsing && f.Body is LinkWelcome w)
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
            Found = _address.HasValue ? LinkHubFound.ByAddress
                : !string.IsNullOrEmpty(_hubName) ? LinkHubFound.ByName
                : _state == LinkConnectionState.Browsing ? LinkHubFound.OnThisMachine : LinkHubFound.OnTheNetwork;
            _failed = null;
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
    }
}
