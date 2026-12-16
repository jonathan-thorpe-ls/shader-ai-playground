using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// A named table of streams with a schema (Design §4 to §7). Sources write commands through a
    /// <see cref="ChannelWriter"/> whenever their callbacks fire; <see cref="Step"/> applies them
    /// once per frame, so that every reader sees one table. Plain C#: no <c>MonoBehaviour</c> and
    /// no read of <c>UnityEngine.Time</c> (invariant 10); time comes from an <see cref="IChannelClock"/>.
    /// <para>
    /// A step: the table grows if the pending begins need it (<c>OnCapacityChanged</c> first);
    /// strands whose tail is over are freed (<c>OnFree</c>); the values written since the last
    /// step are copied for the strands in use; begins and ends apply in time order, ties in
    /// arrival order (<c>OnBegin</c>, <c>OnEnd</c>, and <c>OnFree</c> for a stolen strand, a cut
    /// tail or a zero tail); then <c>OnStepped</c>. Listeners are called as each change is
    /// applied, so they see the table as it is at that moment.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannel
    {
        private struct PendingBegin
        {
            public StreamId Id;
            public StreamId Parent;
            public double Time;
            public long Arrival;
            public int Owner;
            public double TailOverride;
            public bool EndQueued;
        }

        private struct PendingEnd
        {
            public StreamId Id;
            public double Time;
            public long Arrival;
            public StreamEndReason Reason;
        }

        // Identifiers are unique in the process, across channels and Play sessions (defect 5).
        private static long s_lastId;

        private readonly IChannelClock _clock;
        private readonly int _width;
        private readonly int _maximum;
        private readonly ChannelFieldHandle _ranking;
        private readonly int[] _changingFloats;
        private readonly int[] _finalFloats;
        private readonly float[] _defaultRow;

        private int _capacity;
        private StrandState[] _strands;
        private float[] _read;
        private float[] _write;
        private int[] _active;
        private int _activeCount;

        private PendingBegin[] _pending;
        private float[] _pendingValues;
        private int _pendingCount;
        private PendingEnd[] _ends;
        private int _endCount;
        private int[] _order;
        private int[] _expired;
        private readonly Dictionary<long, int> _locations;

        private StrandEvent[] _begun;
        private int _begunCount;
        private StrandEvent[] _ended;
        private int _endedCount;

        private long _arrival;
        private long _releaseSerial;
        private ChannelCounters _counters;
        private ChannelCounters _countersAtLastStep;
        private ChannelCounters _frameCounters;
        private bool _stepping;
        private int _reserveRequest;

        private readonly List<IChannelListener> _listeners = new();
        private int _dispatchDepth;
        private bool _listenersDirty;

        private readonly List<object> _owners = new();

        public string Name { get; }
        public ChannelSchema Schema { get; }
        public ChannelSettings Settings { get; }
        public IChannelClock Clock => _clock;

        /// <summary>The strands allocated. It only grows.</summary>
        public int Capacity => _capacity;
        public int MaximumCapacity => _maximum;
        /// <summary>Floats per stream.</summary>
        public int Width => _width;
        /// <summary>Strands live or released.</summary>
        public int InUse => _activeCount;
        /// <summary>Strands live.</summary>
        public int LiveCount
        {
            get
            {
                int live = 0;
                for (int i = 0; i < _activeCount; i++)
                    if (_strands[_active[i]].Phase == StrandPhase.Live) live++;
                return live;
            }
        }

        /// <summary>The clock's current time: commands are stamped with it.</summary>
        public double Now => _clock.Now;
        /// <summary>The time of the last step.</summary>
        public double FrameTime { get; private set; }
        public int StepCount { get; private set; }
        /// <summary>True from the first step on.</summary>
        public bool HasStepped => StepCount > 0;
        /// <summary>The length of the tail every stream gets, in seconds.</summary>
        public double Tail => Settings.Tail;
        public ChannelFullPolicy WhenFull { get; }

        /// <summary>Totals since the channel was made or <see cref="ResetCounters"/>.</summary>
        public ChannelCounters Counters => _counters;
        /// <summary>What the last step counted, with the writes made since the step before.</summary>
        public ChannelCounters FrameCounters => _frameCounters;

        /// <summary>Every strand of the table. Valid until the next step.</summary>
        public ReadOnlySpan<StrandState> Strands => new(_strands, 0, _capacity);
        /// <summary>The strands live or released, in strand order. Readers walk this, not the table (invariant 11).</summary>
        public ReadOnlySpan<int> ActiveStrands => new(_active, 0, _activeCount);
        /// <summary>The begins of the last step, in the order they applied.</summary>
        public ReadOnlySpan<StrandEvent> Begun => new(_begun, 0, _begunCount);
        /// <summary>The ends of the last step, in the order they applied.</summary>
        public ReadOnlySpan<StrandEvent> Ended => new(_ended, 0, _endedCount);
        /// <summary>The number of begins waiting for the next step.</summary>
        public int PendingBegins => _pendingCount;

        public ControlChannel(string name, ChannelSchema schema, ChannelSettings settings, IChannelClock clock = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Schema = schema ?? throw new ArgumentNullException(nameof(schema));
            Settings = settings.Sanitised();
            _clock = clock ?? new ManualChannelClock();
            _width = schema.Width;
            _maximum = Settings.MaximumStrands;

            WhenFull = Settings.WhenFull;
            if (WhenFull == ChannelFullPolicy.StealLowest)
            {
                if (schema.TryGetHandle(Settings.RankingField, out ChannelFieldHandle ranking) &&
                    ranking.Type == ChannelFieldType.Float)
                    _ranking = ranking;
                else
                    WhenFull = ChannelFullPolicy.StealOldest; // the hub reports the missing field
            }

            List<int> changing = new();
            List<int> final = new();
            _defaultRow = new float[_width];
            foreach (ChannelField field in schema.Fields)
            {
                field.Type.WriteDefault(_defaultRow.AsSpan(field.Offset, field.Width));
                List<int> list = field.Mode == ChannelFieldMode.Changing ? changing
                    : field.Mode == ChannelFieldMode.Final ? final : null;
                if (list == null) continue;
                for (int i = 0; i < field.Width; i++)
                    list.Add(field.Offset + i);
            }
            _changingFloats = changing.ToArray();
            _finalFloats = final.ToArray();

            _locations = new Dictionary<long, int>(2 * Settings.InitialStrands);
            _strands = Array.Empty<StrandState>();
            _read = _write = Array.Empty<float>();
            _active = Array.Empty<int>();
            _pending = Array.Empty<PendingBegin>();
            _pendingValues = Array.Empty<float>();
            _ends = Array.Empty<PendingEnd>();
            _order = _expired = Array.Empty<int>();
            _begun = _ended = Array.Empty<StrandEvent>();
            Resize(Settings.InitialStrands, Settings.InitialStrands);
        }

        public ControlChannel(string name, ChannelSchema schema, IChannelClock clock = null)
            : this(name, schema, ChannelSettings.Default, clock) { }

        // ---------------------------------------------------------------- reading

        /// <summary>The values of a strand, by field offset. Valid until the next step.</summary>
        public ReadOnlySpan<float> Values(int strand) => new(_read, strand * _width, _width);

        public StreamView View(int strand) => new(this, strand);

        internal ref readonly StrandState StrandAt(int strand) => ref _strands[strand];

        /// <summary>True while the stream is waiting for its first step or is live.</summary>
        public bool IsLive(StreamId id)
        {
            if (!_locations.TryGetValue(id.Value, out int location))
                return false;
            return location < 0 || _strands[location].Phase == StrandPhase.Live;
        }

        /// <summary>True while the stream is pending, live or in its tail.</summary>
        public bool IsActive(StreamId id) => _locations.ContainsKey(id.Value);

        /// <summary>The strand a stream holds, once a step has admitted it.</summary>
        public bool TryGetStrand(StreamId id, out int strand)
        {
            if (_locations.TryGetValue(id.Value, out strand) && strand >= 0)
                return true;
            strand = -1;
            return false;
        }

        /// <summary>The tail of a strand: the channel's, or longer if <see cref="ExtendTail"/> asked.</summary>
        public double TailOf(int strand) => Math.Max(Settings.Tail, _strands[strand].TailOverride);

        // ---------------------------------------------------------------- writing

        /// <summary>A writer for an owner. The owner's streams are ended with <see cref="StreamEndReason.SourceLost"/>
        /// when a hub finds the owner destroyed (<see cref="EndStreamsOfGoneOwners"/>).</summary>
        public ChannelWriter CreateWriter(object owner = null)
        {
            if (owner != null)
            {
                for (int i = 0; i < _owners.Count; i++)
                    if (ReferenceEquals(_owners[i], owner))
                        return new ChannelWriter(this, i + 1);
            }
            _owners.Add(owner);
            WriterVersion++;
            return new ChannelWriter(this, _owners.Count);
        }

        /// <summary>Ends the streams of a writer that are pending or live, and forgets its owner (a source that changed channel, an operation that let go).</summary>
        internal void ReleaseWriter(int owner, StreamEndReason reason)
        {
            EndAll(owner, reason);
            if (owner >= 1 && owner <= _owners.Count && _owners[owner - 1] != null)
            {
                _owners[owner - 1] = null;
                WriterVersion++;
            }
        }

        /// <summary>Raised each time a writer is made for a new owner or one is released; a hub compares it to check who writes a channel (D2).</summary>
        public int WriterVersion { get; private set; }

        /// <summary>The owners writers were made for, in order; an entry is null for a writer made with no owner or whose owner was destroyed.</summary>
        public int WriterOwnerCount => _owners.Count;

        public object GetWriterOwner(int index) => _owners[index];

        internal StreamId Begin(int owner, double timeOffset, StreamId parent)
        {
            StreamId id = new(++s_lastId);
            if (_pendingCount == _pending.Length)
            {
                if (_pending.Length >= _maximum)
                {
                    _counters.Dropped++;
                    return id; // never becomes live; writes to it do nothing
                }
                Resize(_capacity, Math.Min(_maximum, Math.Max(1, _pending.Length * 2)));
            }
            int index = _pendingCount++;
            ref PendingBegin pending = ref _pending[index];
            pending.Id = id;
            pending.Parent = parent;
            pending.Time = _clock.Now + Math.Min(0.0, timeOffset);
            pending.Arrival = ++_arrival;
            pending.Owner = owner;
            pending.TailOverride = 0;
            pending.EndQueued = false;
            _defaultRow.AsSpan().CopyTo(_pendingValues.AsSpan(index * _width, _width));
            _locations[id.Value] = -(index + 1);
            return id;
        }

        internal void Set(StreamId id, ChannelFieldHandle field, ReadOnlySpan<float> values)
        {
            if (!_locations.TryGetValue(id.Value, out int location))
                return;
            if (!Schema.TryGetField(field, out ChannelField schemaField))
                return;
            int count = Math.Min(values.Length, schemaField.Width);
            if (location < 0)
            {
                values.Slice(0, count).CopyTo(_pendingValues.AsSpan((-location - 1) * _width + schemaField.Offset, count));
                return;
            }
            if (schemaField.Mode == ChannelFieldMode.Fixed)
            {
                _counters.FixedWritesIgnored++;
                return;
            }
            values.Slice(0, count).CopyTo(_write.AsSpan(location * _width + schemaField.Offset, count));
        }

        internal void End(StreamId id, StreamEndReason reason, double timeOffset)
        {
            if (!_locations.TryGetValue(id.Value, out int location))
                return;
            double time = _clock.Now + Math.Min(0.0, timeOffset);
            if (location < 0)
            {
                ref PendingBegin pending = ref _pending[-location - 1];
                if (pending.EndQueued) return;
                pending.EndQueued = true;
                time = Math.Max(time, pending.Time);
            }
            else
            {
                ref StrandState strand = ref _strands[location];
                if (strand.Phase != StrandPhase.Live || strand.EndQueued) return;
                strand.EndQueued = true;
                time = Math.Max(time, strand.BeginTime);
            }
            // There is room: one end per strand and one per pending begin (Design §5.5).
            _ends[_endCount++] = new PendingEnd
            {
                Id = id,
                Time = time,
                Arrival = ++_arrival,
                Reason = reason == StreamEndReason.None ? StreamEndReason.Released : reason
            };
        }

        /// <summary>Ends every stream an owner began that is pending or live, now.</summary>
        internal void EndAll(int owner, StreamEndReason reason)
        {
            for (int i = 0; i < _pendingCount; i++)
                if (_pending[i].Owner == owner && !_pending[i].EndQueued)
                    End(_pending[i].Id, reason, 0);
            for (int i = 0; i < _activeCount; i++)
            {
                ref StrandState strand = ref _strands[_active[i]];
                if (strand.Owner == owner && strand.Phase == StrandPhase.Live && !strand.EndQueued)
                    End(strand.Id, reason, 0);
            }
        }

        /// <summary>
        /// Ends, with <see cref="StreamEndReason.SourceLost"/>, the streams of every writer whose
        /// owner <paramref name="isGone"/> says was destroyed, and forgets that owner (Design §5.5).
        /// A hub calls it before each step.
        /// </summary>
        public void EndStreamsOfGoneOwners(Func<object, bool> isGone)
        {
            for (int i = 0; i < _owners.Count; i++)
            {
                object owner = _owners[i];
                if (owner == null || !isGone(owner)) continue;
                EndAll(i + 1, StreamEndReason.SourceLost);
                _owners[i] = null;
            }
        }

        /// <summary>
        /// Lengthens the tail of one stream to at least <paramref name="seconds"/> (Design §5.4),
        /// while it is pending, live or released. Called from <c>OnEnd</c>, it still applies to a
        /// stream with no tail of its own.
        /// </summary>
        public void ExtendTail(StreamId id, double seconds)
        {
            if (!_locations.TryGetValue(id.Value, out int location) || !(seconds > 0))
                return;
            if (location < 0)
            {
                ref PendingBegin pending = ref _pending[-location - 1];
                pending.TailOverride = Math.Max(pending.TailOverride, seconds);
            }
            else
            {
                ref StrandState strand = ref _strands[location];
                strand.TailOverride = Math.Max(strand.TailOverride, seconds);
            }
        }

        // ---------------------------------------------------------------- listeners

        public void AddListener(IChannelListener listener)
        {
            if (listener == null || _listeners.Contains(listener)) return;
            _listeners.Add(listener);
        }

        public void RemoveListener(IChannelListener listener)
        {
            int index = _listeners.IndexOf(listener);
            if (index < 0) return;
            if (_dispatchDepth > 0)
            {
                _listeners[index] = null;
                _listenersDirty = true;
            }
            else
            {
                _listeners.RemoveAt(index);
            }
        }

        public int ListenerCount
        {
            get
            {
                int count = 0;
                foreach (IChannelListener listener in _listeners)
                    if (listener != null) count++;
                return count;
            }
        }

        // ---------------------------------------------------------------- capacity

        /// <summary>
        /// Grows the table to at least <paramref name="strands"/> (up to the maximum) now, so that
        /// nothing grows while a scene plays (Design §4.3). Inside a step, it applies at the next one.
        /// </summary>
        public void Reserve(int strands)
        {
            strands = Math.Min(strands, _maximum);
            if (_stepping)
            {
                _reserveRequest = Math.Max(_reserveRequest, strands);
                return;
            }
            if (strands <= _capacity) return;
            Grow(strands);
            NotifyCapacityChanged();
        }

        private void Grow(int needed)
        {
            int capacity = _capacity;
            while (capacity < needed)
                capacity = Math.Min(_maximum, capacity * 2);
            Resize(capacity, Math.Max(_pending.Length, capacity));
            _counters.Grown++;
        }

        private void Resize(int capacity, int pendingCapacity)
        {
            if (capacity != _capacity)
            {
                Array.Resize(ref _strands, capacity);
                Array.Resize(ref _read, capacity * _width);
                Array.Resize(ref _write, capacity * _width);
                Array.Resize(ref _active, capacity);
                Array.Resize(ref _expired, capacity);
                _capacity = capacity;
            }
            if (pendingCapacity != _pending.Length)
            {
                Array.Resize(ref _pending, pendingCapacity);
                Array.Resize(ref _pendingValues, pendingCapacity * _width);
                Array.Resize(ref _begun, pendingCapacity);
            }
            int ends = _capacity + _pending.Length;
            if (_ends.Length != ends)
            {
                Array.Resize(ref _ends, ends);
                Array.Resize(ref _ended, ends);
                Array.Resize(ref _order, ends + _pending.Length);
            }
            _locations.EnsureCapacity(ends);
        }

        // ---------------------------------------------------------------- the step

        /// <summary>
        /// Applies what was written since the last step, at <paramref name="time"/>, the frame
        /// time on the clock. A hub calls it once per frame; a test calls it with explicit times.
        /// </summary>
        public void Step(double time)
        {
            if (_stepping) return;
            _stepping = true;
            _dispatchDepth++;
            try
            {
                FrameTime = time;
                StepCount++;
                _begunCount = 0;
                _endedCount = 0;

                // 1. Growth, before any other callback.
                int expiredCount = 0;
                for (int i = 0; i < _activeCount; i++)
                {
                    int strand = _active[i];
                    ref StrandState state = ref _strands[strand];
                    if (state.Phase == StrandPhase.Released && time >= state.EndTime + TailOf(strand))
                        _expired[expiredCount++] = strand;
                }
                int needed = Math.Max(_reserveRequest, _activeCount - expiredCount + _pendingCount);
                _reserveRequest = 0;
                if (needed > _capacity && _capacity < _maximum)
                {
                    Grow(Math.Min(needed, _maximum));
                    NotifyCapacityChanged();
                }

                // 2. Tails that are over, in strand order.
                for (int i = 0; i < expiredCount; i++)
                    FreeStrand(_expired[i]);

                // 3. The values written since the last step.
                for (int i = 0; i < _activeCount; i++)
                {
                    int strand = _active[i];
                    int row = strand * _width;
                    foreach (int index in _changingFloats)
                        _read[row + index] = _write[row + index];
                    if (_strands[strand].Phase == StrandPhase.Released)
                        foreach (int index in _finalFloats)
                            _read[row + index] = _write[row + index];
                }

                // 4. Begins and ends in time order, ties in arrival order.
                int beginCount = _pendingCount;
                int endCount = _endCount;
                int commands = SortCommands(beginCount, endCount);
                for (int i = 0; i < commands; i++)
                {
                    int command = _order[i];
                    if (command >= 0)
                        ApplyBegin(command);
                    else
                        ApplyEnd(~command);
                }

                // Commands that listeners issued during the step wait for the next one.
                CompactPending(beginCount, endCount);

                _frameCounters = _counters - _countersAtLastStep;
                _countersAtLastStep = _counters;

                // 5. Once per step.
                NotifyStepped();
            }
            finally
            {
                _dispatchDepth--;
                _stepping = false;
                CompactListeners();
            }
        }

        private int SortCommands(int beginCount, int endCount)
        {
            int count = 0;
            for (int i = 0; i < beginCount; i++)
                _order[count++] = i;
            for (int i = 0; i < endCount; i++)
                _order[count++] = ~i;
            // Insertion sort: commands mostly arrive in time order, and it is stable and allocates nothing.
            for (int i = 1; i < count; i++)
            {
                int item = _order[i];
                CommandKey(item, out double time, out long arrival);
                int j = i - 1;
                while (j >= 0)
                {
                    CommandKey(_order[j], out double otherTime, out long otherArrival);
                    if (otherTime < time || (otherTime == time && otherArrival < arrival))
                        break;
                    _order[j + 1] = _order[j];
                    j--;
                }
                _order[j + 1] = item;
            }
            return count;
        }

        private void CommandKey(int command, out double time, out long arrival)
        {
            if (command >= 0)
            {
                time = _pending[command].Time;
                arrival = _pending[command].Arrival;
            }
            else
            {
                time = _ends[~command].Time;
                arrival = _ends[~command].Arrival;
            }
        }

        private void ApplyBegin(int index)
        {
            PendingBegin pending = _pending[index];
            int strand = FindStrand(pending.Time);
            if (strand < 0)
            {
                _counters.Refused++;
                _locations.Remove(pending.Id.Value);
                return;
            }

            ref StrandState state = ref _strands[strand];
            state.Id = pending.Id;
            state.Parent = pending.Parent;
            state.Phase = StrandPhase.Live;
            state.BeginTime = pending.Time;
            state.EndTime = 0;
            state.EndReason = StreamEndReason.None;
            state.Generation++;
            state.Owner = pending.Owner;
            state.TailOverride = pending.TailOverride;
            state.BeginOrder = pending.Arrival;
            state.ReleaseOrder = 0;
            state.EndQueued = pending.EndQueued;

            ReadOnlySpan<float> row = new(_pendingValues, index * _width, _width);
            row.CopyTo(_write.AsSpan(strand * _width, _width));
            row.CopyTo(_read.AsSpan(strand * _width, _width));
            // Final fields read as the default until the end.
            foreach (int offset in _finalFloats)
                _read[strand * _width + offset] = _defaultRow[offset];

            _locations[pending.Id.Value] = strand;
            InsertActive(strand);
            _counters.Begun++;
            if (_activeCount > _counters.PeakInUse)
                _counters.PeakInUse = _activeCount;
            _begun[_begunCount++] = new StrandEvent(strand, pending.Id, pending.Time, StreamEndReason.None);
            NotifyBegin(strand);
        }

        private int FindStrand(double time)
        {
            // 1. The free strand with the lowest index: the first gap in the sorted active list.
            int free = _activeCount;
            for (int i = 0; i < _activeCount; i++)
            {
                if (_active[i] != i)
                {
                    free = i;
                    break;
                }
            }
            if (free < _capacity)
                return free;

            // 2. A new strand (growth was done before the commands; this is a safeguard).
            if (_capacity < _maximum)
            {
                int strand = _capacity;
                Grow(_capacity + 1);
                NotifyCapacityChanged();
                return strand;
            }

            // 3. At the maximum: the strand released first, its tail cut.
            int released = -1;
            long releaseOrder = long.MaxValue;
            for (int i = 0; i < _activeCount; i++)
            {
                ref StrandState state = ref _strands[_active[i]];
                if (state.Phase == StrandPhase.Released && state.ReleaseOrder < releaseOrder)
                {
                    releaseOrder = state.ReleaseOrder;
                    released = _active[i];
                }
            }
            if (released >= 0)
            {
                _counters.TailsCut++;
                FreeStrand(released);
                return released;
            }

            // 4. The policy.
            int victim = -1;
            switch (WhenFull)
            {
                case ChannelFullPolicy.StealOldest:
                    victim = Oldest();
                    break;
                case ChannelFullPolicy.StealLowest:
                    victim = Lowest();
                    break;
            }
            if (victim < 0)
                return -1;
            _counters.Stolen++;
            EndStrand(victim, StreamEndReason.Stolen, time);
            FreeStrand(victim);
            return victim;
        }

        private int Oldest()
        {
            int oldest = -1;
            double beginTime = double.MaxValue;
            long order = long.MaxValue;
            for (int i = 0; i < _activeCount; i++)
            {
                ref StrandState state = ref _strands[_active[i]];
                if (state.Phase != StrandPhase.Live) continue;
                if (state.BeginTime < beginTime || (state.BeginTime == beginTime && state.BeginOrder < order))
                {
                    beginTime = state.BeginTime;
                    order = state.BeginOrder;
                    oldest = _active[i];
                }
            }
            return oldest;
        }

        private int Lowest()
        {
            int lowest = -1;
            float value = float.MaxValue;
            double beginTime = double.MaxValue;
            long order = long.MaxValue;
            for (int i = 0; i < _activeCount; i++)
            {
                int strand = _active[i];
                ref StrandState state = ref _strands[strand];
                if (state.Phase != StrandPhase.Live) continue;
                float rank = _read[strand * _width + _ranking.Offset];
                bool lower = rank < value ||
                             (rank == value && (state.BeginTime < beginTime ||
                                                (state.BeginTime == beginTime && state.BeginOrder < order)));
                if (!lower) continue;
                value = rank;
                beginTime = state.BeginTime;
                order = state.BeginOrder;
                lowest = strand;
            }
            return lowest;
        }

        private void ApplyEnd(int index)
        {
            PendingEnd end = _ends[index];
            if (!_locations.TryGetValue(end.Id.Value, out int strand) || strand < 0)
                return; // refused, stolen, or already over
            ref StrandState state = ref _strands[strand];
            if (state.Phase != StrandPhase.Live)
                return;
            state.EndQueued = false;
            EndStrand(strand, end.Reason, Math.Max(end.Time, state.BeginTime));
            // A zero tail frees the strand in the step of its end, after OnEnd (which may extend it).
            if (_strands[strand].Phase == StrandPhase.Released && _strands[strand].Id == end.Id &&
                TailOf(strand) <= 0)
                FreeStrand(strand);
        }

        private void EndStrand(int strand, StreamEndReason reason, double time)
        {
            ref StrandState state = ref _strands[strand];
            state.Phase = StrandPhase.Released;
            state.EndTime = time;
            state.EndReason = reason;
            state.ReleaseOrder = ++_releaseSerial;
            state.EndQueued = false;
            int row = strand * _width;
            foreach (int index in _finalFloats)
                _read[row + index] = _write[row + index];
            _counters.Ended++;
            _ended[_endedCount++] = new StrandEvent(strand, state.Id, time, reason);
            NotifyEnd(strand, reason);
        }

        private void FreeStrand(int strand)
        {
            ref StrandState state = ref _strands[strand];
            if (state.Phase == StrandPhase.Free) return;
            _locations.Remove(state.Id.Value);
            state.Phase = StrandPhase.Free;
            state.EndQueued = false;
            state.TailOverride = 0;
            RemoveActive(strand);
            NotifyFree(strand);
        }

        private void InsertActive(int strand)
        {
            int i = _activeCount;
            while (i > 0 && _active[i - 1] > strand)
            {
                _active[i] = _active[i - 1];
                i--;
            }
            _active[i] = strand;
            _activeCount++;
        }

        private void RemoveActive(int strand)
        {
            int i = 0;
            while (i < _activeCount && _active[i] != strand) i++;
            if (i == _activeCount) return;
            for (; i < _activeCount - 1; i++)
                _active[i] = _active[i + 1];
            _activeCount--;
        }

        private void CompactPending(int beginCount, int endCount)
        {
            int keptBegins = _pendingCount - beginCount;
            for (int i = 0; i < keptBegins; i++)
            {
                _pending[i] = _pending[beginCount + i];
                _pendingValues.AsSpan((beginCount + i) * _width, _width).CopyTo(_pendingValues.AsSpan(i * _width, _width));
                _locations[_pending[i].Id.Value] = -(i + 1);
            }
            _pendingCount = keptBegins;
            int keptEnds = _endCount - endCount;
            for (int i = 0; i < keptEnds; i++)
                _ends[i] = _ends[endCount + i];
            _endCount = keptEnds;
        }

        // ---------------------------------------------------------------- clearing

        /// <summary>
        /// Ends every stream with <paramref name="reason"/> and frees every strand now (Design
        /// §5.5): a hub that is disabled or whose declaration changed. Pending begins are dropped
        /// and counted. Ignored inside a step.
        /// </summary>
        public void Clear(StreamEndReason reason = StreamEndReason.Reset)
        {
            if (_stepping) return;
            _dispatchDepth++;
            try
            {
                for (int i = 0; i < _pendingCount; i++)
                    _locations.Remove(_pending[i].Id.Value);
                _counters.Dropped += _pendingCount;
                _pendingCount = 0;
                _endCount = 0;
                _endedCount = 0;
                _begunCount = 0;
                while (_activeCount > 0)
                {
                    int strand = _active[0];
                    if (_strands[strand].Phase == StrandPhase.Live)
                        EndStrand(strand, reason, _clock.Now);
                    FreeStrand(strand);
                }
            }
            finally
            {
                _dispatchDepth--;
                CompactListeners();
            }
        }

        public void ResetCounters()
        {
            _counters = default;
            _countersAtLastStep = default;
            _frameCounters = default;
        }

        // ---------------------------------------------------------------- dispatch

        private void NotifyCapacityChanged()
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                IChannelListener listener = _listeners[i];
                if (listener == null) continue;
                try { listener.OnCapacityChanged(this, _capacity); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private void NotifyBegin(int strand)
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                IChannelListener listener = _listeners[i];
                if (listener == null) continue;
                try { listener.OnBegin(this, strand); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private void NotifyEnd(int strand, StreamEndReason reason)
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                IChannelListener listener = _listeners[i];
                if (listener == null) continue;
                try { listener.OnEnd(this, strand, reason); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private void NotifyFree(int strand)
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                IChannelListener listener = _listeners[i];
                if (listener == null) continue;
                try { listener.OnFree(this, strand); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private void NotifyStepped()
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                IChannelListener listener = _listeners[i];
                if (listener == null) continue;
                try { listener.OnStepped(this); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private void CompactListeners()
        {
            if (_dispatchDepth > 0 || !_listenersDirty) return;
            _listeners.RemoveAll(listener => listener == null);
            _listenersDirty = false;
        }

        public override string ToString() =>
            $"{Name} ({Schema.Name}): {_activeCount} in use of {_capacity} (max {_maximum})";
    }
}
