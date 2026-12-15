using System;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Evaluates a <see cref="CompiledControlGraph"/>. All storage is
    /// allocated in the constructor; <see cref="Evaluate"/> does not allocate.
    /// </summary>
    public sealed partial class ControlGraphExecutor
    {
        private readonly CompiledControlGraph _graph;
        private readonly ControlOp[] _operations;
        private readonly int[] _operands;
        private readonly int[] _results;
        private readonly float[] _constants;
        private readonly ControlEventPort[] _eventPorts;
        private readonly int _capacity;

        private readonly float[] _registers;
        private readonly float[] _eventTimes;
        private readonly float[] _eventPayloads;
        private readonly int[] _eventCounts;
        private readonly int[] _eventDropped;
        private readonly bool[] _inputEventPort;
        private readonly float[] _state;
        private readonly double[] _doubleState;
        private readonly int[] _intState;
        private readonly int[] _activity;
        private readonly int[] _counters;

        private ControlTimeStep _step;
        private bool _initialized;
        private ControlDiscontinuity _pendingReset = ControlDiscontinuity.Initial;

        public ControlGraphExecutor(CompiledControlGraph graph)
        {
            _graph = graph ? graph : throw new ArgumentNullException(nameof(graph));
            if (graph.FormatVersion != CompiledControlGraph.CurrentFormatVersion)
                throw new InvalidOperationException(
                    $"Compiled control graph '{graph.name}' has format version {graph.FormatVersion}; " +
                    $"version {CompiledControlGraph.CurrentFormatVersion} is required. Reimport the graph.");

            _operations = graph.Operations;
            _operands = graph.Operands;
            _results = graph.Results;
            _constants = graph.Constants;
            _eventPorts = graph.EventPorts;
            _capacity = Math.Max(1, graph.EventCapacity);

            _registers = (float[])graph.InitialRegisters.Clone();
            _eventTimes = new float[_eventPorts.Length * _capacity];
            _eventPayloads = new float[graph.EventPayloadCount];
            _eventCounts = new int[_eventPorts.Length];
            _eventDropped = new int[_eventPorts.Length];
            _inputEventPort = new bool[_eventPorts.Length];
            for (int index = 0; index < graph.InputCount; index++)
            {
                ControlGraphInput input = graph.GetInput(index);
                if (input.Kind == ControlSignalKind.Event)
                    _inputEventPort[input.Location] = true;
            }
            _state = new float[graph.StateCount];
            _doubleState = new double[graph.DoubleStateCount];
            _intState = new int[graph.IntStateCount];
            _activity = new int[_operations.Length];
            _counters = new int[_operations.Length];
        }

        public CompiledControlGraph Graph => _graph;
        public int EvaluationCount { get; private set; }
        public ControlDiscontinuity LastResetReason { get; private set; }
        public double LastTime => _step.Time;
        public ControlTimeStep LastStep => _step;

        /// <summary>Forces state to reset on the next evaluation.</summary>
        public void Reset(ControlDiscontinuity reason = ControlDiscontinuity.Reset)
        {
            _pendingReset = reason;
        }

        // ---- Inputs -------------------------------------------------------

        /// <summary>Writable registers of a continuous graph input.</summary>
        public Span<float> InputRegisters(int inputIndex)
        {
            ControlGraphInput input = _graph.GetInput(inputIndex);
            if (input.Kind != ControlSignalKind.Continuous)
                throw new InvalidOperationException($"Input '{input.Name}' is not continuous.");
            return _registers.AsSpan(input.Location, ControlValueTypes.Width(input.ValueType));
        }

        public void SetInput<T>(int inputIndex, in T value) where T : unmanaged
        {
            ControlValueTypes.Write(value, InputRegisters(inputIndex));
        }

        /// <summary>Restores every continuous input to its type default and clears input events.</summary>
        public void ClearInputs()
        {
            for (int index = 0; index < _graph.InputCount; index++)
            {
                ControlGraphInput input = _graph.GetInput(index);
                if (input.Kind == ControlSignalKind.Continuous)
                    ControlValueTypes.Get(input.ValueType).Default.CopyTo(_registers.AsSpan(input.Location));
                else
                    _eventCounts[input.Location] = 0;
            }
        }

        public void ClearInputEvents()
        {
            for (int index = 0; index < _eventCounts.Length; index++)
            {
                if (_inputEventPort[index])
                    _eventCounts[index] = 0;
            }
        }

        /// <summary>Adds an event to an event graph input; returns false if it was dropped.</summary>
        public bool AddInputEvent(int inputIndex, float timeOffset, ReadOnlySpan<float> payload)
        {
            ControlGraphInput input = _graph.GetInput(inputIndex);
            if (input.Kind != ControlSignalKind.Event)
                throw new InvalidOperationException($"Input '{input.Name}' is not an event input.");
            return AddEvent(input.Location, timeOffset, payload);
        }

        public bool AddInputEvent<T>(int inputIndex, float timeOffset, in T payload) where T : unmanaged
        {
            Span<float> buffer = stackalloc float[ControlValueType.MaximumWidth];
            ControlGraphInput input = _graph.GetInput(inputIndex);
            int width = ControlValueTypes.Width(input.ValueType);
            ControlValueTypes.Write(payload, buffer);
            return AddInputEvent(inputIndex, timeOffset, buffer.Slice(0, width));
        }

        // ---- Evaluation ---------------------------------------------------

        public void Evaluate(in ControlFrameHeader header)
        {
            ControlFrameHeader effective = header;
            if (!_initialized || _pendingReset != ControlDiscontinuity.None)
            {
                ControlDiscontinuity reason = header.Discontinuity != ControlDiscontinuity.None
                    ? header.Discontinuity
                    : _pendingReset != ControlDiscontinuity.None ? _pendingReset : ControlDiscontinuity.Initial;
                effective = new ControlFrameHeader(header.Time, header.DeltaTime, header.Direction, reason);
                _pendingReset = ControlDiscontinuity.None;
                _initialized = true;
            }

            _step = ControlTimeStep.From(effective);
            if (_step.Reset)
            {
                LastResetReason = _step.Reason;
                ResetState();
            }

            for (int index = 0; index < _eventCounts.Length; index++)
            {
                if (!_inputEventPort[index])
                    _eventCounts[index] = 0;
            }

            for (int index = 0; index < _operations.Length; index++)
                Execute(index, ref _operations[index]);
            EvaluationCount++;
        }

        private void ResetState()
        {
            Array.Clear(_state, 0, _state.Length);
            Array.Clear(_doubleState, 0, _doubleState.Length);
            Array.Clear(_intState, 0, _intState.Length);
            Array.Clear(_activity, 0, _activity.Length);
        }

        // ---- Outputs ------------------------------------------------------

        public int OutputCount => _graph.OutputCount;

        public ReadOnlySpan<float> ReadRegisters(int location, int width) =>
            new(_registers, location, width);

        public ReadOnlySpan<float> GetOutputValue(int outputIndex)
        {
            ControlGraphOutput output = _graph.GetOutput(outputIndex);
            if (output.Kind != ControlSignalKind.Continuous)
                throw new InvalidOperationException($"Output '{output.Name}' is not continuous.");
            return ReadRegisters(output.Location, ControlValueTypes.Width(output.ValueType));
        }

        public T GetOutput<T>(int outputIndex) where T : unmanaged =>
            ControlValueTypes.Read<T>(GetOutputValue(outputIndex));

        public float GetFloat(int outputIndex) => GetOutputValue(outputIndex)[0];

        public bool TryGetOutputIndex(string name, out int index) => _graph.TryGetOutputIndex(name, out index);

        public int GetOutputEventCount(int outputIndex)
        {
            ControlGraphOutput output = _graph.GetOutput(outputIndex);
            return output.Kind == ControlSignalKind.Event ? _eventCounts[output.Location] : 0;
        }

        public ReadOnlySpan<float> GetOutputEvent(int outputIndex, int eventIndex, out float timeOffset)
        {
            ControlGraphOutput output = _graph.GetOutput(outputIndex);
            if (output.Kind != ControlSignalKind.Event)
                throw new InvalidOperationException($"Output '{output.Name}' is not an event output.");
            return EventPayload(output.Location, eventIndex, out timeOffset);
        }

        public int EventCount(int port) => port >= 0 ? _eventCounts[port] : 0;

        public ReadOnlySpan<float> EventPayload(int port, int index, out float timeOffset)
        {
            if ((uint)index >= (uint)_eventCounts[port])
                throw new ArgumentOutOfRangeException(nameof(index));
            timeOffset = _eventTimes[port * _capacity + index];
            ControlEventPort info = _eventPorts[port];
            return new ReadOnlySpan<float>(_eventPayloads, info.PayloadOffset + index * info.Width, info.Width);
        }

        // ---- Diagnostics --------------------------------------------------

        /// <summary>Events dropped on a port because its buffer was full, since creation.</summary>
        public int GetDroppedEvents(int port) => _eventDropped[port];

        public int GetOutputDroppedEvents(int outputIndex)
        {
            ControlGraphOutput output = _graph.GetOutput(outputIndex);
            return output.Kind == ControlSignalKind.Event ? _eventDropped[output.Location] : 0;
        }

        public int TotalDroppedEvents
        {
            get
            {
                int total = 0;
                for (int index = 0; index < _eventDropped.Length; index++)
                    total += _eventDropped[index];
                return total;
            }
        }

        /// <summary>Operation-specific activity, such as active envelope voices.</summary>
        public int GetOperationActivity(int operationIndex) => _activity[operationIndex];

        /// <summary>Operation-specific cumulative counter, such as stolen envelope voices.</summary>
        public int GetOperationCounter(int operationIndex) => _counters[operationIndex];

        public int FindOperation(ControlOpcode opcode, int occurrence = 0)
        {
            for (int index = 0; index < _operations.Length; index++)
            {
                if (_operations[index].Opcode == (ushort)opcode && occurrence-- == 0)
                    return index;
            }
            return -1;
        }

        // ---- Event buffers ------------------------------------------------

        /// <summary>
        /// Inserts an event in time order. When the buffer is full the
        /// earliest events are kept and the drop counter is incremented.
        /// </summary>
        private bool AddEvent(int port, float timeOffset, ReadOnlySpan<float> payload)
        {
            int count = _eventCounts[port];
            int timeBase = port * _capacity;
            ControlEventPort info = _eventPorts[port];
            int width = info.Width;

            int position = count;
            while (position > 0 && _eventTimes[timeBase + position - 1] > timeOffset)
                position--;

            if (count == _capacity)
            {
                _eventDropped[port]++;
                if (position == count)
                    return false;
                count--; // drop the latest event to make room
            }

            for (int index = count; index > position; index--)
            {
                _eventTimes[timeBase + index] = _eventTimes[timeBase + index - 1];
                Array.Copy(_eventPayloads, info.PayloadOffset + (index - 1) * width,
                    _eventPayloads, info.PayloadOffset + index * width, width);
            }
            _eventTimes[timeBase + position] = timeOffset;
            Span<float> destination = _eventPayloads.AsSpan(info.PayloadOffset + position * width, width);
            int copy = Math.Min(width, payload.Length);
            payload.Slice(0, copy).CopyTo(destination);
            for (int component = copy; component < width; component++)
                destination[component] = 0f;
            _eventCounts[port] = count + 1;
            return true;
        }

        private void AddEvent(int port, float timeOffset, float payload)
        {
            Span<float> one = stackalloc float[1];
            one[0] = payload;
            AddEvent(port, timeOffset, one);
        }
    }
}
