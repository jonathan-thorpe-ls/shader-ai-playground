using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Hashes a pair of vertex indices packed in 64 bits (<c>(a &lt;&lt; 32) | b</c>) for a
    /// dictionary or a set. The runtime hashes a <see cref="long"/> as its two halves combined
    /// with XOR, <c>a ^ b</c>, and the edges of a mesh share few such values: the 98,304 edges of
    /// a 256 x 128 grid have 142, so a set of them degrades towards a list (5.3 s against
    /// 10 ms, Phase 7 M5). This comparer multiplies by a 64-bit odd constant (Fibonacci
    /// hashing) and keeps the high half. Enumeration order does not depend on the hash, so a
    /// table that takes it gives the same results, faster.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class EdgeKeyComparer : IEqualityComparer<long>, IEqualityComparer<ulong>
    {
        public static readonly EdgeKeyComparer Instance = new();

        private EdgeKeyComparer()
        {
        }

        public bool Equals(long x, long y) => x == y;

        public int GetHashCode(long key) => Mix((ulong)key);

        public bool Equals(ulong x, ulong y) => x == y;

        public int GetHashCode(ulong key) => Mix(key);

        private static int Mix(ulong key) => (int)((key * 0x9E3779B97F4A7C15UL) >> 32);
    }
}
