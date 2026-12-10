using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;

namespace Sonosthesia.Signals.Xas.Editor
{
    // XAS version 2 source nodes. Each connected output port compiles to one
    // graph input whose name is a request (Xas2Request.ToName), which the
    // XAS 2 track answers from the file its clip plays. Nodes are the only
    // writers of request names.

    /// <summary>The value types an XAS Value node can produce.</summary>
    public enum Xas2OutputType
    {
        Float = ControlValueType.Float,
        Vector2 = ControlValueType.Vector2,
        Vector3 = ControlValueType.Vector3,
        Color = ControlValueType.Color
    }

    /// <summary>One output port of an XAS node: the request it makes.</summary>
    public readonly struct Xas2Port
    {
        public readonly string Name;
        public readonly Xas2RequestOp Op;
        public readonly Xas2Edge Edge;
        /// <summary>The component a Musical Time port reads; null elsewhere.</summary>
        public readonly string Signal;

        public Xas2Port(string name, Xas2RequestOp op, Xas2Edge edge = Xas2Edge.Start, string signal = null)
        {
            Name = name;
            Op = op;
            Edge = edge;
            Signal = signal;
        }
    }

    [Serializable]
    public abstract class Xas2Node : ControlSourceNode
    {
        public const string SourceOption = "Source";

        protected abstract Xas2Port[] Ports { get; }

        /// <summary>The track namespace the node's requests go to.</summary>
        public string Source
        {
            get
            {
                string source = ReadOption(SourceOption, Xas2Request.DefaultNamespace);
                return string.IsNullOrWhiteSpace(source) ? Xas2Request.DefaultNamespace : source.Trim();
            }
        }

        protected virtual int ValueTypeOf(in Xas2Port port) => ControlValueType.Float;

        /// <summary>
        /// How two clips' values combine: responses and values blend by
        /// weight; positions, proximity and segment state take the last clip.
        /// </summary>
        protected virtual ControlCombine CombineOf(in Xas2Port port) => port.Op switch
        {
            Xas2RequestOp.Value or Xas2RequestOp.Window or Xas2RequestOp.Envelope or Xas2RequestOp.Approach
                or Xas2RequestOp.Rate or Xas2RequestOp.Trigger => ControlCombine.Blend,
            _ => ControlCombine.Last
        };

        /// <summary>Fills the request for a port from the node's options.</summary>
        protected abstract bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error);

        protected sealed override void OnDefineOptions(IOptionDefinitionContext context)
        {
            DefineRequestOptions(context);
            context.AddOption<string>(SourceOption).WithDefaultValue(Xas2Request.DefaultNamespace)
                .WithTooltip("The namespace of the XAS 2 track that answers this node.").Delayed();
        }

        protected abstract void DefineRequestOptions(IOptionDefinitionContext context);

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            foreach (Xas2Port port in Ports)
            {
                ControlSignalKind kind = port.Op == Xas2RequestOp.Trigger ? ControlSignalKind.Event : ControlSignalKind.Continuous;
                context.AddOutputPort(port.Name)
                    .WithDataType(ControlPortTypes.For(kind, ValueTypeOf(port)))
                    .WithCapacity(PortCapacity.Multi)
                    .Build();
            }
        }

        public int PortCount => Ports.Length;

        /// <summary>The request behind an output port, or null with the reason.</summary>
        public Xas2Request Request(int port, out string error)
        {
            Xas2Port[] ports = Ports;
            if (port < 0 || port >= ports.Length)
            {
                error = $"There is no output port {port}.";
                return null;
            }
            var request = new Xas2Request { Namespace = Source, Op = ports[port].Op, Edge = ports[port].Edge };
            if (!TryBuildRequest(ports[port], request, out error))
                return null;
            if (string.IsNullOrWhiteSpace(request.Signal))
            {
                error = "Name a signal of the file.";
                return null;
            }
            // The name must read back: this catches characters and values the grammar cannot carry.
            if (!Xas2Request.TryParse(request.ToName(), out _, out string parseError))
            {
                error = parseError;
                return null;
            }
            return request;
        }

        /// <summary>The request behind the output port with a display name.</summary>
        public Xas2Request Request(string portName, out string error)
        {
            Xas2Port[] ports = Ports;
            for (int index = 0; index < ports.Length; index++)
                if (ports[index].Name == portName)
                    return Request(index, out error);
            error = $"There is no output port '{portName}'.";
            return null;
        }

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error)
        {
            output = default;
            Xas2Request request = Request(port, out error);
            if (request == null)
                return false;
            Xas2Port described = Ports[port];
            output = new ControlSourceOutput(request.ToName(), request.Kind, ValueTypeOf(described), CombineOf(described));
            return true;
        }

        /// <summary>The analysis a graph names as its reference, if any.</summary>
        public static Xas2Analysis ReferenceOf(Graph graph)
        {
            foreach (INode node in graph.GetNodes())
            {
                if (node is Xas2ReferenceNode reference && reference.Analysis)
                    return reference.Analysis;
            }
            return null;
        }

        [NonSerialized] private Xas2Analysis _reference;

        public override IEnumerable<UnityEngine.Object> Dependencies
        {
            get
            {
                if (_reference)
                    yield return _reference;
            }
        }

        public override void CollectWarnings(Graph graph, List<string> warnings)
        {
            _reference = ReferenceOf(graph);
            if (!_reference || !_reference.IsValid)
                return;
            Xas2File file = _reference.File;
            if (file == null)
                return;
            Xas2Port[] ports = Ports;
            for (int port = 0; port < ports.Length && port < OutputPortCount; port++)
            {
                IPort output = GetOutputPort(port);
                if (output == null || !output.IsConnected)
                    continue;
                Xas2Request request = Request(port, out _);
                if (request == null)
                    continue;
                if (Xas2Sampler.Create(request, ValueTypeOf(ports[port]), file, Xas2ClipRange.Whole(file), out string problem) == null)
                    warnings.Add($"the reference file '{_reference.name}' cannot answer '{ports[port].Name}': {problem}");
            }
        }

        // ---- option helpers --------------------------------------------------

        protected static void Text(IOptionDefinitionContext context, string name, string value, string tooltip = null)
        {
            if (tooltip != null)
                context.AddOption<string>(name).WithDefaultValue(value).WithTooltip(tooltip).Delayed();
            else
                context.AddOption<string>(name).WithDefaultValue(value).Delayed();
        }

        protected string ReadText(string name, string fallback = "") => (ReadOption(name, fallback) ?? string.Empty).Trim();

        protected bool TryDuration(string option, Xas2Duration fallback, out Xas2Duration duration, ref string error)
        {
            string text = ReadText(option);
            duration = fallback;
            if (text.Length == 0)
                return true;
            if (Xas2Duration.TryParse(text, out duration))
                return true;
            error = $"{option} '{text}' is not a duration. Write seconds (0.25, 250 ms) or a musical length (1/2 beat, 4 bars).";
            return false;
        }

        protected bool TryOffset(string option, Xas2Request request, ref string error)
        {
            string text = ReadText(option);
            if (Xas2Request.TryOffset(text, out request.Offset, out request.OffsetBack))
                return true;
            error = $"{option} '{text}' is not a duration. Write seconds (2, -0.5 s) or a musical length (2 bars, -1 beat).";
            return false;
        }

        protected static string[] List(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Array.Empty<string>();
            var items = new List<string>();
            foreach (string item in text.Split(','))
            {
                string trimmed = item.Trim();
                if (trimmed.Length > 0 && !items.Contains(trimmed))
                    items.Add(trimmed);
            }
            return items.ToArray();
        }

        protected static bool TryMinimums(string text, out KeyValuePair<string, float>[] minimums, ref string error)
        {
            var pairs = new List<KeyValuePair<string, float>>();
            minimums = Array.Empty<KeyValuePair<string, float>>();
            foreach (string item in List(text))
            {
                int split = item.IndexOf('=');
                if (split < 0)
                    split = item.IndexOf(' ');
                if (split <= 0
                    || !float.TryParse(item.Substring(split + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || !float.IsFinite(value))
                {
                    error = $"Minimums '{item}' is not 'attribute=number' (for example velocity=0.5).";
                    return false;
                }
                pairs.Add(new KeyValuePair<string, float>(item.Substring(0, split).Trim(), value));
            }
            minimums = pairs.ToArray();
            return true;
        }
    }

    /// <summary>Base for nodes over an event stream: the stream and its filter.</summary>
    [Serializable]
    public abstract class Xas2EventNode : Xas2Node
    {
        public const string StreamOption = "Stream";
        public const string ChannelOption = "Channel";
        public const string LabelOption = "Label";
        public const string MinimumsOption = "Minimums";

        protected virtual string DefaultStream => "drums.hits";

        protected void DefineFilterOptions(IOptionDefinitionContext context)
        {
            Text(context, StreamOption, DefaultStream, "An event stream of the file, such as drums.hits or structure.sections.");
            Text(context, ChannelOption, string.Empty, "Only these channels: names separated by commas. Empty for all.");
            Text(context, LabelOption, string.Empty, "Only these labels: names separated by commas. Empty for all.");
            Text(context, MinimumsOption, string.Empty, "Only records at or above these attribute values: velocity=0.5, weight=0.2.");
        }

        /// <summary>Sets the attribute a port carries. The Value outputs need one; triggers and Active default to 1.</summary>
        protected bool TryAttribute(in Xas2Port port, string option, Xas2Request request, ref string error)
        {
            request.Attribute = ReadText(option);
            bool needed = port.Op is Xas2RequestOp.Previous or Xas2RequestOp.Next or Xas2RequestOp.Current;
            if (!needed || request.Attribute.Length > 0)
                return true;
            error = $"'{port.Name}' needs the {option} option: the attribute to read (velocity, cluster, @label, @channel).";
            return false;
        }

        protected bool TryFilter(Xas2Request request, ref string error)
        {
            request.Signal = ReadText(StreamOption, DefaultStream);
            request.Channels = List(ReadText(ChannelOption));
            request.Labels = List(ReadText(LabelOption));
            return TryMinimums(ReadText(MinimumsOption), out request.Minimums, ref error);
        }
    }

    // ---- Continuous components ------------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Value"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ValueNode : Xas2Node
    {
        public const string SignalOption = "Signal";
        public const string ModeOption = "Mode";
        public const string ElementOption = "Element";
        public const string OffsetOption = "Offset";
        public const string TypeOption = "Type";
        public const string CombineOption = "Combine";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Value) };
        protected override Xas2Port[] Ports => PortTable;

        private Xas2ValueMode Mode => ReadOption(ModeOption, Xas2ValueMode.Raw);

        protected override int ValueTypeOf(in Xas2Port port) =>
            Mode == Xas2ValueMode.Circle ? ControlValueType.Vector2 : (int)ReadOption(TypeOption, Xas2OutputType.Float);

        protected override ControlCombine CombineOf(in Xas2Port port) => ReadOption(CombineOption, ControlCombine.Blend);

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            Text(context, SignalOption, "mix.loudness", "A continuous signal of the file, such as mix.loudness or baked.kick_punch.");
            context.AddOption<Xas2ValueMode>(ModeOption).WithDefaultValue(Xas2ValueMode.Raw)
                .WithTooltip("Raw values, values through the signal's range to 0..1, or a wrapping signal as a point on the unit circle.").Build();
            context.AddOption<int>(ElementOption).WithDefaultValue(0)
                .WithTooltip("The first element read from a signal with several.").Build();
            Text(context, OffsetOption, string.Empty, "Read ahead of the playhead (2 bars) or behind it (-0.5 s).");
            context.AddOption<Xas2OutputType>(TypeOption).WithDefaultValue(Xas2OutputType.Float).Build();
            context.AddOption<ControlCombine>(CombineOption).WithDefaultValue(ControlCombine.Blend)
                .WithTooltip("How two overlapping clips combine. Use Last for positions.").Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            request.Signal = ReadText(SignalOption);
            request.Mode = Mode;
            request.Element = ReadOption(ElementOption, 0);
            if (request.Element < 0)
            {
                error = "Element cannot be negative.";
                return false;
            }
            return TryOffset(OffsetOption, request, ref error);
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Window"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2WindowNode : Xas2Node
    {
        public const string SignalOption = "Signal";
        public const string WidthOption = "Width";
        public const string AlignmentOption = "Alignment";
        public const string ShapeOption = "Shape";
        public const string StatisticOption = "Statistic";
        public const string OffsetOption = "Offset";
        public const string ElementOption = "Element";
        public const string NormalisedOption = "Normalised";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Window) };
        protected override Xas2Port[] Ports => PortTable;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            Text(context, SignalOption, "mix.loudness", "A continuous signal of the file.");
            Text(context, WidthOption, "400 ms", "The length of the window: 400 ms, 1 beat, 8 bars.");
            context.AddOption<Xas2Alignment>(AlignmentOption).WithDefaultValue(Xas2Alignment.Centred)
                .WithTooltip("Trailing looks back, Leading looks ahead, Centred does both and has no lag.").Build();
            context.AddOption<Xas2Shape>(ShapeOption).WithDefaultValue(Xas2Shape.Box).Build();
            context.AddOption<Xas2Statistic>(StatisticOption).WithDefaultValue(Xas2Statistic.Mean).Build();
            Text(context, OffsetOption, string.Empty, "Move the window ahead of the playhead (2 bars) or behind it (-0.5 s).");
            context.AddOption<int>(ElementOption).WithDefaultValue(0).Build();
            context.AddOption<bool>(NormalisedOption).WithDefaultValue(false)
                .WithTooltip("Through the signal's range to 0..1.").Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            request.Signal = ReadText(SignalOption);
            request.Alignment = ReadOption(AlignmentOption, Xas2Alignment.Centred);
            request.Shape = ReadOption(ShapeOption, Xas2Shape.Box);
            request.Statistic = ReadOption(StatisticOption, Xas2Statistic.Mean);
            request.Element = Math.Max(0, ReadOption(ElementOption, 0));
            request.Mode = ReadOption(NormalisedOption, false) ? Xas2ValueMode.Normalised : Xas2ValueMode.Raw;
            if (!TryDuration(WidthOption, new Xas2Duration(0.4), out request.Width, ref error))
                return false;
            if (request.Width.IsZero)
            {
                error = "Width must be longer than zero.";
                return false;
            }
            return TryOffset(OffsetOption, request, ref error);
        }
    }

    // ---- Event streams ----------------------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Events"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2EventsNode : Xas2EventNode
    {
        public const string ValueOption = "Value";
        public const string UnitOption = "Unit";
        public const string LeadOption = "Lead";

        public const string TriggerPort = "Trigger";
        public const string SincePort = "Since";
        public const string UntilPort = "Until";
        public const string PreviousValuePort = "Previous Value";
        public const string NextValuePort = "Next Value";
        public const string CountPort = "Count";
        public const string ActivePort = "Active";

        private static readonly Xas2Port[] PortTable =
        {
            new(TriggerPort, Xas2RequestOp.Trigger),
            new(SincePort, Xas2RequestOp.Since),
            new(UntilPort, Xas2RequestOp.Until),
            new(PreviousValuePort, Xas2RequestOp.Previous),
            new(NextValuePort, Xas2RequestOp.Next),
            new(CountPort, Xas2RequestOp.Count),
            new(ActivePort, Xas2RequestOp.Active)
        };

        protected override Xas2Port[] Ports => PortTable;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, ValueOption, string.Empty,
                "The attribute the Value outputs read and Trigger carries (velocity, pitch, @label, @channel). Empty: Trigger carries 1.");
            context.AddOption<Xas2Unit>(UnitOption).WithDefaultValue(Xas2Unit.Seconds)
                .WithTooltip("What Since and Until are measured in.").Build();
            Text(context, LeadOption, string.Empty, "Fire Trigger this long before each event: 40 ms, 1/4 beat.");
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryAttribute(port, ValueOption, request, ref error))
                return false;
            request.Unit = ReadOption(UnitOption, Xas2Unit.Seconds);
            return port.Op != Xas2RequestOp.Trigger || TryDuration(LeadOption, Xas2Duration.Zero, out request.Lead, ref error);
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Segment"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2SegmentNode : Xas2EventNode
    {
        public const string ValueOption = "Value";
        public const string UnitOption = "Unit";
        public const string LeadOption = "Lead";

        public const string ActivePort = "Active";
        public const string ProgressPort = "Progress";
        public const string ElapsedPort = "Elapsed";
        public const string RemainingPort = "Remaining";
        public const string ValuePort = "Value";
        public const string NextValuePort = "Next Value";
        public const string PreviousValuePort = "Previous Value";
        public const string IndexPort = "Index";
        public const string StartPort = "Start";
        public const string EndPort = "End";

        private static readonly Xas2Port[] PortTable =
        {
            new(ActivePort, Xas2RequestOp.Active),
            new(ProgressPort, Xas2RequestOp.Progress),
            new(ElapsedPort, Xas2RequestOp.Elapsed),
            new(RemainingPort, Xas2RequestOp.Remaining),
            new(ValuePort, Xas2RequestOp.Current),
            new(NextValuePort, Xas2RequestOp.Next),
            new(PreviousValuePort, Xas2RequestOp.Previous),
            new(IndexPort, Xas2RequestOp.Index),
            new(StartPort, Xas2RequestOp.Trigger),
            new(EndPort, Xas2RequestOp.Trigger, Xas2Edge.End)
        };

        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "structure.sections";

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, ValueOption, string.Empty,
                "The attribute the Value outputs read and the events carry (cluster, intensity, @label). Empty: events carry 1.");
            context.AddOption<Xas2Unit>(UnitOption).WithDefaultValue(Xas2Unit.Seconds)
                .WithTooltip("What Elapsed and Remaining are measured in.").Build();
            Text(context, LeadOption, string.Empty, "Fire Start and End this long before the edge: 40 ms, 1 beat.");
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryAttribute(port, ValueOption, request, ref error))
                return false;
            request.Unit = ReadOption(UnitOption, Xas2Unit.Seconds);
            return port.Op != Xas2RequestOp.Trigger || TryDuration(LeadOption, Xas2Duration.Zero, out request.Lead, ref error);
        }
    }

    // ---- Responses computed by the source (they see the future) ---------------

    [Serializable, Node("XAS 2", null, "XAS Envelope"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2EnvelopeNode : Xas2EventNode
    {
        public const string AttackOption = "Attack";
        public const string HoldOption = "Hold";
        public const string DecayOption = "Decay";
        public const string LeadOption = "Lead";
        public const string RiseOption = "Rise";
        public const string FallOption = "Fall";
        public const string ScaleByOption = "Scale By";
        public const string ScaleLowOption = "Scale Low";
        public const string ScaleHighOption = "Scale High";
        public const string CombineOption = "Combine";
        public const string LeadIsAttack = "attack";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Envelope) };
        protected override Xas2Port[] Ports => PortTable;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, AttackOption, "40 ms", "The rise: 40 ms, 1/4 beat.");
            Text(context, HoldOption, string.Empty, "Time at full strength after the rise.");
            Text(context, DecayOption, "300 ms", "The fall: 300 ms, 1/2 beat.");
            Text(context, LeadOption, LeadIsAttack,
                "How long before each event the envelope starts. 'attack' makes the peak land on the event.");
            context.AddOption<Xas2Curve>(RiseOption).WithDefaultValue(Xas2Curve.Linear).Build();
            context.AddOption<Xas2Curve>(FallOption).WithDefaultValue(Xas2Curve.EaseOut).Build();
            Text(context, ScaleByOption, string.Empty, "An attribute that scales each envelope (velocity). Empty for full strength.");
            context.AddOption<float>(ScaleLowOption).WithDefaultValue(0f)
                .WithTooltip("The attribute value that gives strength 0.").Build();
            context.AddOption<float>(ScaleHighOption).WithDefaultValue(1f)
                .WithTooltip("The attribute value that gives strength 1.").Build();
            context.AddOption<Xas2Combine>(CombineOption).WithDefaultValue(Xas2Combine.Maximum)
                .WithTooltip("How overlapping envelopes combine.").Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryDuration(AttackOption, Xas2Duration.Zero, out request.Attack, ref error)
                || !TryDuration(HoldOption, Xas2Duration.Zero, out request.Hold, ref error)
                || !TryDuration(DecayOption, Xas2Duration.Zero, out request.Decay, ref error))
                return false;
            string lead = ReadText(LeadOption);
            request.LeadIsAttack = string.Equals(lead, LeadIsAttack, StringComparison.OrdinalIgnoreCase);
            if (!request.LeadIsAttack && !TryDuration(LeadOption, Xas2Duration.Zero, out request.Lead, ref error))
                return false;
            request.Rise = ReadOption(RiseOption, Xas2Curve.Linear);
            request.Fall = ReadOption(FallOption, Xas2Curve.EaseOut);
            request.Scale = ReadText(ScaleByOption);
            request.ScaleLow = ReadOption(ScaleLowOption, 0f);
            request.ScaleHigh = ReadOption(ScaleHighOption, 1f);
            if (request.Scale.Length > 0 && request.ScaleLow == request.ScaleHigh)
            {
                error = "Scale Low and Scale High must differ.";
                return false;
            }
            request.Combine = ReadOption(CombineOption, Xas2Combine.Maximum);
            return true;
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Approach"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ApproachNode : Xas2EventNode
    {
        public const string LengthOption = "Length";
        public const string CurveOption = "Curve";
        public const string ReleaseOption = "Release";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Approach) };
        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "structure.drops";

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, LengthOption, "4 bars", "How long before each event the build starts: 4 bars, 8 s.");
            context.AddOption<Xas2Curve>(CurveOption).WithDefaultValue(Xas2Curve.EaseIn).Build();
            Text(context, ReleaseOption, "1 beat", "How long the value takes to fall after the event. Empty to drop at once.");
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryDuration(LengthOption, new Xas2Duration(1, Xas2Unit.Bar), out request.Length, ref error)
                || !TryDuration(ReleaseOption, Xas2Duration.Zero, out request.Release, ref error))
                return false;
            if (request.Length.IsZero)
            {
                error = "Length must be longer than zero.";
                return false;
            }
            request.Curve = ReadOption(CurveOption, Xas2Curve.EaseIn);
            request.ReleaseCurve = request.Curve;
            return true;
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Rate"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2RateNode : Xas2EventNode
    {
        public const string WidthOption = "Width";
        public const string AlignmentOption = "Alignment";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Rate) };
        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "mix.onsets";

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, WidthOption, "1 s", "The window events are counted in: 1 s, 1 bar.");
            context.AddOption<Xas2Alignment>(AlignmentOption).WithDefaultValue(Xas2Alignment.Centred).Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryDuration(WidthOption, new Xas2Duration(1.0), out request.Width, ref error))
                return false;
            if (request.Width.IsZero)
            {
                error = "Width must be longer than zero.";
                return false;
            }
            request.Alignment = ReadOption(AlignmentOption, Xas2Alignment.Centred);
            return true;
        }
    }

    // ---- Musical time and metadata ---------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Musical Time"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2MusicalTimeNode : Xas2Node
    {
        public const string PulsePositionPort = "Pulse Position";
        public const string BeatPositionPort = "Beat Position";
        public const string BarPositionPort = "Bar Position";
        public const string PhrasePositionPort = "Phrase Position";
        public const string SectionPositionPort = "Section Position";
        public const string PulseTempoPort = "Pulse Tempo";
        public const string BeatTempoPort = "Beat Tempo";

        private static readonly Xas2Port[] PortTable =
        {
            new(PulsePositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Pulse)),
            new(BeatPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Beat)),
            new(BarPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Bar)),
            new(PhrasePositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Phrase)),
            new(SectionPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Section)),
            new(PulseTempoPort, Xas2RequestOp.Value, signal: "pulse.tempo"),
            new(BeatTempoPort, Xas2RequestOp.Value, signal: "beat.tempo")
        };

        protected override Xas2Port[] Ports => PortTable;

        /// <summary>Positions of two clips do not blend: the last clip wins.</summary>
        protected override ControlCombine CombineOf(in Xas2Port port) => ControlCombine.Last;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            request.Signal = port.Signal;
            return true;
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Metadata"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2MetadataNode : Xas2Node
    {
        public const string KeyOption = "Key";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable = { new(ValuePort, Xas2RequestOp.Metadata) };
        protected override Xas2Port[] Ports => PortTable;

        protected override void DefineRequestOptions(IOptionDefinitionContext context) =>
            Text(context, KeyOption, "metre.tempo", "A number in the file's metadata, by path: metre.tempo, integratedLoudness.");

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            request.Signal = ReadText(KeyOption);
            return true;
        }
    }

    /// <summary>
    /// Names the analysis a graph is written against. XAS nodes asking for
    /// something the file cannot answer get a warning when the graph is
    /// imported. The graph still plays any file: this is a check, not a
    /// binding.
    /// </summary>
    [Serializable, Node("XAS 2", null, "XAS Reference"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ReferenceNode : ControlNode
    {
        public const string AnalysisOption = "Analysis";

        public Xas2Analysis Analysis => ReadOption<Xas2Analysis>(AnalysisOption, null);

        protected override void OnDefineOptions(IOptionDefinitionContext context) =>
            context.AddOption<Xas2Analysis>(AnalysisOption).WithDefaultValue(null).Build();
    }
}
