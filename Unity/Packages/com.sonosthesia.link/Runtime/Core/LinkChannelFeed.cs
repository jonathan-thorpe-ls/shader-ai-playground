using System;
using System.Threading;

namespace Sonosthesia.Link
{
    /// <summary>One record that arrived on a channel feed, as <see cref="LinkChannelFeed.Incoming"/> gives it.</summary>
    public readonly struct LinkChannelRecord
    {
        public readonly byte Kind;
        public readonly uint Stream;
        /// <summary>On the hub clock, in microseconds.</summary>
        public readonly long Time;
        public readonly byte Reason;
        internal readonly int FieldStart;
        public readonly int FieldCount;

        internal LinkChannelRecord(byte kind, uint stream, long time, byte reason, int fieldStart, int fieldCount)
        {
            Kind = kind;
            Stream = stream;
            Time = time;
            Reason = reason;
            FieldStart = fieldStart;
            FieldCount = fieldCount;
        }
    }

    /// <summary>
    /// A control channel shared with the hub as a channel feed (Protocol §16). It knows nothing
    /// of Control Channels: a description is names, types and modes; a record is a number, a
    /// time and spans of floats. The bridge package turns them into a channel's streams.
    /// <para>
    /// <b>Out</b> (a readable channel): the main thread writes a frame with
    /// <see cref="BeginFrame"/>, <see cref="Record"/>, <see cref="Field"/> and sends it with
    /// <see cref="Send"/>, as the demand (<see cref="Wanted"/>, <see cref="Asks"/>,
    /// <see cref="Rate"/>) allows. <b>In</b> (a writable channel): the receiving thread decodes
    /// streams frames into buffers made at set-up; the main thread takes them with
    /// <see cref="TakeIncoming"/> and reads them with <see cref="Incoming"/>,
    /// <see cref="FieldIndex"/> and <see cref="FieldValues"/>. Neither allocates once made.
    /// </para>
    /// </summary>
    public sealed class LinkChannelFeed : IDisposable
    {
        private sealed class Batch
        {
            public readonly LinkChannelRecord[] Records;
            public readonly byte[] Indices;
            public readonly int[] ValueStarts;
            public readonly byte[] Widths;
            public readonly float[] Values;
            public int RecordCount, FieldCount, ValueCount;

            public Batch(int records, int fields, int values)
            {
                Records = new LinkChannelRecord[records];
                Indices = new byte[fields];
                ValueStarts = new int[fields];
                Widths = new byte[fields];
                Values = new float[values];
            }

            public void Clear() => RecordCount = FieldCount = ValueCount = 0;
        }

        private readonly LinkClient _client;
        private readonly object _inLock = new();
        private readonly object _demandLock = new();
        private Batch _back, _front;
        private readonly LinkWriter _out = new(1024);
        private long _outBase;
        private int _outCountAt = -1, _outRecords;
        private byte[] _mask = Array.Empty<byte>();
        private bool _wanted;
        private int _rate = 100;
        private int _demandVersion;
        private volatile int _feedId;

        internal LinkChannelFeed(LinkClient client, string channel, LinkChannelDescription description, int capacity)
        {
            _client = client;
            Channel = channel;
            Description = description;
            int width = 0;
            foreach (LinkChannelField f in description.Fields) width += f.Width;
            capacity = Math.Max(16, capacity);
            int fields = capacity * Math.Max(1, description.Fields.Count);
            _back = new Batch(capacity, fields, capacity * Math.Max(1, width));
            _front = new Batch(capacity, fields, capacity * Math.Max(1, width));
        }

        public LinkClient Client => _client;
        public string Channel { get; }
        public LinkChannelDescription Description { get; }

        /// <summary>The feed's name, <c>channel/&lt;the client's name&gt;/&lt;channel&gt;</c>, as last declared.</summary>
        public string FeedName { get; internal set; } = string.Empty;

        /// <summary>The feed's id while the hub holds it as this client's; 0 otherwise.</summary>
        public ushort FeedId
        {
            get => (ushort)_feedId;
            internal set => _feedId = value;
        }

        public bool IsShared => FeedId != 0;

        /// <summary>The feed's switch, as the hub last said.</summary>
        public bool On { get; internal set; } = true;

        /// <summary>Why the channel is not shared, or empty.</summary>
        public string Problem { get; internal set; } = string.Empty;

        public bool IsDisposed { get; private set; }

        // ------------------------------------------------------------------ demand

        /// <summary>Whether the hub wants the channel's streams now (Protocol §16.2).</summary>
        public bool Wanted
        {
            get { lock (_demandLock) return _wanted && On && IsShared; }
        }

        /// <summary>The most frames of sets a second the hub asks for, 1 to 100.</summary>
        public int Rate
        {
            get { lock (_demandLock) return _rate; }
        }

        /// <summary>Counts the demands received; a reader compares it with the last it saw.</summary>
        public int DemandVersion => Volatile.Read(ref _demandVersion);

        /// <summary>Whether the demand asks for the field of this index.</summary>
        public bool Asks(int index)
        {
            lock (_demandLock) return index >= 0 && index / 8 < _mask.Length && (_mask[index / 8] & (1 << (index % 8))) != 0;
        }

        internal void SetDemand(LinkDemand d)
        {
            lock (_demandLock)
            {
                _wanted = d.Wanted;
                _rate = d.EffectiveRate;
                if (_mask.Length != d.Mask.Length) _mask = new byte[d.Mask.Length];
                Array.Copy(d.Mask, _mask, d.Mask.Length);
            }
            Interlocked.Increment(ref _demandVersion);
        }

        internal void ClearDemand()
        {
            lock (_demandLock)
            {
                _wanted = false;
                Array.Clear(_mask, 0, _mask.Length);
            }
            Interlocked.Increment(ref _demandVersion);
        }

        // ------------------------------------------------------------------ out

        public long FramesSent { get; private set; }
        public long RecordsSent { get; private set; }

        /// <summary>Frames that could not be sent: not shared, not connected, or the transport refused.</summary>
        public long Unsent { get; private set; }

        internal uint OutSequence;

        /// <summary>Main thread: starts a frame at a time on the hub clock.</summary>
        public void BeginFrame(long baseTime)
        {
            LinkStreamsWriter.Begin(_out, FeedId, 0, baseTime);
            _outBase = baseTime;
            _outRecords = 0;
            _outCountAt = -1;
        }

        /// <summary>Main thread: starts a record of the frame; its fields follow.</summary>
        public void Record(byte kind, uint stream, long time, byte reason = 0)
        {
            _outCountAt = LinkStreamsWriter.Record(_out, _outBase, kind, stream, time, reason);
            _outRecords++;
        }

        /// <summary>Main thread: a field of the record started last.</summary>
        public void Field(int index, ReadOnlySpan<float> values)
        {
            if (_outCountAt < 0) return;
            LinkStreamsWriter.Field(_out, _outCountAt, (byte)index, values);
        }

        public int PendingRecords => _outRecords;

        /// <summary>Main thread: sends the frame when it holds a record. False when it could not be sent.</summary>
        public bool Send()
        {
            if (_outRecords == 0) return true;
            int records = _outRecords;
            _outRecords = 0;
            _outCountAt = -1;
            if (!_client.SendChannelFrame(this, _out))
            {
                Unsent++;
                return false;
            }
            FramesSent++;
            RecordsSent += records;
            return true;
        }

        // ------------------------------------------------------------------ in

        public long RecordsReceived { get; private set; }

        /// <summary>Records that arrived while the buffers were full, and were dropped.</summary>
        public long Dropped { get; private set; }

        internal bool HasInSequence;
        internal uint NextIn;

        /// <summary>
        /// The age of each stream's begin when its frame arrived, on the hub clock, in
        /// microseconds: from the time the writer gave it to the moment this client read it.
        /// </summary>
        public LinkDelaySamples ArrivalAges { get; } = new(1024);

        /// <summary>Receiving thread: the records of a streams body read at <paramref name="hubNow"/>.</summary>
        internal void Receive(ReadOnlySpan<byte> body, long hubNow)
        {
            if (!LinkStreamsReader.Validate(body)) return;
            LinkStreamsReader r = new(body);
            lock (_inLock)
            {
                Batch b = _back;
                while (r.NextRecord())
                {
                    if (b.RecordCount == b.Records.Length || b.FieldCount + r.FieldCount > b.Indices.Length)
                    {
                        Dropped++;
                        continue;
                    }
                    int start = b.FieldCount;
                    int n = 0;
                    bool fits = true;
                    while (r.NextField(out byte index, out ReadOnlySpan<byte> floats))
                    {
                        int count = floats.Length / 4;
                        if (b.ValueCount + count > b.Values.Length)
                        {
                            fits = false;
                            continue;
                        }
                        b.Indices[start + n] = index;
                        b.ValueStarts[start + n] = b.ValueCount;
                        b.Widths[start + n] = (byte)count;
                        for (int i = 0; i < count; i++) b.Values[b.ValueCount + i] = LinkStreamsReader.Float(floats, i);
                        b.ValueCount += count;
                        n++;
                    }
                    if (!fits && r.Kind != LinkStreamKind.End)
                    {
                        Dropped++;
                        continue;
                    }
                    b.FieldCount += n;
                    b.Records[b.RecordCount++] = new LinkChannelRecord(r.Kind, r.Stream, r.BaseTime + r.Offset, r.Reason, start, n);
                    if (r.Kind == LinkStreamKind.Begin) ArrivalAges.Add(hubNow - (r.BaseTime + r.Offset));
                    RecordsReceived++;
                }
            }
        }

        /// <summary>Every stream the hub wrote has ended, source lost: a record of kind <see cref="LinkStreamKind.Lost"/>.</summary>
        internal void Lost(long time)
        {
            HasInSequence = false;
            lock (_inLock)
            {
                Batch b = _back;
                if (b.RecordCount == b.Records.Length) b.RecordCount--;
                b.Records[b.RecordCount++] = new LinkChannelRecord(LinkStreamKind.Lost, 0, time, LinkEndReason.SourceLost, b.FieldCount, 0);
            }
        }

        /// <summary>Main thread: takes what arrived since the last call; returns the number of records.</summary>
        public int TakeIncoming()
        {
            lock (_inLock)
            {
                (_front, _back) = (_back, _front);
                _back.Clear();
            }
            return _front.RecordCount;
        }

        /// <summary>Main thread: a record of those taken last.</summary>
        public LinkChannelRecord Incoming(int i) => _front.Records[i];

        /// <summary>Main thread: the index of field <paramref name="f"/> of a record.</summary>
        public int FieldIndex(in LinkChannelRecord record, int f) => _front.Indices[record.FieldStart + f];

        /// <summary>Main thread: the values of field <paramref name="f"/> of a record.</summary>
        public ReadOnlySpan<float> FieldValues(in LinkChannelRecord record, int f)
        {
            int at = record.FieldStart + f;
            return new ReadOnlySpan<float>(_front.Values, _front.ValueStarts[at], _front.Widths[at]);
        }

        /// <summary>Withdraws the channel from the hub and forgets it.</summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            _client.RemoveChannel(this);
        }
    }
}
