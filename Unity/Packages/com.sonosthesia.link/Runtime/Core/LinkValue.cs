using System;
using System.Globalization;

namespace Sonosthesia.Link
{
    /// <summary>The type of a state value (Protocol §11).</summary>
    public enum LinkValueType : byte
    {
        Nothing = 0,
        Bool = 1,
        Int = 2,
        Float = 3,
        Text = 4,
        Colour = 5,
        Floats = 6
    }

    /// <summary>
    /// A value of a state node (Protocol §11): nothing, a boolean, an integer, a float, a text, a
    /// colour or an array of floats. A value type; text and arrays hold a reference.
    /// </summary>
    public readonly struct LinkValue : IEquatable<LinkValue>
    {
        public readonly LinkValueType Type;
        private readonly long _bits;
        private readonly object _ref;

        private LinkValue(LinkValueType type, long bits, object reference)
        {
            Type = type;
            _bits = bits;
            _ref = reference;
        }

        public static LinkValue Nothing => default;
        public static LinkValue Of(bool v) => new(LinkValueType.Bool, v ? 1 : 0, null);
        public static LinkValue Of(long v) => new(LinkValueType.Int, v, null);
        public static LinkValue Of(double v) => new(LinkValueType.Float, BitConverter.DoubleToInt64Bits(v), null);
        public static LinkValue Of(string v) => new(LinkValueType.Text, 0, v ?? string.Empty);
        public static LinkValue Of(float[] v) => new(LinkValueType.Floats, 0, v ?? Array.Empty<float>());
        public static LinkValue Colour(byte r, byte g, byte b, byte a) => new(LinkValueType.Colour, (long)((uint)r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24)), null);

        public bool IsNothing => Type == LinkValueType.Nothing;
        public bool AsBool => Type switch { LinkValueType.Bool or LinkValueType.Int => _bits != 0, LinkValueType.Float => AsDouble != 0, _ => false };
        public long AsLong => Type switch { LinkValueType.Bool or LinkValueType.Int => _bits, LinkValueType.Float => (long)Math.Round(AsDoubleRaw), _ => 0 };
        public double AsDouble => Type switch { LinkValueType.Float => AsDoubleRaw, LinkValueType.Bool or LinkValueType.Int => _bits, _ => 0 };
        public float AsFloat => (float)AsDouble;
        public string AsText => _ref as string ?? (Type == LinkValueType.Nothing ? string.Empty : ToString());
        public float[] AsFloats => _ref as float[] ?? Array.Empty<float>();
        private double AsDoubleRaw => BitConverter.Int64BitsToDouble(_bits);

        public byte R => (byte)(_bits & 0xFF);
        public byte G => (byte)((_bits >> 8) & 0xFF);
        public byte B => (byte)((_bits >> 16) & 0xFF);
        public byte A => (byte)((_bits >> 24) & 0xFF);

        public void Write(LinkWriter w)
        {
            w.U8((byte)Type);
            switch (Type)
            {
                case LinkValueType.Bool: w.U8((byte)(_bits != 0 ? 1 : 0)); break;
                case LinkValueType.Int: w.I64(_bits); break;
                case LinkValueType.Float: w.F64(AsDoubleRaw); break;
                case LinkValueType.Text: w.Str16((string)_ref); break;
                case LinkValueType.Colour: w.U8(R); w.U8(G); w.U8(B); w.U8(A); break;
                case LinkValueType.Floats:
                    float[] f = AsFloats;
                    int n = Math.Min(f.Length, 65535);
                    w.U16((ushort)n);
                    for (int i = 0; i < n; i++) w.F32(f[i]);
                    break;
            }
        }

        /// <summary>Reads a value; false for a tag the specification does not define.</summary>
        public static bool TryRead(ref LinkReader r, out LinkValue value)
        {
            byte tag = r.U8();
            switch ((LinkValueType)tag)
            {
                case LinkValueType.Nothing: value = Nothing; break;
                case LinkValueType.Bool: value = Of(r.U8() != 0); break;
                case LinkValueType.Int: value = Of(r.I64()); break;
                case LinkValueType.Float: value = Of(r.F64()); break;
                case LinkValueType.Text: value = Of(r.Str16()); break;
                case LinkValueType.Colour: value = Colour(r.U8(), r.U8(), r.U8(), r.U8()); break;
                case LinkValueType.Floats:
                    float[] f = new float[r.U16()];
                    for (int i = 0; i < f.Length; i++) f[i] = r.F32();
                    value = Of(f);
                    break;
                default:
                    value = Nothing;
                    return false;
            }
            return r.Ok;
        }

        public bool Equals(LinkValue other)
        {
            if (Type != other.Type) return false;
            switch (Type)
            {
                case LinkValueType.Text: return (string)_ref == (string)other._ref;
                case LinkValueType.Floats:
                    float[] a = AsFloats, b = other.AsFloats;
                    if (a.Length != b.Length) return false;
                    for (int i = 0; i < a.Length; i++)
                        if (a[i] != b[i]) return false;
                    return true;
                default: return _bits == other._bits;
            }
        }

        public override bool Equals(object obj) => obj is LinkValue v && Equals(v);
        public override int GetHashCode() => ((int)Type * 397) ^ _bits.GetHashCode() ^ (_ref?.GetHashCode() ?? 0);
        public static bool operator ==(LinkValue a, LinkValue b) => a.Equals(b);
        public static bool operator !=(LinkValue a, LinkValue b) => !a.Equals(b);

        /// <summary>The value as text, in the invariant culture. Allocates.</summary>
        public override string ToString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return Type switch
            {
                LinkValueType.Nothing => "nothing",
                LinkValueType.Bool => _bits != 0 ? "true" : "false",
                LinkValueType.Int => _bits.ToString(c),
                LinkValueType.Float => AsDoubleRaw.ToString("0.###", c),
                LinkValueType.Text => (string)_ref,
                LinkValueType.Colour => string.Format(c, "#{0:X2}{1:X2}{2:X2}{3:X2}", R, G, B, A),
                LinkValueType.Floats => "[" + string.Join(", ", Array.ConvertAll(AsFloats, x => x.ToString("0.###", c))) + "]",
                _ => "?"
            };
        }
    }

    /// <summary>The kind of a state record (Protocol §11).</summary>
    public enum LinkRecordKind : byte
    {
        Declare = 1,
        Set = 2,
        Remove = 3,
        Actions = 4
    }

    /// <summary>A record of a snapshot or a changes frame (Protocol §11).</summary>
    public readonly struct LinkRecord
    {
        public readonly LinkRecordKind Kind;
        public readonly uint Id;
        public readonly uint Parent;
        public readonly string Name;
        public readonly LinkValue Value;
        public readonly string[] Actions;

        private LinkRecord(LinkRecordKind kind, uint id, uint parent, string name, LinkValue value, string[] actions)
        {
            Kind = kind;
            Id = id;
            Parent = parent;
            Name = name;
            Value = value;
            Actions = actions;
        }

        public static LinkRecord Declare(uint id, uint parent, string name) => new(LinkRecordKind.Declare, id, parent, name, default, null);
        public static LinkRecord Set(uint id, LinkValue value) => new(LinkRecordKind.Set, id, 0, null, value, null);
        public static LinkRecord Remove(uint id) => new(LinkRecordKind.Remove, id, 0, null, default, null);
        public static LinkRecord ActionsOf(uint id, params string[] actions) => new(LinkRecordKind.Actions, id, 0, null, default, actions ?? Array.Empty<string>());

        public void Write(LinkWriter w)
        {
            w.U8((byte)Kind);
            w.U32(Id);
            switch (Kind)
            {
                case LinkRecordKind.Declare: w.U32(Parent); w.Str8(Name); break;
                case LinkRecordKind.Set: Value.Write(w); break;
                case LinkRecordKind.Actions:
                    int n = Math.Min(Actions.Length, 255);
                    w.U8((byte)n);
                    for (int i = 0; i < n; i++) w.Str8(Actions[i]);
                    break;
            }
        }

        public static bool TryRead(ref LinkReader r, out LinkRecord record)
        {
            byte tag = r.U8();
            uint id = r.U32();
            switch ((LinkRecordKind)tag)
            {
                case LinkRecordKind.Declare:
                    uint parent = r.U32();
                    record = Declare(id, parent, r.Str8());
                    break;
                case LinkRecordKind.Set:
                    bool ok = LinkValue.TryRead(ref r, out LinkValue v);
                    record = Set(id, v);
                    if (!ok) return false;
                    break;
                case LinkRecordKind.Remove:
                    record = Remove(id);
                    break;
                case LinkRecordKind.Actions:
                    string[] actions = new string[r.U8()];
                    for (int i = 0; i < actions.Length; i++) actions[i] = r.Str8();
                    record = ActionsOf(id, actions);
                    break;
                default:
                    record = default;
                    return false;
            }
            return r.Ok;
        }

        public override string ToString() => Kind switch
        {
            LinkRecordKind.Declare => $"declare {Id} under {Parent} \"{Name}\"",
            LinkRecordKind.Set => $"set {Id} {Value}",
            LinkRecordKind.Remove => $"remove {Id}",
            _ => $"actions {Id} [{string.Join(", ", Actions)}]"
        };
    }
}
