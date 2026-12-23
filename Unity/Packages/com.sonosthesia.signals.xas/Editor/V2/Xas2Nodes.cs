using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Xas.Editor
{
    // XAS version 2 source nodes. Each connected output port compiles to one
    // graph input whose name is a request (Xas2Request.ToName), which the
    // XAS 2 track answers from the file its clip plays. Nodes are the only
    // writers of request names.

    // ---- Continuous components ------------------------------------------------

    [Serializable, Node("XAS 2", null, "XAS Value", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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

    // ---- Responses computed by the source (they see the future) ---------------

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
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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
