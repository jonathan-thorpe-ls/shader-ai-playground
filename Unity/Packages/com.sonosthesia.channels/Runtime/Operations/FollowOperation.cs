using System;
using System.Collections.Generic;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The base of the operations that keep, for each stream of an input, one stream of an
    /// output (Design §9.1, §9.2): <see cref="ChannelMap"/>, <see cref="ChannelEnvelope"/>,
    /// <see cref="ChannelSmooth"/>, and those that decide which streams exist and where they go
    /// (<see cref="ChannelAdmit"/>, <see cref="ChannelMerge"/>, <see cref="ChannelSplit"/>).
    /// <para>
    /// It listens to its inputs, so it sees each begin and end as the input applies it, with
    /// the stream's values at that moment (a stream that begins and ends within one frame
    /// included). At an input begin it begins an output stream with the same time and the
    /// input stream as <see cref="StreamView.Parent"/>; at an input end it ends it with the same
    /// time and reason, and lengthens the output's tail to keep it as long as the input's (or
    /// longer, for an envelope's release). Each step, at its place in the hub's order, it writes
    /// the changing fields of every stream it follows, during the tail included (D3).
    /// </para>
    /// <para>
    /// What it keeps per followed stream lives in a slot, sized as the streams need and kept for
    /// reuse. The output channel admits by its own rules: a refused begin leaves the input stream
    /// with no output, a stolen output stream is dropped, and both are that channel's counters.
    /// Enabled while input streams are in flight, it begins an output stream for each.
    /// </para>
    /// <para>
    /// An output field with no assignment of the subclass takes the input field of the same
    /// name and type: a fixed field at the begin, a changing field at the begin and every step,
    /// a final field at the end. Otherwise it keeps its default.
    /// </para>
    /// </summary>
    public abstract class FollowOperation : ChannelOperation, IChannelListener
    {
        private struct Slot
        {
            public StreamId InputId;
            public int Input;
            public int InputStrand;
            public StreamId OutputId;
            public int Output;
            public double BeginTime;
            public double EndTime;
            public bool Ended;
        }

        private struct Copy
        {
            public int Source;
            public ChannelFieldHandle Destination;
            public int Width;
        }

        private Slot[] _slots = Array.Empty<Slot>();
        [NonSerialized] private int[] _freeSlots = Array.Empty<int>();
        [NonSerialized] private int _freeCount;
        [NonSerialized] private int[] _active = Array.Empty<int>();
        [NonSerialized] private int _activeCount;
        private int[][] _slotByStrand = Array.Empty<int[]>();
        private Copy[][] _copies = Array.Empty<Copy[]>();
        private bool[][] _excluded = Array.Empty<bool[]>();

        /// <summary>Streams followed now: their output stream is pending, live or in its tail.</summary>
        public int FollowedCount => _activeCount;

        /// <summary>Input begins that got no output stream because the operation chose none (<see cref="ChannelAdmit"/>, <see cref="ChannelSplit"/>), since it was enabled.</summary>
        public long NotFollowed { get; private set; }

        /// <summary>The slots allocated; they only grow.</summary>
        public int SlotCapacity => _slots.Length;

        // ---------------------------------------------------------------- for subclasses

        /// <summary>The output stream a new input stream goes to, or -1 for none. Called at the begin. The default is the first output.</summary>
        protected virtual int ChooseOutput(int input, in StreamView stream) => 0;

        /// <summary>
        /// Writes the initial values of an output stream (it is pending: every field may be set).
        /// The default copies the fields that match (see the class summary).
        /// </summary>
        protected virtual void OnFollowBegin(int slot, in StreamView input, in ChannelWriter writer, StreamId output) =>
            CopyFields(slot, input, writer, output, ChannelFieldMode.Fixed);

        /// <summary>
        /// Each step while the output stream is active. <paramref name="input"/> is invalid once
        /// the input strand was freed. The default copies the changing fields that match.
        /// </summary>
        protected virtual void OnFollowUpdate(int slot, in StreamView input, in ChannelWriter writer, StreamId output, double time)
        {
            if (input.IsValid)
                CopyFields(slot, input, writer, output, ChannelFieldMode.Changing);
        }

        /// <summary>At the input's end, before the output stream is ended. The default copies the final fields that match.</summary>
        protected virtual void OnFollowEnd(int slot, in StreamView input, in ChannelWriter writer, StreamId output) =>
            CopyFields(slot, input, writer, output, ChannelFieldMode.Final);

        /// <summary>
        /// The time until which the output stream must stay after its end; its tail is lengthened
        /// to reach it. The default is the end of the input stream's tail.
        /// </summary>
        protected virtual double KeepUntil(int slot, in StreamView input) => input.EndTime + input.Tail;

        /// <summary>The slots grew: size the subclass's own per-slot arrays.</summary>
        protected virtual void OnSlotCapacityChanged(int capacity) { }

        /// <summary>Configure the subclass against the schemas; call <see cref="ExcludeFromCopy"/> for the fields it writes itself.</summary>
        protected virtual void OnConfigureFollow(List<string> problems) { }

        /// <summary>Leaves an output field out of the copy by name.</summary>
        protected void ExcludeFromCopy(int output, ChannelFieldHandle field)
        {
            if (field.IsValid && output < _excluded.Length && field.Index < _excluded[output].Length)
                _excluded[output][field.Index] = true;
        }

        protected int InputOf(int slot) => _slots[slot].Input;
        protected int OutputOf(int slot) => _slots[slot].Output;
        protected StreamId InputIdOf(int slot) => _slots[slot].InputId;
        protected StreamId OutputIdOf(int slot) => _slots[slot].OutputId;
        /// <summary>The input stream's begin time on the hub's clock.</summary>
        protected double BeginTimeOf(int slot) => _slots[slot].BeginTime;
        /// <summary>The input stream's end time; meaningful once <see cref="HasEnded"/>.</summary>
        protected double EndTimeOf(int slot) => _slots[slot].EndTime;
        protected bool HasEnded(int slot) => _slots[slot].Ended;

        /// <summary>
        /// Copies the fields of the input that match the output by name and type, for the
        /// output fields of one mode (and, at the begin, every field: the stream is pending).
        /// </summary>
        protected void CopyFields(int slot, in StreamView input, in ChannelWriter writer, StreamId output, ChannelFieldMode moment)
        {
            if (!input.IsValid) return;
            Copy[] copies = _copies[_slots[slot].Input * OutputCount + _slots[slot].Output];
            ReadOnlySpan<float> values = input.Values;
            for (int i = 0; i < copies.Length; i++)
            {
                ref readonly Copy copy = ref copies[i];
                ChannelFieldMode mode = copy.Destination.Mode;
                bool due = moment switch
                {
                    ChannelFieldMode.Fixed => mode != ChannelFieldMode.Final,  // the begin: fixed and changing
                    ChannelFieldMode.Changing => mode == ChannelFieldMode.Changing,
                    _ => mode == ChannelFieldMode.Final,
                };
                if (!due) continue;
                writer.Set(output, copy.Destination, values.Slice(copy.Source, copy.Width));
            }
        }

        // ---------------------------------------------------------------- ChannelOperation

        protected sealed override void OnConfigure(List<string> problems)
        {
            int outputs = OutputCount;
            _excluded = new bool[outputs][];
            for (int o = 0; o < outputs; o++)
                _excluded[o] = new bool[GetOutput(o).Schema.FieldCount];
            OnConfigureFollow(problems);

            _copies = new Copy[InputCount * outputs][];
            List<Copy> list = new();
            for (int i = 0; i < InputCount; i++)
            {
                ChannelSchema source = GetInput(i).Schema;
                for (int o = 0; o < outputs; o++)
                {
                    list.Clear();
                    ChannelSchema destination = GetOutput(o).Schema;
                    foreach (ChannelField field in destination.Fields)
                    {
                        if (_excluded[o][field.Index]) continue;
                        if (!source.TryGetHandle(field.Name, field.Type, out ChannelFieldHandle from)) continue;
                        list.Add(new Copy { Source = from.Offset, Destination = field.Handle, Width = field.Width });
                    }
                    _copies[i * outputs + o] = list.ToArray();
                }
            }
        }

        protected override void OnBind()
        {
            _slotByStrand = new int[InputCount][];
            int needed = 0;
            for (int i = 0; i < InputCount; i++)
            {
                _slotByStrand[i] = Array.Empty<int>();
                EnsureStrands(i, GetInput(i).Capacity);
                needed += GetInput(i).Capacity;
            }
            EnsureSlots(needed);
            for (int i = 0; i < InputCount; i++)
                GetInput(i).AddListener(this);
            // Take up the streams in flight (invariant 6).
            for (int i = 0; i < InputCount; i++)
            {
                ControlChannel input = GetInput(i);
                ReadOnlySpan<int> active = input.ActiveStrands;
                for (int k = 0; k < active.Length; k++)
                    Follow(i, active[k], takeUp: true);
            }
        }

        protected override void OnUnbind()
        {
            for (int i = 0; i < InputCount; i++)
                GetInput(i).RemoveListener(this);
            while (_activeCount > 0)
                ReleaseAt(_activeCount - 1);
        }

        protected override void OnRun(double time)
        {
            for (int k = _activeCount - 1; k >= 0; k--)
            {
                int slot = _active[k];
                Slot state = _slots[slot];
                if (!GetOutput(state.Output).IsActive(state.OutputId))
                {
                    // Refused, stolen, or its tail is over: the follower stops writing it.
                    ReleaseAt(k);
                    continue;
                }
                StreamView input = state.InputStrand >= 0 ? GetInput(state.Input).View(state.InputStrand) : default;
                OnFollowUpdate(slot, input, Writer(state.Output), state.OutputId, time);
            }
        }

        // ---------------------------------------------------------------- following

        private int IndexOfInput(ControlChannel channel)
        {
            for (int i = 0; i < InputCount; i++)
                if (ReferenceEquals(GetInput(i), channel))
                    return i;
            return -1;
        }

        private void Follow(int input, int strand, bool takeUp)
        {
            if (!Runs) return; // the hub found another operation writing an output
            ControlChannel channel = GetInput(input);
            StreamView view = channel.View(strand);
            int output = ChooseOutput(input, view);
            if (output < 0 || output >= OutputCount)
            {
                NotFollowed++;
                return;
            }
            ControlChannel target = GetOutput(output);
            ChannelWriter writer = Writer(output);
            StreamId id = writer.Begin(takeUp ? 0 : view.BeginTime - target.Now, view.Id);

            int slot = TakeSlot();
            _slots[slot] = new Slot
            {
                InputId = view.Id,
                Input = input,
                InputStrand = strand,
                OutputId = id,
                Output = output,
                BeginTime = view.BeginTime,
            };
            EnsureStrands(input, strand + 1);
            _slotByStrand[input][strand] = slot;
            OnFollowBegin(slot, view, writer, id);
            if (view.IsReleased)
                EndFollow(slot, view, view.EndReason, takeUp);
        }

        private void EndFollow(int slot, in StreamView view, StreamEndReason reason, bool takeUp)
        {
            ref Slot state = ref _slots[slot];
            state.Ended = true;
            state.EndTime = view.EndTime;
            ControlChannel target = GetOutput(state.Output);
            ChannelWriter writer = Writer(state.Output);
            OnFollowEnd(slot, view, writer, state.OutputId);
            double outputEnd = takeUp ? target.Now : view.EndTime;
            writer.End(state.OutputId, reason, outputEnd - target.Now);
            double keep = KeepUntil(slot, view) - outputEnd;
            if (keep > 0)
                target.ExtendTail(state.OutputId, keep);
        }

        private void EnsureStrands(int input, int capacity)
        {
            int[] map = _slotByStrand[input];
            if (map.Length >= capacity) return;
            int old = map.Length;
            Array.Resize(ref map, capacity);
            for (int s = old; s < capacity; s++) map[s] = -1;
            _slotByStrand[input] = map;
        }

        private void EnsureSlots(int capacity)
        {
            if (_slots.Length >= capacity) return;
            int old = _slots.Length;
            int size = Math.Max(capacity, Math.Max(8, old * 2));
            Array.Resize(ref _slots, size);
            Array.Resize(ref _active, size);
            Array.Resize(ref _freeSlots, size);
            // New slots are free, the lowest taken first.
            for (int s = size - 1; s >= old; s--)
                _freeSlots[_freeCount++] = s;
            OnSlotCapacityChanged(size);
        }

        private int TakeSlot()
        {
            if (_freeCount == 0)
                EnsureSlots(_slots.Length + 1);
            int slot = _freeSlots[--_freeCount];
            _active[_activeCount++] = slot;
            return slot;
        }

        private void ReleaseAt(int activeIndex)
        {
            int slot = _active[activeIndex];
            ref Slot state = ref _slots[slot];
            if (state.InputStrand >= 0 && state.Input < _slotByStrand.Length)
            {
                int[] map = _slotByStrand[state.Input];
                if (state.InputStrand < map.Length && map[state.InputStrand] == slot)
                    map[state.InputStrand] = -1;
            }
            state = default;
            _active[activeIndex] = _active[--_activeCount];
            _freeSlots[_freeCount++] = slot;
        }

        // ---------------------------------------------------------------- IChannelListener

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            int input = IndexOfInput(channel);
            if (input >= 0) EnsureStrands(input, capacity);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            int input = IndexOfInput(channel);
            if (input >= 0) Follow(input, strand, takeUp: false);
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            int input = IndexOfInput(channel);
            if (input < 0) return;
            int[] map = _slotByStrand[input];
            int slot = strand < map.Length ? map[strand] : -1;
            if (slot < 0) return;
            EndFollow(slot, channel.View(strand), reason, takeUp: false);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            int input = IndexOfInput(channel);
            if (input < 0) return;
            int[] map = _slotByStrand[input];
            if (strand >= map.Length) return;
            int slot = map[strand];
            if (slot < 0) return;
            map[strand] = -1;
            _slots[slot].InputStrand = -1;
        }

        void IChannelListener.OnStepped(ControlChannel channel) { }
    }
}
