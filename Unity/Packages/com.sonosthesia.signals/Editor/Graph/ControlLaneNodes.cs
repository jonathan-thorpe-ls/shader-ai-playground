using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.GraphToolkit.Editor;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    /// <summary>What a Lane Numbers node gives each lane.</summary>
    public enum ControlLaneNumber
    {
        /// <summary>The lane's key read as a number: <c>0.2, 0.5, 1</c> gives those three values.</summary>
        Key = 0,
        /// <summary>The lane's position, from 0.</summary>
        Index = 1,
        /// <summary>The lane's position divided by the number of lanes minus one: 0 to 1.</summary>
        Fraction = 2
    }

    /// <summary>
    /// A node that works on the lanes of a wire (Phase 10). Each compiles to
    /// one <see cref="ControlGraphBuilder.AddLaneNode"/>; the builder lowers
    /// it to wiring or to existing operations. Ports follow the builder's
    /// lane ports, in order, so the adapter connects them by index.
    /// </summary>
    [Serializable]
    public abstract class ControlLaneNode : ControlNode
    {
        public const string KindOption = "Kind";
        public const string TypeOption = "Type";
        public const string CountOption = "Count";
        public const string KeysOption = "Keys";
        public const string LanesOption = "Lanes";
        public const string IndexOption = "Index";
        public const string ValueOption = "Value";
        public const string ModeOption = "Mode";
        public const string IndexPort = "Index";

        public const int DefaultCount = 4;

        protected const string LaneSetHelp =
            "A lane set: a range such as 0..7 or 0..21:3, or a list such as kick, snare, hat. At most " +
            "64 lanes.";

        public abstract ControlLaneOp LaneOp { get; }

        /// <summary>True when the node has a Kind option; otherwise <see cref="FixedKind"/>.</summary>
        protected virtual bool HasKindOption => false;
        protected virtual ControlSignalKind FixedKind => ControlSignalKind.Continuous;
        protected virtual bool HasTypeOption => true;

        public ControlSignalKind SignalKind => HasKindOption ? ReadOption(KindOption, FixedKind) : FixedKind;
        public int ValueType => HasTypeOption ? (int)ReadOption(TypeOption, ControlValueTypeOption.Float) : ControlValueType.Float;

        /// <summary>
        /// The arguments of the lane node: its count, its keys (null for 0 .. N−1)
        /// and its values. False with a message for the node when its options
        /// do not make a lane node.
        /// </summary>
        public abstract bool TryDescribe(out int count, out string[] keys, out float[] values, out string error);

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            if (HasKindOption)
                context.AddOption<ControlSignalKind>(KindOption).WithDefaultValue(FixedKind)
                    .WithTooltip(ControlNodeDocs.KindOption + "\nEvery lane of the wire has this kind.").Build();
            if (HasTypeOption)
                context.AddOption<ControlValueTypeOption>(TypeOption).WithDefaultValue(ControlValueTypeOption.Float)
                    .WithTooltip(TypeTooltip).Build();
            DefineLaneOptions(context);
        }

        protected virtual string TypeTooltip => ControlNodeDocs.TypeOption;

        protected virtual void DefineLaneOptions(IOptionDefinitionContext context)
        {
        }

        protected void AddCountOption(IOptionDefinitionContext context, string tooltip) =>
            context.AddOption<int>(CountOption).WithDefaultValue(DefaultCount).WithTooltip(tooltip).Build();

        protected void AddLanesOption(IOptionDefinitionContext context, string defaultValue, string tooltip) =>
            context.AddOption<string>(LanesOption).WithDefaultValue(defaultValue).WithTooltip(tooltip + "\n" + LaneSetHelp).Delayed();

        protected int Count => Mathf.Clamp(ReadOption(CountOption, DefaultCount), 1, ControlOpSignatures.MaximumPortCount);

        /// <summary>The keys of the Lanes option, or false with a message.</summary>
        protected bool TryReadLanes(out string[] keys, out string error)
        {
            string text = ReadOption(LanesOption, string.Empty);
            if (string.IsNullOrWhiteSpace(text))
            {
                keys = null;
                error = "Lanes is empty. Give a lane set such as 0..3 or kick, snare, hat.";
                return false;
            }
            return ControlLaneSet.TryParse(text, out keys, out error);
        }

        protected void AddInput(IPortDefinitionContext context, string name, string text, bool required,
            ControlSignalKind kind, int valueType) =>
            context.AddInputPort(name)
                .WithTooltip(ControlNodeDocs.Port(text, kind, valueType, input: true, required: required))
                .WithDataType(ControlPortTypes.For(kind, valueType))
                .Build();

        protected void AddIndexInput(IPortDefinitionContext context, string text) =>
            context.AddInputPort(IndexPort)
                .WithTooltip(ControlNodeDocs.Port(text, ControlSignalKind.Continuous, ControlValueType.Float, input: true))
                .WithDataType(typeof(float))
                .WithDefaultValue(0f)
                .Build();

        protected void AddOutput(IPortDefinitionContext context, int index, string name, string text,
            ControlSignalKind kind, int valueType)
        {
            var builder = context.AddOutputPort(name)
                .WithDataType(ControlPortTypes.For(kind, valueType))
                .WithCapacity(PortCapacity.Multi)
                .WithTooltip(ControlNodeDocs.Port(text, kind, valueType, input: false));
            string shown = LaneDisplayName(index, name);
            if (shown != null)
                builder.WithDisplayName(shown).Build();
            else
                builder.Build();
        }

        protected static string Numbered(string name, int index) => name + " " + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Several single wires into one wire of lanes.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lanes", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LanesNode : ControlLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Pack;
        protected override bool HasKindOption => true;

        public override string Description =>
            "Puts several single wires on one wire of lanes: In 0 becomes the first lane, In 1 the second, and so on. " +
            "Use it for signals whose names follow no pattern; every node after it runs once per lane.\n\n" +
            "Wiring only: it adds nothing to the compiled graph.";

        protected override void DefineLaneOptions(IOptionDefinitionContext context)
        {
            AddCountOption(context, "The number of inputs, and of lanes on the output wire, 1 to 16.");
            context.AddOption<string>(KeysOption).WithDefaultValue(string.Empty)
                .WithTooltip("The keys of the lanes, which an Output with {i} in its name puts in its names. " +
                             "Empty gives 0 to Count − 1. Otherwise a lane set with exactly Count keys, " +
                             "such as kick, snare, hat.")
                .Delayed();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            ControlSignalKind kind = SignalKind;
            int type = ValueType;
            for (int index = 0; index < Count; index++)
                AddInput(context, Numbered("In", index), "The lane at this position. It must carry one lane.",
                    required: true, kind, type);
            AddOutput(context, 0, "Out", "One wire whose lanes are the inputs, in order.", kind, type);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = Count;
            values = null;
            keys = null;
            error = null;
            string text = ReadOption(KeysOption, string.Empty);
            if (string.IsNullOrWhiteSpace(text))
                return true;
            if (!ControlLaneSet.TryParse(text, out keys, out error))
                return false;
            if (keys.Length != count)
            {
                error = $"Keys gives {keys.Length} keys for {count} lanes.";
                return false;
            }
            return true;
        }
    }

    /// <summary>One wire of lanes into single wires.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Split Lanes")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SplitLanesNode : ControlLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Unpack;
        protected override bool HasKindOption => true;

        public override string Description =>
            "Takes a wire of lanes apart: Out 0 is the first lane, Out 1 the second, and so on. " +
            "The wire must carry exactly Count lanes.\n\n" +
            "Wiring only: it adds nothing to the compiled graph.";

        protected override void DefineLaneOptions(IOptionDefinitionContext context) =>
            AddCountOption(context, "The number of lanes the input wire carries, and of outputs, 1 to 16.");

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            ControlSignalKind kind = SignalKind;
            int type = ValueType;
            AddInput(context, "In", "A wire with Count lanes.", required: true, kind, type);
            for (int index = 0; index < Count; index++)
                AddOutput(context, index, Numbered("Out", index), "The lane at this position, on a wire of its own.", kind, type);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = Count;
            keys = null;
            values = null;
            error = null;
            return true;
        }
    }

    /// <summary>One lane of a wire.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneNode : ControlLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Pick;
        protected override bool HasKindOption => true;

        public override string Description =>
            "Takes one lane out of a wire of lanes, chosen by its position.\n\n" +
            "Wiring only: it adds nothing to the compiled graph.";

        protected override void DefineLaneOptions(IOptionDefinitionContext context) =>
            context.AddOption<int>(IndexOption).WithDefaultValue(0)
                .WithTooltip("The position of the lane, from 0. It must be less than the number of lanes of the wire.")
                .Build();

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "A wire of lanes.", required: true, SignalKind, ValueType);
            AddOutput(context, 0, "Out", "The chosen lane, on a wire of its own.", SignalKind, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 1;
            keys = null;
            values = new float[] { ReadOption(IndexOption, 0) };
            error = null;
            return true;
        }
    }

    /// <summary>A number per lane.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane Numbers", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneNumbersNode : ControlLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Numbers;
        protected override bool HasTypeOption => false;

        public override string Description =>
            "A float per lane: the lane's key as a number, its position, or its position from 0 to 1. " +
            "Fraction into a Gradient gives a colour per lane; a list such as 0.2, 0.5, 1 with Value set to Key " +
            "gives chosen constants.\n\n" +
            "Into an operation's port, each lane's number becomes that port's value: no operation is added.";

        protected override void DefineLaneOptions(IOptionDefinitionContext context)
        {
            AddLanesOption(context, "0..7", "The lanes, and their keys.");
            context.AddOption<ControlLaneNumber>(ValueOption).WithDefaultValue(ControlLaneNumber.Index)
                .WithTooltip("What each lane gives.\nKey: the key read as a number (each key must be a number).\n" +
                             "Index: the position, from 0.\nFraction: the position divided by the number of lanes " +
                             "minus one, from 0 to 1 (0 for a single lane).")
                .Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context) =>
            AddOutput(context, 0, "Out", "One number per lane, keyed by Lanes.", ControlSignalKind.Continuous, ControlValueType.Float);

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 0;
            values = null;
            if (!TryReadLanes(out keys, out error))
                return false;
            count = keys.Length;
            values = new float[count];
            ControlLaneNumber mode = ReadOption(ValueOption, ControlLaneNumber.Index);
            for (int lane = 0; lane < count; lane++)
            {
                switch (mode)
                {
                    case ControlLaneNumber.Key:
                        if (!float.TryParse(keys[lane], NumberStyles.Float, CultureInfo.InvariantCulture, out values[lane]))
                        {
                            error = $"the key '{keys[lane]}' is not a number. Use Index or Fraction, or keys that are numbers.";
                            return false;
                        }
                        break;
                    case ControlLaneNumber.Fraction:
                        values[lane] = count > 1 ? lane / (float)(count - 1) : 0f;
                        break;
                    default:
                        values[lane] = lane;
                        break;
                }
            }
            return true;
        }
    }

    /// <summary>All lanes into one value.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Reduce Lanes")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ReduceLanesNode : ControlLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Reduce;
        protected override string TypeTooltip => ControlNodeDocs.ArithmeticTypeOption;

        public override string Description =>
            "Combines every lane of a wire into one value: their sum, mean, minimum or maximum. " +
            "Use it for the overall level of several bands.\n\n" +
            "It becomes a chain of Add, Minimum or Maximum operations (one fewer than the lanes).";

        protected override void DefineLaneOptions(IOptionDefinitionContext context) =>
            context.AddOption<ControlLaneReduce>(ModeOption).WithDefaultValue(ControlLaneReduce.Sum)
                .WithTooltip("How the lanes are combined, per component.\nSum: added together.\n" +
                             "Mean: added, then divided by the number of lanes.\nMin: the smallest.\nMax: the largest.")
                .Build();

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "A wire of lanes; a single lane passes through.", required: true,
                ControlSignalKind.Continuous, ValueType);
            AddOutput(context, 0, "Out", "One value for all the lanes.", ControlSignalKind.Continuous, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 1;
            keys = null;
            values = new float[] { (float)ReadOption(ModeOption, ControlLaneReduce.Sum) };
            error = null;
            return true;
        }
    }

    /// <summary>
    /// Base for the lane nodes that stand for an operation with numbered
    /// ports: their parameters come from that operation's signature.
    /// </summary>
    [Serializable]
    public abstract class ControlGatheredLaneNode : ControlLaneNode
    {
        /// <summary>The operation the node becomes.</summary>
        protected abstract ControlOpcode Opcode { get; }

        protected ControlNodeDoc Doc => ControlNodeDocs.For(Opcode);

        /// <summary>Option type for a named parameter of the operation.</summary>
        protected virtual Type ParameterOptionType(string parameter) => typeof(float);

        protected override void DefineLaneOptions(IOptionDefinitionContext context)
        {
            DefineGatheredOptions(context);
            if (!ControlOpSignatures.TryCreate(Opcode, ControlValueType.Float, 1, ReadOnlySpan<float>.Empty,
                    out ControlOpSignature signature, out _))
                return;
            foreach (ControlParameterSpec parameter in signature.Parameters)
            {
                Type type = ParameterOptionType(parameter.Name);
                object defaultValue =
                    type == typeof(float) ? parameter.Default :
                    type == typeof(int) ? (int)parameter.Default :
                    type.IsEnum ? Enum.ToObject(type, (int)parameter.Default) :
                    null;
                context.AddOption(parameter.Name, type).WithDefaultValue(defaultValue)
                    .WithTooltip(Doc?.OptionText(parameter.Name) ?? parameter.Name).Build();
            }
        }

        protected virtual void DefineGatheredOptions(IOptionDefinitionContext context)
        {
        }

        /// <summary>The operation's parameters, read from the options of the same name.</summary>
        protected float[] ReadParameters()
        {
            if (!ControlOpSignatures.TryCreate(Opcode, ControlValueType.Float, 1, ReadOnlySpan<float>.Empty,
                    out ControlOpSignature signature, out _) || signature.Parameters.Count == 0)
                return null;
            var parameters = new float[signature.Parameters.Count];
            for (int index = 0; index < parameters.Length; index++)
            {
                ControlParameterSpec spec = signature.Parameters[index];
                parameters[index] = TryReadNumber(spec.Name, out float value) ? value : spec.Default;
            }
            return parameters;
        }
    }

    /// <summary>Switch N with its outputs on one wire.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane Switch", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneSwitchNode : ControlGatheredLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Switch;
        protected override ControlOpcode Opcode => ControlOpcode.SwitchN;
        protected override Type ParameterOptionType(string parameter) =>
            parameter == "Rest" ? typeof(ControlSwitchRest) : typeof(float);

        public override string Description =>
            "Switch N with its outputs on one wire: In goes to the lane chosen by Index, and the other lanes rest. " +
            "Use it to light one lamp of a row at a time.\n\n" +
            "This node has memory. After a seek, a loop or a change of direction it starts again from the input.";

        protected override void DefineGatheredOptions(IOptionDefinitionContext context) =>
            AddLanesOption(context, "0..3", "The lanes of the output wire, and their keys. At most 16.");

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "The value to send to one lane.", required: true, ControlSignalKind.Continuous, ValueType);
            AddIndexInput(context, "The lane that receives In: rounded to a whole number and limited to 0 .. lanes − 1.");
            AddOutput(context, 0, "Out", "One lane per key of Lanes: In on the chosen lane; the others as set by Rest.",
                ControlSignalKind.Continuous, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 0;
            values = ReadParameters();
            if (!TryReadLanes(out keys, out error))
                return false;
            count = keys.Length;
            return true;
        }
    }

    /// <summary>Select N with its inputs on one wire.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane Select")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneSelectNode : ControlGatheredLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Select;
        protected override ControlOpcode Opcode => ControlOpcode.SelectN;

        public override string Description =>
            "Select N with its inputs on one wire: outputs the lane chosen by Index. " +
            "Use it as a lookup table: a section number in, one of a wire of colours out. At most 16 lanes.";

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "A wire of lanes to choose from.", required: true, ControlSignalKind.Continuous, ValueType);
            AddIndexInput(context, "The lane to output: rounded to a whole number and limited to 0 .. lanes − 1.");
            AddOutput(context, 0, "Out", "The chosen lane. The switch is instant.", ControlSignalKind.Continuous, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 1;
            keys = null;
            values = null;
            error = null;
            return true;
        }
    }

    /// <summary>The events of every lane on one wire.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane Merge")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneMergeNode : ControlGatheredLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Merge;
        protected override ControlOpcode Opcode => ControlOpcode.Merge;
        protected override ControlSignalKind FixedKind => ControlSignalKind.Event;

        public override string Description =>
            "Merge with its inputs on one wire: the events of every lane, in time order, on one event wire. At most 16 lanes.";

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "A wire of event lanes.", required: true, ControlSignalKind.Event, ValueType);
            AddOutput(context, 0, "Out", "The events of every lane, in time order.", ControlSignalKind.Event, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 1;
            keys = null;
            values = null;
            error = null;
            return true;
        }
    }

    /// <summary>Dispatch with its outputs on one wire.</summary>
    [Serializable]
    [Node("Signals/Lanes", null, "Lane Dispatch", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LaneDispatchNode : ControlGatheredLaneNode
    {
        public override ControlLaneOp LaneOp => ControlLaneOp.Dispatch;
        protected override ControlOpcode Opcode => ControlOpcode.Dispatch;
        protected override ControlSignalKind FixedKind => ControlSignalKind.Event;
        protected override Type ParameterOptionType(string parameter) =>
            parameter == "Mode" ? typeof(ControlDispatchMode) : typeof(int);

        public override string Description =>
            "Dispatch with its outputs on one wire: each event goes to one lane. " +
            "Use it to deal hits out over a row of objects.";

        protected override void DefineGatheredOptions(IOptionDefinitionContext context) =>
            AddLanesOption(context, "0..3", "The lanes of the output wire, and their keys. At most 16.");

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            AddInput(context, "In", "The events to deal out.", required: true, ControlSignalKind.Event, ValueType);
            AddOutput(context, 0, "Out", "One lane per key of Lanes, each with the events sent to it.",
                ControlSignalKind.Event, ValueType);
        }

        public override bool TryDescribe(out int count, out string[] keys, out float[] values, out string error)
        {
            count = 0;
            values = ReadParameters();
            if (!TryReadLanes(out keys, out error))
                return false;
            count = keys.Length;
            return true;
        }
    }
}
