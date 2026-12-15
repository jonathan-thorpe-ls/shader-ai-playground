using System;
using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>A graph input: one named signal the graph reads from sources.</summary>
    [Serializable]
    public struct ControlGraphInput
    {
        public string Name;
        public long Id;
        public ControlSignalKind Kind;
        public int ValueType;
        public ControlCombine Combine;
        /// <summary>Register base for continuous inputs, event port for event inputs.</summary>
        public int Location;

        public ControlSignalId SignalId => new(Id);
    }

    /// <summary>A graph output: one named signal routes can read.</summary>
    [Serializable]
    public struct ControlGraphOutput
    {
        public string Name;
        public long Id;
        public ControlSignalKind Kind;
        public int ValueType;
        /// <summary>Register base for continuous outputs, event port for event outputs.</summary>
        public int Location;

        public ControlSignalId SignalId => new(Id);
    }

    /// <summary>A bounded per-frame event buffer.</summary>
    [Serializable]
    public struct ControlEventPort
    {
        public int ValueType;
        public int Width;
        /// <summary>Offset of this port's payloads in the shared payload array (capacity × width floats).</summary>
        public int PayloadOffset;
    }

    /// <summary>
    /// One compiled operation. Operands and results live in the graph's
    /// operand and result tables, parameters in its constant table.
    /// </summary>
    [Serializable]
    public struct ControlOp
    {
        public ushort Opcode;
        public byte ValueType;
        public byte Width;
        public ushort Count;
        public int OperandOffset;
        public int OperandCount;
        public int ResultOffset;
        public int ResultCount;
        public int ConstantOffset;
        public int ConstantCount;
        public int StateOffset;
        public int StateCount;
        public int DoubleStateOffset;
        public int DoubleStateCount;
        public int IntStateOffset;
        public int IntStateCount;

        public ControlOpcode Code => (ControlOpcode)Opcode;
    }

    /// <summary>Operand and result encoding: <c>(kind &lt;&lt; 28) | index</c>.</summary>
    public static class ControlOperand
    {
        public const int None = 0;
        public const int RegisterKind = 1;
        public const int EventKind = 2;
        private const int IndexMask = (1 << 28) - 1;

        public static int Register(int index) => (RegisterKind << 28) | index;
        public static int Event(int port) => (EventKind << 28) | port;
        public static int KindOf(int operand) => (int)((uint)operand >> 28);
        public static int IndexOf(int operand) => operand & IndexMask;
        public static bool IsRegister(int operand) => KindOf(operand) == RegisterKind;
        public static bool IsEvent(int operand) => KindOf(operand) == EventKind;
    }

    /// <summary>Plain data produced by <see cref="ControlGraphBuilder"/>.</summary>
    public sealed class ControlGraphData
    {
        public ControlGraphInput[] Inputs = Array.Empty<ControlGraphInput>();
        public ControlGraphOutput[] Outputs = Array.Empty<ControlGraphOutput>();
        public ControlEventPort[] EventPorts = Array.Empty<ControlEventPort>();
        public ControlOp[] Operations = Array.Empty<ControlOp>();
        public string[] OperationLabels = Array.Empty<string>();
        public int[] Operands = Array.Empty<int>();
        public int[] Results = Array.Empty<int>();
        public float[] Constants = Array.Empty<float>();
        public float[] InitialRegisters = Array.Empty<float>();
        public int EventCapacity = CompiledControlGraph.DefaultEventCapacity;
        public int EventPayloadCount;
        public int StateCount;
        public int DoubleStateCount;
        public int IntStateCount;
    }

    public sealed class CompiledControlGraph : ScriptableObject
    {
        public const int CurrentFormatVersion = 5;
        public const int DefaultEventCapacity = 8;
        public const int MaximumEventCapacity = 32;

        [SerializeField] private int formatVersion;
        [SerializeField] private ControlGraphInput[] inputs = Array.Empty<ControlGraphInput>();
        [SerializeField] private ControlGraphOutput[] outputs = Array.Empty<ControlGraphOutput>();
        [SerializeField] private ControlEventPort[] eventPorts = Array.Empty<ControlEventPort>();
        [SerializeField] private ControlOp[] operations = Array.Empty<ControlOp>();
        [SerializeField] private string[] operationLabels = Array.Empty<string>();
        [SerializeField] private int[] operands = Array.Empty<int>();
        [SerializeField] private int[] results = Array.Empty<int>();
        [SerializeField] private float[] constants = Array.Empty<float>();
        [SerializeField] private float[] initialRegisters = Array.Empty<float>();
        [SerializeField] private int eventCapacity = DefaultEventCapacity;
        [SerializeField] private int eventPayloadCount;
        [SerializeField] private int stateCount;
        [SerializeField] private int doubleStateCount;
        [SerializeField] private int intStateCount;

        public int FormatVersion => formatVersion;
        public int InputCount => inputs.Length;
        public int OutputCount => outputs.Length;
        public int EventPortCount => eventPorts.Length;
        public int OperationCount => operations.Length;
        public int RegisterCount => initialRegisters.Length;
        public int EventCapacity => eventCapacity;
        public int EventPayloadCount => eventPayloadCount;
        public int StateCount => stateCount;
        public int DoubleStateCount => doubleStateCount;
        public int IntStateCount => intStateCount;

        internal ControlOp[] Operations => operations;
        internal int[] Operands => operands;
        internal int[] Results => results;
        internal float[] Constants => constants;
        internal float[] InitialRegisters => initialRegisters;
        internal ControlEventPort[] EventPorts => eventPorts;

        public static CompiledControlGraph Create(ControlGraphData data)
        {
            var graph = CreateInstance<CompiledControlGraph>();
            graph.Configure(data);
            return graph;
        }

        public void Configure(ControlGraphData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            formatVersion = CurrentFormatVersion;
            inputs = data.Inputs ?? Array.Empty<ControlGraphInput>();
            outputs = data.Outputs ?? Array.Empty<ControlGraphOutput>();
            eventPorts = data.EventPorts ?? Array.Empty<ControlEventPort>();
            operations = data.Operations ?? Array.Empty<ControlOp>();
            operationLabels = data.OperationLabels ?? Array.Empty<string>();
            operands = data.Operands ?? Array.Empty<int>();
            results = data.Results ?? Array.Empty<int>();
            constants = data.Constants ?? Array.Empty<float>();
            initialRegisters = data.InitialRegisters ?? Array.Empty<float>();
            eventCapacity = data.EventCapacity;
            eventPayloadCount = data.EventPayloadCount;
            stateCount = data.StateCount;
            doubleStateCount = data.DoubleStateCount;
            intStateCount = data.IntStateCount;
        }

        public ControlGraphInput GetInput(int index) => inputs[index];
        public ControlGraphOutput GetOutput(int index) => outputs[index];
        public ControlOp GetOperation(int index) => operations[index];
        public ControlEventPort GetEventPort(int index) => eventPorts[index];

        public string GetOperationLabel(int index) =>
            (uint)index < (uint)operationLabels.Length ? operationLabels[index] : ((ControlOpcode)operations[index].Opcode).ToString();

        public bool TryGetInputIndex(ControlSignalId id, out int index)
        {
            for (index = 0; index < inputs.Length; index++)
            {
                if (inputs[index].Id == id.Value)
                    return true;
            }
            index = -1;
            return false;
        }

        public bool TryGetOutputIndex(ControlSignalId id, out int index)
        {
            for (index = 0; index < outputs.Length; index++)
            {
                if (outputs[index].Id == id.Value)
                    return true;
            }
            index = -1;
            return false;
        }

        public bool TryGetOutputIndex(string name, out int index) =>
            TryGetOutputIndex(ControlSignalId.FromString(name), out index);

        public bool TryGetInputIndex(string name, out int index) =>
            TryGetInputIndex(ControlSignalId.FromString(name), out index);
    }
}
