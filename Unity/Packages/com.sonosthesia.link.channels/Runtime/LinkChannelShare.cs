using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;

namespace Sonosthesia.Link.Channels
{
    /// <summary>What a share does with a channel: the hub reads it, writes it, or both (Protocol §16.1).</summary>
    public enum LinkShareAccess : byte
    {
        /// <summary>The scene's streams go to the hub, with the fields and at the rate the hub demands.</summary>
        Readable = LinkAccess.Readable,
        /// <summary>The streams the hub's routes write come into the channel.</summary>
        Writable = LinkAccess.Writable,
        Both = LinkAccess.Readable | LinkAccess.Writable
    }

    /// <summary>
    /// One control channel shared with the hub through a client (Link Design §24.5, plan §5.3).
    /// <para>
    /// <b>Out</b> (readable): a listener of the channel. At each begin and end it writes a record
    /// with the event's time on the hub clock; at <see cref="IChannelListener.OnStepped"/> it
    /// compares the demanded changing fields of each stream with what it last sent, writes the
    /// sets the demand's rate allows, and sends the step's frame. A refused stream never begins,
    /// so it never travels. A channel that is not wanted costs one test a step.
    /// </para>
    /// <para>
    /// <b>In</b> (writable): <see cref="Tick"/>, called before the channel hub steps, drains what
    /// the hub sent and writes it through a writer: a begin at the offset of its time (0 when
    /// more than a second old), sets, an end with its reason. A begin the channel refuses is
    /// counted, and what follows for it is dropped.
    /// </para>
    /// <para>
    /// <b>Both</b>: the streams its own writer began are not sent back (D5).
    /// </para>
    /// Allocates nothing once its tables are at the channel's size. Main thread only.
    /// </summary>
    public sealed class LinkChannelShare : IChannelListener, IDisposable
    {
        private readonly LinkClient _client;
        private readonly ControlChannel _channel;
        private readonly LinkChannelFeed _feed;
        private readonly ChannelWriter _writer;
        private readonly int _width;
        private readonly int _fieldCount;
        private readonly int[] _offsets, _widths;
        private readonly ChannelFieldMode[] _modes;
        private readonly ChannelFieldHandle[] _handles;

        // Out: per strand, the hub's number of its stream (0: not sent), whether our writer began
        // it, and the values last sent.
        private uint[] _numbers = Array.Empty<uint>();
        private bool[] _echo = Array.Empty<bool>();
        private float[] _sent = Array.Empty<float>();
        private int _demandVersion = -1;
        private bool _wanted;
        private double _nextSets = double.NegativeInfinity;
        private bool _frameOpen;

        // In: the hub's stream numbers and the streams our writer began for them.
        private readonly Dictionary<uint, StreamId> _in;
        private readonly HashSet<long> _ours;
        private readonly int _limit;

        public LinkChannelShare(LinkClient client, ControlChannel channel, string sharedAs, LinkShareAccess access, int records = 1024)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            Access = access;
            ChannelSchema schema = channel.Schema;
            _width = schema.Width;
            _fieldCount = schema.FieldCount;
            _offsets = new int[_fieldCount];
            _widths = new int[_fieldCount];
            _modes = new ChannelFieldMode[_fieldCount];
            _handles = new ChannelFieldHandle[_fieldCount];
            for (int i = 0; i < _fieldCount; i++)
            {
                ChannelField f = schema[i];
                _offsets[i] = f.Offset;
                _widths[i] = f.Width;
                _modes[i] = f.Mode;
                _handles[i] = f.Handle;
            }
            Description = DescriptionOf(channel, access);
            SharedAs = string.IsNullOrEmpty(sharedAs) ? channel.Name : sharedAs;
            _limit = Math.Max(16, Math.Min(4096, channel.MaximumCapacity));
            _in = new Dictionary<uint, StreamId>(_limit);
            _ours = new HashSet<long>(_limit);
            _feed = client.ShareChannel(SharedAs, Description, records);
            if (IsWritable) _writer = channel.CreateWriter(this);
            if (IsReadable)
            {
                Grow(channel.Capacity);
                channel.AddListener(this);
            }
        }

        public ControlChannel Channel => _channel;
        public LinkChannelFeed Feed => _feed;
        public LinkClient Client => _client;
        public string SharedAs { get; }
        public LinkShareAccess Access { get; }
        public LinkChannelDescription Description { get; }
        public bool IsReadable => ((byte)Access & LinkAccess.Readable) != 0;
        public bool IsWritable => ((byte)Access & LinkAccess.Writable) != 0;
        public bool IsDisposed { get; private set; }

        /// <summary>Why the share does not work; empty when it does.</summary>
        public string Problem => _feed.Problem;

        /// <summary>True while the hub wants the channel's streams.</summary>
        public bool Wanted => _feed.Wanted;

        // ------------------------------------------------------------------ counters

        /// <summary>Streams begun on the hub, and ended there.</summary>
        public long BegunOut { get; private set; }
        public long EndedOut { get; private set; }
        /// <summary>Set records sent, and steps at which the demand's rate let no set go.</summary>
        public long SetsOut { get; private set; }
        public long HeldSteps { get; private set; }
        /// <summary>Streams the hub began in the channel, ended, and refused by the channel.</summary>
        public long BegunIn { get; private set; }
        public long EndedIn { get; private set; }
        public long RefusedIn { get; private set; }
        /// <summary>Records for a stream the share does not know (refused, or begun before a loss).</summary>
        public long UnknownIn { get; private set; }
        /// <summary>Times the hub's streams ended at once: a gap, the feed off, the connection lost.</summary>
        public long LossesIn { get; private set; }

        /// <summary>Streams the hub writes into the channel now.</summary>
        public int StreamsIn => _in.Count;

        /// <summary>
        /// The age of each stream the hub wrote when it reached this client, on the hub clock, in
        /// microseconds: from the time its writer gave it to the moment its frame was read.
        /// </summary>
        public LinkDelaySamples ArrivalAges => _feed.ArrivalAges;

        /// <summary>
        /// The age of each stream the hub wrote when <see cref="Tick"/> began it in the channel, in
        /// microseconds: the arrival's age and the wait for the frame that applies it.
        /// </summary>
        public LinkDelaySamples ApplicationAges { get; } = new(1024);

        /// <summary>
        /// The description of a channel as it travels: its schema's fields, types and modes, its
        /// access and capacity, and since protocol 0.3 the ranges of its fields that the table of
        /// Link's known schemas gives (<see cref="LinkSchemaRanges"/>, Channels.md §2.1), a scene's
        /// own registered there included.
        /// </summary>
        public static LinkChannelDescription DescriptionOf(ControlChannel channel, LinkShareAccess access)
        {
            LinkChannelDescription d = new()
            {
                Access = (byte)access,
                Streams = (ushort)Math.Clamp(channel.MaximumCapacity, 0, ushort.MaxValue),
                Schema = channel.Schema.Name ?? string.Empty
            };
            foreach (ChannelField f in channel.Schema.Fields)
            {
                if (d.Fields.Count < 256 && LinkSchemaRanges.TryGet(d.Schema, f.Name, out LinkRange r))
                    d.Ranges.Add(new LinkFieldRange((byte)d.Fields.Count, r.Least, r.Most));
                d.Fields.Add(new LinkChannelField(f.Name, (LinkFieldType)(byte)f.Type, (LinkFieldMode)(byte)f.Mode));
            }
            return d;
        }

        /// <summary>True when what was told of the channel's ranges is what <see cref="LinkSchemaRanges"/> gives now.</summary>
        internal bool DescribesTheRangesOf(ControlChannel channel)
        {
            List<LinkFieldRange> now = DescriptionOf(channel, Access).Ranges;
            if (now.Count != Description.Ranges.Count) return false;
            for (int i = 0; i < now.Count; i++)
                if (now[i].Index != Description.Ranges[i].Index || now[i].Least != Description.Ranges[i].Least || now[i].Most != Description.Ranges[i].Most)
                    return false;
            return true;
        }

        // ------------------------------------------------------------------ time

        /// <summary>A time of the channel's clock on the hub's clock, in microseconds.</summary>
        private long HubTimeOf(double channelTime) => _client.HubClock.Now + (long)Math.Round((channelTime - _channel.Now) * 1e6);

        /// <summary>The offset of a hub time from now, for a writer: at most 0, and 0 when more than a second old.</summary>
        public static double OffsetOf(long hubTime, long hubNow)
        {
            double offset = (hubTime - hubNow) * 1e-6;
            if (offset < -1.0) return 0.0;
            return Math.Min(0.0, offset);
        }

        // ------------------------------------------------------------------ in

        /// <summary>Writes what the hub sent into the channel. Call it before the channel hub steps.</summary>
        public void Tick()
        {
            if (IsDisposed) return;
            int n = _feed.TakeIncoming();
            if (n == 0 || !IsWritable) return;
            long now = _client.HubClock.Now;
            for (int i = 0; i < n; i++)
            {
                LinkChannelRecord r = _feed.Incoming(i);
                switch (r.Kind)
                {
                    case LinkStreamKind.Lost:
                        LossesIn++;
                        EndAllIn(StreamEndReason.SourceLost);
                        break;
                    case LinkStreamKind.Begin:
                    {
                        if (_in.TryGetValue(r.Stream, out StreamId old))
                        {
                            // The same number again: the first ends.
                            _writer.End(old, StreamEndReason.Reset);
                            Forget(r.Stream, old);
                        }
                        if (_in.Count >= _limit)
                        {
                            // More than the channel can hold: the table is not grown (rule 10).
                            RefusedIn++;
                            break;
                        }
                        StreamId id = _writer.Begin(OffsetOf(r.Time, now));
                        if (!id.IsValid)
                        {
                            RefusedIn++;
                            break;
                        }
                        _in[r.Stream] = id;
                        if (IsReadable) _ours.Add(id.Value);
                        BegunIn++;
                        ApplicationAges.Add(now - r.Time);
                        SetFields(id, r);
                        break;
                    }
                    case LinkStreamKind.Set:
                    {
                        if (!Live(r.Stream, out StreamId id)) break;
                        SetFields(id, r);
                        break;
                    }
                    case LinkStreamKind.End:
                    {
                        if (!Live(r.Stream, out StreamId id)) break;
                        SetFields(id, r);
                        _writer.End(id, ReasonOf(r.Reason), OffsetOf(r.Time, now));
                        _in.Remove(r.Stream);
                        EndedIn++;
                        break;
                    }
                }
            }
        }

        private bool Live(uint stream, out StreamId id)
        {
            if (!_in.TryGetValue(stream, out id))
            {
                UnknownIn++;
                return false;
            }
            if (_writer.IsLive(id)) return true;
            // The channel refused it, stole its strand or something else ended it.
            RefusedIn++;
            Forget(stream, id);
            return false;
        }

        private void Forget(uint stream, StreamId id)
        {
            _in.Remove(stream);
            _ours.Remove(id.Value);
        }

        private void SetFields(StreamId id, in LinkChannelRecord r)
        {
            for (int f = 0; f < r.FieldCount; f++)
            {
                int index = _feed.FieldIndex(r, f);
                if (index >= _fieldCount) continue;
                ReadOnlySpan<float> values = _feed.FieldValues(r, f);
                if (values.Length != _widths[index]) continue;
                _writer.Set(id, _handles[index], values);
            }
        }

        private void EndAllIn(StreamEndReason reason)
        {
            foreach (KeyValuePair<uint, StreamId> pair in _in)
            {
                _writer.End(pair.Value, reason);
                EndedIn++;
            }
            _in.Clear();
        }

        private static StreamEndReason ReasonOf(byte reason) =>
            reason <= (byte)StreamEndReason.Reset ? (StreamEndReason)reason : StreamEndReason.Released;

        // ------------------------------------------------------------------ out

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) => Grow(capacity);

        private void Grow(int capacity)
        {
            if (capacity <= _numbers.Length) return;
            Array.Resize(ref _numbers, capacity);
            Array.Resize(ref _echo, capacity);
            Array.Resize(ref _sent, capacity * _width);
        }

        /// <summary>Takes a new demand: wanted again, the streams in flight begin; a new mask, every asked field is sent again.</summary>
        private void Demand()
        {
            int version = _feed.DemandVersion;
            bool wanted = _feed.Wanted;
            if (version == _demandVersion && wanted == _wanted) return;
            _demandVersion = version;
            bool was = _wanted;
            _wanted = wanted;
            if (!wanted)
            {
                // The hub reads nothing: what was sent is forgotten.
                Array.Clear(_numbers, 0, _numbers.Length);
                return;
            }
            ReadOnlySpan<int> active = _channel.ActiveStrands;
            for (int a = 0; a < active.Length; a++)
            {
                int strand = active[a];
                if (_echo[strand]) continue;
                if (_numbers[strand] == 0)
                {
                    StreamView v = _channel.View(strand);
                    if (v.IsLive) BeginOut(strand, HubTimeOf(_channel.FrameTime));
                }
                else if (was)
                {
                    // Fields newly asked for go at the next sets.
                    _sent.AsSpan(strand * _width, _width).Fill(float.NaN);
                }
            }
        }

        private void Open(long time)
        {
            if (_frameOpen) return;
            _feed.BeginFrame(time);
            _frameOpen = true;
        }

        private void BeginOut(int strand, long time)
        {
            StreamView v = _channel.View(strand);
            uint number = (uint)v.Id.Value;
            if (number == 0) number = 1;
            _numbers[strand] = number;
            Open(time);
            _feed.Record(LinkStreamKind.Begin, number, time);
            ReadOnlySpan<float> values = v.Values;
            for (int i = 0; i < _fieldCount; i++)
            {
                if (_modes[i] == ChannelFieldMode.Final || !_feed.Asks(i)) continue;
                _feed.Field(i, values.Slice(_offsets[i], _widths[i]));
            }
            values.CopyTo(_sent.AsSpan(strand * _width, _width));
            BegunOut++;
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (IsDisposed) return;
            StreamView v = channel.View(strand);
            _echo[strand] = _ours.Contains(v.Id.Value);
            _numbers[strand] = 0;
            // A demand that has just come begins this strand with the others.
            Demand();
            if (_echo[strand] || !_wanted || _numbers[strand] != 0) return;
            BeginOut(strand, HubTimeOf(v.BeginTime));
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (IsDisposed) return;
            if (_echo[strand])
            {
                _echo[strand] = false;
                _ours.Remove(channel.View(strand).Id.Value);
                return;
            }
            uint number = _numbers[strand];
            if (number == 0) return;
            _numbers[strand] = 0;
            StreamView v = channel.View(strand);
            long time = HubTimeOf(v.EndTime);
            // What changed and was not sent yet goes before the end (rule 9).
            WriteSets(strand, number, time, v.Values);
            Open(time);
            _feed.Record(LinkStreamKind.End, number, time, (byte)reason);
            ReadOnlySpan<float> values = v.Values;
            for (int i = 0; i < _fieldCount; i++)
                if (_modes[i] == ChannelFieldMode.Final && _feed.Asks(i))
                    _feed.Field(i, values.Slice(_offsets[i], _widths[i]));
            EndedOut++;
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            if (strand < _numbers.Length)
            {
                _numbers[strand] = 0;
                _echo[strand] = false;
            }
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (IsDisposed) return;
            Demand();
            if (_wanted)
            {
                double now = channel.FrameTime;
                if (now >= _nextSets - 1e-6)
                {
                    long time = HubTimeOf(now);
                    long before = SetsOut;
                    ReadOnlySpan<int> active = channel.ActiveStrands;
                    for (int a = 0; a < active.Length; a++)
                    {
                        int strand = active[a];
                        uint number = _numbers[strand];
                        if (number == 0) continue;
                        WriteSets(strand, number, time, channel.Values(strand));
                    }
                    if (SetsOut != before)
                    {
                        // At most the rate in any second, all of it used, and no burst after a pause.
                        double period = 1.0 / Math.Max(1, _feed.Rate);
                        _nextSets = now - _nextSets >= period ? now + period : _nextSets + period;
                    }
                }
                else HeldSteps++;
            }
            if (_frameOpen)
            {
                _frameOpen = false;
                _feed.Send();
            }
        }

        /// <summary>One set record for the demanded changing fields that differ from what was sent.</summary>
        private void WriteSets(int strand, uint number, long time, ReadOnlySpan<float> values)
        {
            Span<float> sent = _sent.AsSpan(strand * _width, _width);
            bool recorded = false;
            for (int i = 0; i < _fieldCount; i++)
            {
                if (_modes[i] != ChannelFieldMode.Changing || !_feed.Asks(i)) continue;
                ReadOnlySpan<float> now = values.Slice(_offsets[i], _widths[i]);
                Span<float> was = sent.Slice(_offsets[i], _widths[i]);
                if (now.SequenceEqual(was)) continue;
                if (!recorded)
                {
                    Open(time);
                    _feed.Record(LinkStreamKind.Set, number, time);
                    recorded = true;
                    SetsOut++;
                }
                _feed.Field(i, now);
                now.CopyTo(was);
            }
        }

        // ------------------------------------------------------------------

        /// <summary>Ends what the hub wrote, stops listening and withdraws the channel.</summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            if (IsReadable) _channel.RemoveListener(this);
            if (IsWritable)
            {
                EndAllIn(StreamEndReason.SourceLost);
                _writer.Release(StreamEndReason.SourceLost);
            }
            _ours.Clear();
            _feed.Dispose();
        }
    }
}
