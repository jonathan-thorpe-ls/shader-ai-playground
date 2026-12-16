using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;

namespace Sonosthesia.Channels.Signals.Editor
{
    /// <summary>
    /// What the bridge's nodes share: the schema that gives the field ports (a registered schema,
    /// extended by the fields a hub row adds), and the list of the node's ports, from which both
    /// the ports and the graph inputs are made so that they agree.
    /// </summary>
    [Serializable]
    public abstract class ChannelSchemaNode : ControlSourceNode
    {
        public const string SchemaOption = "Schema";
        public const string FieldsOption = "Fields";

        public string SchemaName => (ReadOption(SchemaOption, ChannelSchemas.EmptyName) ?? string.Empty).Trim();
        public string Fields => (ReadOption(FieldsOption, string.Empty) ?? string.Empty).Trim();

        /// <summary>One output port: its name, what it carries, the text of its tooltip, and the request it makes.</summary>
        protected readonly struct PortSpec
        {
            public readonly string Name;
            public readonly ControlSignalKind Kind;
            public readonly int ValueType;
            public readonly string Text;
            /// <summary>The field or built-in value read, or null for a signal of the channel.</summary>
            public readonly string Signal;
            public readonly int Role;

            public PortSpec(string name, ControlSignalKind kind, int valueType, string text, string signal, int role)
            {
                Name = name;
                Kind = kind;
                ValueType = valueType;
                Text = text;
                Signal = signal;
                Role = role;
            }
        }

        /// <summary>The schema named by the options, or why there is none.</summary>
        public bool TryGetSchema(out ChannelSchema schema, out string error)
        {
            schema = null;
            string name = SchemaName.Length == 0 ? ChannelSchemas.EmptyName : SchemaName;
            if (!ChannelSchemas.TryGet(name, out ChannelSchema registered))
            {
                error = $"Schema '{name}' is not registered (registered: {string.Join(", ", ChannelSchemas.Names())}).";
                return false;
            }
            if (Fields.Length == 0)
            {
                schema = registered;
                error = null;
                return true;
            }
            return ChannelSchema.TryExtend(registered, Fields, out schema, out error);
        }

        protected abstract void CollectPorts(ChannelSchema schema, List<PortSpec> ports);

        /// <summary>The ports of the node; with no schema, the ports that need none.</summary>
        protected List<PortSpec> Ports()
        {
            List<PortSpec> ports = new();
            TryGetSchema(out ChannelSchema schema, out _);
            CollectPorts(schema, ports);
            return ports;
        }

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            DefineLeadingOptions(context);
            context.AddOption<string>(SchemaOption).WithDefaultValue(ChannelSchemas.EmptyName)
                .WithTooltip("A registered schema whose fields become ports: empty, pointer, collision, or one your code " +
                             "registers. Use the schema of the channel's hub row.").Delayed();
            context.AddOption<string>(FieldsOption).WithDefaultValue(string.Empty)
                .WithTooltip("The fields the hub row adds to the schema, written as the row writes them: level, hue:color, " +
                             "key:id:fixed. Each becomes a port.").Delayed();
            DefineMoreOptions(context);
        }

        protected virtual void DefineLeadingOptions(IOptionDefinitionContext context)
        {
        }

        protected virtual void DefineMoreOptions(IOptionDefinitionContext context)
        {
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            List<PortSpec> ports = Ports();
            for (int index = 0; index < ports.Count; index++)
            {
                PortSpec spec = ports[index];
                var builder = context.AddOutputPort(spec.Name)
                    .WithDataType(ControlPortTypes.For(spec.Kind, spec.ValueType))
                    .WithCapacity(PortCapacity.Multi)
                    .WithTooltip(ControlNodeDocs.Port(spec.Text, spec.Kind, spec.ValueType, input: false));
                string shown = LaneDisplayName(index, spec.Name);
                if (shown != null)
                    builder.WithDisplayName(shown).Build();
                else
                    builder.Build();
            }
        }

        /// <summary>Checks the node needs before any port, such as a channel name; null when there is none.</summary>
        protected virtual string CheckOptions() => null;

        /// <summary>The port's spec, after the checks every port needs (<see cref="CheckOptions"/>, a schema).</summary>
        protected bool TryGetPort(int port, out PortSpec spec, out ChannelSchema schema, out string error)
        {
            spec = default;
            schema = null;
            error = CheckOptions();
            if (error != null)
                return false;
            if (!TryGetSchema(out schema, out error))
                return false;
            List<PortSpec> ports = new();
            CollectPorts(schema, ports);
            if ((uint)port >= (uint)ports.Count)
            {
                error = $"No port {port}: the schema changed. Open the node again.";
                return false;
            }
            spec = ports[port];
            error = null;
            return true;
        }

        /// <summary>A float or id field to carry as the payload of events, or why it cannot.</summary>
        protected static bool CheckPayload(ChannelSchema schema, string payload, string option, out string error)
        {
            error = null;
            if (payload.Length == 0)
                return true;
            if (!schema.TryGetHandle(payload, out ChannelFieldHandle handle))
            {
                error = $"{option}: the schema has no field '{payload}'.";
                return false;
            }
            if (!ChannelRequestNames.IsPayloadType(handle.Type))
            {
                error = $"{option}: '{payload}' is a {handle.Type.TextName()}; an event carries a float or an id.";
                return false;
            }
            return true;
        }

        protected static string FieldText(ChannelField field) => field.Mode switch
        {
            ChannelFieldMode.Fixed => $"The field '{field.Name}' ({field.Type.TextName()}, set at the begin)",
            ChannelFieldMode.Final => $"The field '{field.Name}' ({field.Type.TextName()}, set at the end)",
            _ => $"The field '{field.Name}' ({field.Type.TextName()})"
        };

        /// <summary>The ports of a stream's own values, after its fields: gate, active, age, release, begin, end.</summary>
        protected static void AddStreamPorts(List<PortSpec> ports, string where, string empty, int builtInRole, int beginRole, int endRole,
            string beginPayload)
        {
            ports.Add(new PortSpec("Gate", ControlSignalKind.Continuous, ControlValueType.Float,
                $"1 while the stream {where} is live, 0 once it ended.{empty}",
                ChannelRequestNames.TextOf(StreamBuiltIn.Gate), builtInRole));
            ports.Add(new PortSpec("Active", ControlSignalKind.Continuous, ControlValueType.Float,
                $"1 while the stream {where} is live or in its tail.{empty}",
                ChannelRequestNames.TextOf(StreamBuiltIn.Active), builtInRole));
            ports.Add(new PortSpec("Age", ControlSignalKind.Continuous, ControlValueType.Float,
                $"Seconds since the stream {where} began.{empty}",
                ChannelRequestNames.TextOf(StreamBuiltIn.Age), builtInRole));
            ports.Add(new PortSpec("Release", ControlSignalKind.Continuous, ControlValueType.Float,
                $"Seconds since the stream {where} ended, 0 before.{empty}",
                ChannelRequestNames.TextOf(StreamBuiltIn.Release), builtInRole));
            ports.Add(new PortSpec("Begin", ControlSignalKind.Event, ControlValueType.Float,
                $"An event when the stream {where} begins, at its time within the frame. Its payload is 1, or the " +
                $"{beginPayload} field.", ChannelRequestNames.BeginSignal, beginRole));
            ports.Add(new PortSpec("End", ControlSignalKind.Event, ControlValueType.Float,
                $"An event when the stream {where} ends, at its time within the frame. Its payload is 1.",
                ChannelRequestNames.EndSignal, endRole));
        }
    }

    /// <summary>The nodes that read a channel by name: <see cref="ChannelSummaryNode"/>, <see cref="ChannelStrandsNode"/>.</summary>
    [Serializable]
    public abstract class ChannelNodeBase : ChannelSchemaNode
    {
        public const string ChannelOption = "Channel";

        protected const string DefaultChannel = "notes";

        public string Channel => (ReadOption(ChannelOption, DefaultChannel) ?? string.Empty).Trim();

        protected override void DefineLeadingOptions(IOptionDefinitionContext context)
        {
            context.AddOption<string>(ChannelOption).WithDefaultValue(DefaultChannel)
                .WithTooltip("The name of the channel, as a Control Channel Hub on the target's object or above it declares it " +
                             "(or the scene's default hub).").Delayed();
        }

        protected override string CheckOptions() =>
            ChannelSchema.IsValidChannelName(Channel)
                ? null
                : Channel.Length == 0
                    ? "Channel is empty: name a channel declared on a Control Channel Hub."
                    : $"'{Channel}' is not a channel name (letters, digits, '_' and '-').";
    }

    /// <summary>
    /// A channel summarised (Design §12.2): the number of live streams, an event at each begin and
    /// end, and each field over the live streams by one rule. Read by Channel Signals.
    /// </summary>
    [Serializable]
    [Node("Channels", null, "Channel Summary", ControlNode.WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ChannelSummaryNode : ChannelNodeBase
    {
        public const string ReduceOption = "Reduce";
        public const string PayloadOption = "Event Payload";
        public const string CountPort = "Count";
        public const string BegunPort = "Begun";
        public const string EndedPort = "Ended";

        private const int CountRole = 0, BegunRole = 1, EndedRole = 2, FieldRole = 3;

        public ChannelReduce Reduce => ReadOption(ReduceOption, ChannelReduce.Max);
        public string Payload => (ReadOption(PayloadOption, string.Empty) ?? string.Empty).Trim();

        public override string Description =>
            "A channel summarised for this graph: how many streams are live, an event at each begin and end, " +
            "and each field over the live streams by the Reduce rule. Read by a Channel Signals component beside " +
            "the target, which finds the channel on a Control Channel Hub on the target's object or above it.\n\n" +
            "Only connected ports are read. A field whose type the rule does not fit has no port (max of a rotation: " +
            "use Latest or Oldest). For one value per stream, use a graph per stream (Stream Signals) instead.";

        protected override void DefineMoreOptions(IOptionDefinitionContext context)
        {
            context.AddOption<ChannelReduce>(ReduceOption).WithDefaultValue(ChannelReduce.Max)
                .WithTooltip("How each field port reads the field over the live streams: Max, Min, Sum or Mean per " +
                             "component, or the value of the Latest or the Oldest stream. With no live stream a field " +
                             "port is unavailable (it holds its type's default), except with Sum, which gives 0.").Build();
            context.AddOption<string>(PayloadOption).WithDefaultValue(string.Empty)
                .WithTooltip("A float or id field whose value is the payload of Begun and Ended (a velocity, a key). " +
                             "Empty gives 1.").Delayed();
        }

        protected override void CollectPorts(ChannelSchema schema, List<PortSpec> ports)
        {
            ports.Add(new PortSpec(CountPort, ControlSignalKind.Continuous, ControlValueType.Float,
                "The number of live streams of the channel.", null, CountRole));
            ports.Add(new PortSpec(BegunPort, ControlSignalKind.Event, ControlValueType.Float,
                "An event at each begin of the channel, at its time within the frame. Its payload is 1, or the " +
                "Event Payload field.", null, BegunRole));
            ports.Add(new PortSpec(EndedPort, ControlSignalKind.Event, ControlValueType.Float,
                "An event at each end of the channel, at its time within the frame. Its payload is 1, or the " +
                "Event Payload field.", null, EndedRole));
            if (schema == null) return;
            ChannelReduce rule = Reduce;
            foreach (ChannelField field in schema.Fields)
            {
                if (!ChannelRequestNames.Fits(rule, field.Type)) continue;
                ports.Add(new PortSpec(field.Name, ControlSignalKind.Continuous, ChannelRequestNames.ValueTypeOf(field.Type),
                    $"{FieldText(field)} over the live streams, by the rule {ChannelRequestNames.TextOf(rule)}. " +
                    "Unavailable while no stream is live" + (rule == ChannelReduce.Sum ? ", when it is 0." : "."),
                    field.Name, FieldRole));
            }
        }

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error)
        {
            output = default;
            if (!TryGetPort(port, out PortSpec spec, out ChannelSchema schema, out error))
                return false;
            string name;
            switch (spec.Role)
            {
                case CountRole:
                    name = ChannelRequestNames.Count(Channel);
                    break;
                case BegunRole:
                case EndedRole:
                    if (!CheckPayload(schema, Payload, PayloadOption, out error))
                        return false;
                    name = spec.Role == BegunRole
                        ? ChannelRequestNames.Begun(Channel, Payload)
                        : ChannelRequestNames.Ended(Channel, Payload);
                    break;
                default:
                    name = ChannelRequestNames.Reduced(Channel, spec.Signal, Reduce);
                    break;
            }
            output = new ControlSourceOutput(name, spec.Kind, spec.ValueType, ControlCombine.Last);
            return true;
        }
    }

    /// <summary>
    /// The first K strands of a channel as K lanes (Design §12.2): for a small, fixed set such as
    /// eight pads. Read by Channel Signals.
    /// </summary>
    [Serializable]
    [Node("Channels", null, "Channel Strands", ControlNode.WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ChannelStrandsNode : ChannelNodeBase
    {
        public const string StrandsOption = "Strands";
        public const string PayloadOption = "Begin Payload";
        public const string GatePort = "Gate";
        public const string ActivePort = "Active";
        public const string AgePort = "Age";
        public const string ReleasePort = "Release";
        public const string BeginPort = "Begin";
        public const string EndPort = "End";
        public const int DefaultStrands = 8;

        private const int FieldRole = 0, BuiltInRole = 1, BeginRole = 2, EndRole = 3;

        public int Strands => ReadOption(StrandsOption, DefaultStrands);
        public string Payload => (ReadOption(PayloadOption, string.Empty) ?? string.Empty).Trim();

        public override string Description =>
            "The first K strands of a channel as K lanes on each wire: lane k is what is on strand k. " +
            "A convenience for a small, fixed set of streams, such as eight pads. Read by a Channel Signals " +
            "component beside the target.\n\n" +
            "Its limits: a stream on a strand beyond K is not seen (Channel Signals reports it on the target when " +
            "the graph reads the channel only by strand); state in the graph carries over from one stream to the " +
            "next on a strand; every lane runs whether its strand is in use or not. For streams as such, use a graph " +
            "per stream (Stream Signals).";

        public override IReadOnlyList<string> LaneKeys => ControlLaneSet.Range(Math.Clamp(Strands, 1, ControlLaneSet.MaximumLanes));

        protected override void DefineMoreOptions(IOptionDefinitionContext context)
        {
            context.AddOption<int>(StrandsOption).WithDefaultValue(DefaultStrands)
                .WithTooltip($"K: how many strands are read, from strand 0, one lane each (1 to {ControlLaneSet.MaximumLanes}). " +
                             "Give the channel at least as many strands (its row's Initial).").Delayed();
            context.AddOption<string>(PayloadOption).WithDefaultValue(string.Empty)
                .WithTooltip("A float or id field whose value is the payload of Begin (a velocity, a key). Empty gives 1.").Delayed();
        }

        protected override void CollectPorts(ChannelSchema schema, List<PortSpec> ports)
        {
            if (schema != null)
            {
                foreach (ChannelField field in schema.Fields)
                    ports.Add(new PortSpec(field.Name, ControlSignalKind.Continuous, ChannelRequestNames.ValueTypeOf(field.Type),
                        $"{FieldText(field)} of the stream on each strand. Unavailable while the strand is free.",
                        field.Name, FieldRole));
            }
            AddStreamPorts(ports, "on the strand", " Unavailable while the strand is free.", BuiltInRole, BeginRole, EndRole, "Begin Payload");
        }

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error) =>
            TryDescribeOutput(port, 0, out output, out error);

        public override bool TryDescribeOutput(int port, int lane, out ControlSourceOutput output, out string error)
        {
            output = default;
            int strands = Strands;
            if (strands < 1 || strands > ControlLaneSet.MaximumLanes)
            {
                error = $"Strands is {strands}: read 1 to {ControlLaneSet.MaximumLanes} strands.";
                return false;
            }
            if (!TryGetPort(port, out PortSpec spec, out ChannelSchema schema, out error))
                return false;
            string name;
            switch (spec.Role)
            {
                case BeginRole:
                    if (!CheckPayload(schema, Payload, PayloadOption, out error))
                        return false;
                    name = ChannelRequestNames.StrandBegin(Channel, lane, Payload);
                    break;
                case EndRole:
                    name = ChannelRequestNames.StrandEnd(Channel, lane);
                    break;
                default:
                    name = ChannelRequestNames.Strand(Channel, spec.Signal, lane);
                    break;
            }
            output = new ControlSourceOutput(name, spec.Kind, spec.ValueType, ControlCombine.Last);
            return true;
        }
    }

    /// <summary>
    /// The one stream of a pooled object (Design §12.3): its fields, its built-in values and its
    /// begin and end. Read by Stream Signals on the pool's prefab; every pooled object runs the
    /// graph for its own stream.
    /// </summary>
    [Serializable]
    [Node("Channels", null, "Stream", ControlNode.WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class StreamNode : ChannelSchemaNode
    {
        public const string PayloadOption = "Begin Payload";
        public const string GatePort = "Gate";
        public const string BeginPort = "Begin";
        public const string EndPort = "End";

        private const int FieldRole = 0, BuiltInRole = 1, BeginRole = 2, EndRole = 3;

        public string Payload => (ReadOption(PayloadOption, string.Empty) ?? string.Empty).Trim();

        public override string Description =>
            "The stream of this object, for a graph that runs once per stream: on the prefab of a Stream Pool, a " +
            "Control Signal Target with this graph and a Stream Signals component. Each pooled object runs the " +
            "graph for the stream it holds, and the graph starts afresh at each new stream.\n\n" +
            "Set Schema and Fields as the channel's hub row has them, and the same on Stream Signals. Every port " +
            "is unavailable while the object holds no stream.";

        protected override void DefineMoreOptions(IOptionDefinitionContext context)
        {
            context.AddOption<string>(PayloadOption).WithDefaultValue(string.Empty)
                .WithTooltip("A float or id field whose value is the payload of Begin (a velocity, a key). Empty gives 1.").Delayed();
        }

        protected override void CollectPorts(ChannelSchema schema, List<PortSpec> ports)
        {
            if (schema != null)
            {
                foreach (ChannelField field in schema.Fields)
                    ports.Add(new PortSpec(field.Name, ControlSignalKind.Continuous, ChannelRequestNames.ValueTypeOf(field.Type),
                        $"{FieldText(field)} of this object's stream.", field.Name, FieldRole));
            }
            AddStreamPorts(ports, "of this object", string.Empty, BuiltInRole, BeginRole, EndRole, "Begin Payload");
        }

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error)
        {
            output = default;
            if (!TryGetPort(port, out PortSpec spec, out ChannelSchema schema, out error))
                return false;
            string payload = null;
            if (spec.Role == BeginRole)
            {
                if (!CheckPayload(schema, Payload, PayloadOption, out error))
                    return false;
                payload = Payload;
            }
            output = new ControlSourceOutput(ChannelRequestNames.Stream(spec.Signal, payload), spec.Kind, spec.ValueType, ControlCombine.Last);
            return true;
        }
    }
}
