using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Signals
{
    public enum ControlClock : byte
    {
        /// <summary>Timeline once any source has submitted a Timeline frame, Game before that.</summary>
        Auto = 0,
        Timeline = 1,
        Game = 2,
        Unscaled = 3
    }

    /// <summary>
    /// Runs one compiled control graph. Sources bind to the target and write
    /// named inputs; the target combines them, evaluates the graph at most
    /// once per frame in Play Mode, and writes outputs to slots through
    /// typed routes.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]
    [AddComponentMenu("Sonosthesia/Signals/Control Signal Target")]
    public sealed class ControlSignalTarget : MonoBehaviour
    {
        [SerializeField] private CompiledControlGraph graph;
        [SerializeField] private ControlClock clock = ControlClock.Auto;
        [SerializeField] private ControlRoute[] routes = Array.Empty<ControlRoute>();
        [SerializeField] private ControlRouteGroup[] routeGroups = Array.Empty<ControlRouteGroup>();

        private readonly List<ControlSourceBinding> _bindings = new();
        private readonly List<string> _groupSummaries = new();
        private readonly List<string> _problems = new();
        private ControlGraphExecutor _executor;
        private IControlRouteWriter[] _routeWriters = Array.Empty<IControlRouteWriter>();

        // Aggregation scratch, one block per graph input.
        private int[] _inputOffsets = Array.Empty<int>();
        private float[] _accumulators = Array.Empty<float>();
        private float[] _weights = Array.Empty<float>();
        private byte[] _available = Array.Empty<byte>();

        private ControlPlaybackTracker _gameTracker;
        private bool _hasTimeline;
        private bool _timelinePending;
        private ControlFrameHeader _timelineHeader;
        private double _timelineTime;
        private ControlClock _lastEffectiveClock = ControlClock.Auto;
        private bool _hasEvaluated;
        private int _lastEvaluatedFrame = -1;
        private bool _evaluationRequested;
        private bool _rebuildPending = true;

        public CompiledControlGraph Graph => graph;
        public ControlClock Clock => clock;
        public ControlGraphExecutor Executor
        {
            get
            {
                EnsureBuilt();
                return _executor;
            }
        }

        public int EvaluationCount { get; private set; }
        public ControlFrameHeader LastHeader { get; private set; }
        public ControlClock EffectiveClock => _lastEffectiveClock;
        public int BindingCount => _bindings.Count;
        public int ResolvedRouteCount => _routeWriters.Length;
        public IReadOnlyList<ControlRoute> Routes => routes;
        /// <summary>The route groups (Phase 10): many routes in one entry each.</summary>
        public IReadOnlyList<ControlRouteGroup> RouteGroups => routeGroups ?? Array.Empty<ControlRouteGroup>();
        /// <summary>Route writers made by the groups at the last rebuild, included in <see cref="ResolvedRouteCount"/>.</summary>
        public int ResolvedGroupRouteCount { get; private set; }
        /// <summary>
        /// One line per route group, in order, saying what it resolved to at
        /// the last rebuild: "24 of 24 routes, spectrum.0.height … spectrum.23.height".
        /// </summary>
        public IReadOnlyList<string> RouteGroupSummaries => _groupSummaries;
        /// <summary>Binding, routing and type problems found by the last rebuild.</summary>
        public IReadOnlyList<string> Problems => _problems;

        public ControlSourceBinding GetBinding(int index) => _bindings[index];

        public void SetGraph(CompiledControlGraph compiledGraph)
        {
            graph = compiledGraph;
            Rebuild();
        }

        public void SetRoutes(params ControlRoute[] value)
        {
            routes = value ?? Array.Empty<ControlRoute>();
            Rebuild();
        }

        public void SetRouteGroups(params ControlRouteGroup[] value)
        {
            routeGroups = value ?? Array.Empty<ControlRouteGroup>();
            Rebuild();
        }

        public void SetClock(ControlClock value)
        {
            clock = value;
        }

        // ---- Binding --------------------------------------------------------

        public ControlSourceBinding Bind(IControlSource source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            EnsureBuilt();
            if (source is IControlRequestSource requests)
                requests.Resolve(new ControlRequestContext(_executor != null ? graph : null, _problems));
            var binding = new ControlSourceBinding(this, source, _bindings.Count);
            _bindings.Add(binding);
            binding.Remap(graph, _problems);
            return binding;
        }

        /// <summary>
        /// Lets a bound source report a problem it finds after binding, such
        /// as a signal a file lacks. It is logged once and listed in
        /// <see cref="Problems"/> until the next rebuild.
        /// </summary>
        public void ReportProblem(string problem)
        {
            if (string.IsNullOrEmpty(problem) || _problems.Contains(problem))
                return;
            _problems.Add(problem);
            Debug.LogWarning($"{name}: {problem}", this);
        }

        internal void Unbind(ControlSourceBinding binding)
        {
            int index = _bindings.IndexOf(binding);
            if (index < 0)
                return;
            _bindings.RemoveAt(index);
            for (int order = 0; order < _bindings.Count; order++)
                _bindings[order].Order = order;
            RequestEvaluation();
        }

        internal void OnBindingSchemaChanged(ControlSourceBinding binding)
        {
            binding.Remap(graph, _problems);
            RequestEvaluation();
        }

        /// <summary>Asks for an evaluation at the next opportunity (Edit Mode included).</summary>
        public void RequestEvaluation()
        {
            _evaluationRequested = true;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
        }

        internal void ReceiveTimelineFrame(in ControlFrameHeader header)
        {
            if (_timelinePending)
            {
                // Several Timeline sources in one frame: keep the first discontinuity reason.
                ControlDiscontinuity reason = _timelineHeader.Discontinuity != ControlDiscontinuity.None
                    ? _timelineHeader.Discontinuity
                    : header.Discontinuity;
                _timelineHeader = new ControlFrameHeader(header.Time, header.DeltaTime, header.Direction, reason);
            }
            else
            {
                _timelineHeader = header;
                _timelinePending = true;
            }
            _hasTimeline = true;
            RequestEvaluation();
        }

        // ---- Evaluation -----------------------------------------------------

        /// <summary>Evaluates now, with the frame time taken from the clock.</summary>
        public bool Evaluate()
        {
            if (!EnsureBuilt())
                return false;
            ControlFrameHeader header = NextHeader();
            EvaluateInternal(header);
            return true;
        }

        /// <summary>Evaluates now with an explicit frame header, ignoring the clock. For tests and custom drivers.</summary>
        public bool Evaluate(in ControlFrameHeader header)
        {
            if (!EnsureBuilt())
                return false;
            _timelinePending = false;
            EvaluateInternal(header);
            return true;
        }

        private void LateUpdate()
        {
            if (Application.isPlaying)
            {
                if (_lastEvaluatedFrame == Time.frameCount)
                    return;
                Evaluate();
            }
            else if (_evaluationRequested || _timelinePending || HasContributors())
            {
                Evaluate();
            }
        }

        private void EvaluateInternal(in ControlFrameHeader header)
        {
            _evaluationRequested = false;
            for (int index = 0; index < _bindings.Count; index++)
            {
                ControlSourceBinding binding = _bindings[index];
                if (binding.Source is IControlFrameContributor contributor)
                {
                    contributor.Contribute(binding);
                    binding.Close();
                }
            }

            AggregateInputs();
            _executor.Evaluate(header);
            for (int index = 0; index < _routeWriters.Length; index++)
                _routeWriters[index].Write(_executor);

            LastHeader = header;
            EvaluationCount++;
            _hasEvaluated = true;
            _lastEvaluatedFrame = Time.frameCount;
        }

        private bool HasContributors()
        {
            for (int index = 0; index < _bindings.Count; index++)
                if (_bindings[index].Source is IControlFrameContributor)
                    return true;
            return false;
        }

        private ControlFrameHeader NextHeader()
        {
            ControlClock effective = clock == ControlClock.Auto
                ? _hasTimeline ? ControlClock.Timeline : ControlClock.Game
                : clock;
            bool clockChanged = _hasEvaluated && effective != _lastEffectiveClock;
            _lastEffectiveClock = effective;

            ControlFrameHeader header;
            if (effective == ControlClock.Timeline)
            {
                if (_timelinePending)
                {
                    header = _timelineHeader;
                    _timelineTime = header.Time;
                }
                else
                {
                    header = new ControlFrameHeader(_timelineTime, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.None);
                }
                _gameTracker.Clear();
            }
            else
            {
                double now;
                double delta;
                if (effective == ControlClock.Unscaled || !Application.isPlaying)
                {
                    now = Application.isPlaying ? Time.unscaledTimeAsDouble : Time.realtimeSinceStartupAsDouble;
                    delta = Application.isPlaying ? Time.unscaledDeltaTime : 0.0;
                }
                else
                {
                    now = Time.timeAsDouble;
                    delta = Time.deltaTime;
                }
                header = _gameTracker.Advance(now, delta);
            }
            _timelinePending = false;

            if (clockChanged)
                header = new ControlFrameHeader(header.Time, header.DeltaTime, header.Direction, ControlDiscontinuity.ClockChange);
            return header;
        }

        private void AggregateInputs()
        {
            int inputCount = graph.InputCount;
            Array.Clear(_available, 0, _available.Length);
            Array.Clear(_weights, 0, _weights.Length);

            for (int index = 0; index < _bindings.Count; index++)
            {
                ControlSourceBinding binding = _bindings[index];
                int entries = binding.EntryCount;
                for (int entry = 0; entry < entries; entry++)
                {
                    int input = binding.MapOf(entry);
                    if (input < 0 || !binding.IsSet(entry))
                        continue;
                    ControlGraphInput descriptor = graph.GetInput(input);
                    if (descriptor.Kind != ControlSignalKind.Continuous)
                        continue;
                    Merge(descriptor, input, binding.ValueOf(entry), binding.WeightOf(entry));
                }
            }

            _executor.ClearInputEvents();
            for (int index = 0; index < _bindings.Count; index++)
            {
                ControlSourceBinding binding = _bindings[index];
                int events = binding.EventCount;
                for (int e = 0; e < events; e++)
                {
                    ReadOnlySpan<float> payload = binding.EventAt(e, out int input, out float timeOffset);
                    if (input < 0)
                        continue;
                    _executor.AddInputEvent(input, timeOffset, payload);
                    _available[input] = 1;
                }
                binding.ConsumeEvents();
            }

            for (int input = 0; input < inputCount; input++)
            {
                ControlGraphInput descriptor = graph.GetInput(input);
                if (descriptor.Kind != ControlSignalKind.Continuous)
                    continue;
                int width = ControlValueTypes.Width(descriptor.ValueType);
                Span<float> destination = _executor.InputRegisters(input);
                if (_available[input] == 0)
                {
                    ControlValueTypes.Get(descriptor.ValueType).Default.CopyTo(destination);
                    continue;
                }
                Span<float> accumulator = _accumulators.AsSpan(_inputOffsets[input], width);
                ControlAggregation.Resolve(descriptor.Combine, descriptor.ValueType, accumulator, _weights[input]);
                accumulator.CopyTo(destination);
            }
        }

        private void Merge(in ControlGraphInput descriptor, int input, ReadOnlySpan<float> value, float weight)
        {
            int width = value.Length;
            Span<float> accumulator = _accumulators.AsSpan(_inputOffsets[input], width);
            bool first = _available[input] == 0;
            switch (descriptor.Combine)
            {
                case ControlCombine.Max:
                    if (first) value.CopyTo(accumulator);
                    else for (int c = 0; c < width; c++) accumulator[c] = Mathf.Max(accumulator[c], value[c]);
                    break;
                case ControlCombine.Sum:
                    if (first) value.CopyTo(accumulator);
                    else for (int c = 0; c < width; c++) accumulator[c] += value[c];
                    break;
                case ControlCombine.Last:
                    value.CopyTo(accumulator);
                    break;
                default:
                    {
                        // Binding accumulators already hold weighted sums.
                        float sign = 1f;
                        if (!first && ControlValueTypes.Get(descriptor.ValueType).Blend == ControlBlendRule.QuaternionNlerp)
                        {
                            float dot = 0f;
                            for (int c = 0; c < width; c++) dot += accumulator[c] * value[c];
                            if (dot < 0f) sign = -1f;
                        }
                        if (first) accumulator.Clear();
                        for (int c = 0; c < width; c++) accumulator[c] += value[c] * sign;
                        _weights[input] += weight;
                        break;
                    }
            }
            _available[input] = 1;
        }

        // ---- Lifecycle ------------------------------------------------------

        private void OnEnable()
        {
            _rebuildPending = true;
            EnsureBuilt();
            RequestEvaluation();
        }

        private void OnDisable()
        {
            _hasEvaluated = false;
        }

        private void OnValidate()
        {
            _rebuildPending = true;
            RequestEvaluation();
        }

        private bool EnsureBuilt()
        {
            if (_rebuildPending || (_executor == null && graph != null) || (_executor != null && _executor.Graph != graph))
                Rebuild();
            return _executor != null;
        }

        /// <summary>Recreates the executor, re-resolves every binding and route.</summary>
        public void Rebuild()
        {
            _rebuildPending = false;
            _problems.Clear();
            _groupSummaries.Clear();
            ResolvedGroupRouteCount = 0;
            _executor = null;
            _routeWriters = Array.Empty<IControlRouteWriter>();
            if (graph == null)
            {
                foreach (ControlSourceBinding binding in _bindings)
                {
                    ResolveRequests(binding, null);
                    binding.Remap(null, null);
                }
                return;
            }

            try
            {
                _executor = new ControlGraphExecutor(graph);
            }
            catch (InvalidOperationException exception)
            {
                _problems.Add(exception.Message);
                Debug.LogError(exception.Message, this);
                return;
            }
            _executor.Reset(ControlDiscontinuity.Rebuild);

            int inputCount = graph.InputCount;
            _inputOffsets = new int[inputCount];
            int total = 0;
            for (int input = 0; input < inputCount; input++)
            {
                _inputOffsets[input] = total;
                total += ControlValueTypes.Width(graph.GetInput(input).ValueType);
            }
            _accumulators = new float[total];
            _weights = new float[inputCount];
            _available = new byte[inputCount];

            foreach (ControlSourceBinding binding in _bindings)
            {
                ResolveRequests(binding, graph);
                binding.Remap(graph, _problems);
            }

            ResolveRoutes();
            foreach (string problem in _problems)
                Debug.LogWarning($"{name}: {problem}", this);
        }

        // A request source builds its schema from the graph: ask it again
        // whenever the graph is rebuilt, then re-read the schema.
        private void ResolveRequests(ControlSourceBinding binding, CompiledControlGraph compiledGraph)
        {
            if (binding.Source is not IControlRequestSource requests)
                return;
            requests.Resolve(new ControlRequestContext(compiledGraph, _problems));
            binding.RefreshSchemaForRebuild();
        }

        private void ResolveRoutes()
        {
            var writers = new List<IControlRouteWriter>();
            foreach (ControlRoute route in routes)
            {
                if (route == null || !route.Enabled)
                    continue;
                if (TryCreateRouteWriter(route.Output, route.Target, route.Slot, out IControlRouteWriter writer, out string problem))
                    writers.Add(writer);
                else
                    _problems.Add(problem);
            }
            int routeWriters = writers.Count;
            foreach (ControlRouteGroup group in RouteGroups)
                ResolveRouteGroup(group, writers);
            ResolvedGroupRouteCount = writers.Count - routeWriters;
            _routeWriters = writers.ToArray();
        }

        /// <summary>The most failed pairs a route group reports before "and N more".</summary>
        public const int MaximumGroupProblems = 3;

        /// <summary>
        /// One route from an output to a slot, or the problem worded as a
        /// route's problem is. Shared by routes and route groups.
        /// </summary>
        private bool TryCreateRouteWriter(string outputName, UnityEngine.Object target, string slotName,
            out IControlRouteWriter writer, out string problem)
        {
            writer = null;
            problem = null;
            if (!graph.TryGetOutputIndex(outputName, out int outputIndex))
            {
                problem = $"Route: the graph has no output named '{outputName}'.";
                return false;
            }
            ControlGraphOutput output = graph.GetOutput(outputIndex);
            ControlSignalId slotId = ControlSignalId.FromString(slotName);
            if (!TryFindSlot(target, slotId, out IControlSlotTarget slot, out int handle, out ControlSlotInfo info))
            {
                problem = $"Route '{outputName}': slot '{slotName}' is unavailable on {(target ? target.name : "<none>")}.";
                return false;
            }
            if (info.Kind != output.Kind || info.ValueType != output.ValueType)
            {
                problem = $"Route '{outputName}' → '{slotName}': output is {output.Kind} {ControlValueTypes.NameOf(output.ValueType)}, " +
                          $"slot is {info}.";
                return false;
            }
            writer = ControlValueTypes.CreateRouteWriter(output.ValueType, slot, handle, output.Location, output.Kind);
            if (writer == null)
            {
                problem = $"Route '{outputName}' → '{slotName}': the slot does not implement the {output.Kind} {ControlValueTypes.NameOf(output.ValueType)} writer.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Pairs the outputs a group names with its objects, in order, and
        /// adds a route writer for each pair. Setup work: strings and lists
        /// are allowed here. A bad group never stops the others.
        /// </summary>
        private void ResolveRouteGroup(ControlRouteGroup group, List<IControlRouteWriter> writers)
        {
            if (group == null)
            {
                _groupSummaries.Add("empty entry");
                return;
            }
            if (!group.Enabled)
            {
                _groupSummaries.Add("disabled");
                return;
            }
            string pattern = group.Output ?? string.Empty;
            string label = $"Route group '{pattern}'";
            void Fail(string problem)
            {
                _problems.Add($"{label}: {problem}");
                _groupSummaries.Add("0 routes: " + problem);
            }

            if (!ControlLaneSet.HasPlaceholder(pattern))
            {
                Fail($"the output name needs {ControlLaneSet.Placeholder} where each lane's key goes, such as spectrum.{{i}}.height.");
                return;
            }

            // 1. Names.
            var names = new List<string>();
            string lanes = group.Lanes?.Trim() ?? string.Empty;
            if (lanes.Length > 0)
            {
                if (!ControlLaneSet.TryParse(lanes, out string[] keys, out string error))
                {
                    Fail(error);
                    return;
                }
                foreach (string key in keys)
                {
                    if (!ControlLaneSet.TryFormat(pattern, key, out string name, out error))
                    {
                        Fail(error);
                        return;
                    }
                    names.Add(name);
                }
            }
            else
            {
                for (int index = 0; index < graph.OutputCount; index++)
                {
                    string name = graph.GetOutput(index).Name;
                    if (ControlLaneSet.TryMatch(pattern, name, out _))
                        names.Add(name);
                }
                if (names.Count == 0)
                {
                    Fail("the graph has no output that fits.");
                    return;
                }
            }

            // 2. Objects.
            ControlSignalId slotId = ControlSignalId.FromString(group.Slot);
            var objects = new List<UnityEngine.Object>();
            string where;
            if (group.Targets == ControlRouteGroupTargets.Children)
            {
                Transform parent = group.Parent;
                if (parent == null)
                {
                    Fail("Targets is Children, but no Parent is set.");
                    return;
                }
                where = $"under '{parent.name}'";
                for (int child = 0; child < parent.childCount; child++)
                {
                    GameObject candidate = parent.GetChild(child).gameObject;
                    if (TryFindSlot(candidate, slotId, out _, out _, out _))
                        objects.Add(candidate);
                }
            }
            else
            {
                where = "in its list";
                if (group.List != null)
                    objects.AddRange(group.List);
            }

            if (names.Count != objects.Count)
                _problems.Add($"{label}: {names.Count} outputs and {objects.Count} objects {where}.");

            // 3. Pairs, through the code path a route uses.
            int pairs = Math.Min(names.Count, objects.Count);
            int made = 0;
            int failed = 0;
            for (int index = 0; index < pairs; index++)
            {
                if (TryCreateRouteWriter(names[index], objects[index], group.Slot, out IControlRouteWriter writer, out string problem))
                {
                    writers.Add(writer);
                    made++;
                    continue;
                }
                if (++failed <= MaximumGroupProblems)
                    _problems.Add($"{label}: {problem}");
            }
            if (failed > MaximumGroupProblems)
                _problems.Add($"{label}: and {failed - MaximumGroupProblems} more.");

            string range = names.Count == 0 ? string.Empty
                : names.Count == 1 ? $", {names[0]}"
                : $", {names[0]} … {names[names.Count - 1]}";
            _groupSummaries.Add($"{made} of {names.Count} routes{range}");
        }

        private static bool TryFindSlot(
            UnityEngine.Object target,
            ControlSignalId slotId,
            out IControlSlotTarget slot,
            out int handle,
            out ControlSlotInfo info)
        {
            slot = null;
            handle = -1;
            info = default;
            if (target is IControlSlotTarget direct)
            {
                slot = direct;
                return direct.TryGetControlSlot(slotId, out handle, out info);
            }
            GameObject gameObject = target as GameObject ?? (target as Component)?.gameObject;
            if (gameObject == null)
                return false;
            foreach (MonoBehaviour behaviour in gameObject.GetComponents<MonoBehaviour>())
            {
                if (behaviour is IControlSlotTarget candidate && candidate.TryGetControlSlot(slotId, out handle, out info))
                {
                    slot = candidate;
                    return true;
                }
            }
            return false;
        }

        // ---- Reading ----------------------------------------------------------

        /// <summary>True if any source provided the input in the last evaluation.</summary>
        public bool IsInputAvailable(int input) => (uint)input < (uint)_available.Length && _available[input] != 0;

        public bool TryGetOutput<T>(string name, out T value) where T : unmanaged
        {
            value = default;
            if (!EnsureBuilt() || !graph.TryGetOutputIndex(name, out int index))
                return false;
            ControlGraphOutput output = graph.GetOutput(index);
            if (output.Kind != ControlSignalKind.Continuous || output.ValueType != ControlValueTypes.IdOf<T>())
                return false;
            value = _executor.GetOutput<T>(index);
            return true;
        }

        public bool TryGetInputValue<T>(string name, out T value) where T : unmanaged
        {
            value = default;
            if (!EnsureBuilt() || !graph.TryGetInputIndex(name, out int index))
                return false;
            ControlGraphInput input = graph.GetInput(index);
            if (input.Kind != ControlSignalKind.Continuous || input.ValueType != ControlValueTypes.IdOf<T>() || !IsInputAvailable(index))
                return false;
            value = ControlValueTypes.Read<T>(_executor.InputRegisters(index));
            return true;
        }
    }
}
