using System.Runtime.InteropServices;
using UnityEngine;

namespace Sonosthesia.Testing
{
    /// <summary>Reads a buffer back at once, for tests; use it with <c>using static</c>.</summary>
    public static class BufferReads
    {
        /// <summary>The whole buffer as <typeparamref name="T"/>, or its first <paramref name="count"/>.</summary>
        public static T[] Read<T>(GraphicsBuffer buffer, int count = -1) where T : struct
        {
            T[] values = new T[count >= 0 ? count : buffer.count * buffer.stride / Marshal.SizeOf<T>()];
            buffer.GetData(values);
            return values;
        }
    }
}
