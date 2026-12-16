using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.Channels.Signals
{
    /// <summary>
    /// Gives channels to the Control Signals graph of the target on this object, summarised
    /// (Design §12.2). It claims every graph input of the namespace <c>channel</c>
    /// (<see cref="ChannelRequestNames"/>), resolves each channel from this transform as any
    /// channel component does, and at each evaluation makes sure the hub has stepped and writes
    /// the values and the events of the frame.
    /// <para>
    /// Every input of the namespace is claimed with the kind and type the graph gives it, so the
    /// schema depends on the graph only: a request that cannot be answered (no such channel or
    /// field, a type that differs) is reported on the target and never written, so the input is
    /// unavailable. When <see cref="ControlChannelHub.Version"/> changes, the requests are
    /// resolved again in place; the target is rebuilt (which resets its graph) only when that
    /// changes the problems to report, so that stale ones go.
    /// </para>
    /// A channel read by strand only (the first K strands as lanes) does not see a stream on a
    /// strand beyond K: the first time one begins, that is reported on the target.
    /// <para>
    /// In Edit Mode the values are written only from hubs on a manual clock, which tests step;
    /// otherwise the inputs are unavailable, since no hub steps.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ControlSignalTarget))]
    [DefaultExecutionOrder(ExecutionOrder)]
    [AddComponentMenu("Sonosthesia/Channels/Channel Signals")]
    public sealed class ChannelSignals : MonoBehaviour, IControlRequestSource, IControlFrameContributor
    {
        /// <summary>After the hubs (900), which step in <c>LateUpdate</c>, and before the target (1000).</summary>
        public const int ExecutionOrder = ControlChannelHub.ExecutionOrder + 50;

        /// <summary>The fewest events the binding holds in a frame.</summary>
        public const int MinimumEventCapacity = ControlSourceBinding.EventCapacity;

        /// <summary>The events held per frame for each channel-wide event request (<c>begun</c>, <c>ended</c>).</summary>
        public const int EventsPerChannelRequest = 64;

        /// <summary>The events held per frame for each strand event request (<c>begin</c>, <c>end</c>).</summary>
        public const int EventsPerStrandRequest = 4;

        private struct Entry
        {
            public ChannelRequest Request;
            public ControlSignalKind Kind;
            public int ValueType;
            public int Source;
            public bool Usable;
            public ChannelFieldHandle Field;
            public int Width;
            public ChannelFieldHandle Payload;
        }

        private sealed class Source
        {
            public string Name;
            public readonly ChannelBinding Binding = new();
            public bool Writable;
            /// <summary>One more than the highest strand a request names; 0 when none does.</summary>
            public int StrandsAsked;
            /// <summary>True when a request reads the channel as a whole (a count, events, a reduced field).</summary>
            public bool ReadWhole;
            public bool BeyondReported;
        }

        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
        private Entry[] _entries = Array.Empty<Entry>();
        private Source[] _sources = Array.Empty<Source>();
        private readonly List<string> _structural = new();
        private readonly List<string> _reported = new();
        private readonly List<string> _scratch = new();
        private int _eventCapacity = MinimumEventCapacity;
        private int _version = int.MinValue;
        private bool _rebuildWanted;

        public ControlSignalTarget Target => _target;
        public ControlSourceBinding Binding => _binding;
        public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        public int EventCapacity => _eventCapacity;

        /// <summary>The number of claimed inputs, usable or not.</summary>
        public int RequestCount => _entries.Length;

        /// <summary>The number of claimed inputs that are answered.</summary>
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

        /// <summary>The problems reported at the last resolution, as in the target's list.</summary>
        public IReadOnlyList<string> Problems => _reported;

        /// <summary>The channels named by the requests, resolved or not.</summary>
        public IEnumerable<ControlChannel> Channels
        {
            get
            {
                foreach (Source source in _sources)
                    if (source.Binding.Channel != null)
                        yield return source.Binding.Channel;
            }
        }

        // ---------------------------------------------------------------- Unity

        private void OnEnable()
        {
            _target = GetComponent<ControlSignalTarget>();
            if (_target != null)
                _binding = _target.Bind(this);
        }

        private void OnDisable()
        {
            _binding?.Dispose();
            _binding = null;
            foreach (Source source in _sources)
                source.Binding.Clear();
        }

        private void LateUpdate() => Refresh();

        /// <summary>
        /// Resolves the requests again if a hub changed, and rebuilds the target if that changed the
        /// problems. Runs each frame before the target evaluates; tests in Edit Mode call it.
        /// </summary>
        public void Refresh()
        {
            if (_binding == null || _target == null)
                return;
            if (_version != ControlChannelHub.Version)
                ResolveChannels();
            if (_rebuildWanted)
            {
                _rebuildWanted = false;
                _target.Rebuild();
            }
        }

        // ---------------------------------------------------------------- resolution

        public void Resolve(in ControlRequestContext context)
        {
            List<ControlInputDescriptor> schema = new();
            List<Entry> entries = new();
            List<Source> sources = new();
            _structural.Clear();
            for (int i = 0; i < context.InputCount; i++)
            {
                ControlGraphInput input = context.GetInput(i);
                if (!ControlRequestName.IsIn(input.Name, ChannelRequestNames.Namespace))
                    continue;
                schema.Add(new ControlInputDescriptor(input.Name, input.Kind, input.ValueType));
                Entry entry = new() { Kind = input.Kind, ValueType = input.ValueType, Source = -1 };
                if (ChannelRequestNames.TryParse(input.Name, out ChannelRequest request, out string error))
                {
                    entry.Request = request;
                    entry.Source = SourceOf(sources, request.Channel);
                    if (request.Strand >= 0)
                        sources[entry.Source].StrandsAsked = Math.Max(sources[entry.Source].StrandsAsked, request.Strand + 1);
                    else
                        sources[entry.Source].ReadWhole = true;
                }
                else
                {
                    _structural.Add($"Channel Signals: {error}");
                }
                entries.Add(entry);
            }
            _schema = schema.ToArray();
            _entries = entries.ToArray();
            _sources = sources.ToArray();

            int capacity = 0;
            foreach (Entry entry in _entries)
            {
                if (entry.Kind != ControlSignalKind.Event) continue;
                capacity += entry.Request != null && entry.Request.Strand >= 0 ? EventsPerStrandRequest : EventsPerChannelRequest;
            }
            _eventCapacity = Math.Max(MinimumEventCapacity, capacity);

            _version = int.MinValue;
            ResolveChannels();
            _rebuildWanted = false;
            _reported.Clear();
            _reported.AddRange(_scratch);
            foreach (string problem in _reported)
                context.Report(problem);
        }

        private static int SourceOf(List<Source> sources, string channel)
        {
            for (int i = 0; i < sources.Count; i++)
                if (sources[i].Name == channel)
                    return i;
            sources.Add(new Source { Name = channel });
            return sources.Count - 1;
        }

        /// <summary>Resolves the channels and the fields of every entry; the problems go to <see cref="_scratch"/>.</summary>
        private void ResolveChannels()
        {
            _version = ControlChannelHub.Version;
            _scratch.Clear();
            _scratch.AddRange(_structural);
            foreach (Source source in _sources)
            {
                source.Binding.Refresh(this, source.Name);
                if (source.Binding.Problem != null)
                    _scratch.Add($"Channel Signals: {source.Binding.Problem}");
            }
            for (int i = 0; i < _entries.Length; i++)
            {
                ref Entry entry = ref _entries[i];
                entry.Usable = false;
                if (entry.Request == null) continue;
                ControlChannel channel = _sources[entry.Source].Binding.Channel;
                if (channel == null) continue;
                if (TryResolve(ref entry, channel, out string problem))
                    entry.Usable = true;
                else
                    _scratch.Add($"Channel Signals: {problem}");
            }
            if (!Same(_scratch, _reported))
                _rebuildWanted = true;
        }

        private static bool TryResolve(ref Entry entry, ControlChannel channel, out string problem)
        {
            ChannelRequest request = entry.Request;
            ChannelSchema schema = channel.Schema;
            problem = null;
            entry.Field = default;
            entry.Payload = default;
            entry.Width = 1;
            ControlSignalKind kind;
            int valueType = ControlValueType.Float;
            switch (request.Kind)
            {
                case ChannelRequestKind.Count:
                case ChannelRequestKind.Refused:
                case ChannelRequestKind.Stolen:
                    kind = ControlSignalKind.Continuous;
                    break;
                case ChannelRequestKind.Begun:
                case ChannelRequestKind.Ended:
                case ChannelRequestKind.StrandBegin:
                case ChannelRequestKind.StrandEnd:
                    kind = ControlSignalKind.Event;
                    if (request.Payload != null)
                    {
                        if (!schema.TryGetHandle(request.Payload, out ChannelFieldHandle payload))
                        {
                            problem = $"'{request.Name}': channel '{channel.Name}' has no field '{request.Payload}' (fields: {FieldList(schema)}).";
                            return false;
                        }
                        if (!ChannelRequestNames.IsPayloadType(payload.Type))
                        {
                            problem = $"'{request.Name}': the payload '{request.Payload}' is a {payload.Type.TextName()}; an event carries a float or an id.";
                            return false;
                        }
                        entry.Payload = payload;
                    }
                    break;
                default:
                    kind = ControlSignalKind.Continuous;
                    if (request.IsBuiltIn) break;
                    if (!schema.TryGetHandle(request.Signal, out ChannelFieldHandle field))
                    {
                        problem = $"'{request.Name}': channel '{channel.Name}' has no field '{request.Signal}' (fields: {FieldList(schema)}).";
                        return false;
                    }
                    if (request.Kind == ChannelRequestKind.Reduced && !ChannelRequestNames.Fits(request.Reduce, field.Type))
                    {
                        problem = $"'{request.Name}': '{ChannelRequestNames.TextOf(request.Reduce)}' does not fit the {field.Type.TextName()} " +
                                  $"field '{request.Signal}' (use latest or oldest).";
                        return false;
                    }
                    entry.Field = field;
                    entry.Width = field.Width;
                    valueType = ChannelRequestNames.ValueTypeOf(field.Type);
                    break;
            }
            if (kind != entry.Kind || valueType != entry.ValueType)
            {
                problem = $"'{request.Name}' is {entry.Kind} {ControlValueTypes.NameOf(entry.ValueType)} in the graph, " +
                          $"but channel '{channel.Name}' gives {kind} {ControlValueTypes.NameOf(valueType)}.";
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

        private static bool Same(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // ---------------------------------------------------------------- evaluation

        public void Contribute(ControlSourceBinding binding)
        {
            binding.BeginFrame();
            if (_version != ControlChannelHub.Version)
                ResolveChannels();

            bool playing = Application.isPlaying;
            for (int s = 0; s < _sources.Length; s++)
            {
                Source source = _sources[s];
                ControlChannel channel = source.Binding.Channel;
                ControlChannelHub hub = source.Binding.Hub;
                source.Writable = false;
                if (channel == null || hub == null || !hub.IsUsable) continue;
                hub.EnsureStepped();
                source.Writable = playing || hub.ClockMode == ChannelClockMode.Manual;
                if (source.Writable && source.StrandsAsked > 0 && !source.ReadWhole && !source.BeyondReported)
                    CheckBeyond(source, channel);
            }

            for (int i = 0; i < _entries.Length; i++)
            {
                ref Entry entry = ref _entries[i];
                if (!entry.Usable) continue;
                Source source = _sources[entry.Source];
                if (!source.Writable) continue;
                ControlChannel channel = source.Binding.Channel;
                ControlInputHandle handle = binding.GetHandle(i);
                ChannelRequest request = entry.Request;
                switch (request.Kind)
                {
                    case ChannelRequestKind.Count:
                        binding.SetContinuous(handle, (float)channel.LiveCount);
                        break;
                    case ChannelRequestKind.Refused:
                        binding.SetContinuous(handle, (float)channel.Counters.Refused);
                        break;
                    case ChannelRequestKind.Stolen:
                        binding.SetContinuous(handle, (float)channel.Counters.Stolen);
                        break;
                    case ChannelRequestKind.Begun:
                        WriteEvents(binding, handle, channel, channel.Begun, -1, entry.Payload);
                        break;
                    case ChannelRequestKind.Ended:
                        WriteEvents(binding, handle, channel, channel.Ended, -1, entry.Payload);
                        break;
                    case ChannelRequestKind.StrandBegin:
                        WriteEvents(binding, handle, channel, channel.Begun, request.Strand, entry.Payload);
                        break;
                    case ChannelRequestKind.StrandEnd:
                        WriteEvents(binding, handle, channel, channel.Ended, request.Strand, entry.Payload);
                        break;
                    case ChannelRequestKind.Reduced:
                        WriteReduced(binding, handle, channel, entry.Field, entry.Width, request.Reduce);
                        break;
                    case ChannelRequestKind.StrandValue:
                        WriteStrand(binding, handle, channel, request, entry.Field, entry.Width);
                        break;
                }
            }
        }

        private void CheckBeyond(Source source, ControlChannel channel)
        {
            ReadOnlySpan<StrandEvent> begun = channel.Begun;
            for (int e = 0; e < begun.Length; e++)
            {
                if (begun[e].Strand < source.StrandsAsked) continue;
                source.BeyondReported = true;
                _target.ReportProblem(
                    $"Channel Signals: channel '{channel.Name}' had a stream on strand {begun[e].Strand}, beyond the " +
                    $"{source.StrandsAsked} strands the graph reads; it is not seen. Read more strands, or use a graph per stream (Stream Signals).");
                return;
            }
        }

        private static void WriteEvents(ControlSourceBinding binding, ControlInputHandle handle, ControlChannel channel,
            ReadOnlySpan<StrandEvent> events, int strand, ChannelFieldHandle payload)
        {
            ReadOnlySpan<StrandState> strands = channel.Strands;
            double frameTime = channel.FrameTime;
            for (int e = 0; e < events.Length; e++)
            {
                StrandEvent strandEvent = events[e];
                if (strand >= 0 && strandEvent.Strand != strand) continue;
                float value = 1f;
                if (payload.IsValid)
                {
                    // A stream stolen, or released with its tail cut, in this step may have given its
                    // strand to a new stream: its values are gone, and the payload is 0.
                    value = strands[strandEvent.Strand].Id == strandEvent.Id
                        ? channel.Values(strandEvent.Strand)[payload.Offset]
                        : 0f;
                }
                binding.AddEvent(handle, (float)Math.Min(0.0, strandEvent.Time - frameTime), value);
            }
        }

        private static void WriteReduced(ControlSourceBinding binding, ControlInputHandle handle, ControlChannel channel,
            ChannelFieldHandle field, int width, ChannelReduce rule)
        {
            Span<float> value = stackalloc float[4];
            value = value.Slice(0, width);
            ReadOnlySpan<int> active = channel.ActiveStrands;
            ReadOnlySpan<StrandState> strands = channel.Strands;
            int count = 0;
            int chosen = -1;
            double chosenTime = 0;
            long chosenId = 0;
            for (int a = 0; a < active.Length; a++)
            {
                int strand = active[a];
                ref readonly StrandState state = ref strands[strand];
                if (state.Phase != StrandPhase.Live) continue;
                ReadOnlySpan<float> values = channel.Values(strand).Slice(field.Offset, width);
                switch (rule)
                {
                    case ChannelReduce.Latest:
                        if (chosen < 0 || state.BeginTime > chosenTime || (state.BeginTime == chosenTime && state.Id.Value > chosenId))
                        {
                            chosen = strand;
                            chosenTime = state.BeginTime;
                            chosenId = state.Id.Value;
                        }
                        break;
                    case ChannelReduce.Oldest:
                        if (chosen < 0 || state.BeginTime < chosenTime || (state.BeginTime == chosenTime && state.Id.Value < chosenId))
                        {
                            chosen = strand;
                            chosenTime = state.BeginTime;
                            chosenId = state.Id.Value;
                        }
                        break;
                    case ChannelReduce.Max:
                        for (int c = 0; c < width; c++)
                            value[c] = count == 0 ? values[c] : Math.Max(value[c], values[c]);
                        break;
                    case ChannelReduce.Min:
                        for (int c = 0; c < width; c++)
                            value[c] = count == 0 ? values[c] : Math.Min(value[c], values[c]);
                        break;
                    default:
                        for (int c = 0; c < width; c++)
                            value[c] = count == 0 ? values[c] : value[c] + values[c];
                        break;
                }
                count++;
            }

            if (count == 0)
            {
                // Unavailable while no stream is live, except a sum, which is 0.
                if (rule != ChannelReduce.Sum) return;
                value.Clear();
            }
            else if (rule is ChannelReduce.Latest or ChannelReduce.Oldest)
            {
                channel.Values(chosen).Slice(field.Offset, width).CopyTo(value);
            }
            else if (rule == ChannelReduce.Mean)
            {
                for (int c = 0; c < width; c++)
                    value[c] /= count;
            }
            binding.SetContinuous(handle, value);
        }

        private static void WriteStrand(ControlSourceBinding binding, ControlInputHandle handle, ControlChannel channel,
            ChannelRequest request, ChannelFieldHandle field, int width)
        {
            int strand = request.Strand;
            if (strand >= channel.Capacity || !channel.Strands[strand].InUse)
                return;
            if (request.IsBuiltIn)
                binding.SetContinuous(handle, channel.View(strand).GetBuiltIn(request.BuiltIn));
            else
                binding.SetContinuous(handle, channel.Values(strand).Slice(field.Offset, width));
        }
    }
}
