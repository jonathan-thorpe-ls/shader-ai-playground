using System;
using System.Collections.Generic;

namespace Sonosthesia.Link.Graph
{
    /// <summary>The kinds of a record (Protocol §16.3).</summary>
    public enum LinkRecordKind : byte
    {
        Begin = 1,
        Set = 2,
        End = 3
    }

    /// <summary>The reasons of an end that a run gives itself (Protocol §16.3).</summary>
    public static class LinkEndReasons
    {
        public const byte Released = 1;
        public const byte Killed = 2;
        public const byte Gated = 3;
        public const byte TimedOut = 4;
        public const byte Stolen = 5;
        public const byte SourceLost = 6;
        public const byte Reset = 7;
    }

    /// <summary>A record a run gives: its fields are <see cref="LinkGraphRecords.Fields"/> from <see cref="FirstField"/>.</summary>
    public readonly struct LinkGraphRecord
    {
        public readonly LinkRecordKind Kind;
        public readonly uint Stream;
        /// <summary>Microseconds, in the clock of the records given to the run.</summary>
        public readonly long Time;
        public readonly byte Reason;
        public readonly int FirstField;
        public readonly int FieldCount;

        public LinkGraphRecord(LinkRecordKind kind, uint stream, long time, byte reason, int firstField, int fieldCount)
        {
            Kind = kind;
            Stream = stream;
            Time = time;
            Reason = reason;
            FirstField = firstField;
            FieldCount = fieldCount;
        }
    }

    /// <summary>A field of a record: the destination field's index, and its values in <see cref="LinkGraphRecords.Values"/>.</summary>
    public readonly struct LinkGraphRecordField
    {
        public readonly int Index;
        public readonly int Offset;
        public readonly int Width;

        public LinkGraphRecordField(int index, int offset, int width)
        {
            Index = index;
            Offset = offset;
            Width = width;
        }
    }

    /// <summary>
    /// What a run writes records into, as the hub writes a frame of the destination feed. Cleared
    /// by its reader; it keeps what it has grown to, so that a steady run allocates nothing.
    /// </summary>
    public sealed class LinkGraphRecords
    {
        public readonly List<LinkGraphRecord> Records = new(64);
        public readonly List<LinkGraphRecordField> Fields = new(256);
        public readonly List<float> Values = new(1024);
        private bool _started;
        private long _base;

        public int Count => Records.Count;

        public void Clear()
        {
            Records.Clear();
            Fields.Clear();
            Values.Clear();
            _started = false;
        }

        internal void Record(LinkRecordKind kind, uint stream, long time, byte reason)
        {
            if (!_started)
            {
                _base = time;
                _started = true;
            }
            Records.Add(new LinkGraphRecord(kind, stream, Math.Max(time, _base), reason, Fields.Count, 0));
        }

        internal void Field(int index, ReadOnlySpan<float> values)
        {
            int last = Records.Count - 1;
            LinkGraphRecord r = Records[last];
            Records[last] = new LinkGraphRecord(r.Kind, r.Stream, r.Time, r.Reason, r.FirstField, r.FieldCount + 1);
            Fields.Add(new LinkGraphRecordField(index, Values.Count, values.Length));
            foreach (float v in values) Values.Add(v);
        }

        /// <summary>A field of a record by its place among the record's fields.</summary>
        public LinkGraphRecordField FieldOf(in LinkGraphRecord r, int k) => Fields[r.FirstField + k];

        public float Value(in LinkGraphRecordField f, int k) => Values[f.Offset + k];
    }

    /// <summary>What a run counts (Link Phase 3 rule 7, Phase 4 rule 12), as the hub counts them.</summary>
    public struct LinkGraphCounters
    {
        public ulong Begun;
        public ulong Ended;
        public ulong Refused;
        public ulong Stolen;
        public ulong NotAdmitted;
        /// <summary>Sets held back by the route's rate.</summary>
        public ulong Held;
        public ulong Sets;
        /// <summary>Destination streams ended by the bound of the route's tail.</summary>
        public ulong TailCut;
    }

    /// <summary>The settings of a route that a run follows (Channels.md §6, Graphs.md §6): its defaults are the hub's.</summary>
    public sealed class LinkGraphRouteSettings
    {
        /// <summary>A source field whose value admits a stream, or null for none.</summary>
        public string AdmitField;
        public float? AdmitMin;
        public float? AdmitMax;
        public int Streams = 64;
        /// <summary>When full, steal the oldest stream; else refuse the new one.</summary>
        public bool StealOldest;
        /// <summary>The most frames of sets a second; 0 for no bound.</summary>
        public int Rate;
        /// <summary>Evaluations a second of a graph of time when no record comes; 0 for none.</summary>
        public int Tick = 100;
        /// <summary>The most seconds a destination stream outlives its source.</summary>
        public float Tail = 10f;

        public LinkGraphRouteSettings Clone() => (LinkGraphRouteSettings)MemberwiseClone();
    }

    /// <summary>
    /// One route's graph at work between a source and a destination (Graphs.md §6): admission,
    /// the limit on streams, evaluations at begin, set, end and tick, holds and tails, the rate.
    /// A port of <c>RouteRun</c> in <c>link-channels</c> (<c>route.rs</c>), held to it by the
    /// graph fixtures. Times are microseconds; it reads no clock. After it is made, it allocates
    /// nothing while streams pass (Phase 4 rule 13).
    /// </summary>
    public sealed class LinkGraphRun
    {
        private sealed class Out
        {
            public uint Src;
            public uint Dest;
            public long Begin;
            public long LastEval;
            public bool Ended;
            public long EndedAt;
            public byte Reason;
            public float[] Values;
            public float[] State;
            public float[] Current;
            public float[] Sent;
            public LinkFieldSet Dirty;
            public bool Live;
        }

        private enum Moment
        {
            Begin,
            During,
            End
        }

        public LinkGraphSchema From { get; }
        public LinkGraphSchema To { get; }
        public LinkCompiledGraph Graph { get; private set; }
        public LinkGraphCounters Counters;

        private int _admitOffset = -1;
        private float _admitMin, _admitMax;
        private int _limit;
        private bool _steal;
        private long _interval;
        private long _lastSets = long.MinValue / 2;
        private int _tick;
        private long _lastTick = long.MinValue / 2;
        private long _tailUs;
        private bool _mayHold;
        private readonly List<Out> _outs = new();
        private readonly Dictionary<uint, int> _bySrc = new();
        private readonly Stack<int> _free = new();
        private readonly List<int> _order = new();
        private uint _nextDest = 1;

        public LinkGraphRun(LinkGraph graph, LinkGraphSchema from, LinkGraphSchema to, LinkGraphRouteSettings settings = null)
        {
            From = from;
            To = to;
            Graph = LinkCompiledGraph.Compile(graph, from, to);
            Apply(settings ?? new LinkGraphRouteSettings());
            Reserve();
        }

        /// <summary>The number the next destination stream takes; streams are numbered from 1.</summary>
        public uint NextDest
        {
            get => _nextDest;
            set => _nextDest = Math.Max(1, value);
        }

        public int Tick => _tick;

        private void Apply(LinkGraphRouteSettings r)
        {
            _admitOffset = -1;
            LinkGraphField f = r.AdmitField != null ? From.Field(r.AdmitField) : null;
            if (f != null)
            {
                _admitOffset = f.Offset;
                _admitMin = r.AdmitMin ?? float.MinValue;
                _admitMax = r.AdmitMax ?? float.MaxValue;
            }
            _limit = Math.Max(1, r.Streams);
            _steal = r.StealOldest;
            _interval = r.Rate > 0 ? 1_000_000 / r.Rate : 0;
            _tick = Math.Max(0, r.Tick);
            _tailUs = (long)Math.Round(Math.Max(0f, r.Tail) * 1e6, MidpointRounding.AwayFromZero);
            _mayHold = Graph.Holds && _tick > 0;
        }

        /// <summary>Makes the slots of every stream the route may hold, so that none is made later.</summary>
        private void Reserve()
        {
            int n = Math.Min(_limit, 256);
            List<int> made = new();
            while (_outs.Count < n) made.Add(NewSlot());
            for (int i = made.Count - 1; i >= 0; i--) _free.Push(made[i]);
        }

        private int NewSlot()
        {
            int w = To.Width;
            _outs.Add(new Out
            {
                Values = (float[])Graph.Template.Clone(),
                State = new float[Graph.StateWidth],
                Current = new float[w],
                Sent = new float[w]
            });
            return _outs.Count - 1;
        }

        /// <summary>The errors of the route's graph against its two schemas, with that of the holding rule (Graphs.md §5, §6.4).</summary>
        public List<LinkGraphError> Errors()
        {
            List<LinkGraphError> e = new(Graph.Errors);
            if (Graph.Holds && _tick == 0) e.Add(new LinkGraphError(null, null, LinkGraphError.Invalid, LinkGraphError.HoldsWithoutTick));
            return e;
        }

        /// <summary>
        /// Takes a graph or settings changed while streams pass (Graphs.md §6.5): the new graph
        /// applies at the next evaluation; nodes kept keep their state; fixed fields keep what they had.
        /// </summary>
        public void SetGraph(LinkGraph graph, LinkGraphRouteSettings settings = null)
        {
            LinkCompiledGraph g = LinkCompiledGraph.Compile(graph, From, To);
            foreach (Out o in _outs)
            {
                float[] values = (float[])g.Template.Clone();
                int n = Math.Min(From.Width, Math.Min(values.Length, o.Values.Length));
                Array.Copy(o.Values, values, n);
                float[] state = new float[g.StateWidth];
                if (o.Live) g.CarryState(Graph, o.State, state);
                o.Values = values;
                o.State = state;
            }
            Graph = g;
            Apply(settings ?? new LinkGraphRouteSettings());
            Reserve();
        }

        /// <summary>The source fields this run reads: those of its graph and of its admission.</summary>
        public LinkFieldSet Reads
        {
            get
            {
                LinkFieldSet r = Graph.Reads;
                if (_admitOffset >= 0)
                    for (int i = 0; i < From.Fields.Count; i++)
                        if (From.Fields[i].Offset == _admitOffset)
                        {
                            r.Add(i);
                            break;
                        }
                return r;
            }
        }

        /// <summary>Streams in flight, those in their tail included.</summary>
        public int InFlight
        {
            get
            {
                int n = 0;
                foreach (Out o in _outs)
                    if (o.Live)
                        n++;
                return n;
            }
        }

        /// <summary>Streams in their tail.</summary>
        public int InTail
        {
            get
            {
                int n = 0;
                foreach (Out o in _outs)
                    if (o.Live && o.Ended)
                        n++;
                return n;
            }
        }

        private int TakeSlot() => _free.Count > 0 ? _free.Pop() : NewSlot();

        private void WriteFields(Out o, LinkFieldSet fields, LinkGraphRecords output)
        {
            for (int fi = fields.Next(0); fi >= 0; fi = fields.Next(fi + 1))
            {
                LinkGraphField f = To.Fields[fi];
                output.Field(fi, new ReadOnlySpan<float>(o.Current, f.Offset, f.Width));
                Array.Copy(o.Current, f.Offset, o.Sent, f.Offset, f.Width);
            }
        }

        /// <summary>Evaluates a stream's graph at a time; returns whether a node holds it.</summary>
        private bool Evaluate(Out o, long time, Moment moment)
        {
            LinkGraphContext ctx = new()
            {
                Age = (float)Math.Max(0.0, (time - o.Begin) / 1e6),
                Dt = moment == Moment.Begin ? 0f : (float)Math.Max(0.0, (time - o.LastEval) / 1e6),
                Ended = o.Ended,
                SinceEnd = o.Ended ? (float)Math.Max(0.0, (time - o.EndedAt) / 1e6) : 0f,
                EndAge = o.Ended ? (float)((o.EndedAt - o.Begin) / 1e6) : 0f
            };
            o.LastEval = time;
            return Graph.Evaluate(o.Values, o.State, ctx);
        }

        /// <summary>Copies the destination fields of these modes from the values row; returns those written.</summary>
        private LinkFieldSet TakeFields(Out o, bool begin, bool changing, bool finals)
        {
            LinkFieldSet written = default;
            foreach (LinkGraphDestField d in Graph.Dest)
            {
                bool take = d.Mode switch
                {
                    LinkGraphMode.Fixed => begin,
                    LinkGraphMode.Changing => changing,
                    _ => finals
                };
                if (!take) continue;
                Array.Copy(o.Values, d.Value, o.Current, d.Offset, d.Width);
                written.Add(d.Index);
            }
            return written;
        }

        private static bool Differs(float[] a, float[] b, int offset, int width)
        {
            for (int q = 0; q < width; q++)
                if (a[offset + q] != b[offset + q])
                    return true;
            return false;
        }

        /// <summary>Marks the changing fields that differ from what was sent.</summary>
        private void MarkChanged(Out o)
        {
            foreach (LinkGraphDestField d in Graph.Dest)
                if (d.Mode == LinkGraphMode.Changing && Differs(o.Current, o.Sent, d.Offset, d.Width))
                    o.Dirty.Add(d.Index);
        }

        /// <summary>
        /// Ends a destination stream: the sets its rate held back first, then the end, with its
        /// final fields when <paramref name="finals"/> (worked out by the evaluation that ends it).
        /// </summary>
        private void EndOut(int i, long time, byte reason, bool finals, LinkGraphRecords output)
        {
            Out o = _outs[i];
            if (!o.Dirty.IsEmpty)
            {
                output.Record(LinkRecordKind.Set, o.Dest, time, 0);
                WriteFields(o, o.Dirty, output);
                o.Dirty = default;
            }
            LinkFieldSet f = finals ? TakeFields(o, false, false, true) : default;
            output.Record(LinkRecordKind.End, o.Dest, time, reason);
            WriteFields(o, f, output);
            o.Live = false;
            o.Ended = false;
            if (_bySrc.TryGetValue(o.Src, out int at) && at == i) _bySrc.Remove(o.Src);
            _free.Push(i);
            Counters.Ended++;
        }

        /// <summary>The slot a begin may take when the run is full: the oldest stream in its tail, else the oldest stream (Graphs.md §6.4).</summary>
        private int Victim()
        {
            int best = -1;
            for (int i = 0; i < _outs.Count; i++)
            {
                Out o = _outs[i];
                if (!o.Live) continue;
                if (best < 0) best = i;
                else
                {
                    Out b = _outs[best];
                    int c = (!o.Ended).CompareTo(!b.Ended);
                    if (c == 0) c = o.Begin.CompareTo(b.Begin);
                    if (c == 0) c = o.Dest.CompareTo(b.Dest);
                    if (c < 0) best = i;
                }
            }
            return best;
        }

        private void CopySource(Out o, ReadOnlySpan<float> row)
        {
            int n = Math.Min(row.Length, Graph.SourceWidth);
            row.Slice(0, n).CopyTo(o.Values);
        }

        /// <summary>A source stream began, with its row of fields (the source schema's, all of them).</summary>
        public void OnBegin(uint src, long time, ReadOnlySpan<float> row, LinkGraphRecords output)
        {
            if (_bySrc.TryGetValue(src, out int existing)) EndOut(existing, time, LinkEndReasons.Reset, false, output);
            if (_admitOffset >= 0)
            {
                float v = row[_admitOffset];
                if (v < _admitMin || v > _admitMax)
                {
                    Counters.NotAdmitted++;
                    return;
                }
            }
            if (InFlight >= _limit)
            {
                if (!_steal)
                {
                    Counters.Refused++;
                    return;
                }
                int victim = Victim();
                if (victim >= 0)
                {
                    Counters.Stolen++;
                    EndOut(victim, time, LinkEndReasons.Stolen, false, output);
                }
            }
            int i = TakeSlot();
            uint dest = _nextDest;
            _nextDest = Math.Max(1u, unchecked(_nextDest + 1));
            Out o = _outs[i];
            o.Src = src;
            o.Dest = dest;
            o.Begin = time;
            o.LastEval = time;
            o.Ended = false;
            o.Reason = 0;
            o.Live = true;
            o.Dirty = default;
            Array.Copy(Graph.Template, o.Values, Graph.Template.Length);
            CopySource(o, row);
            Array.Clear(o.State, 0, o.State.Length);
            To.WriteDefaults(o.Current);
            To.WriteDefaults(o.Sent);
            _bySrc[src] = i;
            Evaluate(o, time, Moment.Begin);
            LinkFieldSet written = TakeFields(o, true, true, false);
            output.Record(LinkRecordKind.Begin, dest, time, 0);
            WriteFields(o, written, output);
            Counters.Begun++;
        }

        /// <summary>A set of a source stream, with its row of fields as they are now.</summary>
        public void OnSet(uint src, long time, ReadOnlySpan<float> row, LinkGraphRecords output)
        {
            if (!_bySrc.TryGetValue(src, out int i)) return;
            Out o = _outs[i];
            if (o.Ended) return;
            CopySource(o, row);
            Evaluate(o, time, Moment.During);
            TakeFields(o, false, true, false);
            MarkChanged(o);
            if (o.Dirty.IsEmpty) return;
            if (_interval > 0 && time - _lastSets < _interval)
            {
                Counters.Held++;
                return;
            }
            FlushOne(o, time, output);
            _lastSets = time;
        }

        private void FlushOne(Out o, long time, LinkGraphRecords output)
        {
            LinkFieldSet dirty = o.Dirty;
            if (dirty.IsEmpty) return;
            LinkFieldSet send = default;
            for (int fi = dirty.Next(0); fi >= 0; fi = dirty.Next(fi + 1))
            {
                LinkGraphField f = To.Fields[fi];
                if (Differs(o.Current, o.Sent, f.Offset, f.Width)) send.Add(fi);
            }
            o.Dirty = default;
            if (send.IsEmpty) return;
            output.Record(LinkRecordKind.Set, o.Dest, time, 0);
            WriteFields(o, send, output);
            Counters.Sets++;
        }

        /// <summary>Sends the sets a rate held back, when the interval has passed.</summary>
        public void FlushDue(long now, LinkGraphRecords output)
        {
            if (_interval == 0 || now - _lastSets < _interval) return;
            bool any = false;
            foreach (Out o in _outs)
                if (o.Live && !o.Dirty.IsEmpty)
                {
                    FlushOne(o, now, output);
                    any = true;
                }
            if (any) _lastSets = now;
        }

        /// <summary>
        /// A source stream ended: an evaluation at its end, then the destination's end, or its
        /// tail when a node holds it (Graphs.md §6.4).
        /// </summary>
        public void OnEnd(uint src, long time, ReadOnlySpan<float> row, byte reason, LinkGraphRecords output)
        {
            if (!_bySrc.TryGetValue(src, out int i)) return;
            Out o = _outs[i];
            if (o.Ended) return;
            CopySource(o, row);
            o.Ended = true;
            o.EndedAt = time;
            o.Reason = reason;
            bool holding = Evaluate(o, time, Moment.End) && _mayHold;
            if (!holding)
            {
                EndOut(i, time, reason, true, output);
                return;
            }
            TakeFields(o, false, true, false);
            MarkChanged(o);
            FlushOne(o, time, output);
        }

        /// <summary>Whether the run ticks: a graph of time, or one that holds, with streams in flight.</summary>
        public bool Ticking
        {
            get
            {
                if (_tick <= 0 || !(Graph.Time || _mayHold)) return false;
                foreach (Out o in _outs)
                    if (o.Live)
                        return true;
                return false;
            }
        }

        /// <summary>Whether a tick is due now.</summary>
        public bool TickDue(long now) => Ticking && now - _lastTick >= TickInterval;

        /// <summary>The tick's interval in microseconds; 0 for none.</summary>
        public long TickInterval => _tick > 0 ? 1_000_000 / _tick : 0;

        /// <summary>
        /// A tick (Graphs.md §6.3): every stream of a graph of time evaluated at <paramref name="now"/>,
        /// in the order the streams began; streams in their tail end when nothing holds them or at the
        /// route's tail.
        /// </summary>
        public void OnTick(long now, LinkGraphRecords output)
        {
            _lastTick = now;
            if (!(Graph.Time || _mayHold)) return;
            _order.Clear();
            for (int i = 0; i < _outs.Count; i++)
                if (_outs[i].Live)
                    _order.Add(i);
            // In the order they began (insertion sort: nothing allocated).
            for (int a = 1; a < _order.Count; a++)
            {
                int v = _order[a];
                int b = a - 1;
                while (b >= 0 && Before(v, _order[b]))
                {
                    _order[b + 1] = _order[b];
                    b--;
                }
                _order[b + 1] = v;
            }
            bool anySet = false;
            foreach (int i in _order)
            {
                Out o = _outs[i];
                if (!o.Live) continue;
                bool holding = Evaluate(o, now, Moment.During) && _mayHold;
                if (o.Ended)
                {
                    if (!holding)
                    {
                        EndOut(i, now, o.Reason, true, output);
                        continue;
                    }
                    if (now - o.EndedAt >= _tailUs)
                    {
                        Counters.TailCut++;
                        EndOut(i, now, o.Reason, true, output);
                        continue;
                    }
                }
                TakeFields(o, false, true, false);
                MarkChanged(o);
                anySet |= !o.Dirty.IsEmpty;
            }
            if (!anySet) return;
            if (_interval > 0 && now - _lastSets < _interval)
            {
                Counters.Held++;
                return;
            }
            foreach (int i in _order)
                if (_outs[i].Live)
                    FlushOne(_outs[i], now, output);
            _lastSets = now;
        }

        private bool Before(int x, int y)
        {
            Out a = _outs[x], b = _outs[y];
            return a.Begin < b.Begin || a.Begin == b.Begin && a.Dest < b.Dest;
        }

        /// <summary>Ends every stream in flight, those in their tail too (Phase 4 rule 11).</summary>
        public void EndAll(long time, byte reason, LinkGraphRecords output)
        {
            for (int i = 0; i < _outs.Count; i++)
                if (_outs[i].Live)
                    EndOut(i, time, reason, false, output);
        }

        /// <summary>The destination stream of a source stream, while it lives; 0 when none.</summary>
        public uint DestOf(uint src) => _bySrc.TryGetValue(src, out int i) ? _outs[i].Dest : 0;

        /// <summary>The values row of the destination stream of a source stream, while it lives.</summary>
        public bool TryGetValues(uint src, out ReadOnlySpan<float> values)
        {
            if (_bySrc.TryGetValue(src, out int i))
            {
                values = _outs[i].Values;
                return true;
            }
            values = default;
            return false;
        }

        /// <summary>The value at a port (<c>node.port</c>) of a source stream's destination stream, while it lives.</summary>
        public bool TryGetPort(uint src, string port, out ReadOnlySpan<float> value)
        {
            value = default;
            LinkGraphPortSlot slot = Graph.Port(port);
            if (slot == null || !TryGetValues(src, out ReadOnlySpan<float> row)) return false;
            value = row.Slice(slot.Offset, slot.Width);
            return true;
        }
    }
}
