using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    // One node class per operation. Ports and named parameters come from
    // ControlOpSignatures; classes only choose a menu entry, default type and
    // option types, and build tail data (constants, colours, curves).

    // ---- Constants ------------------------------------------------------------

    [Serializable]
    public abstract class ConstantNodeBase : ControlOpNode
    {
        public const string ValueOption = "Value";
        public override ControlOpcode Opcode => ControlOpcode.Constant;
        protected override bool HasTypeOption => false;
        protected override bool IsParameterOption(string parameter) => false;
    }

    [Serializable, Node("Signals/Constants", null, "Float Constant"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FloatConstantNode : ConstantNodeBase
    {
        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<float>(ValueOption).WithDefaultValue(0f).WithTooltip(OptionTooltip(ValueOption)).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            parameters = new[] { ReadOption(ValueOption, 0f) };
            return true;
        }
    }

    [Serializable, Node("Signals/Constants", null, "Vector2 Constant"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Vector2ConstantNode : ConstantNodeBase
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector2;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<Vector2>(ValueOption).WithDefaultValue(Vector2.zero).WithTooltip(OptionTooltip(ValueOption)).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            Vector2 value = ReadOption(ValueOption, Vector2.zero);
            parameters = new[] { value.x, value.y };
            return true;
        }
    }

    [Serializable, Node("Signals/Constants", null, "Vector3 Constant"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class Vector3ConstantNode : ConstantNodeBase
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector3;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<Vector3>(ValueOption).WithDefaultValue(Vector3.zero).WithTooltip(OptionTooltip(ValueOption)).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            Vector3 value = ReadOption(ValueOption, Vector3.zero);
            parameters = new[] { value.x, value.y, value.z };
            return true;
        }
    }

    [Serializable, Node("Signals/Constants", null, "Rotation Constant"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RotationConstantNode : ConstantNodeBase
    {
        public const string EulerOption = "Euler";
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Quaternion;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<Vector3>(EulerOption).WithDefaultValue(Vector3.zero).WithTooltip(OptionTooltip(EulerOption)).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            Quaternion value = Quaternion.Euler(ReadOption(EulerOption, Vector3.zero));
            parameters = new[] { value.x, value.y, value.z, value.w };
            return true;
        }
    }

    [Serializable, Node("Signals/Constants", null, "Color Constant"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ColorConstantNode : ConstantNodeBase
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Color;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<Color>(ValueOption).WithDefaultValue(Color.white).WithTooltip(OptionTooltip(ValueOption)).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            Color value = ReadOption(ValueOption, Color.white);
            parameters = new[] { value.r, value.g, value.b, value.a };
            return true;
        }
    }

    // ---- Width-generic math ---------------------------------------------------

    [Serializable, Node("Signals/Math", null, "Add"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class AddNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Add; }

    [Serializable, Node("Signals/Math", null, "Subtract"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SubtractNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Subtract; }

    [Serializable, Node("Signals/Math", null, "Multiply"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MultiplyNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Multiply; }

    [Serializable, Node("Signals/Math", null, "Divide"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DivideNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Divide; }

    [Serializable, Node("Signals/Math", null, "Scale"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ScaleNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Scale; }

    [Serializable, Node("Signals/Math", null, "Minimum"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MinNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Min; }

    [Serializable, Node("Signals/Math", null, "Maximum"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MaxNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Max; }

    [Serializable, Node("Signals/Math", null, "Clamp"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ClampNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Clamp; }

    [Serializable, Node("Signals/Math", null, "Remap"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RemapNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Remap; }

    [Serializable, Node("Signals/Math", null, "Lerp"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LerpNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Lerp; }

    [Serializable, Node("Signals/Math", null, "Select"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SelectNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Select; }

    [Serializable, Node("Signals/Routing", null, "Select N"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SelectNNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.SelectN; }

    [Serializable, Node("Signals/Routing", null, "Switch N"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SwitchNNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.SwitchN;
        protected override Type ParameterOptionType(string parameter) => parameter == "Rest" ? typeof(ControlSwitchRest) : typeof(float);
    }

    [Serializable, Node("Signals/Math", null, "Split"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SplitNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Split;
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector3;
    }

    [Serializable, Node("Signals/Math", null, "Compose"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ComposeNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Compose;
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector3;
    }

    // ---- Filters (stateful) -----------------------------------------------------

    [Serializable, Node("Signals/Filters", null, "Smooth"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SmoothNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Smooth; }

    [Serializable, Node("Signals/Filters", null, "Attack Release"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class AttackReleaseNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.AttackRelease; }

    [Serializable, Node("Signals/Filters", null, "Slew"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SlewNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Slew; }

    [Serializable, Node("Signals/Filters", null, "Delay"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DelayNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Delay; }

    [Serializable, Node("Signals/Filters", null, "Threshold"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ThresholdNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Threshold;
        protected override bool HasTypeOption => false;
    }

    // ---- Float ------------------------------------------------------------------

    [Serializable]
    public abstract class FloatOpNode : ControlOpNode
    {
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Float", null, "Smoothstep"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SmoothstepNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Smoothstep; }

    [Serializable, Node("Signals/Float", null, "Invert"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class InvertNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Invert; }

    [Serializable, Node("Signals/Float", null, "Abs"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class AbsNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Abs; }

    [Serializable, Node("Signals/Float", null, "Power"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PowNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Pow; }

    [Serializable, Node("Signals/Float", null, "Sin"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SinNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Sin; }

    [Serializable, Node("Signals/Float", null, "Cos"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class CosNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Cos; }

    [Serializable, Node("Signals/Float", null, "Fract"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FractNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Fract; }

    [Serializable, Node("Signals/Float", null, "Floor"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FloorNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Floor; }

    [Serializable, Node("Signals/Float", null, "Modulo"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ModuloNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Modulo; }

    [Serializable, Node("Signals/Float", null, "Quantise"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class QuantiseNode : FloatOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Quantise;
        protected override Type ParameterOptionType(string parameter) => typeof(ControlQuantiseMode);
    }

    // ---- Shaping (values from timing inputs; exact under scrubbing) ---------------

    [Serializable]
    public abstract class ShapingOpNode : FloatOpNode
    {
        protected override Type ParameterOptionType(string parameter) => parameter switch
        {
            "Curve" or "Rise" or "Fall" => typeof(ControlEaseCurve),
            "Direction" => typeof(ControlEaseDirection),
            _ => typeof(float)
        };
    }

    [Serializable, Node("Signals/Shaping", null, "Ease"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class EaseNode : ShapingOpNode { public override ControlOpcode Opcode => ControlOpcode.Ease; }

    [Serializable, Node("Signals/Shaping", null, "Ramp To"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RampToNode : ShapingOpNode { public override ControlOpcode Opcode => ControlOpcode.RampTo; }

    [Serializable, Node("Signals/Shaping", null, "Ramp From"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RampFromNode : ShapingOpNode { public override ControlOpcode Opcode => ControlOpcode.RampFrom; }

    [Serializable, Node("Signals/Shaping", null, "Pulse Shape"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PulseShapeNode : ShapingOpNode { public override ControlOpcode Opcode => ControlOpcode.PulseShape; }

    [Serializable, Node("Signals/Shaping", null, "Phase"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PhaseNode : ShapingOpNode { public override ControlOpcode Opcode => ControlOpcode.Phase; }

    /// <summary>A curve asset sampled at import, read between In Min and In Max.</summary>
    [Serializable, Node("Signals/Shaping", null, "Curve"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class CurveNode : FloatOpNode
    {
        public const int CurveSampleCount = 64;
        public const string ShapeOption = "Shape";

        public override ControlOpcode Opcode => ControlOpcode.Curve;
        protected override bool IsParameterOption(string parameter) => false;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<PulseEnvelopeShape>(ShapeOption).WithDefaultValue(null).WithTooltip(OptionTooltip(ShapeOption)).Build();

        public PulseEnvelopeShape Shape => ReadOption<PulseEnvelopeShape>(ShapeOption, null);

        public override IEnumerable<UnityEngine.Object> Dependencies
        {
            get
            {
                PulseEnvelopeShape shape = Shape;
                if (shape)
                    yield return shape;
            }
        }

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            PulseEnvelopeShape shape = Shape;
            if (!shape || shape.Curve == null || shape.Curve.length == 0)
            {
                errors.Add("Curve needs a Pulse Envelope Shape asset.");
                parameters = null;
                return false;
            }
            parameters = new float[1 + CurveSampleCount];
            parameters[0] = CurveSampleCount;
            for (int index = 0; index < CurveSampleCount; index++)
            {
                float sample = shape.Curve.Evaluate((float)index / (CurveSampleCount - 1));
                parameters[1 + index] = float.IsFinite(sample) ? sample : 0f;
            }
            return true;
        }
    }

    // ---- Vector -------------------------------------------------------------------

    [Serializable]
    public abstract class VectorOpNode : ControlOpNode
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector3;
        protected override Type ParameterOptionType(string parameter) =>
            parameter == "Degrees" ? typeof(bool) : parameter == "Octaves" || parameter == "Seed" ? typeof(int) : typeof(float);
    }

    [Serializable, Node("Signals/Vector", null, "Normalize"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class NormalizeNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.Normalize; }

    [Serializable, Node("Signals/Vector", null, "Length"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LengthNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.Length; }

    [Serializable, Node("Signals/Vector", null, "Dot"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DotNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.Dot; }

    [Serializable, Node("Signals/Vector", null, "Cross"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class CrossNode : VectorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Cross;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Vector", null, "Polar"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PolarNode : VectorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Polar;
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Vector2;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Vector", null, "Cylindrical"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class CylindricalNode : VectorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Cylindrical;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Vector", null, "Spherical"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SphericalNode : VectorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Spherical;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Vector", null, "Direction With Length"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DirectionWithLengthNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.DirectionWithLength; }

    [Serializable, Node("Signals/Vector", null, "Oscillator"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class OscillatorNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.Oscillator; }

    [Serializable, Node("Signals/Vector", null, "Brownian"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class BrownianNode : VectorOpNode { public override ControlOpcode Opcode => ControlOpcode.Brownian; }

    // ---- Rotation -------------------------------------------------------------------

    [Serializable]
    public abstract class RotationOpNode : ControlOpNode
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Quaternion;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Rotation", null, "From Euler"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FromEulerNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.FromEuler; }

    [Serializable, Node("Signals/Rotation", null, "To Euler"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ToEulerNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.ToEuler; }

    [Serializable, Node("Signals/Rotation", null, "Axis Angle"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class AxisAngleNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.AxisAngle; }

    [Serializable, Node("Signals/Rotation", null, "Look Rotation"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class LookRotationNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.LookRotation; }

    [Serializable, Node("Signals/Rotation", null, "Rotation Multiply"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RotationMultiplyNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.RotationMultiply; }

    [Serializable, Node("Signals/Rotation", null, "Inverse"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class InverseNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.Inverse; }

    [Serializable, Node("Signals/Rotation", null, "Slerp"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SlerpNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.Slerp; }

    [Serializable, Node("Signals/Rotation", null, "Rotate Vector"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RotateNode : RotationOpNode { public override ControlOpcode Opcode => ControlOpcode.Rotate; }

    // ---- Colour ---------------------------------------------------------------------

    [Serializable]
    public abstract class ColorOpNode : ControlOpNode
    {
        protected override ControlValueTypeOption DefaultType => ControlValueTypeOption.Color;
        protected override bool HasTypeOption => false;
    }

    [Serializable, Node("Signals/Color", null, "From HSV"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FromHsvNode : ColorOpNode { public override ControlOpcode Opcode => ControlOpcode.FromHsv; }

    [Serializable, Node("Signals/Color", null, "To HSV"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ToHsvNode : ColorOpNode { public override ControlOpcode Opcode => ControlOpcode.ToHsv; }

    [Serializable, Node("Signals/Color", null, "Multiply Scalar"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MultiplyScalarNode : ColorOpNode { public override ControlOpcode Opcode => ControlOpcode.MultiplyScalar; }

    [Serializable, Node("Signals/Color", null, "Gradient"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class GradientNode : ColorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Gradient;
        protected override bool IsParameterOption(string parameter) => parameter == "Wrap";
        protected override Type ParameterOptionType(string parameter) => typeof(ControlGradientWrap);

        protected override void DefineExtraOptions(IOptionDefinitionContext context)
        {
            context.AddOption<Color>("Start").WithDefaultValue(Color.black).WithTooltip(OptionTooltip("Start")).Build();
            context.AddOption<Color>("End").WithDefaultValue(Color.white).WithTooltip(OptionTooltip("End")).Build();
        }

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            TryReadNumber("Wrap", out float wrap);
            Color start = ReadOption("Start", Color.black);
            Color end = ReadOption("End", Color.white);
            parameters = new[] { wrap, 2f, 0f, start.r, start.g, start.b, start.a, 1f, end.r, end.g, end.b, end.a };
            return true;
        }
    }

    [Serializable, Node("Signals/Color", null, "Palette"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PaletteNode : ColorOpNode
    {
        private static readonly Color[] Defaults = { Color.black, Color.red, Color.blue, Color.white };

        public override ControlOpcode Opcode => ControlOpcode.Palette;
        protected override bool IsParameterOption(string parameter) => false;

        protected override void DefineExtraOptions(IOptionDefinitionContext context)
        {
            for (int index = 0; index < Defaults.Length; index++)
                context.AddOption<Color>($"Color {index}").WithDefaultValue(Defaults[index])
                    .WithTooltip(OptionTooltip($"Color {index}")).Build();
        }

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            parameters = new float[1 + Defaults.Length * 4];
            parameters[0] = Defaults.Length;
            for (int index = 0; index < Defaults.Length; index++)
            {
                Color color = ReadOption($"Color {index}", Defaults[index]);
                parameters[1 + index * 4] = color.r;
                parameters[2 + index * 4] = color.g;
                parameters[3 + index * 4] = color.b;
                parameters[4 + index * 4] = color.a;
            }
            return true;
        }
    }

    [Serializable, Node("Signals/Color", null, "Tint"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class TintNode : ColorOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Tint;
        protected override bool IsParameterOption(string parameter) => false;

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<Color>("Tint").WithDefaultValue(Color.white).WithTooltip(OptionTooltip("Tint")).Build();

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            Color tint = ReadOption("Tint", Color.white);
            parameters = new[] { tint.r, tint.g, tint.b, tint.a };
            return true;
        }
    }

    // ---- Kind conversion --------------------------------------------------------------

    [Serializable, Node("Signals/Conversion", null, "Threshold Crossing"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ThresholdCrossingNode : FloatOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.ThresholdCrossing;
        protected override Type ParameterOptionType(string parameter) =>
            parameter == "Edge" ? typeof(ControlEdge) : parameter == "Payload" ? typeof(ControlCrossingPayload) : typeof(float);
    }

    [Serializable, Node("Signals/Conversion", null, "Change"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ChangeNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Change; }

    [Serializable, Node("Signals/Conversion", null, "Peak Pick"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class PeakPickNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.PeakPick; }

    [Serializable, Node("Signals/Conversion", null, "Clock"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ClockNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Clock; }

    [Serializable, Node("Signals/Conversion", null, "Sample And Hold"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class SampleAndHoldNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.SampleAndHold; }

    [Serializable, Node("Signals/Conversion", null, "Hold Payload"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class HoldNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Hold; }

    [Serializable, Node("Signals/Conversion", null, "Decay"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DecayNode : FloatOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Decay;
        protected override Type ParameterOptionType(string parameter) => parameter == "Mode" ? typeof(ControlDecayMode) : typeof(float);
    }

    [Serializable, Node("Signals/Conversion", null, "Counter"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class CounterNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Counter;
        protected override Type ParameterOptionType(string parameter) => typeof(int);
    }

    [Serializable, Node("Signals/Conversion", null, "Toggle"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ToggleNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Toggle; }

    [Serializable, Node("Signals/Conversion", null, "Gate"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class GateNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Gate; }

    [Serializable, Node("Signals/Conversion", null, "Rate"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class RateNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Rate; }

    [Serializable, Node("Signals/Conversion", null, "Envelope"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class EnvelopeNode : FloatOpNode
    {
        public const int CurveSampleCount = 64;
        public const string ShapeOption = "Shape";

        public override ControlOpcode Opcode => ControlOpcode.Envelope;
        protected override bool IsParameterOption(string parameter) => parameter != "Sample Count";

        protected override Type ParameterOptionType(string parameter) => parameter switch
        {
            "Mode" => typeof(ControlEnvelopeMode),
            "Overlap" => typeof(ControlEnvelopeOverlap),
            "Scale" => typeof(ControlEnvelopeScale),
            "Voices" => typeof(int),
            _ => typeof(float)
        };

        protected override void DefineExtraOptions(IOptionDefinitionContext context) =>
            context.AddOption<PulseEnvelopeShape>(ShapeOption).WithDefaultValue(null).WithTooltip(OptionTooltip(ShapeOption)).Build();

        public PulseEnvelopeShape Shape => ReadOption<PulseEnvelopeShape>(ShapeOption, null);

        public override IEnumerable<UnityEngine.Object> Dependencies
        {
            get
            {
                PulseEnvelopeShape shape = Shape;
                if (shape)
                    yield return shape;
            }
        }

        public override bool BuildParameters(ControlOpSignature signature, List<string> errors, out float[] parameters)
        {
            base.BuildParameters(signature, errors, out float[] fixedParameters);
            fixedParameters[ControlOpSignatures.EnvelopeSampleCount] = 0f;
            if ((int)fixedParameters[ControlOpSignatures.EnvelopeMode] != (int)ControlEnvelopeMode.CustomCurve)
            {
                parameters = fixedParameters;
                return true;
            }

            PulseEnvelopeShape shape = Shape;
            if (!shape || shape.Curve == null || shape.Curve.length == 0)
            {
                errors.Add("Custom curve mode needs a Pulse Envelope Shape.");
                parameters = null;
                return false;
            }
            parameters = new float[ControlOpSignatures.EnvelopeFixedCount + CurveSampleCount];
            Array.Copy(fixedParameters, parameters, ControlOpSignatures.EnvelopeFixedCount);
            parameters[ControlOpSignatures.EnvelopeSampleCount] = CurveSampleCount;
            for (int index = 0; index < CurveSampleCount; index++)
                parameters[ControlOpSignatures.EnvelopeFixedCount + index] =
                    shape.Curve.Evaluate((float)index / (CurveSampleCount - 1));
            return true;
        }
    }

    /// <summary>Events on a grid of a position signal: sixteenths of a beat position, every two bars.</summary>
    [Serializable, Node("Signals/Conversion", null, "Grid Trigger"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class GridTriggerNode : FloatOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.GridTrigger;
        protected override Type ParameterOptionType(string parameter) => typeof(int);
    }

    // ---- Event to event ------------------------------------------------------------------

    [Serializable, Node("Signals/Events", null, "Event Gate"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class EventGateNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.EventGate; }

    [Serializable, Node("Signals/Events", null, "Merge"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MergeNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.Merge; }

    [Serializable, Node("Signals/Events", null, "Filter"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class FilterNode : FloatOpNode { public override ControlOpcode Opcode => ControlOpcode.Filter; }

    [Serializable, Node("Signals/Events", null, "Every Nth"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class EveryNthNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.EveryNth;
        protected override Type ParameterOptionType(string parameter) => typeof(int);
    }

    [Serializable, Node("Signals/Events", null, "Probability"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class ProbabilityNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Probability;
        protected override Type ParameterOptionType(string parameter) => parameter == "Seed" ? typeof(int) : typeof(float);
    }

    [Serializable, Node("Signals/Events", null, "Delay Events"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DelayEventsNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.DelayEvents;
        protected override Type ParameterOptionType(string parameter) => parameter == "Capacity" ? typeof(int) : typeof(float);
    }

    [Serializable, Node("Signals/Events", null, "Map Payload"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class MapPayloadNode : ControlOpNode { public override ControlOpcode Opcode => ControlOpcode.MapPayload; }

    [Serializable, Node("Signals/Events", null, "Dispatch"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class DispatchNode : ControlOpNode
    {
        public override ControlOpcode Opcode => ControlOpcode.Dispatch;
        protected override Type ParameterOptionType(string parameter) =>
            parameter == "Mode" ? typeof(ControlDispatchMode) : typeof(int);
    }
}
