using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sonosthesia.Xas
{
    /// <summary>What the first bytes of a file say it is.</summary>
    public enum Xas2Probe
    {
        NotXas = 0,
        Version1 = 1,
        Version2 = 2
    }

    /// <summary>
    /// An XAS version 2 file (schemas/xas2.md in sonosthesia-audio-pipeline).
    /// Opening parses the header, descriptor and index and validates them.
    /// A stream is decoded whole the first time one of its signals is asked
    /// for, and kept. Every structural problem is an
    /// <see cref="InvalidDataException"/> that says what is wrong.
    /// </summary>
    public sealed class Xas2File
    {
        public const int HeaderSize = 64;
        public const int ChunkHeaderSize = 48;
        public const int IndexHeaderSize = 32;
        public const int IndexEntrySize = 48;
        public const int MaximumDescriptorSize = 1 << 20;

        private const uint MagicFile = 0x32534158;      // "XAS2"
        private const uint MagicFileV1 = 0x31534158;    // "XAS1"
        private const uint MagicChunk = 0x4B534158;     // "XASK"
        private const uint MagicIndex = 0x49534158;     // "XASI"
        private const ushort FlagHasIndex = 1;
        private const ushort FlagFinalized = 2;

        private readonly byte[] _data;
        private readonly bool _verifyPayloads;
        private readonly Xas2Component[][] _components;     // by stream slot
        private readonly Xas2Events[] _events;              // by stream slot
        private readonly Dictionary<string, Xas2EventView> _views = new(StringComparer.Ordinal);
        private readonly Xas2Component[] _positions = new Xas2Component[6];
        private readonly bool[] _positionsLooked = new bool[6];

        private Xas2File(byte[] data, bool verifyPayloads, Xas2Catalogue catalogue, int ticksPerSecond,
            long durationTicks, int minorVersion, int chunkCount)
        {
            _data = data;
            _verifyPayloads = verifyPayloads;
            Catalogue = catalogue;
            TicksPerSecond = ticksPerSecond;
            DurationTicks = durationTicks;
            MinorVersion = minorVersion;
            ChunkCount = chunkCount;
            _components = new Xas2Component[catalogue.Streams.Count][];
            _events = new Xas2Events[catalogue.Streams.Count];
        }

        public Xas2Catalogue Catalogue { get; }
        public int TicksPerSecond { get; }
        public long DurationTicks { get; }
        public int MinorVersion { get; }
        public int ChunkCount { get; }
        /// <summary>Length of the analysed audio in seconds.</summary>
        public double Duration => DurationTicks / (double)TicksPerSecond;
        public long FileSize => _data.LongLength;
        /// <summary>Bytes held by the streams decoded so far (and the views built on them).</summary>
        public long DecodedBytes { get; private set; }
        /// <summary>Streams decoded so far.</summary>
        public int DecodedStreams { get; private set; }

        // ------------------------------------------------------------ opening

        /// <summary>What a file is, from its first four bytes.</summary>
        public static Xas2Probe Probe(byte[] data)
        {
            if (data == null || data.Length < 4)
                return Xas2Probe.NotXas;
            uint magic = U32(data, 0);
            return magic == MagicFile ? Xas2Probe.Version2
                : magic == MagicFileV1 ? Xas2Probe.Version1
                : Xas2Probe.NotXas;
        }

        public static Xas2Probe Probe(string path)
        {
            var head = new byte[4];
            using FileStream stream = File.OpenRead(path);
            int read = stream.Read(head, 0, 4);
            return read < 4 ? Xas2Probe.NotXas : Probe(head);
        }

        public static Xas2File Open(string path, bool verifyCrc = true) => Open(File.ReadAllBytes(path), verifyCrc);

        /// <summary>
        /// Opens a file held in memory; the array is kept, not copied.
        /// <paramref name="verifyCrc"/> checks the header, descriptor and index
        /// now and each chunk when its stream is decoded.
        /// </summary>
        public static Xas2File Open(byte[] data, bool verifyCrc = true)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (data.Length < HeaderSize)
                throw new InvalidDataException("The file is too short to hold an XAS header.");
            uint magic = U32(data, 0);
            if (magic == MagicFileV1)
                throw new InvalidDataException(
                    "This is an XAS version 1 file, which is no longer read. Analyse the audio again with the pipeline for a version 2 file.");
            if (magic != MagicFile)
                throw new InvalidDataException("Not an XAS file: the magic is not 'XAS2'.");
            int major = U16(data, 4);
            int minor = U16(data, 6);
            int headerSize = U16(data, 8);
            int flags = U16(data, 10);
            uint ticksPerSecond = U32(data, 12);
            ulong durationTicks = U64(data, 16);
            uint descriptorOffset = U32(data, 24);
            uint descriptorSize = U32(data, 28);
            ulong indexOffset = U64(data, 32);
            uint chunkCount = U32(data, 40);
            ulong fileSize = U64(data, 48);
            uint descriptorCrc = U32(data, 56);
            uint headerCrc = U32(data, 60);

            if (major != 2)
                throw new InvalidDataException($"Unsupported XAS major version {major}; this reader reads version 2.");
            if (headerSize != HeaderSize)
                throw new InvalidDataException($"Unsupported XAS header size {headerSize}; expected {HeaderSize}.");
            if ((flags & ~(FlagHasIndex | FlagFinalized)) != 0)
                throw new InvalidDataException($"Unknown XAS header flags 0x{flags:X4}.");
            if ((flags & FlagFinalized) == 0 || (flags & FlagHasIndex) == 0)
                throw new InvalidDataException("The XAS file is not finalized (it has no index).");
            if (verifyCrc && Xas2Crc.Compute(data, 0, HeaderSize - 4) != headerCrc)
                throw new InvalidDataException("The XAS header checksum does not match.");
            if (ticksPerSecond == 0)
                throw new InvalidDataException("The XAS header declares zero ticks per second.");
            if (fileSize != (ulong)data.LongLength)
                throw new InvalidDataException(
                    $"The XAS header declares a file of {fileSize} bytes; the file has {data.LongLength}.");
            if (descriptorOffset < HeaderSize || (ulong)descriptorOffset + descriptorSize > fileSize)
                throw new InvalidDataException("The XAS descriptor lies outside the file.");
            if (descriptorSize > MaximumDescriptorSize)
                throw new InvalidDataException($"The XAS descriptor is {descriptorSize} bytes; the limit is 1 MiB.");
            if (indexOffset > fileSize || fileSize - indexOffset < IndexHeaderSize)
                throw new InvalidDataException("The XAS index lies outside the file.");
            if (verifyCrc && Xas2Crc.Compute(data, (int)descriptorOffset, (int)descriptorSize) != descriptorCrc)
                throw new InvalidDataException("The XAS descriptor checksum does not match.");

            Xas2JsonValue root;
            try
            {
                root = Xas2JsonValue.Parse(data, (int)descriptorOffset, (int)descriptorSize);
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException("The XAS descriptor is not valid JSON: " + exception.Message, exception);
            }
            Xas2Catalogue catalogue = Xas2Catalogue.Parse(root, ticksPerSecond);

            int index = (int)indexOffset;
            if (U32(data, index) != MagicIndex)
                throw new InvalidDataException("The XAS index magic is not 'XASI'.");
            int indexMajor = U16(data, index + 4);
            int indexHeaderSize = U16(data, index + 6);
            int entrySize = U16(data, index + 8);
            int indexFlags = U16(data, index + 10);
            uint entryCount = U32(data, index + 12);
            ulong firstEntry = U64(data, index + 16);
            uint indexCrc = U32(data, index + 24);
            if (indexMajor != 2 || indexHeaderSize != IndexHeaderSize || entrySize != IndexEntrySize || indexFlags != 0)
                throw new InvalidDataException("The XAS index header is not one this reader knows.");
            if (entryCount != chunkCount)
                throw new InvalidDataException(
                    $"The XAS index holds {entryCount} entries; the header declares {chunkCount} chunks.");
            if (firstEntry != indexOffset + IndexHeaderSize)
                throw new InvalidDataException("The XAS index entries do not follow the index header.");
            ulong entriesEnd = firstEntry + (ulong)entryCount * IndexEntrySize;
            if (entriesEnd > fileSize)
                throw new InvalidDataException("The XAS index entries lie outside the file.");
            if (verifyCrc && Xas2Crc.Compute(data, (int)firstEntry, (int)(entryCount * IndexEntrySize)) != indexCrc)
                throw new InvalidDataException("The XAS index checksum does not match.");

            for (int entry = 0; entry < entryCount; entry++)
            {
                int o = (int)firstEntry + entry * IndexEntrySize;
                var chunk = new Xas2ChunkEntry
                {
                    Kind = data[o],
                    Codec = data[o + 1],
                    ChunkOffset = (long)U64(data, o + 8),
                    StoredSize = (int)U32(data, o + 16),
                    RecordCount = (int)U32(data, o + 20),
                    FirstTick = (long)U64(data, o + 24),
                    LastTick = (long)U64(data, o + 32),
                    PayloadSize = (int)U32(data, o + 40)
                };
                int streamId = (int)U32(data, o + 4);
                if (!catalogue.StreamSlots.TryGetValue(streamId, out int slot))
                    throw new InvalidDataException($"The XAS index has a chunk of unknown stream {streamId}.");
                Xas2StreamEntry stream = catalogue.Streams[slot];
                int kind = stream.Continuous ? 1 : 2;
                if (chunk.Kind != kind || chunk.Codec != kind)
                    throw new InvalidDataException(
                        $"A chunk of stream '{stream.Name}' has kind {chunk.Kind} and codec {chunk.Codec}; the stream needs {kind}.");
                if (chunk.RecordCount < 0 || chunk.PayloadSize < 0
                    || (long)chunk.RecordCount * stream.UnitSize != chunk.PayloadSize)
                    throw new InvalidDataException(
                        $"A chunk of stream '{stream.Name}' holds {chunk.PayloadSize} bytes for {chunk.RecordCount} records of {stream.UnitSize} bytes.");
                if (chunk.ChunkOffset < HeaderSize
                    || chunk.ChunkOffset + ChunkHeaderSize + chunk.PayloadSize > (long)indexOffset)
                    throw new InvalidDataException($"A chunk of stream '{stream.Name}' lies outside the file.");
                stream.Chunks.Add(chunk);
            }

            foreach (Xas2StreamEntry stream in catalogue.Streams)
            {
                stream.Chunks.Sort(CompareChunks);
                long records = 0;
                foreach (Xas2ChunkEntry chunk in stream.Chunks)
                {
                    if (stream.Continuous && chunk.FirstTick != stream.FirstTick + records * stream.PeriodTicks)
                        throw new InvalidDataException(
                            $"The chunks of stream '{stream.Name}' do not follow each other: a chunk starts at tick {chunk.FirstTick}, not {stream.FirstTick + records * stream.PeriodTicks}.");
                    records += chunk.RecordCount;
                }
                if (records > int.MaxValue)
                    throw new InvalidDataException($"Stream '{stream.Name}' is too long for this reader.");
                stream.RecordCount = (int)records;
                if (stream.Events != null)
                    stream.Events.Count = stream.RecordCount;
                foreach (Xas2ComponentInfo component in stream.Components)
                    component.FrameCount = stream.RecordCount;
            }

            return new Xas2File(data, verifyCrc, catalogue, (int)ticksPerSecond, (long)durationTicks, minor,
                (int)chunkCount);
        }

        private static int CompareChunks(Xas2ChunkEntry a, Xas2ChunkEntry b)
        {
            int byTick = a.FirstTick.CompareTo(b.FirstTick);
            return byTick != 0 ? byTick : a.ChunkOffset.CompareTo(b.ChunkOffset);
        }

        /// <summary>
        /// Decodes every stream, which checks every chunk header against the
        /// index, and verifies every checksum. Throws on the first problem.
        /// </summary>
        public void Validate()
        {
            for (int slot = 0; slot < Catalogue.Streams.Count; slot++)
            {
                Xas2StreamEntry stream = Catalogue.Streams[slot];
                foreach (Xas2ChunkEntry chunk in stream.Chunks)
                    CheckChunk(stream, chunk, true);
                Decode(slot);
            }
        }

        // ------------------------------------------------------------ signals

        public bool TryGetComponent(string name, out Xas2Component component)
        {
            component = null;
            if (!Catalogue.TryGetComponent(name, out Xas2ComponentInfo info))
                return false;
            Decode(info.StreamSlot);
            component = _components[info.StreamSlot][info.IndexInStream];
            return true;
        }

        public Xas2Component GetComponent(string name) =>
            TryGetComponent(name, out Xas2Component component)
                ? component
                : throw new KeyNotFoundException($"The file has no continuous signal named '{name}'.");

        public bool TryGetEvents(string name, out Xas2Events events)
        {
            events = null;
            if (!Catalogue.TryGetEvents(name, out Xas2EventStreamInfo info))
                return false;
            Decode(info.StreamSlot);
            events = _events[info.StreamSlot];
            return true;
        }

        public Xas2Events GetEvents(string name) =>
            TryGetEvents(name, out Xas2Events events)
                ? events
                : throw new KeyNotFoundException($"The file has no event stream named '{name}'.");

        /// <summary>
        /// The records of an event stream a filter keeps. One view is built per
        /// distinct filter and shared; a null or empty filter is the whole stream.
        /// </summary>
        public Xas2EventView GetView(string name, Xas2EventFilter filter = null)
        {
            Xas2Events events = GetEvents(name);
            string key = filter == null || filter.IsEmpty ? name : name + "\n" + filter.Key();
            if (!_views.TryGetValue(key, out Xas2EventView view))
            {
                view = new Xas2EventView(events, filter);
                _views.Add(key, view);
                DecodedBytes += view.MemoryBytes;
            }
            return view;
        }

        /// <summary>
        /// The position signal a musical unit is measured on, or null when the
        /// file does not have it (or the unit is seconds).
        /// </summary>
        public Xas2Component GetPosition(Xas2Unit unit)
        {
            int slot = (int)unit;
            if (unit == Xas2Unit.Seconds || (uint)slot >= (uint)_positions.Length)
                return null;
            if (!_positionsLooked[slot])
            {
                _positionsLooked[slot] = true;
                if (TryGetComponent(Xas2Catalogue.PositionName(unit), out Xas2Component component)
                    && component.Dimension == 1)
                    _positions[slot] = component;
            }
            return _positions[slot];
        }

        // ----------------------------------------------------------- decoding

        private void Decode(int slot)
        {
            Xas2StreamEntry stream = Catalogue.Streams[slot];
            if (stream.Continuous)
            {
                if (_components[slot] == null)
                {
                    _components[slot] = DecodeContinuous(stream);
                    DecodedStreams++;
                }
            }
            else if (_events[slot] == null)
            {
                _events[slot] = DecodeEvents(stream);
                DecodedStreams++;
            }
        }

        private int CheckChunk(Xas2StreamEntry stream, Xas2ChunkEntry chunk, bool verifyCrc)
        {
            int o = (int)chunk.ChunkOffset;
            byte[] data = _data;
            if (U32(data, o) != MagicChunk
                || data[o + 4] != chunk.Kind
                || data[o + 5] != chunk.Codec
                || U16(data, o + 6) != 0
                || U32(data, o + 8) != (uint)stream.Id
                || U16(data, o + 12) != ChunkHeaderSize
                || U32(data, o + 16) != (uint)chunk.PayloadSize
                || U32(data, o + 20) != (uint)chunk.RecordCount
                || U64(data, o + 28) != (ulong)chunk.FirstTick
                || U64(data, o + 36) != (ulong)chunk.LastTick)
                throw new InvalidDataException(
                    $"A chunk header of stream '{stream.Name}' (at byte {chunk.ChunkOffset}) disagrees with its index entry.");
            int payload = o + ChunkHeaderSize;
            if (verifyCrc && Xas2Crc.Compute(data, payload, chunk.PayloadSize) != U32(data, o + 44))
                throw new InvalidDataException(
                    $"A chunk of stream '{stream.Name}' (at byte {chunk.ChunkOffset}) fails its checksum.");
            return payload;
        }

        private Xas2Component[] DecodeContinuous(Xas2StreamEntry stream)
        {
            int frames = stream.RecordCount;
            int count = stream.Components.Count;
            var floats = new float[count][];
            var shorts = new ushort[count][];
            var bytes = new byte[count][];
            for (int c = 0; c < count; c++)
            {
                Xas2ComponentInfo info = stream.Components[c];
                int values = frames * info.Dimension;
                switch (info.Codec)
                {
                    case Xas2Codec.Float32: floats[c] = new float[values]; break;
                    case Xas2Codec.UInt16: shorts[c] = new ushort[values]; break;
                    default: bytes[c] = new byte[values]; break;
                }
                DecodedBytes += (long)values * info.BytesPerValue;
            }

            byte[] data = _data;
            int frame = 0;
            foreach (Xas2ChunkEntry chunk in stream.Chunks)
            {
                int payload = CheckChunk(stream, chunk, _verifyPayloads);
                for (int c = 0; c < count; c++)
                {
                    Xas2ComponentInfo info = stream.Components[c];
                    int dimension = info.Dimension;
                    int source = payload + info.FrameOffset;
                    int target = frame * dimension;
                    int stride = stream.UnitSize;
                    switch (info.Codec)
                    {
                        case Xas2Codec.Float32:
                        {
                            float[] into = floats[c];
                            for (int record = 0; record < chunk.RecordCount; record++, source += stride)
                            for (int element = 0; element < dimension; element++)
                                into[target++] = BitConverter.Int32BitsToSingle((int)U32(data, source + 4 * element));
                            break;
                        }
                        case Xas2Codec.UInt16:
                        {
                            ushort[] into = shorts[c];
                            for (int record = 0; record < chunk.RecordCount; record++, source += stride)
                            for (int element = 0; element < dimension; element++)
                                into[target++] = U16(data, source + 2 * element);
                            break;
                        }
                        default:
                        {
                            byte[] into = bytes[c];
                            for (int record = 0; record < chunk.RecordCount; record++, source += stride)
                            for (int element = 0; element < dimension; element++)
                                into[target++] = data[source + element];
                            break;
                        }
                    }
                }
                frame += chunk.RecordCount;
            }

            var result = new Xas2Component[count];
            for (int c = 0; c < count; c++)
                result[c] = new Xas2Component(stream.Components[c], frames, floats[c], shorts[c], bytes[c]);
            return result;
        }

        private Xas2Events DecodeEvents(Xas2StreamEntry stream)
        {
            Xas2EventStreamInfo info = stream.Events;
            int count = stream.RecordCount;
            int attributeCount = info.Attributes.Length;
            var start = new double[count];
            var duration = new double[count];
            var channel = new ushort[count];
            var label = new ushort[count];
            var attributes = new float[attributeCount][];
            for (int a = 0; a < attributeCount; a++)
                attributes[a] = new float[count];

            byte[] data = _data;
            double ticksPerSecond = TicksPerSecond;
            int record = 0;
            long previous = long.MinValue;
            foreach (Xas2ChunkEntry chunk in stream.Chunks)
            {
                int o = CheckChunk(stream, chunk, _verifyPayloads);
                for (int index = 0; index < chunk.RecordCount; index++, o += stream.UnitSize, record++)
                {
                    long tick = chunk.FirstTick + U32(data, o);
                    if (tick < previous)
                        throw new InvalidDataException(
                            $"The records of stream '{stream.Name}' are not sorted by start (record {record}).");
                    previous = tick;
                    start[record] = tick / ticksPerSecond;
                    duration[record] = U32(data, o + 4) / ticksPerSecond;
                    channel[record] = U16(data, o + 8);
                    label[record] = U16(data, o + 10);
                    for (int a = 0; a < attributeCount; a++)
                        attributes[a][record] = BitConverter.Int32BitsToSingle((int)U32(data, o + 12 + 4 * a));
                }
            }

            var events = new Xas2Events(info, start, duration, channel, label, attributes);
            DecodedBytes += events.MemoryBytes;
            return events;
        }

        // ---------------------------------------------------------- utilities

        internal static ushort U16(byte[] data, int offset) =>
            (ushort)(data[offset] | (data[offset + 1] << 8));

        internal static uint U32(byte[] data, int offset) =>
            (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));

        internal static ulong U64(byte[] data, int offset) =>
            U32(data, offset) | ((ulong)U32(data, offset + 4) << 32);
    }

    /// <summary>CRC-32C (Castagnoli), as the format specifies.</summary>
    public static class Xas2Crc
    {
        private static readonly uint[] Table = BuildTable();

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (uint index = 0; index < 256; index++)
            {
                uint value = index;
                for (int bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? (value >> 1) ^ 0x82F63B78u : value >> 1;
                table[index] = value;
            }
            return table;
        }

        public static uint Compute(byte[] data, int offset, int count)
        {
            uint crc = 0xFFFFFFFFu;
            uint[] table = Table;
            int end = offset + count;
            for (int index = offset; index < end; index++)
                crc = table[(crc ^ data[index]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        public static uint Compute(string ascii) =>
            Compute(Encoding.ASCII.GetBytes(ascii), 0, ascii.Length);
    }
}
