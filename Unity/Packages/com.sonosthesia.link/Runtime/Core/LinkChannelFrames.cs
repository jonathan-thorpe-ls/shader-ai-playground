using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Sonosthesia.Link
{
    /// <summary>A peer's kind, the last field of hello since 0.2 (Protocol §6).</summary>
    public static class LinkPeerKind
    {
        public const byte Other = 0;
        public const byte Engine = 1;
        public const byte Workstation = 2;
        public const byte Tool = 3;

        public static string Name(byte kind) => kind switch
        {
            Engine => "engine",
            Workstation => "workstation",
            Tool => "tool",
            _ => "other"
        };
    }

    /// <summary>The access of a channel feed (Protocol §16.1).</summary>
    public static class LinkAccess
    {
        public const byte Readable = 0x01;
        public const byte Writable = 0x02;
        public const byte Both = 0x03;
    }

    /// <summary>A field's type; the order is that of Control Channels (Protocol §16.1).</summary>
    public enum LinkFieldType : byte
    {
        Float = 0,
        Vector2 = 1,
        Vector3 = 2,
        Quaternion = 3,
        Colour = 4,
        Id = 5
    }

    public enum LinkFieldMode : byte
    {
        Fixed = 0,
        Changing = 1,
        Final = 2
    }

    /// <summary>The kinds of a record of a streams frame (Protocol §16.3).</summary>
    public static class LinkStreamKind
    {
        public const byte Begin = 1;
        public const byte Set = 2;
        public const byte End = 3;
        /// <summary>Not a kind of the protocol: every stream of the feed ended, source lost (a gap, the feed off, the connection gone).</summary>
        public const byte Lost = 255;
    }

    /// <summary>End reasons, those of Control Channels (Protocol §16.3).</summary>
    public static class LinkEndReason
    {
        public const byte Released = 1;
        public const byte Killed = 2;
        public const byte Gated = 3;
        public const byte TimedOut = 4;
        public const byte Stolen = 5;
        public const byte SourceLost = 6;
        public const byte Reset = 7;
    }

    public struct LinkChannelField
    {
        public string Name;
        public LinkFieldType Type;
        public LinkFieldMode Mode;

        public LinkChannelField(string name, LinkFieldType type, LinkFieldMode mode)
        {
            Name = name;
            Type = type;
            Mode = mode;
        }

        public int Width => LinkChannelDescription.WidthOf(Type);
    }

    /// <summary>The range a field's values are expected in (Protocol §16.1, since 0.3): expected, never enforced.</summary>
    public struct LinkFieldRange
    {
        /// <summary>The field's index in the description.</summary>
        public byte Index;
        public float Least;
        public float Most;

        public LinkFieldRange(byte index, float least, float most)
        {
            Index = index;
            Least = least;
            Most = most;
        }
    }

    /// <summary>What a declare of a channel feed carries after the name (Protocol §16.1).</summary>
    public sealed class LinkChannelDescription
    {
        public byte Access;
        public ushort Streams;
        public string Schema = "";
        public List<LinkChannelField> Fields = new();
        /// <summary>The ranges of the fields that have one (since 0.3). Written after the fields only when there is one, so a description with none is the same bytes as in 0.2.</summary>
        public List<LinkFieldRange> Ranges = new();

        public bool Readable => (Access & LinkAccess.Readable) != 0;
        public bool Writable => (Access & LinkAccess.Writable) != 0;

        public static int WidthOf(LinkFieldType t) => t switch
        {
            LinkFieldType.Vector2 => 2,
            LinkFieldType.Vector3 => 3,
            LinkFieldType.Quaternion or LinkFieldType.Colour => 4,
            _ => 1
        };

        /// <summary>Readable: an access bit, known types and modes, names given and not repeated.</summary>
        public bool IsValid
        {
            get
            {
                if ((Access & LinkAccess.Both) == 0 || Fields.Count > 255) return false;
                HashSet<string> names = new();
                foreach (LinkChannelField f in Fields)
                    if (string.IsNullOrEmpty(f.Name) || (byte)f.Type > 5 || (byte)f.Mode > 2 || !names.Add(f.Name))
                        return false;
                return true;
            }
        }

        public void Write(LinkWriter w)
        {
            w.U8(Access);
            w.U16(Streams);
            w.Str8(Schema);
            int n = Math.Min(255, Fields.Count);
            w.U8((byte)n);
            for (int i = 0; i < n; i++)
            {
                w.Str8(Fields[i].Name);
                w.U8((byte)Fields[i].Type);
                w.U8((byte)Fields[i].Mode);
            }
            int m = Math.Min(255, Ranges.Count);
            if (m == 0) return;
            w.U8((byte)m);
            for (int i = 0; i < m; i++)
            {
                w.U8(Ranges[i].Index);
                w.F32(Ranges[i].Least);
                w.F32(Ranges[i].Most);
            }
        }

        public static LinkChannelDescription Read(ref LinkReader r)
        {
            LinkChannelDescription d = new() { Access = r.U8(), Streams = r.U16(), Schema = r.Str8() };
            int n = r.U8();
            for (int i = 0; i < n && r.Ok; i++) d.Fields.Add(new LinkChannelField(r.Str8(), (LinkFieldType)r.U8(), (LinkFieldMode)r.U8()));
            // Since 0.3: the ranges. A block cut short is read as far as it goes; a second range
            // of one field is ignored (as link-protocol reads it).
            if (r.Ok && r.Remaining > 0)
            {
                int m = r.U8();
                for (int i = 0; i < m && r.Ok && r.Remaining >= 9; i++)
                {
                    LinkFieldRange range = new(r.U8(), r.F32(), r.F32());
                    if (d.RangeIndex(range.Index) < 0) d.Ranges.Add(range);
                }
            }
            return d;
        }

        private int RangeIndex(int field)
        {
            for (int i = 0; i < Ranges.Count; i++)
                if (Ranges[i].Index == field)
                    return i;
            return -1;
        }

        /// <summary>The range of a field when the description gives one that can be read: its index is a field and its least is not above its most.</summary>
        public bool TryGetRange(int field, out float least, out float most)
        {
            int i = RangeIndex(field);
            if (i >= 0 && field < Fields.Count && Ranges[i].Least <= Ranges[i].Most)
            {
                least = Ranges[i].Least;
                most = Ranges[i].Most;
                return true;
            }
            least = most = 0;
            return false;
        }

        /// <summary>Sets a field's range by its name; false when there is no such field.</summary>
        public bool SetRange(string field, float least, float most)
        {
            int f = IndexOf(field);
            if (f < 0 || f > 255) return false;
            int i = RangeIndex(f);
            LinkFieldRange range = new((byte)f, least, most);
            if (i >= 0) Ranges[i] = range;
            else Ranges.Add(range);
            return true;
        }

        public int IndexOf(string name)
        {
            for (int i = 0; i < Fields.Count; i++)
                if (Fields[i].Name == name)
                    return i;
            return -1;
        }

        public bool SameAs(LinkChannelDescription o)
        {
            if (o == null || o.Access != Access || o.Streams != Streams || o.Schema != Schema || o.Fields.Count != Fields.Count) return false;
            for (int i = 0; i < Fields.Count; i++)
                if (o.Fields[i].Name != Fields[i].Name || o.Fields[i].Type != Fields[i].Type || o.Fields[i].Mode != Fields[i].Mode)
                    return false;
            if (o.Ranges.Count != Ranges.Count) return false;
            for (int i = 0; i < Ranges.Count; i++)
                if (!o.TryGetRange(Ranges[i].Index, out float a, out float b) || a != Ranges[i].Least || b != Ranges[i].Most)
                    return false;
            return true;
        }
    }

    /// <summary>Describe (Protocol §6): named values a peer gives of itself.</summary>
    public sealed class LinkDescribe
    {
        public List<KeyValuePair<string, string>> Pairs = new();
    }

    /// <summary>Withdraw (Protocol §8): no body.</summary>
    public sealed class LinkWithdraw
    {
    }

    /// <summary>Demand (Protocol §16.2), from the hub to the owner of a readable channel.</summary>
    public sealed class LinkDemand
    {
        public bool Wanted;
        public byte Rate = 100;
        public byte[] Mask = Array.Empty<byte>();

        public bool Asks(int index) => index >= 0 && index / 8 < Mask.Length && (Mask[index / 8] & (1 << (index % 8))) != 0;

        /// <summary>The rate as a receiver reads it: outside 1 to 100 is 100.</summary>
        public int EffectiveRate => Rate == 0 || Rate > 100 ? 100 : Rate;
    }

    public struct LinkStreamField
    {
        public byte Index;
        public float[] Values;
    }

    /// <summary>One record of a streams frame, as an object: for fixtures and tests. The client reads and writes them in place.</summary>
    public sealed class LinkStreamRecord
    {
        public byte Kind;
        public uint Stream;
        public uint Offset;
        public byte Reason;
        public List<LinkStreamField> Fields = new();
    }

    public sealed class LinkStreams
    {
        public long BaseTime;
        public List<LinkStreamRecord> Records = new();
    }

    /// <summary>
    /// Reads a streams body (Protocol §16.3) in place, record by record and field by field,
    /// allocating nothing. <see cref="Validate"/> checks the whole body first: a reader then
    /// never stops inside a record.
    /// </summary>
    public ref struct LinkStreamsReader
    {
        private readonly ReadOnlySpan<byte> _body;
        private int _at;
        private int _fieldsLeft;

        public LinkStreamsReader(ReadOnlySpan<byte> body)
        {
            _body = body;
            _at = 8;
            _fieldsLeft = 0;
            BaseTime = body.Length >= 8 ? BinaryPrimitives.ReadInt64LittleEndian(body) : 0;
            Kind = 0;
            Stream = 0;
            Offset = 0;
            Reason = 0;
            FieldCount = 0;
        }

        public long BaseTime { get; }
        public byte Kind { get; private set; }
        public uint Stream { get; private set; }
        public uint Offset { get; private set; }
        public byte Reason { get; private set; }
        public int FieldCount { get; private set; }

        /// <summary>True when the body holds a base time and whole records.</summary>
        public static bool Validate(ReadOnlySpan<byte> body)
        {
            if (body.Length < 8) return false;
            int at = 8;
            while (at < body.Length)
            {
                if (body.Length - at < 9) return false;
                byte kind = body[at];
                if (kind < 1 || kind > 3) return false;
                at += 9;
                if (kind == LinkStreamKind.End)
                {
                    if (at >= body.Length) return false;
                    at++;
                }
                if (at >= body.Length) return false;
                int n = body[at++];
                for (int i = 0; i < n; i++)
                {
                    if (body.Length - at < 2) return false;
                    int floats = body[at + 1];
                    at += 2 + 4 * floats;
                    if (at > body.Length) return false;
                }
            }
            return true;
        }

        /// <summary>Moves to the next record, skipping fields not read. False at the end.</summary>
        public bool NextRecord()
        {
            while (_fieldsLeft > 0) NextField(out _, out _);
            if (_at >= _body.Length) return false;
            Kind = _body[_at];
            Stream = BinaryPrimitives.ReadUInt32LittleEndian(_body.Slice(_at + 1));
            Offset = BinaryPrimitives.ReadUInt32LittleEndian(_body.Slice(_at + 5));
            _at += 9;
            Reason = 0;
            if (Kind == LinkStreamKind.End) Reason = _body[_at++];
            FieldCount = _fieldsLeft = _body[_at++];
            return true;
        }

        /// <summary>The next field of the record: its index and its floats as bytes (4 a float).</summary>
        public bool NextField(out byte index, out ReadOnlySpan<byte> floats)
        {
            if (_fieldsLeft == 0)
            {
                index = 0;
                floats = default;
                return false;
            }
            _fieldsLeft--;
            index = _body[_at];
            int n = _body[_at + 1];
            floats = _body.Slice(_at + 2, 4 * n);
            _at += 2 + 4 * n;
            return true;
        }

        public static float Float(ReadOnlySpan<byte> floats, int i) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(floats.Slice(4 * i)));
    }

    /// <summary>Writes a streams frame (Protocol §16.3) into a <see cref="LinkWriter"/>, allocating nothing once the writer is large enough.</summary>
    public static class LinkStreamsWriter
    {
        public static void Begin(LinkWriter w, ushort feed, uint sequence, long baseTime)
        {
            w.Header(LinkKind.Streams, feed, sequence);
            w.I64(baseTime);
        }

        /// <summary>Starts a record; returns the position of its field count, for <see cref="Field"/>.</summary>
        public static int Record(LinkWriter w, long baseTime, byte kind, uint stream, long time, byte reason = 0)
        {
            w.U8(kind);
            w.U32(stream);
            w.U32((uint)Math.Clamp(time - baseTime, 0, uint.MaxValue));
            if (kind == LinkStreamKind.End) w.U8(reason);
            int at = w.Length;
            w.U8(0);
            return at;
        }

        public static void Field(LinkWriter w, int countAt, byte index, ReadOnlySpan<float> values)
        {
            w.Patch(countAt, (byte)(w.Buffer[countAt] + 1));
            w.U8(index);
            w.U8((byte)values.Length);
            for (int i = 0; i < values.Length; i++) w.F32(values[i]);
        }
    }
}
