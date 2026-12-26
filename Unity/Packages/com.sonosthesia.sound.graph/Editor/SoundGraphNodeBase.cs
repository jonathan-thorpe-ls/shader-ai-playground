// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M8), after LinkGraphNodeBase.cs.

using System;
using System.Globalization;
using System.Reflection;
using Sonosthesia.Sound.Engine;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>What a port of sound carries. It has no value to edit: only a wire gives it something.</summary>
    [Serializable]
    public struct Audio
    {
    }

    /// <summary>What a port that is on or off carries.</summary>
    [Serializable]
    public struct Gate
    {
    }

    /// <summary>The colours of a sound graph: one for each kind of wire, one for each group of nodes.</summary>
    [NoAutoStaticsCleanup]
    public static class SoundGraphColours
    {
        public static readonly Color Sound = new Color(0.98f, 0.68f, 0.25f), Value = new Color(0.40f, 0.78f, 0.92f), Gate = new Color(0.62f, 0.87f, 0.42f);

        public static Color Of(PortKind kind) => kind == PortKind.Audio ? Sound : kind == PortKind.Gate ? Gate : Value;

        public static Color Of(string group) => group switch
        {
            SoundNodeCatalogue.Sources => new Color(0.95f, 0.52f, 0.25f),
            SoundNodeCatalogue.Inserts => new Color(0.90f, 0.40f, 0.48f),
            SoundNodeCatalogue.Effects => new Color(0.72f, 0.48f, 0.90f),
            SoundNodeCatalogue.Audio => Sound,
            SoundNodeCatalogue.Notes => Gate,
            SoundNodeCatalogue.Shape => new Color(0.30f, 0.80f, 0.70f),
            SoundNodeCatalogue.Control => Value,
            _ => new Color(0.85f, 0.85f, 0.85f)
        };
    }

    /// <summary>Ports take the colours of <see cref="SoundGraphColours"/>.</summary>
    [DataTypeStyleMapper(typeof(SoundGraphDrawing))]
    public sealed class SoundGraphTypeStyles : DataTypeStyleMapper
    {
        public SoundGraphTypeStyles()
        {
            Register(typeof(Audio), null, SoundGraphColours.Sound);
            Register(typeof(Gate), null, SoundGraphColours.Gate);
            Register(typeof(float), null, SoundGraphColours.Value);
        }
    }

    /// <summary>
    /// A node of the catalogue: its ports and options are those its <see cref="SoundNodeInfo"/>
    /// lists, read each time it is defined, so a class of its own says only which one it is.
    /// </summary>
    [NoAutoStaticsCleanup]
    [Serializable]
    public abstract class SoundCatalogueNode : Node
    {
        /// <summary>The option, in the Inspector, that names the node in messages and in the model.</summary>
        public const string IdOption = "Node Id";
        public const string Stylesheet = "Packages/com.sonosthesia.sound.graph/Editor/SoundGraphNode.uss";

        public abstract string NodeType { get; }

        public SoundNodeInfo Info => SoundNodeCatalogue.TryFind(NodeType, out SoundNodeInfo info) ? info : null;

        /// <summary>The enum that stands for a choice, its values in the catalogue's order.</summary>
        protected virtual Type ChoiceOf(string option) => null;
        public Type ChoiceTypeOf(string option) => ChoiceOf(option);

        public string Id => GetNodeOptionByName(IdOption) is INodeOption o && o.TryGetValue(out string id) ? id ?? "" : "";

        public override void OnEnable()
        {
            base.OnEnable();
            Dress();
        }

        void Dress()
        {
            SoundNodeInfo info = Info;
            if (info == null) return;
            if (Tooltip != info.summary) Tooltip = info.summary;
            Color colour = SoundGraphColours.Of(info.group);
            if (DefaultColor != colour) DefaultColor = colour;
        }

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            Dress();
            SoundNodeInfo info = Info;
            if (info != null)
                foreach (NodeOptionInfo o in info.options) Define(context, o);
            context.AddOption(IdOption, typeof(string)).WithDefaultValue("").Delayed().ShowInInspectorOnly()
                .WithTooltip("What messages and scripts call this node. Empty, it is called by its type, numbered.").Build();
        }

        void Define(IOptionDefinitionContext context, NodeOptionInfo o)
        {
            switch (o.kind)
            {
                case NodeOptionKind.Choice:
                    Type choices = ChoiceOf(o.id);
                    context.AddOption(o.id, choices).WithDisplayName(o.label).WithTooltip(o.summary).WithDefaultValue(Enum.ToObject(choices, (int)o.defaultValue)).Build();
                    break;
                case NodeOptionKind.Toggle:
                    context.AddOption(o.id, typeof(bool)).WithDisplayName(o.label).WithTooltip(o.summary).WithDefaultValue(o.defaultValue >= 0.5f).Build();
                    break;
                case NodeOptionKind.Whole:
                    context.AddOption(o.id, typeof(int)).WithDisplayName(o.label).WithTooltip(o.summary + Range(o.min, o.max, ParamUnit.None)).WithDefaultValue((int)o.defaultValue).Build();
                    break;
                case NodeOptionKind.Number:
                    context.AddOption(o.id, typeof(float)).WithDisplayName(o.label).WithTooltip(o.summary + Range(o.min, o.max, ParamUnit.None)).WithDefaultValue(o.defaultValue).Build();
                    break;
                case NodeOptionKind.Envelope:
                case NodeOptionKind.Steps:
                case NodeOptionKind.Table:
                case NodeOptionKind.Sample:
                    // The node's own view edits it; the Inspector has the text.
                    context.AddOption(o.id, typeof(string)).WithDisplayName(o.label).WithTooltip(o.summary).WithDefaultValue(o.defaultText ?? "").Delayed().ShowInInspectorOnly().Build();
                    break;
                default:
                    context.AddOption(o.id, typeof(string)).WithDisplayName(o.label).WithTooltip(o.summary).WithDefaultValue(o.defaultText ?? "").Delayed().Build();
                    break;
            }
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            SoundNodeInfo info = Info;
            if (info == null) return;
            foreach (NodePortInfo p in info.inputs)
            {
                string label = p.label + Rest(p.rest), tip = Kind(p.kind) + p.summary;
                if (p.kind == PortKind.Control)
                    context.AddInputPort(p.id).WithDataType<float>().WithDefaultValue(p.spec.defaultValue).WithDisplayName(label).WithTooltip(tip + Range(p.spec.min, p.spec.max, p.unit)).Build();
                else context.AddInputPort(p.id).WithDataType(TypeOf(p.kind)).WithDisplayName(label).WithTooltip(tip).Build();
            }
            foreach (NodePortInfo p in info.outputs)
                context.AddOutputPort(p.id).WithDataType(TypeOf(p.kind)).WithDisplayName(p.label).WithTooltip(Kind(p.kind) + p.summary).WithCapacity(PortCapacity.Multi).Build();
        }

        public static Type TypeOf(PortKind kind) => kind == PortKind.Audio ? typeof(Audio) : kind == PortKind.Gate ? typeof(Gate) : typeof(float);

        /// <summary>What an input has with no wire, where its number would mislead.</summary>
        static string Rest(PortRest rest) => rest switch
        {
            PortRest.NotePitch or PortRest.NoteGate => " (note)",
            PortRest.LeftSide => " (= Left)",
            _ => ""
        };

        static string Kind(PortKind kind) => kind == PortKind.Audio ? "Sound. " : kind == PortKind.Gate ? "Gate. " : "Value. ";

        static string Range(float min, float max, ParamUnit unit)
        {
            // The limits that only keep a number finite say nothing.
            if (min <= -100000f && max >= 100000f) return "";
            return "\n" + Text(min) + " to " + Text(max) + (unit == ParamUnit.None ? "" : unit == ParamUnit.Percent ? ", 1 for 100 %" : " " + unit.ToString().ToLowerInvariant());
        }

        static string Text(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>The values of options, whatever their type, as the numbers and texts of a model.</summary>
    [NoAutoStaticsCleanup]
    public static class SoundOptionValues
    {
        static readonly MethodInfo Getter = typeof(INodeOption).GetMethod(nameof(INodeOption.TryGetValue)), Setter = typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));

        public static bool TryRead(INodeOption option, out float value)
        {
            value = 0f;
            Type type = option.DataType;
            if (type == typeof(float)) return option.TryGetValue(out value);
            if (type == typeof(bool))
            {
                bool read = option.TryGetValue(out bool on);
                value = on ? 1f : 0f;
                return read;
            }
            if (type == typeof(int))
            {
                bool read = option.TryGetValue(out int whole);
                value = whole;
                return read;
            }
            if (!type.IsEnum) return false;
            object[] args = { null };
            if (!(bool)Getter.MakeGenericMethod(type).Invoke(option, args)) return false;
            value = Convert.ToInt32(args[0], CultureInfo.InvariantCulture);
            return true;
        }

        public static bool TryWrite(INodeOption option, float value)
        {
            Type type = option.DataType;
            if (type == typeof(float)) return option.TrySetValue(value);
            if (type == typeof(bool)) return option.TrySetValue(value >= 0.5f);
            if (type == typeof(int)) return option.TrySetValue((int)value);
            return type.IsEnum && Enum.IsDefined(type, (int)value) && (bool)Setter.MakeGenericMethod(type).Invoke(option, new[] { Enum.ToObject(type, (int)value) });
        }
    }
}
