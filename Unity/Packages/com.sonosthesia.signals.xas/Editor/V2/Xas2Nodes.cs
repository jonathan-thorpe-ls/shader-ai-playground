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
        /// <summary>What the port gives, for its tooltip.</summary>
        public readonly string Tooltip;

        public Xas2Port(string name, Xas2RequestOp op, Xas2Edge edge = Xas2Edge.Start, string signal = null,
            string tooltip = null)
        {
            Name = name;
            Op = op;
            Edge = edge;
            Signal = signal;
            Tooltip = tooltip;
        }
    }

    [Serializable]
    public abstract class Xas2Node : ControlSourceNode
    {
        public const string SourceOption = "Source";

        /// <summary>The end of every XAS 2 node's header tooltip.</summary>
        protected const string SourceNote =
            "\n\nThe XAS 2 track whose Signal Namespace is this node's Source answers it, from the file the track's clip plays. " +
            "Values are read from the file at the playhead, so they are the same when playing, scrubbing or after a seek. " +
            "Each connected output becomes one graph input; an output nothing is connected to costs nothing.";

        protected const string SignalNote =
            " The analysis asset's Inspector lists what a file holds, with a Copy button for each name.";

        protected const string DurationNote =
            " Durations are text: seconds (0.25, 250 ms, 2 s) or musical lengths (1/2 beat, 4 bars, 1 phrase), which follow the tempo.";

        protected const string CurveNote =
            "\nLinear: a straight line.\nEase In: starts slowly, ends fast.\nEase Out: starts fast, ends slowly.\n" +
            "Ease In Out: slow at both ends.\nExponential: stays low, then rises steeply; when falling, drops fast and trails off.";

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
            ApplyDescription();
            DefineRequestOptions(context);
            context.AddOption<string>(LanesOption).WithDefaultValue(string.Empty)
                .WithTooltip(
                    "Empty for one request per output. Otherwise a lane set, and every connected output carries one lane per key " +
                    "on one wire: {i} in any text option is replaced by the lane's key. Signal {i}.loudness with Lanes " +
                    "bass, drums, melody reads three stems; Label {i} with kick, snare, hat makes a punch per drum class. " +
                    "A range such as 0..7 or a list; at most 64 lanes.").Delayed();
            context.AddOption<string>(SourceOption).WithDefaultValue(Xas2Request.DefaultNamespace)
                .WithTooltip(
                    "The Signal Namespace of the XAS 2 track that answers this node (xas unless changed). " +
                    "Give two tracks different namespaces to read two files in one graph.").Delayed();
        }

        protected abstract void DefineRequestOptions(IOptionDefinitionContext context);

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            Xas2Port[] ports = Ports;
            for (int index = 0; index < ports.Length; index++)
            {
                Xas2Port port = ports[index];
                ControlSignalKind kind = port.Op == Xas2RequestOp.Trigger ? ControlSignalKind.Event : ControlSignalKind.Continuous;
                int valueType = ValueTypeOf(port);
                var builder = context.AddOutputPort(port.Name)
                    .WithDataType(ControlPortTypes.For(kind, valueType))
                    .WithCapacity(PortCapacity.Multi)
                    .WithTooltip(ControlNodeDocs.Port(port.Tooltip, kind, valueType, input: false));
                string shown = LaneDisplayName(index, port.Name);
                if (shown != null)
                    builder.WithDisplayName(shown).Build();
                else
                    builder.Build();
            }
        }

        // ---- lanes (Phase 10) ------------------------------------------------

        public const string LanesOption = "Lanes";

        // The lane being described: ReadText replaces {i} with its key.
        [NonSerialized] private string _laneKey;
        [NonSerialized] private int _lane;
        [NonSerialized] private string _laneError;

        /// <summary>The lane being described, from 0; 0 outside a lane.</summary>
        protected int CurrentLane => _lane;

        /// <summary>The text of the Lanes option, trimmed.</summary>
        protected string LanesText => (ReadOption(LanesOption, string.Empty) ?? string.Empty).Trim();

        /// <summary>The keys of the Lanes option; null when it is empty or does not parse.</summary>
        public override IReadOnlyList<string> LaneKeys =>
            LanesText.Length > 0 && ControlLaneSet.TryParse(LanesText, out string[] keys, out _) ? keys : null;

        /// <summary>
        /// True when the node's lanes need no {i}: each lane already makes its
        /// own request (XAS Elements with Outputs set to Lanes).
        /// </summary>
        protected virtual bool LanesNeedNoPlaceholder => false;

        /// <summary>The first text option (other than Lanes and Source) that holds {i}, or null.</summary>
        private string PlaceholderOption()
        {
            foreach (INodeOption option in NodeOptions)
            {
                if (option.DataType != typeof(string) || option.Name == LanesOption || option.Name == SourceOption)
                    continue;
                if (option.TryGetValue(out string text) && ControlLaneSet.HasPlaceholder(text))
                    return option.Name;
            }
            return null;
        }

        /// <summary>Why the node's lane options are wrong for a node described with one lane, or null.</summary>
        private string SingleLaneProblem()
        {
            string lanes = LanesText;
            if (lanes.Length > 0)
                return ControlLaneSet.TryParse(lanes, out _, out string error) ? null : error;
            string option = PlaceholderOption();
            return option == null
                ? null
                : $"{option} holds {ControlLaneSet.Placeholder}, but Lanes is empty. Give a lane set, such as kick, snare, hat or 0..7.";
        }

        /// <summary>The request behind an output port for one lane, or null with the reason.</summary>
        public Xas2Request Request(int port, int lane, out string error)
        {
            IReadOnlyList<string> keys = LaneKeys;
            if (keys == null)
            {
                error = SingleLaneProblem();
                return error == null ? Request(port, out error) : null;
            }
            if (!LanesNeedNoPlaceholder && PlaceholderOption() == null)
            {
                error = $"Lanes is filled, but no text option holds {ControlLaneSet.Placeholder}: every lane would make the same request. " +
                        $"Put {ControlLaneSet.Placeholder} where each lane's key goes, such as Signal {{i}}.loudness or Label {{i}}.";
                return null;
            }
            if ((uint)lane >= (uint)keys.Count)
            {
                error = $"There is no lane {lane}.";
                return null;
            }
            _laneKey = keys[lane];
            _lane = lane;
            _laneError = null;
            try
            {
                Xas2Request request = Request(port, out error);
                if (_laneError != null)
                {
                    error = _laneError;
                    return null;
                }
                return request;
            }
            finally
            {
                _laneKey = null;
                _lane = 0;
                _laneError = null;
            }
        }

        public override bool TryDescribeOutput(int port, int lane, out ControlSourceOutput output, out string error)
        {
            output = default;
            Xas2Request request = Request(port, lane, out error);
            if (request == null)
                return false;
            Xas2Port described = Ports[port];
            output = new ControlSourceOutput(request.ToName(), request.Kind, ValueTypeOf(described), CombineOf(described));
            return true;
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
            error = SingleLaneProblem();
            if (error != null)
                return false;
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
            IReadOnlyList<string> keys = LaneKeys;
            for (int port = 0; port < ports.Length && port < OutputPortCount; port++)
            {
                IPort output = GetOutputPort(port);
                if (output == null || !output.IsConnected)
                    continue;
                int lanes = keys?.Count ?? 1;
                for (int lane = 0; lane < lanes; lane++)
                {
                    Xas2Request request = keys == null ? Request(port, out _) : Request(port, lane, out _);
                    if (request == null)
                        continue;
                    if (Xas2Sampler.Create(request, ValueTypeOf(ports[port]), file, Xas2ClipRange.Whole(file), out string problem) == null)
                        warnings.Add(keys == null
                            ? $"the reference file '{_reference.name}' cannot answer '{ports[port].Name}': {problem}"
                            : $"the reference file '{_reference.name}' cannot answer '{ports[port].Name}' for lane '{keys[lane]}': {problem}");
                }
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

        /// <summary>
        /// A text option, trimmed. While a lane is described, {i} is
        /// replaced by the lane's key (Phase 10).
        /// </summary>
        protected string ReadText(string name, string fallback = "")
        {
            string text = (ReadOption(name, fallback) ?? string.Empty).Trim();
            if (_laneKey == null || !ControlLaneSet.HasPlaceholder(text))
                return text;
            if (ControlLaneSet.TryFormat(text, _laneKey, out string formatted, out string error))
                return formatted;
            _laneError ??= $"{name}: {error}";
            return text;
        }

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

        protected static string[] List(string text) => Xas2FilterText.List(text);

        protected static bool TryMinimums(string text, out KeyValuePair<string, float>[] minimums, ref string error) =>
            Xas2FilterText.TryMinimums(text, out minimums, ref error);
    }

    /// <summary>Base for nodes over an event stream: the stream and its filter.</summary>
    [Serializable]
    public abstract class Xas2EventNode : Xas2Node
    {
        public const string StreamOption = "Stream";
        public const string ChannelOption = "Channel";
        public const string LabelOption = "Label";
        public const string MinimumsOption = "Minimums";
        public const string LabelMapOption = "Label Map";

        protected const string LabelMapTooltip =
            "Gives each label a number of your choosing, so that a graph means the same with every file: " +
            "intro=0, main=1, peak=2, *=-1. * is the number of every label not named (−1 when left out). " +
            "A label the file does not have is not an error: the map is a vocabulary. Needs Value to be @label. Empty: the label's index in this file.";

        protected virtual string DefaultStream => "drums.hits";

        protected void DefineFilterOptions(IOptionDefinitionContext context)
        {
            Text(context, StreamOption, DefaultStream,
                "The name of an event stream of the file, such as drums.hits, mix.onsets or structure.sections." + SignalNote);
            Text(context, ChannelOption, string.Empty,
                "Keeps only the events of these channels: names separated by commas. Empty keeps every channel.");
            Text(context, LabelOption, string.Empty,
                "Keeps only the events with these labels: names separated by commas, such as kick or kick, snare. Empty keeps every label.");
            Text(context, MinimumsOption, string.Empty,
                "Keeps only the events whose attributes are at or above these values: velocity=0.5, weight=0.2. Empty keeps all.");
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

        protected static void DefineLabelMapOption(IOptionDefinitionContext context) =>
            Text(context, LabelMapOption, string.Empty, LabelMapTooltip);

        /// <summary>
        /// Reads the Label Map option into the request when the port reads
        /// the attribute. A map needs Value to be @label: otherwise every port
        /// of the node shows the error.
        /// </summary>
        protected bool TryLabelMap(in Xas2Port port, Xas2Request request, string valueOption, ref string error)
        {
            if (!Xas2FilterText.TryLabelMap(ReadText(LabelMapOption), out KeyValuePair<string, float>[] map,
                    out float otherwise, ref error))
                return false;
            bool hasMap = map.Length > 0 || otherwise != Xas2Request.DefaultMapElse;
            if (!hasMap)
                return true;
            if (ReadText(valueOption) != Xas2Request.LabelAttribute)
            {
                error = $"Label Map needs {valueOption} to be {Xas2Request.LabelAttribute}: the map gives each label a number.";
                return false;
            }
            if (Xas2Request.ReadsAttribute(port.Op))
            {
                request.LabelMap = map;
                request.MapElse = otherwise;
            }
            return true;
        }
    }

    // ---- Continuous components ------------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Value", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ValueNode : Xas2Node
    {
        public const string SignalOption = "Signal";
        public const string ModeOption = "Mode";
        public const string ElementOption = "Element";
        public const string OffsetOption = "Offset";
        public const string TypeOption = "Type";
        public const string CombineOption = "Combine";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Value, tooltip:
                "The signal at the playhead (moved by Offset), interpolated between the frames of the file. " +
                "Unavailable while a clip plays whose file lacks the signal.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "Reads a continuous signal of an XAS version 2 file: a loudness, a stem's level, a position, " +
            "or a response the audio pipeline baked into the file." + SourceNote;

        private Xas2ValueMode Mode => ReadOption(ModeOption, Xas2ValueMode.Raw);

        protected override int ValueTypeOf(in Xas2Port port) =>
            Mode == Xas2ValueMode.Circle ? ControlValueType.Vector2 : (int)ReadOption(TypeOption, Xas2OutputType.Float);

        protected override ControlCombine CombineOf(in Xas2Port port) => ReadOption(CombineOption, ControlCombine.Blend);

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            Text(context, SignalOption, "mix.loudness",
                "The name of a continuous signal of the file, such as mix.loudness or baked.kick_punch." + SignalNote);
            context.AddOption<Xas2ValueMode>(ModeOption).WithDefaultValue(Xas2ValueMode.Raw)
                .WithTooltip(
                    "Raw: the value as stored, in the signal's own unit.\n" +
                    "Normalised: scaled to 0..1 over the range the file declares for the signal.\n" +
                    "Circle: for a signal that wraps around (a phase, a pitch class), the point on the unit circle as a Vector2, " +
                    "which stays continuous across the wrap.").Build();
            context.AddOption<int>(ElementOption).WithDefaultValue(0)
                .WithTooltip(
                    "For a signal with several values per frame (a spectrum, a chroma): the first one to read, counting from 0. " +
                    "A Vector2, Vector3 or Color output reads the following ones too.").Build();
            Text(context, OffsetOption, string.Empty,
                "Reads the signal at another time: 2 bars reads ahead of the playhead, -0.5 s behind it. Empty reads at the playhead." + DurationNote);
            context.AddOption<Xas2OutputType>(TypeOption).WithDefaultValue(Xas2OutputType.Float)
                .WithTooltip(
                    "The type of the output. Types wider than Float read consecutive elements of the signal, starting at Element. " +
                    "Circle mode gives a Vector2 whatever is set here.").Build();
            context.AddOption<ControlCombine>(CombineOption).WithDefaultValue(ControlCombine.Blend)
                .WithTooltip(
                    "What happens while two clips overlap on the track.\n" +
                    "Blend: the values crossfade by the clips' weights.\n" +
                    "Last: the later clip's value. Use it for positions and states, which do not mix.\n" +
                    "Max, Sum: the largest value, or the values added.").Build();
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

    [Serializable, Node("XAS 2", null, "XAS Window", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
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

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Window, tooltip:
                "The Statistic of the signal over the window around the playhead. With Mean, the smoothed signal.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "A continuous signal of an XAS version 2 file, smoothed or measured over a window of time. " +
            "The file knows what comes next, so a centred window smooths without the lag of a Smooth node, " +
            "and a leading window shows what is about to happen." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            Text(context, SignalOption, "mix.loudness",
                "The name of a continuous signal of the file, such as mix.loudness." + SignalNote);
            Text(context, WidthOption, "400 ms", "The length of the window: 400 ms, 1 beat, 8 bars." + DurationNote);
            context.AddOption<Xas2Alignment>(AlignmentOption).WithDefaultValue(Xas2Alignment.Centred)
                .WithTooltip(
                    "Where the window lies.\n" +
                    "Trailing: behind the playhead, what has just happened.\n" +
                    "Centred: half behind and half ahead; smooths without lag.\n" +
                    "Leading: ahead of the playhead, what is coming.").Build();
            context.AddOption<Xas2Shape>(ShapeOption).WithDefaultValue(Xas2Shape.Box)
                .WithTooltip(
                    "How much each frame in the window counts.\n" +
                    "Box: all the same.\n" +
                    "Triangular: less the further it is from the playhead.\n" +
                    "Gaussian: a bell curve around the playhead, the smoothest.\n" +
                    "Maximum and Minimum ignore the shape.").Build();
            context.AddOption<Xas2Statistic>(StatisticOption).WithDefaultValue(Xas2Statistic.Mean)
                .WithTooltip(
                    "What is measured over the window.\n" +
                    "Mean: the weighted average, which smooths the signal.\n" +
                    "Maximum, Minimum: the highest or lowest value.\n" +
                    "Slope: how fast the signal rises (positive) or falls (negative), in its unit per second.").Build();
            Text(context, OffsetOption, string.Empty,
                "Moves the window: 2 bars places it ahead of the playhead, -0.5 s behind it. Empty leaves it at the playhead." + DurationNote);
            context.AddOption<int>(ElementOption).WithDefaultValue(0)
                .WithTooltip("For a signal with several values per frame: the one to read, counting from 0.").Build();
            context.AddOption<bool>(NormalisedOption).WithDefaultValue(false)
                .WithTooltip("On: the result is scaled to 0..1 over the range the file declares for the signal. Off: the signal's own unit.").Build();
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

    [Serializable, Node("XAS 2", null, "XAS Events", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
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
            new(TriggerPort, Xas2RequestOp.Trigger, tooltip:
                "One event per event of the stream, at its exact time within the frame, carrying the Value attribute (1 when Value is empty). " +
                "With a Lead it fires that long before each event. Fires only while playing forward: nothing on a seek or backwards."),
            new(SincePort, Xas2RequestOp.Since, tooltip:
                "How long ago the previous event started, in Unit. Feed Ramp From, Pulse Shape or Curve. " +
                "Before the first event: the length of the track."),
            new(UntilPort, Xas2RequestOp.Until, tooltip:
                "How long until the next event starts, in Unit: the file knows it in advance. Feed Ramp To, Pulse Shape or Curve. " +
                "After the last event: the length of the track."),
            new(PreviousValuePort, Xas2RequestOp.Previous, tooltip:
                "The Value attribute of the previous event, held until the next one starts. 0 before the first event. Needs the Value option."),
            new(NextValuePort, Xas2RequestOp.Next, tooltip:
                "The Value attribute of the next event, known in advance. 0 after the last event. Needs the Value option."),
            new(CountPort, Xas2RequestOp.Count, tooltip:
                "How many events have started so far, from the start of the clip's part of the file."),
            new(ActivePort, Xas2RequestOp.Active, tooltip:
                "Whether an event is sounding now, for events with a length such as notes: the largest Value among them, " +
                "or 1 when Value is empty. 0 when none is. Feed Attack Release for a sustain.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "Reads an event stream of an XAS version 2 file, such as drum hits, onsets, notes or drops: " +
            "the events themselves, and what the file knows about the previous and the next one. " +
            "Because the file knows the next event, Until and Next Value let a graph anticipate it." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, ValueOption, string.Empty,
                "The attribute the value outputs read and Trigger carries: a name such as velocity or pitch, " +
                "or @label or @channel for the event's label or channel number. Empty: Trigger carries 1, and Previous Value and Next Value cannot be used.");
            DefineLabelMapOption(context);
            context.AddOption<Xas2Unit>(UnitOption).WithDefaultValue(Xas2Unit.Seconds)
                .WithTooltip(
                    "What Since and Until are measured in: seconds, or the pulses, beats, bars, phrases or sections of the file's musical time. " +
                    "Musical units follow tempo and metre changes.").Build();
            Text(context, LeadOption, string.Empty,
                "Fires Trigger this long before each event, so a node with memory (Envelope, Decay) can start early: 40 ms, 1/4 beat. " +
                "Empty fires on the event." + DurationNote);
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryAttribute(port, ValueOption, request, ref error) || !TryLabelMap(port, request, ValueOption, ref error))
                return false;
            request.Unit = ReadOption(UnitOption, Xas2Unit.Seconds);
            return port.Op != Xas2RequestOp.Trigger || TryDuration(LeadOption, Xas2Duration.Zero, out request.Lead, ref error);
        }
    }

    [Serializable, Node("XAS 2", null, "XAS Segment", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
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
            new(ActivePort, Xas2RequestOp.Active, tooltip:
                "1 while the playhead is inside a segment that passes the filter (the largest Value when Value is set), otherwise 0. " +
                "With a Label it says whether the music is in that kind of section. Feed Event Gate, Select or Attack Release."),
            new(ProgressPort, Xas2RequestOp.Progress, tooltip:
                "How far through the current segment the playhead is, 0 at its start to 1 at its end. 0 outside any segment. Feed Curve or Ease."),
            new(ElapsedPort, Xas2RequestOp.Elapsed, tooltip:
                "How long ago the current segment started, in Unit. Feed Ramp From."),
            new(RemainingPort, Xas2RequestOp.Remaining, tooltip:
                "How long until the current segment ends, in Unit. Feed Ramp To to prepare the change into the next one."),
            new(ValuePort, Xas2RequestOp.Current, tooltip:
                "The Value attribute of the current segment, held for its whole length: a section's cluster or intensity. " +
                "Feed the Index of Select N to pick a colour per section. Needs the Value option."),
            new(NextValuePort, Xas2RequestOp.Next, tooltip:
                "The Value attribute of the segment that comes next, known in advance. 0 after the last one. Needs the Value option."),
            new(PreviousValuePort, Xas2RequestOp.Previous, tooltip:
                "The Value attribute of the last segment that started at or before the playhead, held until the next one starts: " +
                "inside a segment it is the current one, and in a gap between segments it is the one that just ended. " +
                "0 before the first. Needs the Value option."),
            new(IndexPort, Xas2RequestOp.Index, tooltip:
                "The number of the current segment among those that pass the filter, counting from 0. −1 outside any segment."),
            new(StartPort, Xas2RequestOp.Trigger, tooltip:
                "Fires when a segment starts, carrying the Value attribute (1 when Value is empty). With a Lead it fires that long before. " +
                "Fires only while playing forward."),
            new(EndPort, Xas2RequestOp.Trigger, Xas2Edge.End, tooltip:
                "Fires when a segment ends, carrying the Value attribute (1 when Value is empty). With a Lead it fires that long before. " +
                "Fires only while playing forward.")
        };

        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "structure.sections";

        public override string Description =>
            "Reads a stream of segments of an XAS version 2 file, such as sections, roles, bars or chords: " +
            "which segment the playhead is in, how far through it, and what comes next." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, ValueOption, string.Empty,
                "The attribute the value outputs read and Start and End carry: a name such as cluster or intensity, " +
                "or @label or @channel for the segment's label or channel number. A label number belongs to one file; " +
                "an attribute means the same in every file. Empty: the events carry 1, and the value outputs cannot be used.");
            DefineLabelMapOption(context);
            context.AddOption<Xas2Unit>(UnitOption).WithDefaultValue(Xas2Unit.Seconds)
                .WithTooltip(
                    "What Elapsed and Remaining are measured in: seconds, or the pulses, beats, bars, phrases or sections of the file's musical time. " +
                    "Musical units follow tempo and metre changes.").Build();
            Text(context, LeadOption, string.Empty,
                "Fires Start and End this long before the edge: 40 ms, 1 beat. Empty fires on the edge." + DurationNote);
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            if (!TryAttribute(port, ValueOption, request, ref error) || !TryLabelMap(port, request, ValueOption, ref error))
                return false;
            request.Unit = ReadOption(UnitOption, Xas2Unit.Seconds);
            return port.Op != Xas2RequestOp.Trigger || TryDuration(LeadOption, Xas2Duration.Zero, out request.Lead, ref error);
        }
    }

    // ---- Responses computed by the source (they see the future) ---------------

    [Serializable, Node("XAS 2", null, "XAS Envelope", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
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

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Envelope, tooltip:
                "The envelopes of every event near the playhead, combined: 0 at rest, up to each event's strength at its peak.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "One envelope per event of a stream, computed from the file: a rise, a hold and a fall. " +
            "Because the file knows what comes next, the envelope can start before each event and peak exactly on it, " +
            "which a graph Envelope node cannot do. It is exact when events overlap with different strengths." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, AttackOption, "40 ms", "How long the rise takes: 40 ms, 1/4 beat. Empty rises at once." + DurationNote);
            Text(context, HoldOption, string.Empty, "How long the envelope stays at full strength after the rise. Empty for none." + DurationNote);
            Text(context, DecayOption, "300 ms", "How long the fall takes: 300 ms, 1/2 beat." + DurationNote);
            Text(context, LeadOption, LeadIsAttack,
                "How long before each event the envelope starts. The word attack starts it one Attack early, so the peak lands on the event. " +
                "Empty starts on the event, so the peak comes one Attack late." + DurationNote);
            context.AddOption<Xas2Curve>(RiseOption).WithDefaultValue(Xas2Curve.Linear)
                .WithTooltip("The shape of the rise." + CurveNote).Build();
            context.AddOption<Xas2Curve>(FallOption).WithDefaultValue(Xas2Curve.EaseOut)
                .WithTooltip("The shape of the fall." + CurveNote).Build();
            Text(context, ScaleByOption, string.Empty,
                "An attribute that sets the strength of each envelope, such as velocity. Empty gives every envelope full strength.");
            context.AddOption<float>(ScaleLowOption).WithDefaultValue(0f)
                .WithTooltip("The value of the Scale By attribute that gives strength 0.").Build();
            context.AddOption<float>(ScaleHighOption).WithDefaultValue(1f)
                .WithTooltip("The value of the Scale By attribute that gives strength 1. It must differ from Scale Low.").Build();
            context.AddOption<Xas2Combine>(CombineOption).WithDefaultValue(Xas2Combine.Maximum)
                .WithTooltip(
                    "How envelopes that overlap combine.\nMaximum: the highest one.\nSum: added together, which can exceed 1 in dense passages.").Build();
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

    [Serializable, Node("XAS 2", null, "XAS Approach", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ApproachNode : Xas2EventNode
    {
        public const string LengthOption = "Length";
        public const string CurveOption = "Curve";
        public const string ReleaseOption = "Release";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Approach, tooltip:
                "0 at rest, rising to 1 over Length before each event and reaching 1 on it, then falling over Release.")
        };

        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "structure.drops";

        public override string Description =>
            "A build toward each event of a stream: 0 rising to 1 over Length before the event, then released. " +
            "For drops, section changes and anything else worth preparing." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, LengthOption, "4 bars", "How long before each event the build starts: 4 bars, 8 s." + DurationNote);
            context.AddOption<Xas2Curve>(CurveOption).WithDefaultValue(Xas2Curve.EaseIn)
                .WithTooltip("The shape of the build, and of the release." + CurveNote).Build();
            Text(context, ReleaseOption, "1 beat",
                "How long the value takes to fall back to 0 after the event. Empty drops to 0 at once." + DurationNote);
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

    [Serializable, Node("XAS 2", null, "XAS Rate", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2RateNode : Xas2EventNode
    {
        public const string WidthOption = "Width";
        public const string AlignmentOption = "Alignment";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Rate, tooltip:
                "Events per second in the window around the playhead: how busy the music is.")
        };

        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "mix.onsets";

        public override string Description =>
            "How dense the events of a stream are: events per second, counted in a window around the playhead." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, WidthOption, "1 s",
                "The length of the window the events are counted in: 1 s, 1 bar. Longer is steadier." + DurationNote);
            context.AddOption<Xas2Alignment>(AlignmentOption).WithDefaultValue(Xas2Alignment.Centred)
                .WithTooltip(
                    "Where the window lies.\n" +
                    "Trailing: behind the playhead, the events that have just happened.\n" +
                    "Centred: half behind and half ahead.\n" +
                    "Leading: ahead of the playhead, the events that are coming.").Build();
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

    [Serializable, Node("XAS 2", null, "XAS Glide", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2GlideNode : Xas2EventNode
    {
        public const string ValueOption = "Value";
        public const string LengthOption = "Length";
        public const string CurveOption = "Curve";
        public const string PlacementOption = "Placement";
        public const string WrapOption = "Wrap";

        public const string ValuePort = "Value";
        public const string FromPort = "From";
        public const string ToPort = "To";
        public const string MixPort = "Mix";

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Glide, tooltip:
                "The Value attribute of the current record, gliding into the next record's value over Length so that it arrives on the boundary " +
                "(with Placement Before). With Wrap, it goes the short way round. Use it for a quantity: an intensity, a pitch, a hue."),
            new(FromPort, Xas2RequestOp.Glide, tooltip:
                "The value the glide leaves; outside a glide, the value that holds. Feed the Index of a Select N for a category."),
            new(ToPort, Xas2RequestOp.Glide, tooltip:
                "The value the glide reaches; outside a glide, the value that holds. Feed the Index of a second Select N."),
            new(MixPort, Xas2RequestOp.Glide, tooltip:
                "How far through the glide, 0 to 1 along Curve; 0 outside a glide. Feed the T of a Lerp between the two Select N, " +
                "so that going from section A to section C never passes through the colour of B.")
        };

        protected override Xas2Port[] Ports => PortTable;
        protected override string DefaultStream => "structure.sections";

        public override string Description =>
            "A value that steps from record to record of a stream (a section's intensity, a chord's root) and glides into each new value " +
            "over a length, ending on the boundary because the file knows when it comes. " +
            "Value gives the gliding number; From, To and Mix give the two ends and the blend, for categories such as colours." + SourceNote;

        protected override ControlCombine CombineOf(in Xas2Port port) => ControlCombine.Last;

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            DefineFilterOptions(context);
            Text(context, ValueOption, "intensity",
                "The attribute that glides: a name such as intensity, cluster, root or fifths, or @label for the label's number " +
                "(give a Label Map so the numbers mean the same in every file).");
            DefineLabelMapOption(context);
            Text(context, LengthOption, "1 beat", "How long each glide takes: 1 beat, 2 bars, 300 ms." + DurationNote);
            context.AddOption<Xas2Curve>(CurveOption).WithDefaultValue(Xas2Curve.EaseInOut)
                .WithTooltip("The shape of the glide." + CurveNote).Build();
            context.AddOption<Xas2GlidePlacement>(PlacementOption).WithDefaultValue(Xas2GlidePlacement.Before)
                .WithTooltip(
                    "Where the glide lies around each boundary.\n" +
                    "Before: it ends on the boundary, so the new value is reached as the record starts.\n" +
                    "Centre: half before and half after.\n" +
                    "After: it starts on the boundary.\n" +
                    "Glides are shortened so that two never overlap.").Build();
            context.AddOption<float>(WrapOption).WithDefaultValue(0f)
                .WithTooltip(
                    "For a value that wraps around (a pitch class 0 to 12, a place on the circle of fifths 0 to 1): its period. " +
                    "The glide then goes the short way round, from 11 to 0 through 11.5 rather than back through 6. 0: no wrap.").Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            if (!TryFilter(request, ref error))
                return false;
            request.Attribute = ReadText(ValueOption);
            if (request.Attribute.Length == 0)
            {
                error = "XAS Glide needs the Value option: the attribute that glides (intensity, root, @label).";
                return false;
            }
            if (!TryLabelMap(port, request, ValueOption, ref error))
                return false;
            if (!TryDuration(LengthOption, Xas2Request.DefaultGlideLength, out request.Length, ref error))
                return false;
            request.Curve = ReadOption(CurveOption, Xas2Curve.EaseInOut);
            request.Placement = ReadOption(PlacementOption, Xas2GlidePlacement.Before);
            float wrap = ReadOption(WrapOption, 0f);
            if (wrap < 0 || !float.IsFinite(wrap))
            {
                error = "Wrap must be 0 (no wrap) or a period above 0.";
                return false;
            }
            request.Wrap = wrap;
            request.Part = port.Name switch
            {
                FromPort => Xas2GlidePart.From,
                ToPort => Xas2GlidePart.To,
                MixPort => Xas2GlidePart.Mix,
                _ => Xas2GlidePart.Value
            };
            return true;
        }
    }

    /// <summary>How an XAS Elements node reads each element.</summary>
    public enum Xas2ElementMode
    {
        Raw = 0,
        Normalised = 1
    }

    /// <summary>How XAS Elements gives its elements: a port each, or a lane each on one port (Phase 10).</summary>
    public enum Xas2ElementOutputs
    {
        Ports = 0,
        Lanes = 1
    }

    [Serializable, Node("XAS 2", null, "XAS Elements", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2ElementsNode : Xas2Node
    {
        public const string SignalOption = "Signal";
        public const string FirstOption = "First";
        public const string CountOption = "Count";
        public const string GroupOption = "Group";
        public const string ModeOption = "Mode";
        public const string OffsetOption = "Offset";
        public const string CombineOption = "Combine";
        public const string OutputsOption = "Outputs";
        public const string LanePort = "Out";
        public const int MaximumCount = ControlOpSignatures.MaximumPortCount;
        /// <summary>The most elements one node reads with Outputs set to Lanes.</summary>
        public const int MaximumLaneCount = ControlLaneSet.MaximumLanes;

        public static string PortName(int index) => "Out " + index.ToString(CultureInfo.InvariantCulture);

        private Xas2Port[] _ports;
        private bool _portsAsLanes;

        /// <summary>True when the node has one output whose lanes are the elements (Phase 10).</summary>
        public bool OutputsAsLanes => ReadOption(OutputsOption, Xas2ElementOutputs.Ports) == Xas2ElementOutputs.Lanes;

        public int Count => Math.Clamp(ReadOption(CountOption, 12), 1, OutputsAsLanes ? MaximumLaneCount : MaximumCount);
        public int First => Math.Max(0, ReadOption(FirstOption, 0));
        public int Group => Math.Max(1, ReadOption(GroupOption, 1));

        /// <summary>
        /// One port per output, named Out 0 to Out Count−1 whatever First is, so wires survive a change of First;
        /// or, with Outputs set to Lanes, one port Out.
        /// </summary>
        protected override Xas2Port[] Ports
        {
            get
            {
                bool lanes = OutputsAsLanes;
                int count = lanes ? 1 : Count;
                if (_ports == null || _ports.Length != count || _portsAsLanes != lanes)
                {
                    var ports = new Xas2Port[count];
                    if (lanes)
                        ports[0] = new Xas2Port(LanePort, Xas2RequestOp.Value, tooltip:
                            "One lane per element: lane k is element First + k × Group of the signal at the playhead " +
                            "(with Group above 1, the mean of Group elements from there). The lanes are keyed 0 to Count − 1.");
                    else
                        for (int index = 0; index < count; index++)
                            ports[index] = new Xas2Port(PortName(index), Xas2RequestOp.Value, tooltip:
                                "Element First + " + index.ToString(CultureInfo.InvariantCulture) + " × Group of the signal at the playhead " +
                                "(with Group above 1, the mean of Group elements from there).");
                    _ports = ports;
                    _portsAsLanes = lanes;
                }
                return _ports;
            }
        }

        /// <summary>With Outputs set to Lanes, the elements are the lanes, keyed 0 to Count − 1.</summary>
        public override IReadOnlyList<string> LaneKeys
        {
            get
            {
                if (!OutputsAsLanes)
                    return base.LaneKeys;
                // A Lanes text with Outputs set to Lanes would nest lanes: reported by the single-lane description.
                return LanesText.Length > 0 ? null : ControlLaneSet.Range(Count);
            }
        }

        protected override bool LanesNeedNoPlaceholder => OutputsAsLanes;

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error)
        {
            if (OutputsAsLanes && LanesText.Length > 0)
            {
                output = default;
                error = "Lanes must be empty while Outputs is Lanes: the elements are the lanes.";
                return false;
            }
            return base.TryDescribeOutput(port, out output, out error);
        }

        public override string Description =>
            "Reads a signal with several values per frame, such as harmony.chroma (12 pitch classes) or mix.spectrum (24 bands), " +
            "as one output per element: Count outputs from element First. With Group above 1, each output is the mean of Group " +
            "neighbouring elements, so 24 bands can be read as 8. With Outputs set to Lanes, the elements are the lanes of one " +
            "output, Out, and Count goes up to 64." + SourceNote;

        protected override ControlCombine CombineOf(in Xas2Port port) => ReadOption(CombineOption, ControlCombine.Blend);

        protected override void DefineRequestOptions(IOptionDefinitionContext context)
        {
            Text(context, SignalOption, "harmony.chroma",
                "The name of a continuous signal with several values per frame, such as harmony.chroma or mix.spectrum." + SignalNote);
            context.AddOption<int>(FirstOption).WithDefaultValue(0)
                .WithTooltip("The element the first output reads, counting from 0. Two nodes with First 0 and 12 read 24 elements.").Build();
            context.AddOption<int>(CountOption).WithDefaultValue(12)
                .WithTooltip($"How many outputs, 1 to {MaximumCount}, named Out 0 onwards whatever First is; " +
                             $"with Outputs set to Lanes, how many lanes, 1 to {MaximumLaneCount}.").Build();
            context.AddOption<Xas2ElementOutputs>(OutputsOption).WithDefaultValue(Xas2ElementOutputs.Ports)
                .WithTooltip("Ports: one output port per element.\n" +
                             "Lanes: one output port, Out, whose wire carries one lane per element, keyed 0 to Count − 1. " +
                             "Every node after it runs once per element.").Build();
            context.AddOption<int>(GroupOption).WithDefaultValue(1)
                .WithTooltip("How many neighbouring elements each output averages. 1 reads one element per output; 3 reads 24 bands as 8.").Build();
            context.AddOption<Xas2ElementMode>(ModeOption).WithDefaultValue(Xas2ElementMode.Raw)
                .WithTooltip(
                    "Raw: the values as stored.\n" +
                    "Normalised: scaled to 0..1 over the range the file declares for the signal.").Build();
            Text(context, OffsetOption, string.Empty,
                "Reads the signal at another time: 2 bars reads ahead of the playhead, -0.5 s behind it. Empty reads at the playhead." + DurationNote);
            context.AddOption<ControlCombine>(CombineOption).WithDefaultValue(ControlCombine.Blend)
                .WithTooltip(
                    "What happens while two clips overlap on the track.\n" +
                    "Blend: the values crossfade by the clips' weights.\n" +
                    "Last: the later clip's value.\n" +
                    "Max, Sum: the largest value, or the values added.").Build();
        }

        protected override bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error)
        {
            error = null;
            request.Signal = ReadText(SignalOption);
            if (ReadOption(FirstOption, 0) < 0)
            {
                error = "First cannot be negative.";
                return false;
            }
            if (ReadOption(GroupOption, 1) < 1)
            {
                error = "Group must be 1 or more.";
                return false;
            }
            int index = 0;
            Xas2Port[] ports = Ports;
            for (int candidate = 0; candidate < ports.Length; candidate++)
                if (ports[candidate].Name == port.Name)
                    index = candidate;
            if (OutputsAsLanes)
                index = CurrentLane;
            int group = Group;
            request.Mode = ReadOption(ModeOption, Xas2ElementMode.Raw) == Xas2ElementMode.Normalised
                ? Xas2ValueMode.Normalised
                : Xas2ValueMode.Raw;
            request.Element = First + index * group;
            request.Span = group > 1 ? group : 0;
            return TryOffset(OffsetOption, request, ref error);
        }
    }

    // ---- Musical time and metadata ---------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Musical Time", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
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
            new(PulsePositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Pulse), tooltip:
                "Pulses since the first bar line, rising by exactly 1 per pulse; the part after the decimal point is the phase within the pulse. " +
                "The pulse is the smallest regular count of the track: the quarter note in 4/4, the eighth note in 7/8."),
            new(BeatPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Beat), tooltip:
                "Beats since the first bar line, rising by exactly 1 per beat; the part after the decimal point is the phase within the beat. " +
                "A beat is a group of pulses as the bar is felt; in plain quarter-note bars beats and pulses are the same. " +
                "Feed Grid Trigger with Division 0.25 for sixteenth notes."),
            new(BarPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Bar), tooltip:
                "Bars since the first bar line, rising by exactly 1 over each bar whatever its length; the part after the decimal point is the phase within the bar."),
            new(PhrasePositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Phrase), tooltip:
                "Phrases through the track, rising by 1 over each phrase. Unavailable for a file without phrases."),
            new(SectionPositionPort, Xas2RequestOp.Value, signal: Xas2Catalogue.PositionName(Xas2Unit.Section), tooltip:
                "Sections through the track, rising by 1 over each section. Unavailable for a file without sections."),
            new(PulseTempoPort, Xas2RequestOp.Value, signal: "pulse.tempo", tooltip:
                "The tempo in pulses per minute at the playhead."),
            new(BeatTempoPort, Xas2RequestOp.Value, signal: "beat.tempo", tooltip:
                "The tempo in beats per minute at the playhead: the beats of the current bar over its length.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "The musical time of an XAS version 2 file: positions that count pulses, beats, bars, phrases and sections through the track, and the tempo. " +
            "Positions never go backwards while playing and follow every tempo and metre change. " +
            "Feed Phase, Fract, Floor or Grid Trigger to lock motion and events to the music.\n\n" +
            "Where two clips overlap, the later clip's position is used: positions of two songs do not mix." + SourceNote;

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

    [Serializable, Node("XAS 2", null, "XAS Metadata", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Xas2MetadataNode : Xas2Node
    {
        public const string KeyOption = "Key";
        public const string ValuePort = "Value";

        private static readonly Xas2Port[] PortTable =
        {
            new(ValuePort, Xas2RequestOp.Metadata, tooltip:
                "The number, constant while the clip plays. Unavailable when the file has no number at that path.")
        };

        protected override Xas2Port[] Ports => PortTable;

        public override string Description =>
            "One number from the metadata of an XAS version 2 file, such as its overall tempo or loudness: " +
            "a value that describes the whole track and does not change while it plays." + SourceNote;

        protected override void DefineRequestOptions(IOptionDefinitionContext context) =>
            Text(context, KeyOption, "metre.tempo",
                "The path of a number in the file's metadata, with dots between levels: metre.tempo, integratedLoudness. " +
                "The analysis asset's Inspector lists the metadata under Metadata and analysers.");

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

        public override string Description =>
            "Names the XAS version 2 file this graph is written for. When the graph is saved, every XAS 2 node is checked against it, " +
            "and a signal, label, attribute or musical unit the file lacks is shown as a warning on the graph asset.\n\n" +
            "It is a check, not a binding: the graph plays whatever file the XAS 2 clip holds.";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            context.AddOption<Xas2Analysis>(AnalysisOption).WithDefaultValue(null)
                .WithTooltip("An imported .xas file (version 2) to check the graph's XAS 2 nodes against. Empty: no check.").Build();
        }
    }
}
