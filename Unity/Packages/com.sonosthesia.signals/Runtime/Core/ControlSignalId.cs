using System;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Stable 64-bit FNV-1a hash of an authored signal, slot or output name.
    /// Hash names at bind or compile time; compare ids per frame.
    /// </summary>
    [Serializable]
    public readonly struct ControlSignalId : IEquatable<ControlSignalId>
    {
        public readonly long Value;

        public ControlSignalId(long value)
        {
            Value = value;
        }

        public bool IsValid => Value != 0;

        public static ControlSignalId FromString(string name)
        {
            if (string.IsNullOrEmpty(name))
                return default;

            const long offsetBasis = unchecked((long)0xcbf29ce484222325);
            const long prime = 0x100000001b3;
            long hash = offsetBasis;
            for (int index = 0; index < name.Length; index++)
            {
                hash ^= name[index];
                hash *= prime;
            }
            return new ControlSignalId(hash);
        }

        public bool Equals(ControlSignalId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is ControlSignalId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => $"0x{Value:X16}";
        public static bool operator ==(ControlSignalId left, ControlSignalId right) => left.Equals(right);
        public static bool operator !=(ControlSignalId left, ControlSignalId right) => !left.Equals(right);
    }
}
