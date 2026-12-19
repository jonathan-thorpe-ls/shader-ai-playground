namespace Sonosthesia.Link
{
    /// <summary>
    /// The constants of the Link protocol, version 0.2 (<c>Link/Specs/Protocol.md</c>). The
    /// specification is the contract; this file and the Rust protocol crate are its two
    /// implementations, held together by the fixtures of <c>Link/Specs/Fixtures</c>.
    /// </summary>
    public static class LinkProtocol
    {
        public const ushort Major = 0;
        public const ushort Minor = 2;
        public const string WebSocketPath = "/link";
        public const string Subprotocol = "sonosthesia-link";
        public const int DefaultPort = 47400;
        public const string ServiceType = "_sonosthesia._tcp.local";
        public const int HeaderSize = 8;

        /// <summary>The ASCII bytes <c>SNLK</c> at the head of hello, as a little-endian word.</summary>
        public const uint Magic = 0x4B4C4E53;
    }

    /// <summary>The numbers of the kinds (Protocol §4).</summary>
    public static class LinkKind
    {
        public const byte Hello = 0x01;
        public const byte Welcome = 0x02;
        public const byte Refuse = 0x03;
        public const byte Goodbye = 0x04;
        public const byte Describe = 0x05;
        public const byte Ping = 0x10;
        public const byte Pong = 0x11;
        public const byte ClientStatistics = 0x12;
        public const byte FeedList = 0x20;
        public const byte Declare = 0x21;
        public const byte Subscribe = 0x22;
        public const byte Unsubscribe = 0x23;
        public const byte FeedSwitched = 0x24;
        public const byte Withdraw = 0x25;
        public const byte Events = 0x30;
        public const byte Time = 0x40;
        public const byte Snapshot = 0x50;
        public const byte Changes = 0x51;
        public const byte SnapshotRequest = 0x52;
        public const byte Command = 0x60;
        public const byte CommandResult = 0x61;
        public const byte Streams = 0x70;
        public const byte Demand = 0x71;

        /// <summary>The kind's name as the fixtures write it: <c>client-statistics</c>.</summary>
        public static string Name(byte kind) => kind switch
        {
            Hello => "hello",
            Welcome => "welcome",
            Refuse => "refuse",
            Goodbye => "goodbye",
            Describe => "describe",
            Ping => "ping",
            Pong => "pong",
            ClientStatistics => "client-statistics",
            FeedList => "feed-list",
            Declare => "declare",
            Subscribe => "subscribe",
            Unsubscribe => "unsubscribe",
            FeedSwitched => "feed-switched",
            Withdraw => "withdraw",
            Events => "events",
            Time => "time",
            Snapshot => "snapshot",
            Changes => "changes",
            SnapshotRequest => "snapshot-request",
            Command => "command",
            CommandResult => "command-result",
            Streams => "streams",
            Demand => "demand",
            _ => "unknown"
        };

        public static byte FromName(string name)
        {
            for (int k = 1; k < 0x80; k++)
                if (Name((byte)k) == name)
                    return (byte)k;
            return 0;
        }
    }

    /// <summary>Roles in hello (Protocol §6).</summary>
    public static class LinkRole
    {
        public const byte Client = 0x01;
        public const byte Source = 0x02;
    }

    /// <summary>Kinds of feed (Protocol §8).</summary>
    public enum LinkFeedKind : byte
    {
        Unknown = 0,
        Events = 1,
        Time = 2,
        State = 3,
        Channel = 4
    }

    /// <summary>Feed flags (Protocol §8).</summary>
    public static class LinkFeedFlags
    {
        public const byte On = 0x01;
        public const byte CommandsOn = 0x02;
        public const byte Removed = 0x04;
        public const byte Subscribed = 0x08;
        public const byte Yours = 0x10;
        public const byte Writable = 0x20;
        public const byte TakesCommands = 0x40;
    }

    /// <summary>Refuse reasons (Protocol §6).</summary>
    public static class LinkRefuseReason
    {
        public const ushort Version = 1;
        public const ushort NotHello = 2;
        public const ushort Full = 3;
        public const ushort Malformed = 4;
    }

    /// <summary>Goodbye reasons (Protocol §6).</summary>
    public static class LinkGoodbyeReason
    {
        public const ushort Closing = 0;
        public const ushort HubStopping = 1;
        public const ushort Malformed = 2;
        public const ushort TooSlow = 3;
    }

    /// <summary>Segment flags (Protocol §10).</summary>
    public static class LinkSegmentFlags
    {
        public const byte Playing = 0x01;
        public const byte Jump = 0x02;
    }

    /// <summary>Command result statuses (Protocol §12).</summary>
    public enum LinkCommandStatus : byte
    {
        Done = 0,
        Refused = 1,
        Replaced = 2,
        /// <summary>Not a status of the protocol: the connection was lost before the result came.</summary>
        Lost = 255
    }

    /// <summary>Command refusal reasons (Protocol §12).</summary>
    public enum LinkCommandReason : byte
    {
        None = 0,
        CommandsOff = 1,
        NoPublisher = 2,
        NoSuchNode = 3,
        NotInPart = 4,
        NoSuchAction = 5,
        BadValue = 6,
        ReadOnly = 7,
        Other = 8
    }
}
