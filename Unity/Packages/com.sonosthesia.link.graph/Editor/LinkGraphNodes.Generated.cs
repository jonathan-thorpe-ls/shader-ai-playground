// Written by Tools~/write_catalogue.py from Link/Specs/GraphNodes.json. Do not edit by hand.
using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>The eases of the catalogue (Graphs.md §8.2), as an option of a node.</summary>
    public enum LinkEaseChoice
    {
        linear,
        inQuad,
        outQuad,
        inOutQuad,
        inCubic,
        outCubic,
        inOutCubic
    }

    [Serializable]
    [Node("Input", null, "Source")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSourceNode : LinkSchemaNode
    {
        public const string Kind = "source";
        public override string NodeType => Kind;
    }

    [Serializable]
    [Node("Input", null, "Stream")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkStreamNode : LinkCatalogueNode
    {
        public const string Kind = "stream";
        public override string NodeType => Kind;
    }

    /// <summary>The types a Constant node may take.</summary>
    public enum LinkConstantType
    {
        @float,
        vector2,
        vector3,
        colour,
        quaternion,
        id
    }

    [Serializable]
    [Node("Input", null, "Constant")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkConstantNode : LinkCatalogueNode
    {
        public const string Kind = "constant";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkConstantType), _ => null };
    }

    [Serializable]
    [Node("Output", null, "Destination")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkDestinationNode : LinkSchemaNode
    {
        public const string Kind = "destination";
        public override string NodeType => Kind;
    }

    /// <summary>The types a Add node may take.</summary>
    public enum LinkAddType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Add")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkAddNode : LinkCatalogueNode
    {
        public const string Kind = "add";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkAddType), _ => null };
    }

    /// <summary>The types a Subtract node may take.</summary>
    public enum LinkSubtractType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Subtract")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSubtractNode : LinkCatalogueNode
    {
        public const string Kind = "subtract";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkSubtractType), _ => null };
    }

    /// <summary>The types a Multiply node may take.</summary>
    public enum LinkMultiplyType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Multiply")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkMultiplyNode : LinkCatalogueNode
    {
        public const string Kind = "multiply";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkMultiplyType), _ => null };
    }

    /// <summary>The types a Divide node may take.</summary>
    public enum LinkDivideType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Divide")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkDivideNode : LinkCatalogueNode
    {
        public const string Kind = "divide";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkDivideType), _ => null };
    }

    /// <summary>The types a Min node may take.</summary>
    public enum LinkMinType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Min")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkMinNode : LinkCatalogueNode
    {
        public const string Kind = "min";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkMinType), _ => null };
    }

    /// <summary>The types a Max node may take.</summary>
    public enum LinkMaxType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Max")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkMaxNode : LinkCatalogueNode
    {
        public const string Kind = "max";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkMaxType), _ => null };
    }

    /// <summary>The types a Negate node may take.</summary>
    public enum LinkNegateType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Negate")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkNegateNode : LinkCatalogueNode
    {
        public const string Kind = "negate";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkNegateType), _ => null };
    }

    /// <summary>The types a Abs node may take.</summary>
    public enum LinkAbsType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Abs")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkAbsNode : LinkCatalogueNode
    {
        public const string Kind = "abs";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkAbsType), _ => null };
    }

    [Serializable]
    [Node("Math", null, "Power")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkPowerNode : LinkCatalogueNode
    {
        public const string Kind = "power";
        public override string NodeType => Kind;
    }

    [Serializable]
    [Node("Math", null, "Clamp")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkClampNode : LinkCatalogueNode
    {
        public const string Kind = "clamp";
        public override string NodeType => Kind;
    }

    /// <summary>The types a Mix node may take.</summary>
    public enum LinkMixType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Mix")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkMixNode : LinkCatalogueNode
    {
        public const string Kind = "mix";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkMixType), _ => null };
    }

    /// <summary>The types a Select node may take.</summary>
    public enum LinkSelectType
    {
        @float,
        vector2,
        vector3,
        colour,
        quaternion,
        id
    }

    [Serializable]
    [Node("Math", null, "Select")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSelectNode : LinkCatalogueNode
    {
        public const string Kind = "select";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkSelectType), _ => null };
    }

    /// <summary>The types a Scale node may take.</summary>
    public enum LinkScaleType
    {
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Math", null, "Scale")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkScaleNode : LinkCatalogueNode
    {
        public const string Kind = "scale";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkScaleType), _ => null };
    }

    [Serializable]
    [Node("Shape", null, "Remap")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkRemapNode : LinkCatalogueNode
    {
        public const string Kind = "remap";
        public override string NodeType => Kind;
    }

    /// <summary>The values of the option shape of a Curve node.</summary>
    public enum LinkCurveShape
    {
        keys,
        linear,
        power,
        smoothstep,
        steps
    }

    [Serializable]
    [Node("Shape", null, "Curve")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkCurveNode : LinkCatalogueNode
    {
        public const string Kind = "curve";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "shape" => typeof(LinkCurveShape), _ => null };
    }

    /// <summary>The values of the option mode of a Quantise node.</summary>
    public enum LinkQuantiseMode
    {
        size,
        scale
    }

    [Serializable]
    [Node("Shape", null, "Quantise")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkQuantiseNode : LinkCatalogueNode
    {
        public const string Kind = "quantise";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "mode" => typeof(LinkQuantiseMode), _ => null };
    }

    /// <summary>The values of the option op of a Modulate node.</summary>
    public enum LinkModulateOp
    {
        multiply,
        add,
        max,
        min
    }

    [Serializable]
    [Node("Shape", null, "Modulate")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkModulateNode : LinkCatalogueNode
    {
        public const string Kind = "modulate";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "op" => typeof(LinkModulateOp), _ => null };
    }

    [Serializable]
    [Node("Shape", null, "Gradient")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkGradientNode : LinkCatalogueNode
    {
        public const string Kind = "gradient";
        public override string NodeType => Kind;
    }

    /// <summary>The types a Split node may take.</summary>
    public enum LinkSplitType
    {
        vector2,
        vector3,
        colour,
        quaternion
    }

    [Serializable]
    [Node("Vectors", null, "Split")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSplitNode : LinkCatalogueNode
    {
        public const string Kind = "split";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkSplitType), _ => null };
    }

    /// <summary>The types a Combine node may take.</summary>
    public enum LinkCombineType
    {
        vector2,
        vector3,
        colour,
        quaternion
    }

    [Serializable]
    [Node("Vectors", null, "Combine")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkCombineNode : LinkCatalogueNode
    {
        public const string Kind = "combine";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkCombineType), _ => null };
    }

    /// <summary>The types a Length node may take.</summary>
    public enum LinkLengthType
    {
        vector2,
        vector3
    }

    [Serializable]
    [Node("Vectors", null, "Length")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkLengthNode : LinkCatalogueNode
    {
        public const string Kind = "length";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkLengthType), _ => null };
    }

    [Serializable]
    [Node("Vectors", null, "HSV")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkHsvNode : LinkCatalogueNode
    {
        public const string Kind = "hsv";
        public override string NodeType => Kind;
    }

    [Serializable]
    [Node("Vectors", null, "To Float")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkToFloatNode : LinkCatalogueNode
    {
        public const string Kind = "toFloat";
        public override string NodeType => Kind;
    }

    [Serializable]
    [Node("Vectors", null, "To Id")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkToIdNode : LinkCatalogueNode
    {
        public const string Kind = "toId";
        public override string NodeType => Kind;
    }

    /// <summary>The types a Latch node may take.</summary>
    public enum LinkLatchType
    {
        @float,
        vector2,
        vector3,
        colour,
        quaternion,
        id
    }

    /// <summary>The values of the option at of a Latch node.</summary>
    public enum LinkLatchAt
    {
        begin,
        end
    }

    [Serializable]
    [Node("Time", null, "Latch")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkLatchNode : LinkCatalogueNode
    {
        public const string Kind = "latch";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkLatchType), "at" => typeof(LinkLatchAt), _ => null };
    }

    /// <summary>The types a Change node may take.</summary>
    public enum LinkChangeType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    /// <summary>The values of the option mode of a Change node.</summary>
    public enum LinkChangeMode
    {
        difference,
        ratio
    }

    [Serializable]
    [Node("Time", null, "Change")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkChangeNode : LinkCatalogueNode
    {
        public const string Kind = "change";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkChangeType), "mode" => typeof(LinkChangeMode), _ => null };
    }

    /// <summary>The types a Smooth node may take.</summary>
    public enum LinkSmoothType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Time", null, "Smooth")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSmoothNode : LinkCatalogueNode
    {
        public const string Kind = "smooth";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkSmoothType), _ => null };
    }

    /// <summary>The types a One Euro node may take.</summary>
    public enum LinkOneEuroType
    {
        @float,
        vector2,
        vector3,
        colour
    }

    [Serializable]
    [Node("Time", null, "One Euro")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkOneEuroNode : LinkCatalogueNode
    {
        public const string Kind = "oneEuro";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "type" => typeof(LinkOneEuroType), _ => null };
    }

    [Serializable]
    [Node("Time", null, "Slew")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSlewNode : LinkCatalogueNode
    {
        public const string Kind = "slew";
        public override string NodeType => Kind;
    }

    [Serializable]
    [Node("Time", null, "Speed")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkSpeedNode : LinkCatalogueNode
    {
        public const string Kind = "speed";
        public override string NodeType => Kind;
    }

    /// <summary>The values of the option mode of a Envelope node.</summary>
    public enum LinkEnvelopeMode
    {
        stages,
        keys
    }

    /// <summary>The values of the option op of a Envelope node.</summary>
    public enum LinkEnvelopeOp
    {
        multiply,
        add,
        max,
        min
    }

    [Serializable]
    [Node("Envelopes", null, "Envelope")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkEnvelopeNode : LinkCatalogueNode
    {
        public const string Kind = "envelope";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "mode" => typeof(LinkEnvelopeMode), "attackEase" => typeof(LinkEaseChoice), "decayEase" => typeof(LinkEaseChoice), "releaseEase" => typeof(LinkEaseChoice), "op" => typeof(LinkEnvelopeOp), _ => null };
    }

    /// <summary>The values of the option op of a Tracked Envelope node.</summary>
    public enum LinkTrackedEnvelopeOp
    {
        multiply,
        add,
        max,
        min
    }

    [Serializable]
    [Node("Envelopes", null, "Tracked Envelope")]
    [UseWithGraph(typeof(LinkMappingGraph))]
    public sealed class LinkTrackedEnvelopeNode : LinkCatalogueNode
    {
        public const string Kind = "trackedEnvelope";
        public override string NodeType => Kind;
        protected override Type ChoiceOf(string option) => option switch { "attackEase" => typeof(LinkEaseChoice), "decayEase" => typeof(LinkEaseChoice), "releaseEase" => typeof(LinkEaseChoice), "op" => typeof(LinkTrackedEnvelopeOp), _ => null };
    }

    /// <summary>The node class of each type of the catalogue.</summary>
    [NoAutoStaticsCleanup]
    public static class LinkGraphNodeClasses
    {
        public static readonly IReadOnlyDictionary<string, Type> ByType = new Dictionary<string, Type>
        {
            { "source", typeof(LinkSourceNode) },
            { "stream", typeof(LinkStreamNode) },
            { "constant", typeof(LinkConstantNode) },
            { "destination", typeof(LinkDestinationNode) },
            { "add", typeof(LinkAddNode) },
            { "subtract", typeof(LinkSubtractNode) },
            { "multiply", typeof(LinkMultiplyNode) },
            { "divide", typeof(LinkDivideNode) },
            { "min", typeof(LinkMinNode) },
            { "max", typeof(LinkMaxNode) },
            { "negate", typeof(LinkNegateNode) },
            { "abs", typeof(LinkAbsNode) },
            { "power", typeof(LinkPowerNode) },
            { "clamp", typeof(LinkClampNode) },
            { "mix", typeof(LinkMixNode) },
            { "select", typeof(LinkSelectNode) },
            { "scale", typeof(LinkScaleNode) },
            { "remap", typeof(LinkRemapNode) },
            { "curve", typeof(LinkCurveNode) },
            { "quantise", typeof(LinkQuantiseNode) },
            { "modulate", typeof(LinkModulateNode) },
            { "gradient", typeof(LinkGradientNode) },
            { "split", typeof(LinkSplitNode) },
            { "combine", typeof(LinkCombineNode) },
            { "length", typeof(LinkLengthNode) },
            { "hsv", typeof(LinkHsvNode) },
            { "toFloat", typeof(LinkToFloatNode) },
            { "toId", typeof(LinkToIdNode) },
            { "latch", typeof(LinkLatchNode) },
            { "change", typeof(LinkChangeNode) },
            { "smooth", typeof(LinkSmoothNode) },
            { "oneEuro", typeof(LinkOneEuroNode) },
            { "slew", typeof(LinkSlewNode) },
            { "speed", typeof(LinkSpeedNode) },
            { "envelope", typeof(LinkEnvelopeNode) },
            { "trackedEnvelope", typeof(LinkTrackedEnvelopeNode) },
        };
    }
}
