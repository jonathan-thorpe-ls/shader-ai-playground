using System;
using System.Globalization;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// The ports of the lane nodes: the only definition, as <see cref="ControlOpSignatures"/> is of
    /// the operations' ports. The builder and the editor nodes read it. Names are saved in graph
    /// assets: do not change them.
    /// </summary>
    public static class ControlLanePorts
    {
        public const string In = "In";
        public const string Out = "Out";
        /// <summary>The port that chooses a lane, a number whatever the wire carries. It is 0 when nothing is connected.</summary>
        public const string Index = "Index";

        /// <param name="op">The lane operation.</param>
        /// <param name="count">The node's count, which only Pack uses here.</param>
        public static int InputCount(ControlLaneOp op, int count) => op switch
        {
            ControlLaneOp.Pack => Math.Max(0, count),
            ControlLaneOp.Numbers => 0,
            ControlLaneOp.Switch or ControlLaneOp.Select => 2,
            _ => 1
        };

        public static int OutputCount(ControlLaneOp op, int count) =>
            op == ControlLaneOp.Unpack ? Math.Max(0, count) : 1;

        public static string InputName(ControlLaneOp op, int port) =>
            IsIndex(op, port) ? Index : op == ControlLaneOp.Pack ? Numbered(In, port) : In;

        public static string OutputName(ControlLaneOp op, int port) =>
            op == ControlLaneOp.Unpack ? Numbered(Out, port) : Out;

        public static bool IsIndex(ControlLaneOp op, int port) =>
            port == 1 && (op == ControlLaneOp.Switch || op == ControlLaneOp.Select);

        /// <summary>What an input carries, on a node whose wire carries <paramref name="nodeKind"/> and <paramref name="nodeType"/>.</summary>
        public static void InputSpec(ControlLaneOp op, int port, ControlSignalKind nodeKind, int nodeType,
            out ControlSignalKind kind, out int valueType) =>
            Spec(IsIndex(op, port), nodeKind, nodeType, out kind, out valueType);

        public static void OutputSpec(ControlLaneOp op, ControlSignalKind nodeKind, int nodeType,
            out ControlSignalKind kind, out int valueType) =>
            Spec(op == ControlLaneOp.Numbers, nodeKind, nodeType, out kind, out valueType);

        private static void Spec(bool number, ControlSignalKind nodeKind, int nodeType, out ControlSignalKind kind, out int valueType)
        {
            kind = number ? ControlSignalKind.Continuous : nodeKind;
            valueType = number ? ControlValueType.Float : nodeType;
        }

        private static string Numbered(string name, int index) => name + " " + index.ToString(CultureInfo.InvariantCulture);
    }
}
