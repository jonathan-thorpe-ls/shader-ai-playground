using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Pitch;

namespace Sonosthesia.Link
{
    /// <summary>A MIDI port of the hub, as <c>hub/state</c> shows it.</summary>
    public sealed class LinkPortInfo
    {
        public string Name = string.Empty;
        public bool Output;
        public bool Open;
    }

    /// <summary>A channel shared with the hub: a peer's, or the hub's own (owner 0).</summary>
    public sealed class LinkChannelInfo
    {
        public uint Owner;
        public string OwnerName = string.Empty;
        public string Name = string.Empty;
        /// <summary><c>r</c>, <c>w</c> or <c>rw</c>.</summary>
        public string Access = string.Empty;
        public string Schema = string.Empty;
        public bool On = true;
        public bool Wanted;
        public int Rate;
        public int Streams;
        public bool Readable => Access.IndexOf('r') >= 0;
        public bool Writable => Access.IndexOf('w') >= 0;
    }

    /// <summary>A peer of the hub with its description and channels.</summary>
    public sealed class LinkPeerInfo
    {
        public uint Id;
        public string Name = string.Empty;
        public string Application = string.Empty;
        /// <summary><c>other</c>, <c>engine</c>, <c>workstation</c> or <c>tool</c>.</summary>
        public string Kind = "other";
        public string Address = string.Empty;
        /// <summary>The protocol version of its hello, <c>major.minor</c>; empty from a hub before 0.4, which does not tell it.</summary>
        public string Version = string.Empty;
        public long Since;
        /// <summary>True for the client that reads the directory.</summary>
        public bool IsSelf;
        public readonly List<KeyValuePair<string, string>> About = new();
        public readonly List<LinkChannelInfo> Channels = new();

        /// <summary>A pair of its description, or empty.</summary>
        public string AboutOf(string key)
        {
            foreach (KeyValuePair<string, string> p in About)
                if (p.Key == key)
                    return p.Value;
            return string.Empty;
        }

        public byte KindCode => Kind switch { "engine" => LinkPeerKind.Engine, "workstation" => LinkPeerKind.Workstation, "tool" => LinkPeerKind.Tool, _ => LinkPeerKind.Other };

        /// <summary>What it runs on, from its description: product and engine, platform, mode.</summary>
        public string Summary
        {
            get
            {
                List<string> parts = new();
                void Add(string v)
                {
                    if (!string.IsNullOrEmpty(v) && !parts.Contains(v)) parts.Add(v);
                }
                string product = AboutOf("product"), engine = AboutOf("engine");
                Add(string.IsNullOrEmpty(product) ? Application : product + (AboutOf("product.version") is { Length: > 0 } pv ? " " + pv : ""));
                if (!string.IsNullOrEmpty(engine)) Add(engine + (AboutOf("engine.version") is { Length: > 0 } ev ? " " + ev : ""));
                Add(AboutOf("mode"));
                Add(AboutOf("platform"));
                Add(AboutOf("xr"));
                return string.Join(", ", parts);
            }
        }
    }

    /// <summary>A route of the hub.</summary>
    public sealed class LinkRouteInfo
    {
        public string Name = string.Empty;
        public bool On;
        public bool Bound;
        /// <summary><c>owner/channel</c>; the owner may be <c>*</c> or <c>hub</c>.</summary>
        public string From = string.Empty, To = string.Empty;
        /// <summary>One a line; empty when bound.</summary>
        public string Errors = string.Empty;
        /// <summary>What its graph had to assume (Graphs.md §5), one a line, since 0.4; the route works.</summary>
        public string Warnings = string.Empty;
        /// <summary>The number that stands for its graph (Channels.md §4.1), since 0.4: compared for equality only; 0 when the hub does not tell it.</summary>
        public long Revision;
        public int Streams;

        /// <summary>True when the route only waits for a client that is not connected (Channels.md §7, <c>missing-client</c>).</summary>
        public bool IsWaiting
        {
            get
            {
                if (Bound || string.IsNullOrEmpty(Errors)) return false;
                foreach (string line in Errors.Split('\n'))
                    if (line.Length > 0 && !line.StartsWith("missing-client", StringComparison.Ordinal))
                        return false;
                return true;
            }
        }

        public string FromOwner => Owner(From);
        public string ToOwner => Owner(To);
        public string FromChannel => Channel(From);
        public string ToChannel => Channel(To);
        private static string Owner(string end) => end.IndexOf('/') is int i and >= 0 ? end.Substring(0, i) : end;
        private static string Channel(string end) => end.IndexOf('/') is int i and >= 0 ? end.Substring(i + 1) : string.Empty;
    }

    /// <summary>A note output of the hub (Phase 3 M10).</summary>
    public sealed class LinkNoteOutputInfo
    {
        public string Name = string.Empty;
        public string Port = string.Empty;
        public string Mode = string.Empty;
        public bool Bound;
        public int Sounding;
        /// <summary>Its errors, one a line; empty when it plays.</summary>
        public string Errors = string.Empty;
        /// <summary>The keys it sounds, each once, in order.</summary>
        public int[] Keys = System.Array.Empty<int>();
        /// <summary>
        /// The hub's own delay of a contact to its bytes, over its last notes (at most 512): from
        /// each note-on's time, as the contact's writer stamped it, to its bytes given to the
        /// port's writer, in microseconds. Zero count before any note.
        /// </summary>
        public long DelayCount, DelayMedian, DelayP99, DelayWorst;

        /// <summary>Whether it sounds a key now.</summary>
        public bool Sounds(int key) => System.Array.BinarySearch(Keys, key) >= 0;

        /// <summary>A key's name, middle C (60) being C4.</summary>
        public static string KeyName(int key) => NoteNames.Of(key);

        /// <summary>The keys of <c>notes/&lt;name&gt;/keys</c>: decimal numbers separated by spaces; anything else is skipped.</summary>
        public static int[] ParseKeys(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return System.Array.Empty<int>();
            string[] parts = text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            List<int> keys = new(parts.Length);
            foreach (string part in parts)
                if (int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int k) && k >= 0 && k < 128)
                    keys.Add(k);
            keys.Sort();
            return keys.Distinct().ToArray();
        }
    }

    /// <summary>
    /// The hub and everything connected to it, read from the hub's state feed <c>hub/state</c>
    /// (Channels.md §4, plan §5.5): the hub, its ports, its peers with their descriptions and
    /// channels, its own channels, the routes and the note outputs, as lists that are made again
    /// when the tree changes, after the frame that changed it is applied. No visuals. It reads
    /// only; the hub refuses any command on that feed.
    /// </summary>
    public sealed class LinkHubView : IDisposable
    {
        public const string FeedName = "hub/state";

        private readonly LinkClient _client;
        private readonly LinkStateFeed _feed;
        private bool _dirty = true;

        public LinkHubView(LinkClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _feed = client.SubscribeState(FeedName);
            _feed.ValueChanged += OnValue;
            _feed.TreeChanged += OnTree;
            _feed.Applied += OnApplied;
        }

        public LinkStateFeed Feed => _feed;
        public bool IsCurrent => _feed.IsCurrent;

        public string HubName { get; private set; } = string.Empty;
        public string HubId { get; private set; } = string.Empty;
        public string Version { get; private set; } = string.Empty;
        public string Address { get; private set; } = string.Empty;
        public string Session { get; private set; } = string.Empty;
        /// <summary>The hub takes graphs that tools send to its routes (Channels.md §4.1, since 0.4); its user switches it.</summary>
        public bool AcceptsGraphs { get; private set; }

        public IReadOnlyList<LinkPortInfo> Ports => _ports;
        public IReadOnlyList<LinkPeerInfo> Peers => _peers;
        /// <summary>The hub's own channels.</summary>
        public IReadOnlyList<LinkChannelInfo> HubChannels => _hubChannels;
        public IReadOnlyList<LinkRouteInfo> Routes => _routes;
        public IReadOnlyList<LinkNoteOutputInfo> NoteOutputs => _notes;

        /// <summary>Counts the times the lists were made again.</summary>
        public int Revision { get; private set; }

        /// <summary>Main thread: the lists were made again.</summary>
        public event Action<LinkHubView> Changed;

        private List<LinkPortInfo> _ports = new();
        private List<LinkPeerInfo> _peers = new();
        private List<LinkChannelInfo> _hubChannels = new();
        private List<LinkRouteInfo> _routes = new();
        private List<LinkNoteOutputInfo> _notes = new();
        private uint _self;

        public LinkPeerInfo FindPeer(uint id)
        {
            foreach (LinkPeerInfo p in _peers)
                if (p.Id == id)
                    return p;
            return null;
        }

        public LinkPeerInfo FindPeer(string name)
        {
            foreach (LinkPeerInfo p in _peers)
                if (p.Name == name)
                    return p;
            return null;
        }

        /// <summary>The peer that reads this, once the hub lists it.</summary>
        public LinkPeerInfo Self => FindPeer(_client.PeerId);

        private void OnValue(LinkStateNode node) => _dirty = true;
        private void OnTree(LinkStateFeed feed) => _dirty = true;

        private void OnApplied(LinkStateFeed feed)
        {
            if (!_dirty && _self == _client.PeerId) return;
            Rebuild();
        }

        /// <summary>Makes the lists again from the tree now. Called after each frame that changed it.</summary>
        public void Rebuild()
        {
            _dirty = false;
            _self = _client.PeerId;
            LinkStateNode root = _feed.Root;
            LinkStateNode hub = root.Child("hub");
            HubName = Text(hub, "name");
            HubId = Text(hub, "id");
            Version = Text(hub, "version");
            Address = Text(hub, "address");
            Session = Text(hub, "session");
            AcceptsGraphs = Bool(hub, "accepts-graphs");

            List<LinkPortInfo> ports = new();
            LinkStateNode portsNode = root.Child("ports");
            if (portsNode != null)
                foreach (LinkStateNode direction in portsNode.Children)
                    foreach (LinkStateNode port in direction.Children)
                        ports.Add(new LinkPortInfo { Name = port.Name, Output = direction.Name == "out", Open = Bool(port, "open") });

            List<LinkPeerInfo> peers = new();
            LinkStateNode peersNode = root.Child("peers");
            if (peersNode != null)
                foreach (LinkStateNode n in peersNode.Children)
                {
                    if (!uint.TryParse(n.Name, out uint id)) continue;
                    LinkPeerInfo p = new()
                    {
                        Id = id,
                        Name = Text(n, "name"),
                        Application = Text(n, "application"),
                        Kind = Text(n, "kind") is { Length: > 0 } k ? k : "other",
                        Address = Text(n, "address"),
                        Version = Text(n, "version"),
                        Since = n.Child("since")?.Value.AsLong ?? 0,
                        IsSelf = id == _self && _self != 0
                    };
                    LinkStateNode about = n.Child("about");
                    if (about != null)
                        foreach (LinkStateNode a in about.Children)
                            p.About.Add(new KeyValuePair<string, string>(a.Name, a.Value.AsText));
                    LinkStateNode channels = n.Child("channels");
                    if (channels != null)
                        foreach (LinkStateNode c in channels.Children)
                            p.Channels.Add(ChannelOf(c, id, p.Name));
                    peers.Add(p);
                }
            peers.Sort((a, b) => a.Id.CompareTo(b.Id));

            List<LinkChannelInfo> hubChannels = new();
            LinkStateNode own = root.Child("channels");
            if (own != null)
                foreach (LinkStateNode c in own.Children)
                    hubChannels.Add(ChannelOf(c, 0, "hub"));

            List<LinkRouteInfo> routes = new();
            LinkStateNode routesNode = root.Child("routes");
            if (routesNode != null)
                foreach (LinkStateNode r in routesNode.Children)
                    routes.Add(new LinkRouteInfo
                    {
                        Name = r.Name,
                        On = Bool(r, "on"),
                        Bound = Bool(r, "bound"),
                        From = Text(r, "from"),
                        To = Text(r, "to"),
                        Errors = Text(r, "errors"),
                        Warnings = Text(r, "warnings"),
                        Revision = r.Child("revision")?.Value.AsLong ?? 0,
                        Streams = (int)(r.Child("streams")?.Value.AsLong ?? 0)
                    });

            List<LinkNoteOutputInfo> notes = new();
            LinkStateNode notesNode = root.Child("notes");
            if (notesNode != null)
                foreach (LinkStateNode o in notesNode.Children)
                    notes.Add(new LinkNoteOutputInfo
                    {
                        Name = o.Name,
                        Port = Text(o, "port"),
                        Mode = Text(o, "mode"),
                        Bound = Bool(o, "bound"),
                        Sounding = (int)(o.Child("sounding")?.Value.AsLong ?? 0),
                        Errors = Text(o, "errors"),
                        Keys = LinkNoteOutputInfo.ParseKeys(Text(o, "keys")),
                        DelayCount = o.Child("delay")?.Child("count")?.Value.AsLong ?? 0,
                        DelayMedian = o.Child("delay")?.Child("median")?.Value.AsLong ?? 0,
                        DelayP99 = o.Child("delay")?.Child("p99")?.Value.AsLong ?? 0,
                        DelayWorst = o.Child("delay")?.Child("worst")?.Value.AsLong ?? 0
                    });

            _ports = ports;
            _peers = peers;
            _hubChannels = hubChannels;
            _routes = routes;
            _notes = notes;
            Revision++;
            Changed?.Invoke(this);
        }

        private static LinkChannelInfo ChannelOf(LinkStateNode c, uint owner, string ownerName) => new()
        {
            Owner = owner,
            OwnerName = ownerName,
            Name = c.Name,
            Access = Text(c, "access"),
            Schema = Text(c, "schema"),
            On = c.Child("on") == null || Bool(c, "on"),
            Wanted = Bool(c, "wanted"),
            Rate = (int)(c.Child("rate")?.Value.AsLong ?? 0),
            Streams = (int)(c.Child("streams")?.Value.AsLong ?? 0)
        };

        private static string Text(LinkStateNode parent, string child) => parent?.Child(child)?.Value.AsText ?? string.Empty;
        private static bool Bool(LinkStateNode parent, string child) => parent?.Child(child)?.Value.AsBool ?? false;

        public void Dispose()
        {
            _feed.ValueChanged -= OnValue;
            _feed.TreeChanged -= OnTree;
            _feed.Applied -= OnApplied;
            _feed.Dispose();
        }
    }
}
