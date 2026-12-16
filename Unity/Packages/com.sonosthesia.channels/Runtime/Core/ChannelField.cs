using System;

namespace Sonosthesia.Channels
{
    /// <summary>What a schema is made from: a name, a type and a mode.</summary>
    public readonly struct ChannelFieldDefinition
    {
        public readonly string Name;
        public readonly ChannelFieldType Type;
        public readonly ChannelFieldMode Mode;

        public ChannelFieldDefinition(string name, ChannelFieldType type, ChannelFieldMode mode)
        {
            Name = name;
            Type = type;
            Mode = mode;
        }

        public static ChannelFieldDefinition Fixed(string name, ChannelFieldType type = ChannelFieldType.Float) =>
            new(name, type, ChannelFieldMode.Fixed);

        public static ChannelFieldDefinition Changing(string name, ChannelFieldType type = ChannelFieldType.Float) =>
            new(name, type, ChannelFieldMode.Changing);

        public static ChannelFieldDefinition Final(string name, ChannelFieldType type = ChannelFieldType.Float) =>
            new(name, type, ChannelFieldMode.Final);

        /// <summary>"key:float:fixed", the form a hub row uses.</summary>
        public override string ToString() => $"{Name}:{Type.TextName()}:{Mode.TextName()}";
    }

    /// <summary>A field of a schema, with its place in a stream's row of floats.</summary>
    public readonly struct ChannelField
    {
        public readonly string Name;
        public readonly ChannelFieldType Type;
        public readonly ChannelFieldMode Mode;
        /// <summary>The field's position in the schema.</summary>
        public readonly int Index;
        /// <summary>The first float of the field in a stream's row.</summary>
        public readonly int Offset;
        public readonly int Width;

        internal ChannelField(string name, ChannelFieldType type, ChannelFieldMode mode, int index, int offset)
        {
            Name = name;
            Type = type;
            Mode = mode;
            Index = index;
            Offset = offset;
            Width = type.Width();
        }

        public ChannelFieldHandle Handle => new(Index, Offset, Type, Mode);

        public override string ToString() => $"{Name}:{Type.TextName()}:{Mode.TextName()}";
    }

    /// <summary>
    /// A field resolved once, at setup (invariant 4). The default handle is invalid. A schema
    /// extended with added fields keeps the fields of its base at the same places, so a handle
    /// taken from the base is valid on the extended schema.
    /// </summary>
    public readonly struct ChannelFieldHandle : IEquatable<ChannelFieldHandle>
    {
        private readonly int _indexPlusOne;
        public readonly int Offset;
        public readonly ChannelFieldType Type;
        public readonly ChannelFieldMode Mode;

        internal ChannelFieldHandle(int index, int offset, ChannelFieldType type, ChannelFieldMode mode)
        {
            _indexPlusOne = index + 1;
            Offset = offset;
            Type = type;
            Mode = mode;
        }

        public bool IsValid => _indexPlusOne > 0;
        public int Index => _indexPlusOne - 1;
        public int Width => IsValid ? Type.Width() : 0;

        public bool Equals(ChannelFieldHandle other) =>
            _indexPlusOne == other._indexPlusOne && Offset == other.Offset && Type == other.Type && Mode == other.Mode;

        public override bool Equals(object obj) => obj is ChannelFieldHandle other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(_indexPlusOne, Offset, (int)Type, (int)Mode);
        public override string ToString() => IsValid ? $"field {Index} @{Offset} ({Type}, {Mode})" : "invalid field";
    }
}
