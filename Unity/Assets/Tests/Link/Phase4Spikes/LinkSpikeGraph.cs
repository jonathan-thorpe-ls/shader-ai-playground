using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Phase4.Spikes
{
    // Link Phase 4, spikes S2 and S3 (Docs/Link/Done/Phase4-MappingGraphs.md §5.13): a graph type of
    // the spikes' own (plan rule 16), never the one scenes will use, with nodes that stand for
    // what the mapping graph needs: ports made from a schema written in an option, a node of
    // arithmetic, and a node whose curve, gradient and keys are options.

    /// <summary>The spikes' graph type. Its assets are written to a temporary folder and deleted.</summary>
    [Graph(Extension)]
    [Serializable]
    [NoAutoStaticsCleanup]
    public sealed class LinkSpikeGraph : Graph
    {
        public const string Extension = "linkspike";

        /// <summary>Calls of <see cref="OnGraphChanged"/>, so a spike can see that it runs.</summary>
        public static int ChangedCalls;

        public override void OnGraphChanged(GraphLogger logger)
        {
            ChangedCalls++;
            foreach (INode node in GetNodes())
                if (node is LinkSpikeSchemaNode schema && !schema.TryParse(out _, out string error))
                    logger.LogError(error, node);
        }
    }

    /// <summary>The identifier type of a port (a field of type id).</summary>
    [Serializable]
    public struct LinkSpikeId
    {
        public int Value;
    }

    /// <summary>A field written as <c>name:type:mode</c>, as the channel schemas write them.</summary>
    public readonly struct LinkSpikeField
    {
        public readonly string Name;
        public readonly string Type;
        public readonly string Mode;

        public LinkSpikeField(string name, string type, string mode)
        {
            Name = name;
            Type = type;
            Mode = mode;
        }

        public Type DataType => TypeOf(Type);

        public static Type TypeOf(string type) => type switch
        {
            "float" => typeof(float),
            "vector2" => typeof(Vector2),
            "vector3" => typeof(Vector3),
            "colour" or "color" => typeof(Color),
            "quaternion" => typeof(Quaternion),
            "id" => typeof(LinkSpikeId),
            _ => null
        };

        /// <summary>Reads <c>name:type:mode;...</c>; the type defaults to float and the mode to changing.</summary>
        public static bool TryParse(string text, List<LinkSpikeField> fields, out string error)
        {
            fields.Clear();
            error = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            foreach (string raw in text.Split(';'))
            {
                string entry = raw.Trim();
                if (entry.Length == 0) continue;
                string[] parts = entry.Split(':');
                string name = parts[0].Trim();
                string type = parts.Length > 1 ? parts[1].Trim() : "float";
                string mode = parts.Length > 2 ? parts[2].Trim() : "changing";
                if (name.Length == 0 || TypeOf(type) == null)
                {
                    error = $"invalid field '{entry}'";
                    return false;
                }
                fields.Add(new LinkSpikeField(name, type, mode));
            }
            return true;
        }
    }

    /// <summary>What the Source and Destination nodes share: the schema written out in options.</summary>
    [Serializable]
    public abstract class LinkSpikeSchemaNode : Node
    {
        public const string SchemaOption = "Schema";
        public const string FieldsOption = "Fields";

        public string Fields =>
            GetNodeOptionByName(FieldsOption) is INodeOption option && option.TryGetValue(out string text) ? text : string.Empty;

        public bool TryParse(out List<LinkSpikeField> fields, out string error)
        {
            fields = new List<LinkSpikeField>();
            return LinkSpikeField.TryParse(Fields, fields, out error);
        }

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<string>(SchemaOption).WithDefaultValue("empty").Delayed().Build();
            context.AddOption<string>(FieldsOption).WithDefaultValue(string.Empty).Delayed().Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            if (!TryParse(out List<LinkSpikeField> fields, out _)) return;
            foreach (LinkSpikeField field in fields)
                AddPort(context, field);
        }

        protected abstract void AddPort(IPortDefinitionContext context, LinkSpikeField field);
    }

    [Serializable]
    [Node("Link Spike", null, "Source")]
    [UseWithGraph(typeof(LinkSpikeGraph))]
    public sealed class LinkSpikeSourceNode : LinkSpikeSchemaNode
    {
        protected override void AddPort(IPortDefinitionContext context, LinkSpikeField field) =>
            context.AddOutputPort(field.Name).WithDataType(field.DataType).WithCapacity(PortCapacity.Multi).Build();
    }

    [Serializable]
    [Node("Link Spike", null, "Destination")]
    [UseWithGraph(typeof(LinkSpikeGraph))]
    public sealed class LinkSpikeDestinationNode : LinkSpikeSchemaNode
    {
        protected override void AddPort(IPortDefinitionContext context, LinkSpikeField field) =>
            context.AddInputPort(field.Name).WithDataType(field.DataType).Build();
    }

    /// <summary>A node of arithmetic: one float in, one float out, a range as two options.</summary>
    [Serializable]
    [Node("Link Spike", null, "Remap")]
    [UseWithGraph(typeof(LinkSpikeGraph))]
    public sealed class LinkSpikeRemapNode : Node
    {
        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<float>("In Min").WithDefaultValue(0f).Build();
            context.AddOption<float>("In Max").WithDefaultValue(1f).Build();
            context.AddOption<bool>("Clamp").WithDefaultValue(true).Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddInputPort<float>("value").Build();
            context.AddOutputPort<float>("value").Build();
        }
    }

    /// <summary>
    /// A node whose shape is an option (S3): an <see cref="AnimationCurve"/>, a <see cref="Gradient"/>,
    /// and the same curve's keys written as text, the fallback the plan names.
    /// </summary>
    [Serializable]
    [Node("Link Spike", null, "Curve")]
    [UseWithGraph(typeof(LinkSpikeGraph))]
    public sealed class LinkSpikeCurveNode : Node
    {
        public const string CurveOption = "Curve";
        public const string GradientOption = "Gradient";
        public const string KeysOption = "Keys";

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<AnimationCurve>(CurveOption).WithDefaultValue(AnimationCurve.Linear(0, 0, 1, 1)).Build();
            context.AddOption<Gradient>(GradientOption).WithDefaultValue(new Gradient()).Build();
            context.AddOption<string>(KeysOption).WithDefaultValue(LinkSpikeKeys.Write(AnimationCurve.Linear(0, 0, 1, 1)))
                .ShowInInspectorOnly().Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddInputPort<float>("value").Build();
            context.AddOutputPort<float>("value").Build();
        }

        public string Keys =>
            GetNodeOptionByName(KeysOption) is INodeOption option && option.TryGetValue(out string text) ? text : string.Empty;
    }

    /// <summary>A curve's keys as text, <c>time,value,inTangent,outTangent;...</c>, invariant culture.</summary>
    public static class LinkSpikeKeys
    {
        public static string Write(AnimationCurve curve)
        {
            System.Text.StringBuilder text = new();
            foreach (Keyframe key in curve.keys)
            {
                if (text.Length > 0) text.Append(';');
                text.Append(string.Join(",",
                    key.time.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    key.value.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    key.inTangent.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    key.outTangent.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            }
            return text.ToString();
        }

        public static AnimationCurve Read(string text)
        {
            List<Keyframe> keys = new();
            if (!string.IsNullOrWhiteSpace(text))
                foreach (string entry in text.Split(';'))
                {
                    string[] parts = entry.Split(',');
                    float F(int i) => float.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
                    keys.Add(new Keyframe(F(0), F(1), F(2), F(3)));
                }
            return new AnimationCurve(keys.ToArray());
        }
    }
}
