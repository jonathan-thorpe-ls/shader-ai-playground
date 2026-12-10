using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.GraphToolkit.Editor;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    /// <summary>
    /// Port data type for event ports carrying <typeparamref name="T"/>
    /// payloads. Authoring only; nothing at runtime refers to it.
    /// </summary>
    public abstract class ControlEvent<T> where T : unmanaged
    {
    }

    /// <summary>Maps (kind, value type) to Graph Toolkit port types and back.</summary>
    public static class ControlPortTypes
    {
        public static Type For(ControlSignalKind kind, int valueType)
        {
            if (!ControlValueTypes.TryGet(valueType, out ControlValueTypeInfo info))
                return typeof(float);
            return kind == ControlSignalKind.Continuous
                ? info.ClrType
                : typeof(ControlEvent<>).MakeGenericType(info.ClrType);
        }

        public static bool TryParse(Type type, out ControlSignalKind kind, out int valueType)
        {
            kind = ControlSignalKind.Continuous;
            if (type != null && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ControlEvent<>))
            {
                kind = ControlSignalKind.Event;
                type = type.GetGenericArguments()[0];
            }
            valueType = ControlValueTypes.IdOf(type);
            return valueType != ControlValueType.None;
        }

        public static object DefaultObject(int valueType, float[] value)
        {
            if (value == null)
                return null;
            switch (valueType)
            {
                case ControlValueType.Float: return value[0];
                case ControlValueType.Vector2: return new Vector2(value[0], value[1]);
                case ControlValueType.Vector3: return new Vector3(value[0], value[1], value[2]);
                case ControlValueType.Color: return new Color(value[0], value[1], value[2], value[3]);
                default: return null;
            }
        }

        /// <summary>Reads the embedded value of an unconnected input port.</summary>
        public static bool TryReadPortValue(IPort port, int valueType, out float[] value)
        {
            value = null;
            switch (valueType)
            {
                case ControlValueType.Float:
                    if (port.TryGetValue(out float f)) value = new[] { f };
                    break;
                case ControlValueType.Vector2:
                    if (port.TryGetValue(out Vector2 v2)) value = new[] { v2.x, v2.y };
                    break;
                case ControlValueType.Vector3:
                    if (port.TryGetValue(out Vector3 v3)) value = new[] { v3.x, v3.y, v3.z };
                    break;
                case ControlValueType.Color:
                    if (port.TryGetValue(out Color c)) value = new[] { c.r, c.g, c.b, c.a };
                    break;
            }
            return value != null;
        }
    }

    /// <summary>Base for every node that takes part in compilation.</summary>
    [Serializable]
    public abstract class ControlNode : Node
    {
        /// <summary>
        /// Stylesheet for nodes with a text option that names a signal: twice
        /// the default width, so the name can be read. Pass it as the fourth
        /// argument of the node's <see cref="NodeAttribute"/>;
        /// <see cref="ControlGraphLayout"/> sizes such nodes to match.
        /// </summary>
        public const string WideStylesheet = "Packages/com.sonosthesia.signals/Editor/Graph/ControlWideNode.uss";

        /// <summary>What the node does: the tooltip of its header.</summary>
        public virtual string Description => null;

        public override void OnEnable()
        {
            base.OnEnable();
            ApplyDescription();
        }

        /// <summary>
        /// Puts <see cref="Description"/> on the header. Called when the node
        /// is enabled and each time it is defined, so a graph saved before
        /// the text changed shows the current one.
        /// </summary>
        protected void ApplyDescription()
        {
            string description = Description;
            if (!string.IsNullOrEmpty(description) && Tooltip != description)
                Tooltip = description;
        }

        protected T ReadOption<T>(string name, T fallback)
        {
            INodeOption option = GetNodeOptionByName(name);
            return option != null && option.TryGetValue(out T value) ? value : fallback;
        }

        private static readonly MethodInfo ReadEnumMethod =
            typeof(ControlNode).GetMethod(nameof(ReadEnum), BindingFlags.NonPublic | BindingFlags.Static);

        /// <summary>Reads a float, int, bool or enum option as a float.</summary>
        protected bool TryReadNumber(string name, out float value)
        {
            value = 0f;
            INodeOption option = GetNodeOptionByName(name);
            if (option == null)
                return false;
            Type type = option.DataType;
            if (type == typeof(float))
                return option.TryGetValue(out value);
            if (type == typeof(int))
            {
                bool ok = option.TryGetValue(out int integer);
                value = integer;
                return ok;
            }
            if (type == typeof(bool))
            {
                bool ok = option.TryGetValue(out bool flag);
                value = flag ? 1f : 0f;
                return ok;
            }
            if (type != null && type.IsEnum)
            {
                object[] arguments = { option, 0f };
                bool ok = (bool)ReadEnumMethod.MakeGenericMethod(type).Invoke(null, arguments);
                value = (float)arguments[1];
                return ok;
            }
            return false;
        }

        private static bool ReadEnum<TEnum>(INodeOption option, out float value) where TEnum : struct, Enum
        {
            bool ok = option.TryGetValue(out TEnum enumValue);
            value = Convert.ToInt32(enumValue);
            return ok;
        }
    }

    /// <summary>Graph input: one named signal read from sources.</summary>
    [Serializable]
    [Node("Signals/Sources", null, "Input", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public class ControlInputNode : ControlNode
    {
        public const string NameOption = "Name";
        public const string KindOption = "Kind";
        public const string TypeOption = "Type";
        public const string CombineOption = "Combine";
        public const string ValuePort = "Value";

        /// <summary>Presets return a fixed name, kind and type and declare no options for them.</summary>
        protected virtual bool IsPreset => false;
        protected virtual string PresetName => "signal";
        protected virtual ControlSignalKind PresetKind => ControlSignalKind.Continuous;
        protected virtual int PresetValueType => ControlValueType.Float;
        protected virtual ControlCombine DefaultCombine => ControlCombine.Blend;

        public string SignalName => IsPreset ? PresetName : ReadOption(NameOption, PresetName);
        public ControlSignalKind SignalKind => IsPreset ? PresetKind : ReadOption(KindOption, PresetKind);
        public int ValueType => IsPreset ? PresetValueType : (int)ReadOption(TypeOption, (ControlValueTypeOption)PresetValueType);
        public ControlCombine Combine => ReadOption(CombineOption, DefaultCombine);

        public override string Description =>
            "A graph input: one named signal provided by sources, such as an XAS track, a Control Curve track, " +
            "Control Inputs or your own code.\n\n" +
            "Input nodes with the same name are one input, and must agree on Kind, Type and Combine. " +
            "A signal that no source provides holds the type's default value.";

        /// <summary>What the Value port carries; presets say what their signal is.</summary>
        protected virtual string ValueTooltip =>
            "The signal this frame, after the values of every source that provides it have been combined.";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            if (!IsPreset)
            {
                context.AddOption<string>(NameOption).WithDefaultValue(PresetName)
                    .WithTooltip("The name of the signal, exactly as a source provides it: cube.a, xas.rms.").Delayed();
                context.AddOption<ControlSignalKind>(KindOption).WithDefaultValue(PresetKind)
                    .WithTooltip(ControlNodeDocs.KindOption + "\nIt must match what the source provides.").Build();
                context.AddOption<ControlValueTypeOption>(TypeOption)
                    .WithDefaultValue((ControlValueTypeOption)PresetValueType)
                    .WithTooltip("The value type of the signal. It must match what the source provides.").Build();
            }
            context.AddOption<ControlCombine>(CombineOption).WithDefaultValue(DefaultCombine)
                .WithTooltip(ControlNodeDocs.CombineOption).Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddOutputPort(ValuePort)
                .WithDataType(ControlPortTypes.For(SignalKind, ValueType))
                .WithCapacity(PortCapacity.Multi)
                .WithTooltip(ControlNodeDocs.Port(ValueTooltip, SignalKind, ValueType, input: false))
                .Build();
        }
    }

    /// <summary>The graph input behind one output port of a <see cref="ControlSourceNode"/>.</summary>
    public readonly struct ControlSourceOutput
    {
        public readonly string Name;
        public readonly ControlSignalKind Kind;
        public readonly int ValueType;
        public readonly ControlCombine Combine;

        public ControlSourceOutput(string name, ControlSignalKind kind, int valueType, ControlCombine combine)
        {
            Name = name;
            Kind = kind;
            ValueType = valueType;
            Combine = combine;
        }
    }

    /// <summary>
    /// A node whose output ports are graph inputs: each connected port
    /// compiles to one input, named by the node from its options. Ports
    /// nothing is connected to create no input, so they cost nothing.
    /// Nodes with the same settings share inputs, as the builder merges
    /// inputs by name.
    /// </summary>
    [Serializable]
    public abstract class ControlSourceNode : ControlNode
    {
        /// <summary>
        /// Describes the input behind an output port. False with a message
        /// for the node when its options do not make a valid input.
        /// </summary>
        public abstract bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error);

        /// <summary>Notes that do not stop compilation (a signal the reference file lacks).</summary>
        public virtual void CollectWarnings(Graph graph, List<string> warnings)
        {
        }

        /// <summary>Asset files the node's validation reads, for importer dependencies.</summary>
        public virtual IEnumerable<UnityEngine.Object> Dependencies
        {
            get { yield break; }
        }
    }

    /// <summary>Graph output: one named signal routes can read.</summary>
    [Serializable]
    [Node("Signals/Outputs", null, "Output", WideStylesheet)]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ControlOutputNode : ControlNode
    {
        public const string NameOption = "Name";
        public const string KindOption = "Kind";
        public const string TypeOption = "Type";
        public const string ValuePort = "Value";

        public string SignalName => ReadOption(NameOption, "control.output");
        public ControlSignalKind SignalKind => ReadOption(KindOption, ControlSignalKind.Continuous);
        public int ValueType => (int)ReadOption(TypeOption, ControlValueTypeOption.Float);

        public override string Description =>
            "A graph output: one named signal that the routes of a Control Signal Target send to slots, " +
            "such as a transform's height or a material's colour.\n\n" +
            "Output names must be unique in the graph, and every output must be connected.";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            context.AddOption<string>(NameOption).WithDefaultValue("control.output")
                .WithTooltip("The name routes refer to. It must be unique among the graph's outputs.").Delayed();
            context.AddOption<ControlSignalKind>(KindOption).WithDefaultValue(ControlSignalKind.Continuous)
                .WithTooltip(ControlNodeDocs.KindOption + "\nA route needs a slot of the same kind.").Build();
            context.AddOption<ControlValueTypeOption>(TypeOption).WithDefaultValue(ControlValueTypeOption.Float)
                .WithTooltip("The value type of the output. A route needs a slot of the same type.").Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddInputPort(ValuePort)
                .WithDataType(ControlPortTypes.For(SignalKind, ValueType))
                .WithTooltip(ControlNodeDocs.Port("The value published under this output's name.", SignalKind, ValueType,
                    input: true, required: true))
                .Build();
        }
    }

    /// <summary>Optional graph-wide settings. At most one per graph.</summary>
    [Serializable]
    [Node("Signals", null, "Graph Settings")]
    [UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ControlGraphSettingsNode : ControlNode
    {
        public const string EventCapacityOption = "Event Capacity";

        public int EventCapacity => ReadOption(EventCapacityOption, CompiledControlGraph.DefaultEventCapacity);

        public override string Description =>
            "Settings for the whole graph. A graph needs this node only to change a setting, and can hold one at most.";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            context.AddOption<int>(EventCapacityOption)
                .WithDefaultValue(CompiledControlGraph.DefaultEventCapacity)
                .WithTooltip(
                    $"The most events one port can hold in a frame, 1..{CompiledControlGraph.MaximumEventCapacity}. " +
                    "When more arrive, the earliest are kept and the rest are counted as dropped; " +
                    "the Control Signal Target shows the count.")
                .Build();
        }
    }

    /// <summary>
    /// A node that compiles to one operation. Ports come from
    /// <see cref="ControlOpSignatures"/> for the node's Type and Count
    /// options; named float parameters become options automatically.
    /// </summary>
    [Serializable]
    public abstract class ControlOpNode : ControlNode
    {
        public const string TypeOption = "Type";
        public const string CountOption = "Count";

        public abstract ControlOpcode Opcode { get; }
        protected virtual ControlValueTypeOption DefaultType => ControlValueTypeOption.Float;
        /// <summary>False for operations with a single valid type.</summary>
        protected virtual bool HasTypeOption => true;
        protected virtual int DefaultCount => 2;
        protected bool HasCount => ControlOpSignatures.HasCount(Opcode);

        public int ValueType => HasTypeOption ? (int)ReadOption(TypeOption, DefaultType) : (int)DefaultType;
        public int Count => HasCount ? Mathf.Clamp(ReadOption(CountOption, DefaultCount), 1, ControlOpSignatures.MaximumPortCount) : 0;

        public bool TryGetSignature(out ControlOpSignature signature, out string error) =>
            ControlOpSignatures.TryCreate(Opcode, ValueType, Count, ReadOnlySpan<float>.Empty, out signature, out error);

        /// <summary>The tooltips of the node, its ports and its options.</summary>
        protected ControlNodeDoc Doc => ControlNodeDocs.For(Opcode);

        public override string Description => Doc?.Summary;

        /// <summary>The tooltip of an option, for the options a subclass declares itself.</summary>
        protected string OptionTooltip(string option) => Doc?.OptionText(option) ?? string.Empty;

        /// <summary>Option type for a named parameter: float by default; override for enums, ints and flags.</summary>
        protected virtual Type ParameterOptionType(string parameter) => typeof(float);

        /// <summary>Parameters declared as options; others are filled by <see cref="BuildParameters"/>.</summary>
        protected virtual bool IsParameterOption(string parameter) => true;

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            ControlNodeDoc doc = Doc;
            if (HasTypeOption)
                context.AddOption<ControlValueTypeOption>(TypeOption).WithDefaultValue(DefaultType)
                    .WithTooltip(doc?.OptionText(TypeOption) ?? ControlNodeDocs.TypeOption).Build();
            if (HasCount)
                context.AddOption<int>(CountOption).WithDefaultValue(DefaultCount)
                    .WithTooltip(doc?.OptionText(CountOption) ?? ControlNodeDocs.CountOption).Build();

            if (!ControlOpSignatures.TryCreate(Opcode, (int)DefaultType, HasCount ? DefaultCount : 0,
                    ReadOnlySpan<float>.Empty, out ControlOpSignature signature, out _))
                return;
            foreach (ControlParameterSpec parameter in signature.Parameters)
            {
                if (!IsParameterOption(parameter.Name))
                    continue;
                Type type = ParameterOptionType(parameter.Name);
                object defaultValue =
                    type == typeof(float) ? parameter.Default :
                    type == typeof(int) ? (int)parameter.Default :
                    type == typeof(bool) ? parameter.Default != 0f :
                    type.IsEnum ? Enum.ToObject(type, (int)parameter.Default) :
                    null;
                context.AddOption(parameter.Name, type).WithDefaultValue(defaultValue)
                    .WithTooltip(OptionTooltip(parameter.Name)).Build();
            }
            DefineExtraOptions(context);
        }

        /// <summary>Options that are not named float parameters (colours, shapes, tail data).</summary>
        protected virtual void DefineExtraOptions(IOptionDefinitionContext context)
        {
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            if (!TryGetSignature(out ControlOpSignature signature, out _))
                return;
            ControlNodeDoc doc = Doc;
            foreach (ControlPortSpec input in signature.Inputs)
            {
                ITypedInputPortBuilder builder = context.AddInputPort(input.Name)
                    .WithTooltip(ControlNodeDocs.Port(doc?.Input(input.Name), input.Kind, input.ValueType,
                        input: true, required: input.Required))
                    .WithDataType(ControlPortTypes.For(input.Kind, input.ValueType));
                object defaultValue = input.Kind == ControlSignalKind.Continuous
                    ? ControlPortTypes.DefaultObject(input.ValueType, input.Default)
                    : null;
                if (defaultValue != null)
                    builder.WithDefaultValue(defaultValue).Build();
                else
                    builder.Build();
            }
            foreach (ControlPortSpec output in signature.Outputs)
            {
                context.AddOutputPort(output.Name)
                    .WithDataType(ControlPortTypes.For(output.Kind, output.ValueType))
                    .WithCapacity(PortCapacity.Multi)
                    .WithTooltip(ControlNodeDocs.Port(doc?.Output(output.Name), output.Kind, output.ValueType, input: false))
                    .Build();
            }
        }

        /// <summary>Builds the operation's constant block. Errors are reported against the node.</summary>
        public virtual bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            parameters = new float[signature.Parameters.Count];
            for (int index = 0; index < parameters.Length; index++)
            {
                ControlParameterSpec spec = signature.Parameters[index];
                parameters[index] = TryReadNumber(spec.Name, out float value) ? value : spec.Default;
            }
            return true;
        }

        /// <summary>Asset files whose content is baked into the parameters, for importer dependencies.</summary>
        public virtual IEnumerable<UnityEngine.Object> Dependencies
        {
            get { yield break; }
        }
    }
}
