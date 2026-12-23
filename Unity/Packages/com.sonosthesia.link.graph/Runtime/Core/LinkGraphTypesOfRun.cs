using System;

namespace Sonosthesia.Link.Graph
{
    /// <summary>A set of field indices (0 to 255), iterated in rising order; a value, so it allocates nothing.</summary>
    public struct LinkFieldSet : IEquatable<LinkFieldSet>
    {
        private ulong _a, _b, _c, _d;

        public bool IsEmpty => (_a | _b | _c | _d) == 0;

        public void Add(int i)
        {
            ulong bit = 1UL << (i & 63);
            switch (i >> 6)
            {
                case 0: _a |= bit; break;
                case 1: _b |= bit; break;
                case 2: _c |= bit; break;
                case 3: _d |= bit; break;
            }
        }

        public bool Contains(int i)
        {
            ulong bit = 1UL << (i & 63);
            return (i >> 6) switch
            {
                0 => (_a & bit) != 0,
                1 => (_b & bit) != 0,
                2 => (_c & bit) != 0,
                3 => (_d & bit) != 0,
                _ => false
            };
        }

        public int Count => Bits(_a) + Bits(_b) + Bits(_c) + Bits(_d);

        private static int Bits(ulong v)
        {
            int n = 0;
            while (v != 0)
            {
                v &= v - 1;
                n++;
            }
            return n;
        }

        /// <summary>The next index in the set at or after <paramref name="from"/>; -1 when none.</summary>
        public int Next(int from)
        {
            for (int i = Math.Max(0, from); i < 256; i++)
                if (Contains(i))
                    return i;
            return -1;
        }

        public bool Equals(LinkFieldSet o) => _a == o._a && _b == o._b && _c == o._c && _d == o._d;
        public override bool Equals(object obj) => obj is LinkFieldSet s && Equals(s);
        public override int GetHashCode() => HashCode.Combine(_a, _b, _c, _d);
    }

    /// <summary>What a line about a graph is: an error stops a node or a wire, a warning says what was assumed and stops nothing (Graphs.md §5).</summary>
    public enum LinkGraphSeverity : byte
    {
        Error = 0,
        Warning = 1
    }

    /// <summary>An error or a warning of a graph, on its node, or its node and port (Graphs.md §5).</summary>
    public sealed class LinkGraphError
    {
        public const string UnknownNode = "unknown-node";
        public const string TypeMismatch = "type-mismatch";
        public const string Cycle = "cycle";
        public const string MissingPort = "missing-port";
        public const string Invalid = "invalid";
        /// <summary>A warning since 0.4: a declared range that nothing declares, taken as 0 to 1.</summary>
        public const string NoRange = "no-range";

        /// <summary>The text of the error of a route whose graph holds and that has no tick (Graphs.md §6.4).</summary>
        public const string HoldsWithoutTick = "the graph holds its streams and the route has no tick";

        public string Node;
        public string Port;
        public string Code;
        public string Text;
        public LinkGraphSeverity Severity;

        public bool IsWarning => Severity == LinkGraphSeverity.Warning;

        public LinkGraphError(string node, string port, string code, string text, LinkGraphSeverity severity = LinkGraphSeverity.Error)
        {
            Severity = severity;
            Node = node;
            Port = port;
            Code = code;
            Text = text;
        }

        /// <summary>The error as one line: where it is, then what.</summary>
        public string Line => Node != null && Port != null ? $"{Node}.{Port}: {Text}" : Node != null ? $"{Node}: {Text}" : Text;

        public override string ToString() => $"{Code} {Line}";
    }

    /// <summary>A destination field a graph writes, and where its value is in the values row.</summary>
    public readonly struct LinkGraphDestField
    {
        public readonly int Index;
        public readonly LinkGraphMode Mode;
        /// <summary>Its first float in the destination row.</summary>
        public readonly int Offset;
        public readonly int Width;
        /// <summary>Its first float in the values row.</summary>
        public readonly int Value;

        public LinkGraphDestField(int index, LinkGraphMode mode, int offset, int width, int value)
        {
            Index = index;
            Mode = mode;
            Offset = offset;
            Width = width;
            Value = value;
        }
    }

    /// <summary>Where a port's value is in the values row: for the probe, and for the editor.</summary>
    public sealed class LinkGraphPortSlot
    {
        /// <summary><c>node.port</c>.</summary>
        public string Name;
        public int Offset;
        public int Width;
        public string Type;
        public LinkRange? Range;
    }

    /// <summary>What an evaluation knows of its stream (Graphs.md §6.1). Times are seconds.</summary>
    public struct LinkGraphContext
    {
        public float Age;
        public float Dt;
        /// <summary>The source stream has ended.</summary>
        public bool Ended;
        /// <summary>Seconds since the source's end; 0 while it lives.</summary>
        public float SinceEnd;
        /// <summary>The age at which the source ended.</summary>
        public float EndAge;
    }
}
