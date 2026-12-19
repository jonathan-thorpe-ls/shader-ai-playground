using System;
using System.Buffers.Binary;
using System.Text;

namespace Sonosthesia.Link
{
    /// <summary>
    /// Writes frames little-endian into a buffer it keeps (Protocol §1). Reused from frame to
    /// frame, it allocates only when a frame is larger than any before it; text allocates
    /// nothing either, as long as it is written from a string that exists.
    /// </summary>
    public sealed class LinkWriter
    {
        private byte[] _buffer;

        public LinkWriter(int capacity = 256) => _buffer = new byte[Math.Max(16, capacity)];

        public int Length { get; private set; }
        public byte[] Buffer => _buffer;
        public ReadOnlySpan<byte> Written => new(_buffer, 0, Length);

        public void Clear() => Length = 0;

        public byte[] ToArray() => Written.ToArray();

        private Span<byte> Take(int n)
        {
            if (Length + n > _buffer.Length)
                Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, Length + n));
            Span<byte> s = new(_buffer, Length, n);
            Length += n;
            return s;
        }

        /// <summary>Clears the buffer and writes a header (Protocol §3).</summary>
        public void Header(byte kind, ushort feed = 0, uint sequence = 0, byte flags = 0)
        {
            Clear();
            U8(kind);
            U8(flags);
            U16(feed);
            U32(sequence);
        }

        public void U8(byte v) => Take(1)[0] = v;
        public void U16(ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(Take(2), v);
        public void U32(uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Take(4), v);
        public void U64(ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(Take(8), v);
        public void I32(int v) => BinaryPrimitives.WriteInt32LittleEndian(Take(4), v);
        public void I64(long v) => BinaryPrimitives.WriteInt64LittleEndian(Take(8), v);
        public void F32(float v) => BinaryPrimitives.WriteInt32LittleEndian(Take(4), BitConverter.SingleToInt32Bits(v));
        public void F64(double v) => BinaryPrimitives.WriteInt64LittleEndian(Take(8), BitConverter.DoubleToInt64Bits(v));

        public void Bytes(ReadOnlySpan<byte> bytes) => bytes.CopyTo(Take(bytes.Length));

        /// <summary>Writes a byte where one was already written.</summary>
        public void Patch(int position, byte value) => _buffer[position] = value;

        /// <summary>A <c>str8</c>: cut at 255 bytes, on a character boundary.</summary>
        public void Str8(string s) => Str(s, 255, false);

        /// <summary>A <c>str16</c>.</summary>
        public void Str16(string s) => Str(s, 65535, true);

        private void Str(string s, int max, bool wide)
        {
            s ??= string.Empty;
            int chars = s.Length;
            int count = Encoding.UTF8.GetByteCount(s);
            while (count > max)
            {
                chars--;
                if (chars > 0 && char.IsLowSurrogate(s[chars])) chars--;
                count = Encoding.UTF8.GetByteCount(s.AsSpan(0, chars));
            }
            if (wide) U16((ushort)count);
            else U8((byte)count);
            Encoding.UTF8.GetBytes(s.AsSpan(0, chars), Take(count));
        }
    }

    /// <summary>
    /// Reads a frame little-endian. A read past the end gives 0 and marks the reader not
    /// <see cref="Ok"/>; the caller checks once at the end. Text allocates a string; numbers
    /// allocate nothing.
    /// </summary>
    public ref struct LinkReader
    {
        private readonly ReadOnlySpan<byte> _bytes;
        private int _at;

        public LinkReader(ReadOnlySpan<byte> bytes)
        {
            _bytes = bytes;
            _at = 0;
            Ok = true;
        }

        public bool Ok { get; private set; }
        public int Position => _at;
        public int Remaining => _bytes.Length - _at;

        public ReadOnlySpan<byte> Take(int n)
        {
            if (n < 0 || Remaining < n)
            {
                Ok = false;
                _at = _bytes.Length;
                return ReadOnlySpan<byte>.Empty;
            }
            ReadOnlySpan<byte> s = _bytes.Slice(_at, n);
            _at += n;
            return s;
        }

        public ReadOnlySpan<byte> Rest() => Take(Remaining);

        public byte U8() { ReadOnlySpan<byte> s = Take(1); return s.Length == 1 ? s[0] : (byte)0; }
        public ushort U16() { ReadOnlySpan<byte> s = Take(2); return s.Length == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(s) : (ushort)0; }
        public uint U32() { ReadOnlySpan<byte> s = Take(4); return s.Length == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(s) : 0; }
        public ulong U64() { ReadOnlySpan<byte> s = Take(8); return s.Length == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(s) : 0; }
        public int I32() { ReadOnlySpan<byte> s = Take(4); return s.Length == 4 ? BinaryPrimitives.ReadInt32LittleEndian(s) : 0; }
        public long I64() { ReadOnlySpan<byte> s = Take(8); return s.Length == 8 ? BinaryPrimitives.ReadInt64LittleEndian(s) : 0; }
        public float F32() => BitConverter.Int32BitsToSingle(I32());
        public double F64() => BitConverter.Int64BitsToDouble(I64());

        public string Str8() => Encoding.UTF8.GetString(Take(U8()));
        public string Str16() => Encoding.UTF8.GetString(Take(U16()));
    }

    /// <summary>A frame's header (Protocol §3).</summary>
    public readonly struct LinkHeader
    {
        public readonly byte Kind;
        public readonly byte Flags;
        public readonly ushort Feed;
        public readonly uint Sequence;

        public LinkHeader(byte kind, byte flags, ushort feed, uint sequence)
        {
            Kind = kind;
            Flags = flags;
            Feed = feed;
            Sequence = sequence;
        }

        public static bool TryRead(ReadOnlySpan<byte> frame, out LinkHeader header)
        {
            if (frame.Length < LinkProtocol.HeaderSize)
            {
                header = default;
                return false;
            }
            header = new LinkHeader(frame[0], frame[1], BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(2)), BinaryPrimitives.ReadUInt32LittleEndian(frame.Slice(4)));
            return true;
        }
    }
}
