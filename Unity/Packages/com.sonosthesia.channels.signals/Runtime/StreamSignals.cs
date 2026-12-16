using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.Channels.Signals
{
    /// <summary>
    /// A graph per stream (Design §12.3): on the prefab of a <see cref="StreamPool"/>, beside a
    /// target whose graph every pooled object shares, it gives that graph the one stream its
    /// object holds. It claims every graph input of the namespace <c>stream</c>
    /// (<see cref="ChannelRequestNames.Stream"/>): a field, <c>gate</c>, <c>active</c>, <c>age</c>,
    /// <c>release</c>, and the events <c>begin</c> and <c>end</c> in the frames they happen.
    /// <para>
    /// The requests are checked against the schema named on the component when the target
    /// resolves, since no stream is held then, and against the real channel at the first stream;
    /// a mismatch is a problem on the target. At each begin the target's graph is reset, so a
    /// reused object starts afresh. The binding is kept while the object is inactive, and the
    /// requests are not read again for the same graph, so that a pool that deactivates free
    /// objects does not bind again at each stream.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ControlSignalTarget))]
    [AddComponentMenu("Sonosthesia/Channels/Stream Signals")]
    public sealed class StreamSignals : MonoBehaviour, IStreamHandler, IControlRequestSource, IControlFrameContributor
    {
        [Tooltip("The registered schema of the pool's channel: empty, pointer, collision, or one your code registers. " +
                 "The graph's requests are checked against it before any stream is held.")]
        [SerializeField] private string schema = ChannelSchemas.EmptyName;

        [Tooltip("The fields the channel's hub row adds to the schema, as the row writes them: level, hue:color.")]
        [SerializeField] private string fields = string.Empty;

        private enum What : byte { Field, BuiltIn, Begin, End }

        private struct Entry
        {
            public string Name;
            public ControlSignalKind Kind;
            public int ValueType;
            public What What;
            public string Signal;
            public StreamBuiltIn BuiltIn;
            public string PayloadName;
            /// <summary>False when the request is malformed or does not fit the named schema.</summary>
            public bool Declared;
            /// <summary>True when it fits the channel of the stream held.</summary>
            public bool Usable;
            public ChannelFieldHandle Field;
            public int Width;
            public ChannelFieldHandle Payload;
        }

        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
        private Entry[] _entries = Array.Empty<Entry>();
        private readonly List<string> _problems = new();
        private readonly List<string> _channelProblems = new();
        private CompiledControlGraph _resolvedGraph;
        private ControlChannel _resolvedChannel;

        private ControlChannel _channel;
        private int _strand = -1;
        private bool _beginPending;
        private bool _endPending;
        private double _beginTime;
        private double _endTime;

        public string SchemaName => schema;
        public string Fields => fields;
        public ControlSignalTarget Target => _target;
        public ControlSourceBinding Binding => _binding;
        public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        public int EventCapacity => ControlSourceBinding.EventCapacity;

        /// <summary>The stream this object holds, or an invalid view.</summary>
        public StreamView Stream => _channel != null ? new StreamView(_channel, _strand) : default;
        public bool HasStream => _channel != null;
        /// <summary>The number of claimed inputs, and of those that fit the channel of the stream held.</summary>
        public int RequestCount => _entries.Length;
        public int UsableCount
        {
            get
            {
                int usable = 0;
                foreach (Entry entry in _entries)
                    if (entry.Usable) usable++;
                return usable;
            }
        }

        /// <summary>The problems found against the named schema at the last resolution.</summary>
        public IReadOnlyList<string> Problems => _problems;

        /// <summary>Sets the schema the requests are checked against, for objects made in code; the target resolves again.</summary>
        public void Configure(string schemaName, string addedFields)
        {
            schema = schemaName ?? ChannelSchemas.EmptyName;
            fields = addedFields ?? string.Empty;
            _resolvedGraph = null;
            if (_target != null)
                _target.Rebuild();
        }

        // ---------------------------------------------------------------- Unity

        private void OnEnable()
        {
            if (_target == null)
                _target = GetComponent<ControlSignalTarget>();
            if (_binding == null && _target != null)
                _binding = _target.Bind(this);
        }

        // The binding is kept while the object is inactive: a pool deactivates free objects.
        private void OnDestroy()
        {
            _binding?.Dispose();
            _binding = null;
        }

        private void OnValidate()
        {
            _resolvedGraph = null;
        }

        // ---------------------------------------------------------------- resolution

        public void Resolve(in ControlRequestContext context)
        {
            CompiledControlGraph graph = _target != null ? _target.Graph : null;
            if (graph != null && ReferenceEquals(graph, _resolvedGraph))
            {
                // The same graph: a target rebuilt when its object came back. Report again, read nothing.
                foreach (string problem in _problems)
                    context.Report(problem);
                foreach (string problem in _channelProblems)
                    context.Report(problem);
                return;
            }

            _problems.Clear();
            _channelProblems.Clear();
            _resolvedChannel = null;
            ChannelSchema declared = null;
            if (!ChannelSchemas.TryGet(string.IsNullOrWhiteSpace(schema) ? ChannelSchemas.EmptyName : schema.Trim(), out ChannelSchema registered))
                _problems.Add($"Stream Signals: schema '{schema}' is not registered (registered: {string.Join(", ", ChannelSchemas.Names())}).");
            else if (string.IsNullOrWhiteSpace(fields))
                declared = registered;
            else if (!ChannelSchema.TryExtend(registered, fields, out declared, out string extendError))
                _problems.Add($"Stream Signals: {extendError}");

            List<ControlInputDescriptor> descriptors = new();
            List<Entry> entries = new();
            for (int i = 0; i < context.InputCount; i++)
            {
                ControlGraphInput input = context.GetInput(i);
                if (!ControlRequestName.IsIn(input.Name, ChannelRequestNames.StreamNamespace))
                    continue;
                descriptors.Add(new ControlInputDescriptor(input.Name, input.Kind, input.ValueType));
                Entry entry = new() { Name = input.Name, Kind = input.Kind, ValueType = input.ValueType };
                if (!ChannelRequestNames.TryParseStream(input.Name, out string signal, out string payload, out string error))
                {
                    _problems.Add($"Stream Signals: {error}");
                }
                else
                {
                    entry.Signal = signal;
                    entry.PayloadName = payload;
                    if (signal == ChannelRequestNames.BeginSignal) entry.What = What.Begin;
                    else if (signal == ChannelRequestNames.EndSignal) entry.What = What.End;
                    else if (ChannelRequestNames.TryParseBuiltIn(signal, out StreamBuiltIn builtIn))
                    {
                        entry.What = What.BuiltIn;
                        entry.BuiltIn = builtIn;
                    }
                    else entry.What = What.Field;

                    if (declared == null)
                        entry.Declared = true; // checked against the channel at the first stream
                    else if (TryCheck(ref entry, declared, "the schema of Stream Signals", out string problem))
                        entry.Declared = true;
                    else
                        _problems.Add($"Stream Signals: {problem}");
                }
                entries.Add(entry);
            }
            _schema = descriptors.ToArray();
            _entries = entries.ToArray();
            _resolvedGraph = graph;
            if (_channel != null)
                ResolveChannel(_channel, viaTarget: false);
            foreach (string problem in _problems)
                context.Report(problem);
            foreach (string problem in _channelProblems)
                context.Report(problem);
        }

        /// <summary>Checks an entry against a schema and takes its handles from it.</summary>
        private static bool TryCheck(ref Entry entry, ChannelSchema against, string where, out string problem)
        {
            problem = null;
            entry.Field = default;
            entry.Payload = default;
            entry.Width = 1;
            ControlSignalKind kind = ControlSignalKind.Continuous;
            int valueType = ControlValueType.Float;
            switch (entry.What)
            {
                case What.Begin:
                case What.End:
                    kind = ControlSignalKind.Event;
                    if (entry.PayloadName != null)
                    {
                        if (!against.TryGetHandle(entry.PayloadName, out ChannelFieldHandle payload))
                        {
                            problem = $"'{entry.Name}': {where} has no field '{entry.PayloadName}' (fields: {FieldList(against)}).";
                            return false;
                        }
                        if (!ChannelRequestNames.IsPayloadType(payload.Type))
                        {
                            problem = $"'{entry.Name}': the payload '{entry.PayloadName}' is a {payload.Type.TextName()}; an event carries a float or an id.";
                            return false;
                        }
                        entry.Payload = payload;
                    }
                    break;
                case What.Field:
                    if (!against.TryGetHandle(entry.Signal, out ChannelFieldHandle field))
                    {
                        problem = $"'{entry.Name}': {where} has no field '{entry.Signal}' (fields: {FieldList(against)}).";
                        return false;
                    }
                    entry.Field = field;
                    entry.Width = field.Width;
                    valueType = ChannelRequestNames.ValueTypeOf(field.Type);
                    break;
            }
            if (kind != entry.Kind || valueType != entry.ValueType)
            {
                problem = $"'{entry.Name}' is {entry.Kind} {ControlValueTypes.NameOf(entry.ValueType)} in the graph, " +
                          $"but {where} gives {kind} {ControlValueTypes.NameOf(valueType)}.";
                return false;
            }
            return true;
        }

        private static string FieldList(ChannelSchema schema)
        {
            if (schema.FieldCount == 0) return "none";
            string[] names = new string[schema.FieldCount];
            for (int i = 0; i < names.Length; i++)
                names[i] = schema[i].Name;
            return string.Join(", ", names);
        }

        /// <summary>Takes the handles from the channel of the stream; once per channel, and setup only.</summary>
        private void ResolveChannel(ControlChannel channel, bool viaTarget)
        {
            if (ReferenceEquals(channel, _resolvedChannel))
                return;
            _resolvedChannel = channel;
            _channelProblems.Clear();
            for (int i = 0; i < _entries.Length; i++)
            {
                ref Entry entry = ref _entries[i];
                entry.Usable = false;
                if (!entry.Declared) continue;
                if (TryCheck(ref entry, channel.Schema, $"channel '{channel.Name}'", out string problem))
                    entry.Usable = true;
                else
                {
                    _channelProblems.Add($"Stream Signals: {problem}");
                    if (viaTarget && _target != null)
                        _target.ReportProblem(_channelProblems[_channelProblems.Count - 1]);
                }
            }
        }

        // ---------------------------------------------------------------- IStreamHandler

        public void OnStreamBegin(in StreamView stream)
        {
            _channel = stream.Channel;
            _strand = stream.Strand;
            _beginPending = true;
            _beginTime = stream.BeginTime;
            _endPending = false;
            ResolveChannel(_channel, viaTarget: true);
            // A reused object starts afresh: the next evaluation clears the graph's state (spike K2).
            if (_target != null)
                _target.Executor?.Reset(ControlDiscontinuity.Reset);
        }

        public void OnStreamUpdate(in StreamView stream)
        {
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason)
        {
            _endPending = true;
            _endTime = stream.EndTime;
        }

        public void OnStreamFree()
        {
            _channel = null;
            _strand = -1;
            _beginPending = false;
            _endPending = false;
        }

        // ---------------------------------------------------------------- evaluation

        public void Contribute(ControlSourceBinding binding)
        {
            binding.BeginFrame();
            ControlChannel channel = _channel;
            if (channel == null || _strand < 0 || _strand >= channel.Capacity)
                return;
            StreamView view = new(channel, _strand);
            ReadOnlySpan<float> values = channel.Values(_strand);
            for (int i = 0; i < _entries.Length; i++)
            {
                ref Entry entry = ref _entries[i];
                if (!entry.Usable) continue;
                ControlInputHandle handle = binding.GetHandle(i);
                switch (entry.What)
                {
                    case What.Field:
                        binding.SetContinuous(handle, values.Slice(entry.Field.Offset, entry.Width));
                        break;
                    case What.BuiltIn:
                        binding.SetContinuous(handle, view.GetBuiltIn(entry.BuiltIn));
                        break;
                    case What.Begin:
                        if (_beginPending)
                            binding.AddEvent(handle, Offset(_beginTime, channel), entry.Payload.IsValid ? values[entry.Payload.Offset] : 1f);
                        break;
                    case What.End:
                        if (_endPending)
                            binding.AddEvent(handle, Offset(_endTime, channel), entry.Payload.IsValid ? values[entry.Payload.Offset] : 1f);
                        break;
                }
            }
            _beginPending = false;
            _endPending = false;
        }

        private static float Offset(double time, ControlChannel channel) => (float)Math.Min(0.0, time - channel.FrameTime);
    }
}
