using System;
using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>One signal a source can provide.</summary>
    public readonly struct ControlInputDescriptor
    {
        public readonly string Name;
        public readonly ControlSignalId Id;
        public readonly ControlSignalKind Kind;
        public readonly int ValueType;

        public ControlInputDescriptor(string name, ControlSignalKind kind, int valueType)
        {
            Name = name;
            Id = ControlSignalId.FromString(name);
            Kind = kind;
            ValueType = valueType;
        }

        public static ControlInputDescriptor Continuous<T>(string name) where T : unmanaged =>
            new(name, ControlSignalKind.Continuous, ControlValueTypes.IdOf<T>());

        public static ControlInputDescriptor Event<T>(string name) where T : unmanaged =>
            new(name, ControlSignalKind.Event, ControlValueTypes.IdOf<T>());

        public override string ToString() => $"{Name} ({Kind} {ControlValueTypes.NameOf(ValueType)})";
    }

    /// <summary>Anything that provides named control signals to a <see cref="ControlSignalTarget"/>.</summary>
    public interface IControlSource
    {
        /// <summary>The signals this source can provide. Call <see cref="ControlSourceBinding.RefreshSchema"/> when it changes.</summary>
        ReadOnlySpan<ControlInputDescriptor> Schema { get; }
    }

    /// <summary>
    /// A source the target pulls from once per evaluation, such as the code
    /// API. Push sources such as Timeline mixers write whenever they process.
    /// </summary>
    public interface IControlFrameContributor : IControlSource
    {
        void Contribute(ControlSourceBinding binding);
    }

    /// <summary>
    /// A source whose schema depends on what the graph asks for. The target
    /// calls <see cref="Resolve"/> when the source binds and whenever its
    /// graph is rebuilt, before it reads <see cref="IControlSource.Schema"/>:
    /// the source inspects the graph's inputs, claims the ones it can provide
    /// (by namespace, see <see cref="ControlRequestName"/>) and rebuilds its
    /// schema with entries named as the inputs they answer. Schema entries
    /// are then matched to inputs by name as for any source.
    /// </summary>
    public interface IControlRequestSource : IControlSource
    {
        /// <summary>Setup only: may allocate and parse text.</summary>
        void Resolve(in ControlRequestContext context);

        /// <summary>
        /// Events the binding can hold per frame, read after
        /// <see cref="Resolve"/>. 0 or less means
        /// <see cref="ControlSourceBinding.EventCapacity"/>.
        /// </summary>
        int EventCapacity { get; }
    }

    /// <summary>What a request source sees of the target's graph while it resolves.</summary>
    public readonly struct ControlRequestContext
    {
        private readonly CompiledControlGraph _graph;
        private readonly System.Collections.Generic.List<string> _problems;

        internal ControlRequestContext(CompiledControlGraph graph, System.Collections.Generic.List<string> problems)
        {
            _graph = graph;
            _problems = problems;
        }

        /// <summary>Number of inputs of the graph; 0 when the target has no graph.</summary>
        public int InputCount => _graph != null ? _graph.InputCount : 0;

        public ControlGraphInput GetInput(int index) => _graph.GetInput(index);

        /// <summary>Adds a problem to <see cref="ControlSignalTarget.Problems"/>.</summary>
        public void Report(string problem)
        {
            if (_problems != null && !string.IsNullOrEmpty(problem) && !_problems.Contains(problem))
                _problems.Add(problem);
        }
    }

    /// <summary>Index of a schema entry in a binding; stays valid when the target's graph changes.</summary>
    public readonly struct ControlInputHandle : IEquatable<ControlInputHandle>
    {
        private readonly int _entryPlusOne;

        internal ControlInputHandle(int entry)
        {
            _entryPlusOne = entry + 1;
        }

        public bool IsValid => _entryPlusOne > 0;
        internal int Entry => _entryPlusOne - 1;

        public bool Equals(ControlInputHandle other) => _entryPlusOne == other._entryPlusOne;
        public override bool Equals(object obj) => obj is ControlInputHandle other && Equals(other);
        public override int GetHashCode() => _entryPlusOne;
    }

    /// <summary>
    /// A source's connection to one target. The binding keeps the source's
    /// latest contribution per schema entry: continuous values are held until
    /// the source next writes, events last for one evaluation.
    /// </summary>
    public sealed class ControlSourceBinding : IDisposable
    {
        public const int EventCapacity = 64;

        private readonly ControlSignalTarget _target;
        private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
        private int[] _valueOffsets = Array.Empty<int>();
        private float[] _values = Array.Empty<float>();
        private float[] _weights = Array.Empty<float>();
        private byte[] _set = Array.Empty<byte>();
        // Graph input index per schema entry, or -1 when the graph does not use it.
        private int[] _map = Array.Empty<int>();
        private ControlCombine[] _combine = Array.Empty<ControlCombine>();

        private int[] _eventEntries = Array.Empty<int>();
        private float[] _eventOffsets = Array.Empty<float>();
        private int _eventCapacity = EventCapacity;
        private float[] _eventPayloads = Array.Empty<float>();
        private int _eventWidth;
        private int _eventCount;
        private bool _open;

        internal ControlSourceBinding(ControlSignalTarget target, IControlSource source, int order)
        {
            _target = target;
            Source = source;
            Order = order;
            RefreshSchemaInternal();
        }

        public IControlSource Source { get; }
        public ControlSignalTarget Target => _target;
        public int Order { get; internal set; }
        public bool IsBound { get; private set; } = true;
        public int DroppedEvents { get; private set; }
        public int SchemaCount => _schema.Length;
        /// <summary>
        /// Events this binding holds per frame: <see cref="EventCapacity"/>
        /// unless the source is an <see cref="IControlRequestSource"/> that
        /// asks for another size.
        /// </summary>
        public int Capacity => _eventCapacity;
        public ControlInputDescriptor GetSchema(int entry) => _schema[entry];

        /// <summary>Graph input the entry maps to, or -1.</summary>
        public int GetMappedInput(ControlInputHandle handle) => handle.IsValid ? _map[handle.Entry] : -1;

        public bool TryGetHandle(ControlSignalId id, out ControlInputHandle handle)
        {
            for (int index = 0; index < _schema.Length; index++)
            {
                if (_schema[index].Id == id)
                {
                    handle = new ControlInputHandle(index);
                    return true;
                }
            }
            handle = default;
            return false;
        }

        public ControlInputHandle GetHandle(string name)
        {
            TryGetHandle(ControlSignalId.FromString(name), out ControlInputHandle handle);
            return handle;
        }

        /// <summary>The handle of a schema entry by its index in the schema; invalid when out of range.</summary>
        public ControlInputHandle GetHandle(int entry) =>
            (uint)entry < (uint)_schema.Length ? new ControlInputHandle(entry) : default;

        /// <summary>Re-reads the source schema. Existing handles are invalid afterwards.</summary>
        public void RefreshSchema()
        {
            RefreshSchemaInternal();
            _target?.OnBindingSchemaChanged(this);
        }

        /// <summary>Re-reads the schema without telling the target, which is about to remap.</summary>
        internal void RefreshSchemaForRebuild() => RefreshSchemaInternal();

        private void RefreshSchemaInternal()
        {
            int capacity = Source is IControlRequestSource requests ? requests.EventCapacity : 0;
            _eventCapacity = capacity > 0 ? capacity : EventCapacity;
            if (_eventEntries.Length != _eventCapacity)
            {
                _eventEntries = new int[_eventCapacity];
                _eventOffsets = new float[_eventCapacity];
            }
            ReadOnlySpan<ControlInputDescriptor> schema = Source.Schema;
            _schema = schema.ToArray();
            _valueOffsets = new int[_schema.Length];
            int total = 0;
            int maximumWidth = 1;
            for (int index = 0; index < _schema.Length; index++)
            {
                int width = Math.Max(1, ControlValueTypes.Width(_schema[index].ValueType));
                _valueOffsets[index] = total;
                total += width;
                maximumWidth = Math.Max(maximumWidth, width);
            }
            _values = new float[total];
            _weights = new float[_schema.Length];
            _set = new byte[_schema.Length];
            _map = new int[_schema.Length];
            _combine = new ControlCombine[_schema.Length];
            for (int index = 0; index < _map.Length; index++)
                _map[index] = -1;
            _eventWidth = maximumWidth;
            _eventPayloads = new float[_eventCapacity * maximumWidth];
            _eventCount = 0;
        }

        /// <summary>Called by the target when its graph or this schema changes.</summary>
        internal void Remap(CompiledControlGraph graph, System.Collections.Generic.List<string> problems)
        {
            for (int index = 0; index < _schema.Length; index++)
            {
                _map[index] = -1;
                if (graph == null || !graph.TryGetInputIndex(_schema[index].Id, out int input))
                    continue;
                ControlGraphInput descriptor = graph.GetInput(input);
                if (descriptor.Kind != _schema[index].Kind || descriptor.ValueType != _schema[index].ValueType)
                {
                    problems?.Add(
                        $"'{_schema[index].Name}' is {_schema[index].Kind} {ControlValueTypes.NameOf(_schema[index].ValueType)} in " +
                        $"{SourceName} but {descriptor.Kind} {ControlValueTypes.NameOf(descriptor.ValueType)} in the graph.");
                    continue;
                }
                _map[index] = input;
                _combine[index] = descriptor.Combine;
            }
            Array.Clear(_set, 0, _set.Length);
            _eventCount = 0;
        }

        internal string SourceName => Source is UnityEngine.Object unityObject && unityObject
            ? unityObject.name
            : Source.GetType().Name;

        // ---- Writing --------------------------------------------------------

        public void SetContinuous(ControlInputHandle handle, float value, float weight = 1f)
        {
            Span<float> one = stackalloc float[1];
            one[0] = value;
            SetContinuous(handle, one, weight);
        }

        public void SetContinuous<T>(ControlInputHandle handle, in T value, float weight = 1f) where T : unmanaged
        {
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            if (ControlValueCodec<T>.Id != _schema[entry].ValueType)
                throw new InvalidOperationException(
                    $"'{_schema[entry].Name}' is {ControlValueTypes.NameOf(_schema[entry].ValueType)}, not {typeof(T).Name}.");
            Span<float> buffer = stackalloc float[ControlValueType.MaximumWidth];
            ControlValueCodec<T>.Write(value, buffer);
            SetContinuous(handle, buffer.Slice(0, ControlValueTypes.Width(_schema[entry].ValueType)), weight);
        }

        public void SetContinuous(ControlInputHandle handle, ReadOnlySpan<float> value, float weight = 1f)
        {
            Open();
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            if (_map[entry] < 0 || _schema[entry].Kind != ControlSignalKind.Continuous || !(weight > 0f))
                return;
            int width = ControlValueTypes.Width(_schema[entry].ValueType);
            if (value.Length < width)
                throw new ArgumentException($"'{_schema[entry].Name}' needs {width} components.");
            Span<float> accumulator = _values.AsSpan(_valueOffsets[entry], width);
            ControlAggregation.Accumulate(
                _combine[entry],
                _schema[entry].ValueType,
                accumulator,
                ref _weights[entry],
                _set[entry] != 0,
                value.Slice(0, width),
                weight);
            _set[entry] = 1;
        }

        public void AddEvent(ControlInputHandle handle, float timeOffset, float payload)
        {
            Span<float> one = stackalloc float[1];
            one[0] = payload;
            AddEvent(handle, timeOffset, one);
        }

        public void AddEvent<T>(ControlInputHandle handle, float timeOffset, in T payload) where T : unmanaged
        {
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            if (ControlValueCodec<T>.Id != _schema[entry].ValueType)
                throw new InvalidOperationException(
                    $"'{_schema[entry].Name}' is {ControlValueTypes.NameOf(_schema[entry].ValueType)}, not {typeof(T).Name}.");
            Span<float> buffer = stackalloc float[ControlValueType.MaximumWidth];
            ControlValueCodec<T>.Write(payload, buffer);
            AddEvent(handle, timeOffset, buffer.Slice(0, ControlValueTypes.Width(_schema[entry].ValueType)));
        }

        public void AddEvent(ControlInputHandle handle, float timeOffset, ReadOnlySpan<float> payload)
        {
            Open();
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            if (_map[entry] < 0 || _schema[entry].Kind != ControlSignalKind.Event)
                return;
            if (_eventCount == _eventCapacity)
            {
                DroppedEvents++;
                return;
            }
            int width = ControlValueTypes.Width(_schema[entry].ValueType);
            _eventEntries[_eventCount] = entry;
            _eventOffsets[_eventCount] = timeOffset;
            payload.Slice(0, Math.Min(width, payload.Length)).CopyTo(_eventPayloads.AsSpan(_eventCount * _eventWidth, width));
            _eventCount++;
            _target?.RequestEvaluation();
        }

        /// <summary>
        /// Starts a source frame: clears held continuous values. Push sources
        /// call it before writing, so inputs they no longer provide become
        /// unavailable. Writing without it starts a frame implicitly.
        /// </summary>
        public void BeginFrame()
        {
            _open = false;
            Open();
        }

        /// <summary>
        /// Ends a source frame and reports its time. Timeline sources call this
        /// once per processed frame; it drives the target's Timeline clock.
        /// </summary>
        public void Submit(in ControlFrameHeader header)
        {
            _open = false;
            _target?.ReceiveTimelineFrame(header);
        }

        /// <summary>Clears every held value, for example when the source stops.</summary>
        public void Clear()
        {
            Array.Clear(_set, 0, _set.Length);
            _eventCount = 0;
            _open = false;
            _target?.RequestEvaluation();
        }

        public void Dispose()
        {
            if (!IsBound)
                return;
            IsBound = false;
            _target?.Unbind(this);
        }

        private void Open()
        {
            if (_open)
                return;
            _open = true;
            Array.Clear(_set, 0, _set.Length);
            _target?.RequestEvaluation();
        }

        internal void Close() => _open = false;

        // ---- Reading (target) -------------------------------------------------

        internal int EntryCount => _schema.Length;
        internal bool IsSet(int entry) => _set[entry] != 0;
        internal int MapOf(int entry) => _map[entry];
        internal float WeightOf(int entry) => _weights[entry];

        internal ReadOnlySpan<float> ValueOf(int entry) =>
            new(_values, _valueOffsets[entry], ControlValueTypes.Width(_schema[entry].ValueType));

        internal int EventCount => _eventCount;

        internal ReadOnlySpan<float> EventAt(int index, out int input, out float timeOffset)
        {
            int entry = _eventEntries[index];
            input = _map[entry];
            timeOffset = _eventOffsets[index];
            return new ReadOnlySpan<float>(_eventPayloads, index * _eventWidth, ControlValueTypes.Width(_schema[entry].ValueType));
        }

        internal void ConsumeEvents() => _eventCount = 0;
    }

    /// <summary>Combination of contributions for one input, shared by bindings and the target.</summary>
    public static class ControlAggregation
    {
        /// <summary>
        /// Folds <paramref name="value"/> with <paramref name="weight"/> into an
        /// accumulator. For <see cref="ControlCombine.Blend"/> the accumulator
        /// holds the weighted sum; divide by the weight with <see cref="Resolve"/>.
        /// </summary>
        public static void Accumulate(
            ControlCombine combine,
            int valueType,
            Span<float> accumulator,
            ref float accumulatedWeight,
            bool hasValue,
            ReadOnlySpan<float> value,
            float weight)
        {
            int width = accumulator.Length;
            switch (combine)
            {
                case ControlCombine.Max:
                    if (!hasValue)
                        value.CopyTo(accumulator);
                    else
                        for (int c = 0; c < width; c++) accumulator[c] = Mathf.Max(accumulator[c], value[c]);
                    accumulatedWeight = 1f;
                    break;
                case ControlCombine.Sum:
                    if (!hasValue)
                        accumulator.Clear();
                    for (int c = 0; c < width; c++) accumulator[c] += value[c] * weight;
                    accumulatedWeight = 1f;
                    break;
                case ControlCombine.Last:
                    value.CopyTo(accumulator);
                    accumulatedWeight = 1f;
                    break;
                default:
                    {
                        if (!hasValue)
                        {
                            accumulator.Clear();
                            accumulatedWeight = 0f;
                        }
                        float sign = 1f;
                        if (hasValue && IsRotation(valueType))
                        {
                            float dot = 0f;
                            for (int c = 0; c < width; c++) dot += accumulator[c] * value[c];
                            if (dot < 0f) sign = -1f;
                        }
                        for (int c = 0; c < width; c++) accumulator[c] += value[c] * weight * sign;
                        accumulatedWeight += weight;
                        break;
                    }
            }
        }

        /// <summary>Turns an accumulator into a value in place.</summary>
        public static void Resolve(ControlCombine combine, int valueType, Span<float> accumulator, float accumulatedWeight)
        {
            if (combine == ControlCombine.Blend && accumulatedWeight > 0f)
            {
                for (int c = 0; c < accumulator.Length; c++) accumulator[c] /= accumulatedWeight;
            }
            if (IsRotation(valueType))
            {
                float lengthSquared = 0f;
                for (int c = 0; c < accumulator.Length; c++) lengthSquared += accumulator[c] * accumulator[c];
                if (lengthSquared > 0.0000001f)
                {
                    float inverse = 1f / Mathf.Sqrt(lengthSquared);
                    for (int c = 0; c < accumulator.Length; c++) accumulator[c] *= inverse;
                }
                else
                {
                    ControlValueTypes.Get(valueType).Default.CopyTo(accumulator);
                }
            }
        }

        private static bool IsRotation(int valueType) =>
            ControlValueTypes.TryGet(valueType, out ControlValueTypeInfo info) && info.Blend == ControlBlendRule.QuaternionNlerp;
    }
}
