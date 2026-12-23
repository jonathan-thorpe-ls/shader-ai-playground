using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>One input or output of an operation.</summary>
    public sealed class ControlPortSpec
    {
        public ControlPortSpec(string name, ControlSignalKind kind, int valueType, bool required, float[] defaultValue)
        {
            Name = name;
            Kind = kind;
            ValueType = valueType;
            Required = required;
            Default = defaultValue;
        }

        public string Name { get; }
        public ControlSignalKind Kind { get; }
        public int ValueType { get; }
        /// <summary>Must be connected. Optional continuous inputs use <see cref="Default"/>; optional event inputs are empty.</summary>
        public bool Required { get; }
        /// <summary>Default value of an unconnected continuous input; null means the value type default.</summary>
        public float[] Default { get; }
        public int Width => ControlValueTypes.Width(ValueType);
    }

    /// <summary>
    /// A named parameter in an operation's constant block. The block holds
    /// floats; <see cref="Type"/> says what the number stands for, and is
    /// the type of the node option of the same name.
    /// </summary>
    public readonly struct ControlParameterSpec
    {
        public readonly string Name;
        public readonly float Default;
        /// <summary>float, int, bool or an enum.</summary>
        public readonly Type Type;

        public ControlParameterSpec(string name, float defaultValue, Type type)
        {
            Name = name;
            Default = defaultValue;
            Type = type;
        }

        /// <summary>The default as a value of <see cref="Type"/>.</summary>
        public object TypedDefault
        {
            get
            {
                if (Type == typeof(int)) return (int)Default;
                if (Type == typeof(bool)) return Default != 0f;
                if (Type.IsEnum) return Enum.ToObject(Type, (int)Default);
                return Default;
            }
        }

        /// <summary>False for a number that is no value of the parameter's enum.</summary>
        public bool Accepts(float value)
        {
            if (!Type.IsEnum)
                return true;
            int number = (int)value;
            object member = Enum.ToObject(Type, number);
            return number == value && Convert.ToInt32(member) == number && Enum.IsDefined(Type, member);
        }
    }

    /// <summary>
    /// The resolved shape of one operation for a value type and port count:
    /// ports, parameters and state. Op factories in
    /// <see cref="ControlOpSignatures"/> are the single source of truth used
    /// by the compiler, the executor's tests and the editor nodes.
    /// </summary>
    public sealed class ControlOpSignature
    {
        internal ControlOpSignature(ControlOpcode opcode, int valueType, int count)
        {
            Opcode = opcode;
            ValueType = valueType;
            Count = count;
        }

        public ControlOpcode Opcode { get; }
        public int ValueType { get; }
        public int Width => ControlValueTypes.Width(ValueType);
        public int Count { get; }
        public List<ControlPortSpec> Inputs { get; } = new();
        public List<ControlPortSpec> Outputs { get; } = new();
        public List<ControlParameterSpec> Parameters { get; } = new();
        /// <summary>Floats accepted after the named parameters (curve samples, keys, constant values).</summary>
        public bool AcceptsTail { get; internal set; }
        public int StateCount { get; internal set; }
        public int DoubleStateCount { get; internal set; }
        public int IntStateCount { get; internal set; }

        public int InputIndexOf(string name)
        {
            for (int index = 0; index < Inputs.Count; index++)
                if (Inputs[index].Name == name)
                    return index;
            return -1;
        }

        public int OutputIndexOf(string name)
        {
            for (int index = 0; index < Outputs.Count; index++)
                if (Outputs[index].Name == name)
                    return index;
            return -1;
        }

        public int ParameterIndexOf(string name)
        {
            for (int index = 0; index < Parameters.Count; index++)
                if (Parameters[index].Name == name)
                    return index;
            return -1;
        }

        internal void Parameter(int index, string name, float defaultValue) =>
            Declare(index, new ControlParameterSpec(name, defaultValue, typeof(float)));

        internal void Parameter<TEnum>(int index, string name, TEnum defaultValue) where TEnum : struct, Enum =>
            Declare(index, new ControlParameterSpec(name, Convert.ToInt32(defaultValue), typeof(TEnum)));

        internal void Whole(int index, string name, int defaultValue) =>
            Declare(index, new ControlParameterSpec(name, defaultValue, typeof(int)));

        internal void Flag(int index, string name, bool defaultValue) =>
            Declare(index, new ControlParameterSpec(name, defaultValue ? 1f : 0f, typeof(bool)));

        /// <summary>A parameter's value in a constant block, or its default when the block does not reach it.</summary>
        internal float Value(ReadOnlySpan<float> parameters, int index) =>
            index < parameters.Length ? parameters[index] : Parameters[index].Default;

        // The executor reads a parameter by the index named after it, so a
        // declaration out of order would make it read another one.
        private void Declare(int index, ControlParameterSpec parameter)
        {
            if (index != Parameters.Count)
                throw new InvalidOperationException(
                    $"{Opcode} declares {parameter.Name} at {Parameters.Count}; its index says {index}.");
            Parameters.Add(parameter);
        }

        public float[] DefaultParameters()
        {
            var result = new float[Parameters.Count];
            for (int index = 0; index < result.Length; index++)
                result[index] = Parameters[index].Default;
            return result;
        }
    }

    public static partial class ControlOpSignatures
    {
        public const int MaximumPortCount = 16;
        public const int MaximumEnvelopeVoices = 64;
        public const int MaximumDelayEntries = 4096;
        public const int MaximumDelayedEvents = 256;
        public const int MaximumCurveSamples = 256;
        public const int MaximumGradientKeys = 16;
        public const int RateHistory = 64;

        private static readonly string[] VectorComponents = { "X", "Y", "Z", "W" };
        private static readonly string[] ColorComponents = { "R", "G", "B", "A" };

        /// <summary>True for operations whose port count comes from <c>count</c>.</summary>
        public static bool HasCount(ControlOpcode opcode) =>
            opcode is ControlOpcode.SwitchN or ControlOpcode.SelectN or ControlOpcode.Merge or ControlOpcode.Dispatch;

        /// <summary>
        /// Resolves an operation's signature. <paramref name="parameters"/> may be
        /// empty when only ports are needed (editor port definition); parameter
        /// validation and state sizing then use defaults.
        /// </summary>
        public static bool TryCreate(
            ControlOpcode opcode,
            int valueType,
            int count,
            ReadOnlySpan<float> parameters,
            out ControlOpSignature signature,
            out string error)
        {
            signature = null;
            error = null;
            if (!ControlValueTypes.TryGet(valueType, out ControlValueTypeInfo info))
            {
                error = $"Unknown value type {valueType}.";
                return false;
            }
            if (HasCount(opcode) && (count < 1 || count > MaximumPortCount))
            {
                error = $"Port count must be 1..{MaximumPortCount}; got {count}.";
                return false;
            }

            var s = new ControlOpSignature(opcode, valueType, HasCount(opcode) ? count : 0);
            int w = info.Width;
            bool isFloat = valueType == ControlValueType.Float;
            bool isVector = valueType is ControlValueType.Vector2 or ControlValueType.Vector3;
            bool isQuaternion = valueType == ControlValueType.Quaternion;
            bool isColor = valueType == ControlValueType.Color;

            switch (opcode)
            {
                case ControlOpcode.Constant:
                    s.Outputs.Add(Out("Value", valueType));
                    s.AcceptsTail = true;
                    break;
                case ControlOpcode.Add:
                case ControlOpcode.Subtract:
                case ControlOpcode.Multiply:
                case ControlOpcode.Min:
                case ControlOpcode.Max:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType, opcode == ControlOpcode.Multiply ? Ones(w) : null));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Divide:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType, Ones(w)));
                    s.Parameter(DivideFallback, "Fallback", 0f);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Scale:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Inputs.Add(InF("Scale", 1f));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Clamp:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Inputs.Add(In("Min", valueType, Fill(w, 0f)));
                    s.Inputs.Add(In("Max", valueType, Ones(w)));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Remap:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Inputs.Add(In("In Min", valueType, Fill(w, 0f)));
                    s.Inputs.Add(In("In Max", valueType, Ones(w)));
                    s.Inputs.Add(In("Out Min", valueType, Fill(w, 0f)));
                    s.Inputs.Add(In("Out Max", valueType, Ones(w)));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Lerp:
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType, info.Arithmetic ? Ones(w) : null));
                    s.Inputs.Add(InF("T", 0.5f));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Select:
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType));
                    s.Inputs.Add(InF("Selector", 0f));
                    s.Parameter(SelectThreshold, "Threshold", 0.5f);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Smooth:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Parameter(SmoothTime, "Time", 0.1f);
                    s.Outputs.Add(Out("Out", valueType));
                    s.StateCount = w;
                    break;
                case ControlOpcode.AttackRelease:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Parameter(AttackReleaseAttack, "Attack", 0.05f);
                    s.Parameter(AttackReleaseRelease, "Release", 0.25f);
                    s.Outputs.Add(Out("Out", valueType));
                    s.StateCount = w;
                    break;
                case ControlOpcode.Slew:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Parameter(SlewRate, "Rate", 1f);
                    s.Outputs.Add(Out("Out", valueType));
                    s.StateCount = w;
                    break;
                case ControlOpcode.Delay:
                    {
                        s.Inputs.Add(In("In", valueType));
                        s.Parameter(DelayDelay, "Delay", 0.25f);
                        s.Parameter(DelayMaximumRate, "Maximum Rate", 240f);
                        s.Outputs.Add(Out("Out", valueType));
                        float delay = s.Value(parameters, DelayDelay);
                        float rate = s.Value(parameters, DelayMaximumRate);
                        if (!NonNegative("Delay", delay, ref error) || !Positive("Maximum Rate", rate, ref error))
                            return false;
                        int entries = DelayEntries(delay, rate);
                        if (entries > MaximumDelayEntries)
                        {
                            error = $"Delay needs {entries} history entries; the budget is {MaximumDelayEntries}. Reduce Delay or Maximum Rate.";
                            return false;
                        }
                        s.StateCount = entries * w;
                        s.DoubleStateCount = entries;
                        s.IntStateCount = 2;
                        break;
                    }
                case ControlOpcode.SampleAndHold:
                    s.Inputs.Add(In("Value", valueType));
                    s.Inputs.Add(InEvent("Trigger", ControlValueType.Float, true));
                    s.Outputs.Add(Out("Out", valueType));
                    s.StateCount = w;
                    break;
                case ControlOpcode.Change:
                    s.Inputs.Add(In("In", valueType));
                    s.Parameter(ChangeTolerance, "Tolerance", 0.0001f);
                    s.Outputs.Add(OutEvent("Changed", valueType));
                    s.StateCount = w;
                    s.IntStateCount = 1;
                    break;
                case ControlOpcode.SwitchN:
                    s.Inputs.Add(In("In", valueType));
                    s.Inputs.Add(InF("Index", 0f));
                    s.Parameter(SwitchNRest, "Rest", ControlSwitchRest.Hold);
                    for (int index = 0; index < count; index++)
                        s.Outputs.Add(Out($"Out {index}", valueType));
                    s.StateCount = count * w;
                    break;
                case ControlOpcode.SelectN:
                    for (int index = 0; index < count; index++)
                        s.Inputs.Add(In($"In {index}", valueType));
                    s.Inputs.Add(InF("Index", 0f));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Split:
                    if (isFloat) { error = "Split needs a multi-component type."; return false; }
                    s.Inputs.Add(In("In", valueType));
                    for (int index = 0; index < w; index++)
                        s.Outputs.Add(Out(ComponentName(valueType, index), ControlValueType.Float));
                    break;
                case ControlOpcode.Compose:
                    if (isFloat) { error = "Compose needs a multi-component type."; return false; }
                    for (int index = 0; index < w; index++)
                        s.Inputs.Add(InF(ComponentName(valueType, index), info.Default[index]));
                    s.Outputs.Add(Out("Out", valueType));
                    break;

                case ControlOpcode.Smoothstep:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Parameter(SmoothstepEdge0, "Edge 0", 0f);
                    s.Parameter(SmoothstepEdge1, "Edge 1", 1f);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Invert:
                case ControlOpcode.Abs:
                case ControlOpcode.Sin:
                case ControlOpcode.Cos:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Pow:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("A", 0f));
                    s.Inputs.Add(InF("B", 1f));
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Threshold:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Parameter(ThresholdThreshold, "Threshold", 0.5f);
                    s.Parameter(ThresholdHysteresis, "Hysteresis", 0f);
                    s.Outputs.Add(OutF("Out"));
                    s.StateCount = 1;
                    if (!NonNegative("Hysteresis", s.Value(parameters, ThresholdHysteresis), ref error)) return false;
                    break;
                case ControlOpcode.Ease:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Parameter(EaseCurve, "Curve", ControlEaseCurve.EaseInOut);
                    s.Parameter(EaseDirection, "Direction", ControlEaseDirection.Rise);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Curve:
                    {
                        if (!RequireFloat(isFloat, opcode, ref error)) return false;
                        s.Inputs.Add(InF("In", 0f));
                        s.Inputs.Add(InF("In Min", 0f));
                        s.Inputs.Add(InF("In Max", 1f));
                        s.Whole(CurveSampleCount, "Sample Count", 0);
                        s.Outputs.Add(OutF("Out"));
                        s.AcceptsTail = true;
                        int samples = (int)s.Value(parameters, CurveSampleCount);
                        if (samples < 0 || samples == 1 || samples > MaximumCurveSamples)
                        {
                            error = $"Curve sample count must be 0 (a straight line) or 2..{MaximumCurveSamples}.";
                            return false;
                        }
                        if (parameters.Length > 0 && parameters.Length != CurveFixedCount + samples)
                        {
                            error = "Curve sample data does not match the sample count.";
                            return false;
                        }
                        break;
                    }
                case ControlOpcode.RampTo:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Until", 1f));
                    s.Inputs.Add(InF("Length", 1f));
                    s.Parameter(RampToCurve, "Curve", ControlEaseCurve.Linear);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.RampFrom:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Since", 1f));
                    s.Inputs.Add(InF("Length", 1f));
                    s.Parameter(RampFromCurve, "Curve", ControlEaseCurve.Linear);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.PulseShape:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Since", 1f));
                    s.Inputs.Add(InF("Until", 1f));
                    s.Inputs.Add(InF("Attack", 0.04f));
                    s.Inputs.Add(InF("Hold", 0f));
                    s.Inputs.Add(InF("Decay", 0.2f));
                    s.Inputs.Add(InF("Previous Strength", 1f));
                    s.Inputs.Add(InF("Next Strength", 1f));
                    s.Parameter(PulseShapeRise, "Rise", ControlEaseCurve.Linear);
                    s.Parameter(PulseShapeFall, "Fall", ControlEaseCurve.Linear);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Fract:
                case ControlOpcode.Floor:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Modulo:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Inputs.Add(InF("Divisor", 1f));
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Quantise:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Inputs.Add(InF("Step", 1f));
                    s.Parameter(QuantiseMode, "Mode", ControlQuantiseMode.Floor);
                    s.Outputs.Add(OutF("Out"));
                    break;
                case ControlOpcode.Phase:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Position", 0f));
                    s.Inputs.Add(InF("Rate", 1f));
                    s.Inputs.Add(InF("Offset", 0f));
                    s.Outputs.Add(OutF("Out"));
                    break;

                case ControlOpcode.Normalize:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Length:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(In("In", valueType));
                    s.Outputs.Add(OutF("Length"));
                    break;
                case ControlOpcode.Dot:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType));
                    s.Outputs.Add(OutF("Dot"));
                    break;
                case ControlOpcode.Cross:
                    if (valueType != ControlValueType.Vector3) { error = "Cross needs Vector3."; return false; }
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Polar:
                    if (valueType != ControlValueType.Vector2) { error = "Polar produces Vector2."; return false; }
                    s.Inputs.Add(InF("Angle", 0f));
                    s.Inputs.Add(InF("Radius", 1f));
                    s.Flag(PolarDegrees, "Degrees", true);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Cylindrical:
                    if (valueType != ControlValueType.Vector3) { error = "Cylindrical produces Vector3."; return false; }
                    s.Inputs.Add(InF("Angle", 0f));
                    s.Inputs.Add(InF("Radius", 1f));
                    s.Inputs.Add(InF("Height", 0f));
                    s.Flag(CylindricalDegrees, "Degrees", true);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Spherical:
                    if (valueType != ControlValueType.Vector3) { error = "Spherical produces Vector3."; return false; }
                    s.Inputs.Add(InF("Azimuth", 0f));
                    s.Inputs.Add(InF("Elevation", 0f));
                    s.Inputs.Add(InF("Radius", 1f));
                    s.Flag(SphericalDegrees, "Degrees", true);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.DirectionWithLength:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(In("Direction", valueType, valueType == ControlValueType.Vector3 ? new[] { 0f, 0f, 1f } : new[] { 1f, 0f }));
                    s.Inputs.Add(InF("Length", 1f));
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Oscillator:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Frequency", 1f));
                    s.Inputs.Add(InF("Amplitude", 1f));
                    s.Inputs.Add(InF("Excitation", 1f));
                    s.Inputs.Add(InF("Phase", 0f));
                    s.Parameter(OscillatorPhaseB, "Phase B", 0f);
                    s.Parameter(OscillatorPhaseC, "Phase C", 0f);
                    s.Outputs.Add(Out("Out", valueType));
                    break;
                case ControlOpcode.Brownian:
                    if (!RequireVector(isVector, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Amplitude", 1f));
                    s.Inputs.Add(InF("Frequency", 1f));
                    s.Inputs.Add(InF("Excitation", 1f));
                    s.Whole(BrownianSeed, "Seed", 0);
                    s.Whole(BrownianOctaves, "Octaves", 3);
                    s.Parameter(BrownianPersistence, "Persistence", 0.5f);
                    s.Parameter(BrownianLacunarity, "Lacunarity", 2f);
                    s.Outputs.Add(Out("Out", valueType));
                    {
                        float octaves = s.Value(parameters, BrownianOctaves);
                        if (octaves < 1f || octaves > 8f) { error = "Octaves must be 1..8."; return false; }
                    }
                    break;

                case ControlOpcode.FromEuler:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Euler", ControlValueType.Vector3));
                    s.Outputs.Add(Out("Rotation", valueType));
                    break;
                case ControlOpcode.ToEuler:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Rotation", valueType));
                    s.Outputs.Add(Out("Euler", ControlValueType.Vector3));
                    break;
                case ControlOpcode.AxisAngle:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Axis", ControlValueType.Vector3, new[] { 0f, 1f, 0f }));
                    s.Inputs.Add(InF("Angle", 0f));
                    s.Outputs.Add(Out("Rotation", valueType));
                    break;
                case ControlOpcode.LookRotation:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Forward", ControlValueType.Vector3, new[] { 0f, 0f, 1f }));
                    s.Inputs.Add(In("Up", ControlValueType.Vector3, new[] { 0f, 1f, 0f }));
                    s.Outputs.Add(Out("Rotation", valueType));
                    break;
                case ControlOpcode.RotationMultiply:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType));
                    s.Outputs.Add(Out("Rotation", valueType));
                    break;
                case ControlOpcode.Inverse:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Rotation", valueType));
                    s.Outputs.Add(Out("Inverse", valueType));
                    break;
                case ControlOpcode.Slerp:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("A", valueType));
                    s.Inputs.Add(In("B", valueType));
                    s.Inputs.Add(InF("T", 0.5f));
                    s.Outputs.Add(Out("Rotation", valueType));
                    break;
                case ControlOpcode.Rotate:
                    if (!RequireQuaternion(isQuaternion, opcode, ref error)) return false;
                    s.Inputs.Add(In("Rotation", valueType));
                    s.Inputs.Add(In("Vector", ControlValueType.Vector3, new[] { 0f, 0f, 1f }));
                    s.Outputs.Add(Out("Out", ControlValueType.Vector3));
                    break;

                case ControlOpcode.FromHsv:
                    if (!RequireColor(isColor, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Hue", 0f));
                    s.Inputs.Add(InF("Saturation", 1f));
                    s.Inputs.Add(InF("Value", 1f));
                    s.Inputs.Add(InF("Alpha", 1f));
                    s.Outputs.Add(Out("Color", valueType));
                    break;
                case ControlOpcode.ToHsv:
                    if (!RequireColor(isColor, opcode, ref error)) return false;
                    s.Inputs.Add(In("Color", valueType));
                    s.Outputs.Add(OutF("Hue"));
                    s.Outputs.Add(OutF("Saturation"));
                    s.Outputs.Add(OutF("Value"));
                    s.Outputs.Add(OutF("Alpha"));
                    break;
                case ControlOpcode.Gradient:
                    {
                        if (!RequireColor(isColor, opcode, ref error)) return false;
                        s.Inputs.Add(InF("Time", 0f));
                        s.Parameter(GradientWrap, "Wrap", ControlGradientWrap.Clamp);
                        s.Whole(GradientKeyCount, "Key Count", 0);
                        s.Outputs.Add(Out("Color", valueType));
                        s.AcceptsTail = true;
                        int keys = (int)s.Value(parameters, GradientKeyCount);
                        if (keys < 0 || keys > MaximumGradientKeys) { error = $"Gradient key count must be 0..{MaximumGradientKeys}."; return false; }
                        if (parameters.Length > 0 && parameters.Length != GradientFixedCount + keys * 5) { error = "Gradient key data does not match the key count."; return false; }
                        break;
                    }
                case ControlOpcode.Palette:
                    {
                        if (!RequireColor(isColor, opcode, ref error)) return false;
                        s.Inputs.Add(InF("Time", 0f));
                        s.Whole(PaletteColorCount, "Color Count", 0);
                        s.Outputs.Add(Out("Color", valueType));
                        s.AcceptsTail = true;
                        int colors = (int)s.Value(parameters, PaletteColorCount);
                        if (colors < 0 || colors > MaximumGradientKeys) { error = $"Palette size must be 0..{MaximumGradientKeys}."; return false; }
                        if (parameters.Length > 0 && parameters.Length != PaletteFixedCount + colors * 4) { error = "Palette data does not match the color count."; return false; }
                        break;
                    }
                case ControlOpcode.Tint:
                    if (!RequireColor(isColor, opcode, ref error)) return false;
                    s.Inputs.Add(In("Color", valueType));
                    s.Inputs.Add(InF("Strength", 1f));
                    s.Parameter(TintTintR, "Tint R", 1f);
                    s.Parameter(TintTintG, "Tint G", 1f);
                    s.Parameter(TintTintB, "Tint B", 1f);
                    s.Parameter(TintTintA, "Tint A", 1f);
                    s.Outputs.Add(Out("Color", valueType));
                    break;
                case ControlOpcode.MultiplyScalar:
                    if (!RequireColor(isColor, opcode, ref error)) return false;
                    s.Inputs.Add(In("Color", valueType));
                    s.Inputs.Add(InF("Scale", 1f));
                    s.Outputs.Add(Out("Color", valueType));
                    break;

                case ControlOpcode.ThresholdCrossing:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Parameter(ThresholdCrossingThreshold, "Threshold", 0.5f);
                    s.Parameter(ThresholdCrossingHysteresis, "Hysteresis", 0f);
                    s.Parameter(ThresholdCrossingEdge, "Edge", ControlEdge.Rising);
                    s.Parameter(ThresholdCrossingPayload, "Payload", ControlCrossingPayload.Value);
                    s.Parameter(ThresholdCrossingFixedValue, "Fixed Value", 1f);
                    s.Outputs.Add(OutEvent("Crossed", ControlValueType.Float));
                    s.IntStateCount = 1;
                    if (!NonNegative("Hysteresis", s.Value(parameters, ThresholdCrossingHysteresis), ref error)) return false;
                    break;
                case ControlOpcode.PeakPick:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("In", 0f));
                    s.Parameter(PeakPickThreshold, "Threshold", 0.1f);
                    s.Parameter(PeakPickMinimumInterval, "Minimum Interval", 0.1f);
                    s.Outputs.Add(OutEvent("Peak", ControlValueType.Float));
                    s.StateCount = 2;
                    s.DoubleStateCount = 1;
                    s.IntStateCount = 1;
                    if (!NonNegative("Minimum Interval", s.Value(parameters, PeakPickMinimumInterval), ref error)) return false;
                    break;
                case ControlOpcode.Clock:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InF("Interval", 1f));
                    s.Parameter(ClockOffset, "Offset", 0f);
                    s.Outputs.Add(OutEvent("Tick", ControlValueType.Float));
                    s.DoubleStateCount = 1;
                    s.IntStateCount = 1;
                    break;
                case ControlOpcode.Envelope:
                    {
                        if (!RequireFloat(isFloat, opcode, ref error)) return false;
                        s.Inputs.Add(InEvent("Trigger", ControlValueType.Float, true));
                        s.Parameter(EnvelopeMode, "Mode", ControlEnvelopeMode.Adsr);
                        s.Parameter(EnvelopeOverlap, "Overlap", ControlEnvelopeOverlap.Max);
                        s.Parameter(EnvelopeScale, "Scale", ControlEnvelopeScale.Payload);
                        s.Parameter(EnvelopeAttack, "Attack", 0.01f);
                        s.Parameter(EnvelopeDecay, "Decay", 0.1f);
                        s.Parameter(EnvelopeSustainLevel, "Sustain Level", 0.5f);
                        s.Parameter(EnvelopeSustain, "Sustain", 0f);
                        s.Parameter(EnvelopeRelease, "Release", 0.2f);
                        s.Parameter(EnvelopeDuration, "Duration", 1f);
                        s.Whole(EnvelopeVoices, "Voices", 8);
                        s.Whole(EnvelopeSampleCount, "Sample Count", 0);
                        s.Outputs.Add(OutF("Out"));
                        s.AcceptsTail = true;
                        if (!ValidateEnvelope(parameters, ref error)) return false;
                        int voices = (int)s.Value(parameters, EnvelopeVoices);
                        s.StateCount = voices;
                        s.DoubleStateCount = voices;
                        break;
                    }
                case ControlOpcode.Decay:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InEvent("Trigger", ControlValueType.Float, true));
                    s.Parameter(DecayRate, "Rate", 1f);
                    s.Parameter(DecayMode, "Mode", ControlDecayMode.Linear);
                    s.Outputs.Add(OutF("Out"));
                    s.StateCount = 1;
                    if (!NonNegative("Rate", s.Value(parameters, DecayRate), ref error)) return false;
                    break;
                case ControlOpcode.Counter:
                    s.Inputs.Add(InEvent("Trigger", valueType, true));
                    s.Whole(CounterModulo, "Modulo", 0);
                    s.Outputs.Add(OutF("Count"));
                    s.IntStateCount = 1;
                    if (!NonNegative("Modulo", s.Value(parameters, CounterModulo), ref error)) return false;
                    break;
                case ControlOpcode.Toggle:
                    s.Inputs.Add(InEvent("Trigger", valueType, true));
                    s.Outputs.Add(OutF("Out"));
                    s.IntStateCount = 1;
                    break;
                case ControlOpcode.Gate:
                    s.Inputs.Add(InEvent("Trigger", valueType, true));
                    s.Parameter(GateDuration, "Duration", 0.1f);
                    s.Outputs.Add(OutF("Out"));
                    s.DoubleStateCount = 1;
                    s.IntStateCount = 1;
                    if (!NonNegative("Duration", s.Value(parameters, GateDuration), ref error)) return false;
                    break;
                case ControlOpcode.Rate:
                    s.Inputs.Add(InEvent("Trigger", valueType, true));
                    s.Parameter(RateWindow, "Window", 1f);
                    s.Outputs.Add(OutF("Rate"));
                    s.DoubleStateCount = RateHistory;
                    s.IntStateCount = 2;
                    if (!Positive("Window", s.Value(parameters, RateWindow), ref error)) return false;
                    break;
                case ControlOpcode.Hold:
                    s.Inputs.Add(InEvent("Trigger", valueType, true));
                    s.Outputs.Add(Out("Out", valueType));
                    s.StateCount = w;
                    break;

                case ControlOpcode.GridTrigger:
                    {
                        if (!RequireFloat(isFloat, opcode, ref error)) return false;
                        s.Inputs.Add(InF("Position", 0f));
                        s.Inputs.Add(InF("Division", 1f));
                        s.Inputs.Add(InF("Offset", 0f));
                        s.Whole(GridTriggerMaximumPerFrame, "Maximum Per Frame", 8);
                        s.Outputs.Add(OutEvent("Step", ControlValueType.Float));
                        s.DoubleStateCount = 1;
                        s.IntStateCount = 1;
                        float most = s.Value(parameters, GridTriggerMaximumPerFrame);
                        if (!(most >= 1f && most <= 256f)) { error = "Maximum Per Frame must be 1..256."; return false; }
                        break;
                    }

                case ControlOpcode.Merge:
                    for (int index = 0; index < count; index++)
                        s.Inputs.Add(InEvent($"In {index}", valueType, false));
                    s.Outputs.Add(OutEvent("Out", valueType));
                    break;
                case ControlOpcode.Filter:
                    if (!RequireFloat(isFloat, opcode, ref error)) return false;
                    s.Inputs.Add(InEvent("In", ControlValueType.Float, true));
                    s.Parameter(FilterMinimum, "Minimum", 0f);
                    s.Parameter(FilterMaximum, "Maximum", 1f);
                    s.Outputs.Add(OutEvent("Out", ControlValueType.Float));
                    break;
                case ControlOpcode.EveryNth:
                    {
                        s.Inputs.Add(InEvent("In", valueType, true));
                        s.Whole(EveryNthN, "N", 2);
                        s.Whole(EveryNthOffset, "Offset", 0);
                        s.Outputs.Add(OutEvent("Out", valueType));
                        s.IntStateCount = 1;
                        if (s.Value(parameters, EveryNthN) < 1f) { error = "N must be at least 1."; return false; }
                        break;
                    }
                case ControlOpcode.Probability:
                    {
                        s.Inputs.Add(InEvent("In", valueType, true));
                        s.Parameter(ProbabilityProbability, "Probability", 0.5f);
                        s.Whole(ProbabilitySeed, "Seed", 0);
                        s.Outputs.Add(OutEvent("Out", valueType));
                        s.IntStateCount = 1;
                        float p = s.Value(parameters, ProbabilityProbability);
                        if (!(p >= 0f && p <= 1f)) { error = "Probability must be 0..1."; return false; }
                        break;
                    }
                case ControlOpcode.DelayEvents:
                    {
                        s.Inputs.Add(InEvent("In", valueType, true));
                        s.Parameter(DelayEventsDelay, "Delay", 0.25f);
                        s.Whole(DelayEventsCapacity, "Capacity", 16);
                        s.Outputs.Add(OutEvent("Out", valueType));
                        if (!NonNegative("Delay", s.Value(parameters, DelayEventsDelay), ref error)) return false;
                        int capacity = (int)s.Value(parameters, DelayEventsCapacity);
                        if (capacity < 1 || capacity > MaximumDelayedEvents) { error = $"Capacity must be 1..{MaximumDelayedEvents}."; return false; }
                        s.StateCount = capacity * w;
                        s.DoubleStateCount = capacity;
                        s.IntStateCount = 1;
                        break;
                    }
                case ControlOpcode.MapPayload:
                    if (!RequireArithmetic(info, opcode, ref error)) return false;
                    s.Inputs.Add(InEvent("In", valueType, true));
                    s.Inputs.Add(In("Gain", valueType, Ones(w)));
                    s.Inputs.Add(In("Offset", valueType, Fill(w, 0f)));
                    s.Outputs.Add(OutEvent("Out", valueType));
                    break;
                case ControlOpcode.Dispatch:
                    s.Inputs.Add(InEvent("In", valueType, true));
                    s.Parameter(DispatchMode, "Mode", ControlDispatchMode.RoundRobin);
                    s.Whole(DispatchSeed, "Seed", 0);
                    for (int index = 0; index < count; index++)
                        s.Outputs.Add(OutEvent($"Out {index}", valueType));
                    s.IntStateCount = 2;
                    if (s.Value(parameters, DispatchMode) == (float)ControlDispatchMode.ByPayload && !isFloat)
                    {
                        error = "Dispatch by payload needs float events.";
                        return false;
                    }
                    break;
                case ControlOpcode.EventGate:
                    s.Inputs.Add(InEvent("In", valueType, true));
                    s.Inputs.Add(InF("Gate", 1f));
                    s.Parameter(EventGateThreshold, "Threshold", 0.5f);
                    s.Outputs.Add(OutEvent("Out", valueType));
                    break;
                default:
                    error = $"Unknown opcode {opcode}.";
                    return false;
            }

            if (parameters.Length > 0)
            {
                if (opcode == ControlOpcode.Constant)
                {
                    if (parameters.Length != w)
                    {
                        error = $"Constant needs {w} values.";
                        return false;
                    }
                }
                else if (parameters.Length < s.Parameters.Count || (!s.AcceptsTail && parameters.Length != s.Parameters.Count))
                {
                    error = $"{opcode} expects {s.Parameters.Count} parameters; got {parameters.Length}.";
                    return false;
                }
                for (int index = 0; index < parameters.Length; index++)
                {
                    if (!float.IsFinite(parameters[index]))
                    {
                        error = $"Parameter {ParameterName(s, index)} is not finite.";
                        return false;
                    }
                    if (index < s.Parameters.Count && !s.Parameters[index].Accepts(parameters[index]))
                    {
                        error = $"{s.Parameters[index].Name}: {parameters[index]} is not a value of {s.Parameters[index].Type.Name}.";
                        return false;
                    }
                }
                if (!ValidateDurations(opcode, parameters, ref error))
                    return false;
            }

            signature = s;
            return true;
        }

        public static ControlOpSignature Create(ControlOpcode opcode, int valueType, int count = 0, float[] parameters = null)
        {
            if (!TryCreate(opcode, valueType, count, parameters ?? Array.Empty<float>(), out ControlOpSignature signature, out string error))
                throw new ArgumentException(error);
            return signature;
        }

        public static int DelayEntries(float delay, float maximumRate) =>
            Mathf.CeilToInt(delay * maximumRate) + 2;

        public static float EnvelopeLength(ReadOnlySpan<float> parameters)
        {
            return (ControlEnvelopeMode)(int)parameters[EnvelopeMode] == ControlEnvelopeMode.CustomCurve
                ? parameters[EnvelopeDuration]
                : parameters[EnvelopeAttack] + parameters[EnvelopeDecay] + parameters[EnvelopeSustain] + parameters[EnvelopeRelease];
        }

        private static bool ValidateEnvelope(ReadOnlySpan<float> parameters, ref string error)
        {
            if (parameters.Length == 0)
                return true;
            if (parameters.Length < EnvelopeFixedCount)
            {
                error = $"Envelope expects at least {EnvelopeFixedCount} parameters.";
                return false;
            }
            for (int index = EnvelopeAttack; index <= EnvelopeDuration; index++)
            {
                if (index == EnvelopeSustainLevel)
                    continue;
                if (!(parameters[index] >= 0f) || !float.IsFinite(parameters[index]))
                {
                    error = "Envelope durations must be finite and non-negative.";
                    return false;
                }
            }
            if (!(parameters[EnvelopeSustainLevel] >= 0f) || !float.IsFinite(parameters[EnvelopeSustainLevel]))
            {
                error = "Envelope sustain level must be finite and non-negative.";
                return false;
            }
            int voices = (int)parameters[EnvelopeVoices];
            if (voices < 1 || voices > MaximumEnvelopeVoices)
            {
                error = $"Envelope voices must be 1..{MaximumEnvelopeVoices}.";
                return false;
            }
            int samples = (int)parameters[EnvelopeSampleCount];
            if (samples < 0 || samples > MaximumCurveSamples || parameters.Length != EnvelopeFixedCount + samples)
            {
                error = "Envelope curve sample data does not match the sample count.";
                return false;
            }
            bool custom = (int)parameters[EnvelopeMode] == (int)ControlEnvelopeMode.CustomCurve;
            if (custom)
            {
                if (samples < 2)
                {
                    error = "A custom envelope curve needs at least 2 samples.";
                    return false;
                }
                if (!(parameters[EnvelopeDuration] > 0f))
                {
                    error = "A custom envelope needs a positive duration.";
                    return false;
                }
                for (int index = 0; index < samples; index++)
                {
                    float sample = parameters[EnvelopeFixedCount + index];
                    if (!float.IsFinite(sample) || sample < 0f)
                    {
                        error = "Custom envelope samples must be finite and non-negative.";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool ValidateDurations(ControlOpcode opcode, ReadOnlySpan<float> parameters, ref string error)
        {
            switch (opcode)
            {
                case ControlOpcode.Smooth:
                    return NonNegative("Time", parameters[SmoothTime], ref error);
                case ControlOpcode.AttackRelease:
                    return NonNegative("Attack", parameters[AttackReleaseAttack], ref error) && NonNegative("Release", parameters[AttackReleaseRelease], ref error);
                case ControlOpcode.Slew:
                    return NonNegative("Rate", parameters[SlewRate], ref error);
                case ControlOpcode.Change:
                    return NonNegative("Tolerance", parameters[ChangeTolerance], ref error);
                default:
                    return true;
            }
        }

        private static string ParameterName(ControlOpSignature signature, int index) =>
            index < signature.Parameters.Count ? signature.Parameters[index].Name : $"#{index}";

        private static bool NonNegative(string name, float value, ref string error)
        {
            if (value >= 0f && float.IsFinite(value))
                return true;
            error = $"{name} must be finite and non-negative.";
            return false;
        }

        private static bool Positive(string name, float value, ref string error)
        {
            if (value > 0f && float.IsFinite(value))
                return true;
            error = $"{name} must be finite and positive.";
            return false;
        }

        private static bool RequireArithmetic(ControlValueTypeInfo info, ControlOpcode opcode, ref string error)
        {
            if (info.Arithmetic)
                return true;
            error = $"{opcode} is not supported for {info.Name}.";
            return false;
        }

        private static bool RequireFloat(bool ok, ControlOpcode opcode, ref string error)
        {
            if (ok) return true;
            error = $"{opcode} is only supported for float.";
            return false;
        }

        private static bool RequireVector(bool ok, ControlOpcode opcode, ref string error)
        {
            if (ok) return true;
            error = $"{opcode} is only supported for Vector2 and Vector3.";
            return false;
        }

        private static bool RequireQuaternion(bool ok, ControlOpcode opcode, ref string error)
        {
            if (ok) return true;
            error = $"{opcode} is only supported for Quaternion.";
            return false;
        }

        private static bool RequireColor(bool ok, ControlOpcode opcode, ref string error)
        {
            if (ok) return true;
            error = $"{opcode} is only supported for Color.";
            return false;
        }

        public static string ComponentName(int valueType, int index) =>
            valueType == ControlValueType.Color ? ColorComponents[index] :
            index < VectorComponents.Length ? VectorComponents[index] : $"C{index}";

        private static float[] Ones(int width) => Fill(width, 1f);

        private static float[] Fill(int width, float value)
        {
            var result = new float[width];
            for (int index = 0; index < width; index++)
                result[index] = value;
            return result;
        }

        private static ControlPortSpec In(string name, int valueType, float[] defaultValue = null) =>
            new(name, ControlSignalKind.Continuous, valueType, false, defaultValue);

        private static ControlPortSpec InF(string name, float defaultValue) =>
            new(name, ControlSignalKind.Continuous, ControlValueType.Float, false, new[] { defaultValue });

        private static ControlPortSpec InEvent(string name, int valueType, bool required) =>
            new(name, ControlSignalKind.Event, valueType, required, null);

        private static ControlPortSpec Out(string name, int valueType) =>
            new(name, ControlSignalKind.Continuous, valueType, false, null);

        private static ControlPortSpec OutF(string name) => Out(name, ControlValueType.Float);

        private static ControlPortSpec OutEvent(string name, int valueType) =>
            new(name, ControlSignalKind.Event, valueType, false, null);
    }
}
