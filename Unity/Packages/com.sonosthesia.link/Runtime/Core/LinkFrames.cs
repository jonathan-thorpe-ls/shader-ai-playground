using System;
using System.Collections.Generic;

namespace Sonosthesia.Link
{
    /// <summary>
    /// One record of an events frame (Protocol §9): an offset from the frame's base time and one
    /// UMP message of one to four words. A value; reading and writing allocate nothing.
    /// </summary>
    public readonly struct LinkEventRecord
    {
        public readonly uint Offset;
        public readonly uint W0, W1, W2, W3;
        public readonly byte Length;

        public LinkEventRecord(uint offset, uint w0, uint w1 = 0, uint w2 = 0, uint w3 = 0, int length = -1)
        {
            Offset = offset;
            W0 = w0;
            W1 = w1;
            W2 = w2;
            W3 = w3;
            Length = (byte)(length < 0 ? WordCount(w0) : length);
        }

        public uint Word(int i) => i switch { 0 => W0, 1 => W1, 2 => W2, _ => W3 };

        /// <summary>The number of words of a UMP message, from its first word's message type.</summary>
        public static int WordCount(uint word0) => (word0 >> 28) switch
        {
            0 or 1 or 2 or 6 or 7 => 1,
            3 or 4 or 8 or 9 or 10 => 2,
            11 or 12 => 3,
            _ => 4
        };

        public void Write(LinkWriter w)
        {
            w.U32(Offset);
            for (int i = 0; i < Length; i++) w.U32(Word(i));
        }

        /// <summary>Reads one record; false when the bytes end inside it.</summary>
        public static bool TryRead(ref LinkReader r, out LinkEventRecord record)
        {
            uint offset = r.U32();
            uint w0 = r.U32();
            int n = WordCount(w0);
            uint w1 = n > 1 ? r.U32() : 0;
            uint w2 = n > 2 ? r.U32() : 0;
            uint w3 = n > 3 ? r.U32() : 0;
            record = new LinkEventRecord(offset, w0, w1, w2, w3, n);
            return r.Ok;
        }
    }

    public sealed class LinkHello
    {
        public ushort Major = LinkProtocol.Major, Minor = LinkProtocol.Minor;
        public byte Role;
        public string Name = "", Application = "";
        /// <summary>The peer's kind (since 0.2), <see cref="LinkPeerKind"/>; -1 for a hello of 0.1 that does not say.</summary>
        public int PeerKind = -1;
    }

    public sealed class LinkWelcome
    {
        public ushort Major, Minor;
        public ulong HubId;
        public uint PeerId;
        public long HubTime;
        public string HubName = "";
    }

    /// <summary>Refuse and goodbye.</summary>
    public sealed class LinkReason
    {
        public ushort Reason;
        public string Text = "";
    }

    public sealed class LinkPing
    {
        public long PeerTime;
    }

    public sealed class LinkPong
    {
        public long PeerTime, HubTime;
    }

    public struct LinkMeasure
    {
        public uint Count;
        public int Median, P99, Worst;
    }

    public sealed class LinkClientStatistics
    {
        public long Offset;
        public uint Gaps;
        public LinkMeasure RoundTrip, Arrival, Application;
    }

    public struct LinkFeedEntry
    {
        public ushort Id;
        public LinkFeedKind Kind;
        public byte Flags;
        public uint Publisher;
        public string Name;
    }

    public sealed class LinkFeedList
    {
        /// <summary>0 complete, 1 changes.</summary>
        public byte Mode;
        public List<LinkFeedEntry> Entries = new();
    }

    public sealed class LinkDeclare
    {
        public LinkFeedKind Kind;
        public byte Flags;
        public string Name = "";
        /// <summary>For a channel feed (since 0.2): its description.</summary>
        public LinkChannelDescription Channel;
    }

    public sealed class LinkSubscribe
    {
        public string Pattern = "";
        public List<string> Paths = new();
    }

    public sealed class LinkUnsubscribe
    {
        public string Pattern = "";
    }

    public sealed class LinkFeedSwitched
    {
        public byte Flags;
    }

    public sealed class LinkEvents
    {
        public long BaseTime;
        public List<LinkEventRecord> Records = new();
    }

    public sealed class LinkTimeFrame
    {
        public List<LinkSegment> Segments = new();
    }

    /// <summary>Snapshot and changes (Protocol §11).</summary>
    public sealed class LinkStateFrame
    {
        public ulong Revision;
        public List<LinkRecord> Records = new();
    }

    public sealed class LinkSnapshotRequest
    {
    }

    public sealed class LinkCommand
    {
        public uint Number, Node;
        public bool IsCall;
        public LinkValue Value;
        public string Action = "";
        public List<LinkValue> Arguments = new();
    }

    public sealed class LinkCommandResult
    {
        public uint Number;
        public LinkCommandStatus Status;
        public LinkCommandReason Reason;
        public string Text = "";
        /// <summary>What the action gives, since 0.4 (Protocol §12); nothing when it gives nothing, and from a hub before 0.4.</summary>
        public LinkValue Value;
    }

    /// <summary>A frame of a kind this implementation does not know: skipped (Protocol §5).</summary>
    public sealed class LinkUnknown
    {
        public byte[] Bytes = Array.Empty<byte>();
    }

    /// <summary>
    /// A frame as an object: the header and a body of one of the classes above. Decoding and
    /// encoding through it allocate; the client uses it for frames about the connection, feeds,
    /// state and commands, and reads and writes events, pings and pongs without it.
    /// </summary>
    public sealed class LinkFrame
    {
        public byte Kind, Flags;
        public ushort Feed;
        public uint Sequence;
        public object Body;

        public LinkFrame(byte kind, object body, ushort feed = 0, uint sequence = 0, byte flags = 0)
        {
            Kind = kind;
            Body = body;
            Feed = feed;
            Sequence = sequence;
            Flags = flags;
        }

        public T As<T>() where T : class => Body as T;

        public override string ToString() => $"{LinkKind.Name(Kind)} feed {Feed} seq {Sequence}";
    }

    /// <summary>Encodes and decodes every kind of frame (Protocol §6 to §12).</summary>
    public static class LinkFrames
    {
        public static byte[] Encode(LinkFrame frame)
        {
            LinkWriter w = new();
            Encode(frame, w);
            return w.ToArray();
        }

        /// <summary>Clears the writer and writes the frame.</summary>
        public static void Encode(LinkFrame f, LinkWriter w)
        {
            w.Header(f.Kind, f.Feed, f.Sequence, f.Flags);
            switch (f.Body)
            {
                case LinkHello h:
                    w.U32(LinkProtocol.Magic);
                    w.U16(h.Major);
                    w.U16(h.Minor);
                    w.U8(h.Role);
                    w.Str8(h.Name);
                    w.Str8(h.Application);
                    if (h.PeerKind >= 0) w.U8((byte)h.PeerKind);
                    break;
                case LinkWelcome h:
                    w.U16(h.Major);
                    w.U16(h.Minor);
                    w.U64(h.HubId);
                    w.U32(h.PeerId);
                    w.I64(h.HubTime);
                    w.Str8(h.HubName);
                    break;
                case LinkReason r:
                    w.U16(r.Reason);
                    w.Str16(r.Text);
                    break;
                case LinkPing p:
                    w.I64(p.PeerTime);
                    break;
                case LinkPong p:
                    w.I64(p.PeerTime);
                    w.I64(p.HubTime);
                    break;
                case LinkClientStatistics s:
                    w.I64(s.Offset);
                    w.U32(s.Gaps);
                    WriteMeasure(w, s.RoundTrip);
                    WriteMeasure(w, s.Arrival);
                    WriteMeasure(w, s.Application);
                    break;
                case LinkFeedList l:
                    w.U8(l.Mode);
                    w.U16((ushort)l.Entries.Count);
                    foreach (LinkFeedEntry e in l.Entries)
                    {
                        w.U16(e.Id);
                        w.U8((byte)e.Kind);
                        w.U8(e.Flags);
                        w.U32(e.Publisher);
                        w.Str8(e.Name);
                    }
                    break;
                case LinkDeclare d:
                    w.U8((byte)d.Kind);
                    w.U8(d.Flags);
                    w.Str8(d.Name);
                    if (d.Kind == LinkFeedKind.Channel) d.Channel?.Write(w);
                    break;
                case LinkDescribe dd:
                {
                    int pairs = Math.Min(64, dd.Pairs.Count);
                    w.U8((byte)pairs);
                    for (int i = 0; i < pairs; i++)
                    {
                        w.Str8(dd.Pairs[i].Key);
                        w.Str16(dd.Pairs[i].Value);
                    }
                    break;
                }
                case LinkWithdraw _:
                    break;
                case LinkDemand dm:
                    w.U8((byte)(dm.Wanted ? 1 : 0));
                    w.U8(dm.Rate);
                    w.U8((byte)dm.Mask.Length);
                    w.Bytes(dm.Mask);
                    break;
                case LinkStreams st:
                    w.I64(st.BaseTime);
                    foreach (LinkStreamRecord rec in st.Records)
                    {
                        w.U8(rec.Kind);
                        w.U32(rec.Stream);
                        w.U32(rec.Offset);
                        if (rec.Kind == LinkStreamKind.End) w.U8(rec.Reason);
                        w.U8((byte)rec.Fields.Count);
                        foreach (LinkStreamField sf in rec.Fields)
                        {
                            w.U8(sf.Index);
                            w.U8((byte)sf.Values.Length);
                            foreach (float v in sf.Values) w.F32(v);
                        }
                    }
                    break;
                case LinkSubscribe s:
                    w.Str8(s.Pattern);
                    int n = Math.Min(255, s.Paths.Count);
                    w.U8((byte)n);
                    for (int i = 0; i < n; i++) w.Str8(s.Paths[i]);
                    break;
                case LinkUnsubscribe u:
                    w.Str8(u.Pattern);
                    break;
                case LinkFeedSwitched s:
                    w.U8(s.Flags);
                    break;
                case LinkEvents e:
                    w.I64(e.BaseTime);
                    foreach (LinkEventRecord r in e.Records) r.Write(w);
                    break;
                case LinkTimeFrame t:
                    int count = Math.Min(255, t.Segments.Count);
                    w.U8((byte)count);
                    for (int i = 0; i < count; i++) t.Segments[i].Write(w);
                    break;
                case LinkStateFrame s:
                    w.U64(s.Revision);
                    foreach (LinkRecord r in s.Records) r.Write(w);
                    break;
                case LinkSnapshotRequest _:
                    break;
                case LinkCommand c:
                    w.U32(c.Number);
                    w.U32(c.Node);
                    if (c.IsCall)
                    {
                        w.U8(2);
                        w.Str8(c.Action);
                        int args = Math.Min(255, c.Arguments.Count);
                        w.U8((byte)args);
                        for (int i = 0; i < args; i++) c.Arguments[i].Write(w);
                    }
                    else
                    {
                        w.U8(1);
                        c.Value.Write(w);
                    }
                    break;
                case LinkCommandResult r:
                    w.U32(r.Number);
                    w.U8((byte)r.Status);
                    w.U8((byte)r.Reason);
                    w.Str8(r.Text);
                    if (!r.Value.IsNothing) r.Value.Write(w);
                    break;
                case LinkUnknown u:
                    w.Bytes(u.Bytes);
                    break;
            }
        }

        private static void WriteMeasure(LinkWriter w, LinkMeasure m)
        {
            w.U32(m.Count);
            w.I32(m.Median);
            w.I32(m.P99);
            w.I32(m.Worst);
        }

        private static LinkMeasure ReadMeasure(ref LinkReader r) => new() { Count = r.U32(), Median = r.I32(), P99 = r.I32(), Worst = r.I32() };

        /// <summary>
        /// Decodes a frame. False when the bytes are too short or a field holds what the
        /// specification does not allow. A kind it does not know gives a <see cref="LinkUnknown"/>
        /// body; bytes after the known fields are ignored (Protocol §5).
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> bytes, out LinkFrame frame)
        {
            frame = null;
            if (!LinkHeader.TryRead(bytes, out LinkHeader h)) return false;
            LinkReader r = new(bytes.Slice(LinkProtocol.HeaderSize));
            object body;
            switch (h.Kind)
            {
                case LinkKind.Hello:
                    if (r.U32() != LinkProtocol.Magic) return false;
                {
                    LinkHello hello = new() { Major = r.U16(), Minor = r.U16(), Role = r.U8(), Name = r.Str8(), Application = r.Str8() };
                    if (r.Ok && r.Remaining > 0) hello.PeerKind = r.U8();
                    body = hello;
                    break;
                }
                case LinkKind.Welcome:
                    body = new LinkWelcome { Major = r.U16(), Minor = r.U16(), HubId = r.U64(), PeerId = r.U32(), HubTime = r.I64(), HubName = r.Str8() };
                    break;
                case LinkKind.Refuse:
                case LinkKind.Goodbye:
                    body = new LinkReason { Reason = r.U16(), Text = r.Str16() };
                    break;
                case LinkKind.Ping:
                    body = new LinkPing { PeerTime = r.I64() };
                    break;
                case LinkKind.Pong:
                    body = new LinkPong { PeerTime = r.I64(), HubTime = r.I64() };
                    break;
                case LinkKind.ClientStatistics:
                    body = new LinkClientStatistics { Offset = r.I64(), Gaps = r.U32(), RoundTrip = ReadMeasure(ref r), Arrival = ReadMeasure(ref r), Application = ReadMeasure(ref r) };
                    break;
                case LinkKind.FeedList:
                {
                    LinkFeedList l = new() { Mode = r.U8() };
                    int n = r.U16();
                    for (int i = 0; i < n && r.Ok; i++)
                        l.Entries.Add(new LinkFeedEntry { Id = r.U16(), Kind = (LinkFeedKind)r.U8(), Flags = r.U8(), Publisher = r.U32(), Name = r.Str8() });
                    body = l;
                    break;
                }
                case LinkKind.Declare:
                {
                    LinkDeclare d = new() { Kind = (LinkFeedKind)r.U8(), Flags = r.U8(), Name = r.Str8() };
                    if (d.Kind == LinkFeedKind.Channel && r.Ok) d.Channel = LinkChannelDescription.Read(ref r);
                    body = d;
                    break;
                }
                case LinkKind.Describe:
                {
                    LinkDescribe d = new();
                    int n = r.U8();
                    for (int i = 0; i < n && r.Ok; i++)
                    {
                        string key = r.Str8();
                        d.Pairs.Add(new KeyValuePair<string, string>(key, r.Str16()));
                    }
                    body = d;
                    break;
                }
                case LinkKind.Withdraw:
                    body = new LinkWithdraw();
                    break;
                case LinkKind.Demand:
                {
                    LinkDemand d = new() { Wanted = r.U8() != 0, Rate = r.U8() };
                    d.Mask = r.Take(r.U8()).ToArray();
                    body = d;
                    break;
                }
                case LinkKind.Streams:
                {
                    ReadOnlySpan<byte> all = bytes.Slice(LinkProtocol.HeaderSize);
                    if (!LinkStreamsReader.Validate(all)) return false;
                    LinkStreamsReader sr = new(all);
                    LinkStreams st = new() { BaseTime = sr.BaseTime };
                    while (sr.NextRecord())
                    {
                        LinkStreamRecord rec = new() { Kind = sr.Kind, Stream = sr.Stream, Offset = sr.Offset, Reason = sr.Reason };
                        while (sr.NextField(out byte index, out ReadOnlySpan<byte> floats))
                        {
                            float[] values = new float[floats.Length / 4];
                            for (int i = 0; i < values.Length; i++) values[i] = LinkStreamsReader.Float(floats, i);
                            rec.Fields.Add(new LinkStreamField { Index = index, Values = values });
                        }
                        st.Records.Add(rec);
                    }
                    r.Rest();
                    body = st;
                    break;
                }
                case LinkKind.Subscribe:
                {
                    LinkSubscribe s = new() { Pattern = r.Str8() };
                    int n = r.U8();
                    for (int i = 0; i < n && r.Ok; i++) s.Paths.Add(r.Str8());
                    body = s;
                    break;
                }
                case LinkKind.Unsubscribe:
                    body = new LinkUnsubscribe { Pattern = r.Str8() };
                    break;
                case LinkKind.FeedSwitched:
                    body = new LinkFeedSwitched { Flags = r.U8() };
                    break;
                case LinkKind.Events:
                {
                    LinkEvents e = new() { BaseTime = r.I64() };
                    while (r.Ok && r.Remaining > 0)
                    {
                        if (!LinkEventRecord.TryRead(ref r, out LinkEventRecord rec)) return false;
                        e.Records.Add(rec);
                    }
                    body = e;
                    break;
                }
                case LinkKind.Time:
                {
                    LinkTimeFrame t = new();
                    int n = r.U8();
                    for (int i = 0; i < n && r.Ok; i++) t.Segments.Add(LinkSegment.Read(ref r));
                    body = t;
                    break;
                }
                case LinkKind.Snapshot:
                case LinkKind.Changes:
                {
                    LinkStateFrame s = new() { Revision = r.U64() };
                    while (r.Ok && r.Remaining > 0)
                    {
                        if (!LinkRecord.TryRead(ref r, out LinkRecord rec)) return false;
                        s.Records.Add(rec);
                    }
                    body = s;
                    break;
                }
                case LinkKind.SnapshotRequest:
                    body = new LinkSnapshotRequest();
                    break;
                case LinkKind.Command:
                {
                    LinkCommand c = new() { Number = r.U32(), Node = r.U32() };
                    byte op = r.U8();
                    if (op == 1)
                    {
                        if (!LinkValue.TryRead(ref r, out c.Value)) return false;
                    }
                    else if (op == 2)
                    {
                        c.IsCall = true;
                        c.Action = r.Str8();
                        int n = r.U8();
                        for (int i = 0; i < n; i++)
                        {
                            if (!LinkValue.TryRead(ref r, out LinkValue v)) return false;
                            c.Arguments.Add(v);
                        }
                    }
                    else return false;
                    body = c;
                    break;
                }
                case LinkKind.CommandResult:
                {
                    LinkCommandResult result = new() { Number = r.U32(), Status = (LinkCommandStatus)r.U8(), Reason = (LinkCommandReason)r.U8(), Text = r.Str8() };
                    // Since 0.4: a value after the text, when the action gives one.
                    if (r.Ok && r.Remaining > 0)
                    {
                        if (!LinkValue.TryRead(ref r, out LinkValue given)) return false;
                        result.Value = given;
                    }
                    body = result;
                    break;
                }
                default:
                    body = new LinkUnknown { Bytes = r.Rest().ToArray() };
                    break;
            }
            if (!r.Ok) return false;
            frame = new LinkFrame(h.Kind, body, h.Feed, h.Sequence, h.Flags);
            return true;
        }
    }
}
