using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    // What the client subscribes to, and the feeds the hub has.
    public sealed partial class LinkClient
    {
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
    }
}
