using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Xas.Editor
{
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

    [Serializable, Node("XAS 2", null, "XAS Events", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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

    [Serializable, Node("XAS 2", null, "XAS Envelope", ControlNode.WideStylesheet), UseWithGraph(typeof(ControlSignalGraph))]
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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
    [NoAutoStaticsCleanup]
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
}
