using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    // The channels the client shares, and what it says of itself.
    public sealed partial class LinkClient
    {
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
    }
}
