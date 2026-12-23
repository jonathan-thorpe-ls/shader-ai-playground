using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    // The receiving thread: frames to feeds, sequences, the clock's answers.
    public sealed partial class LinkClient
    {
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
    }
}
