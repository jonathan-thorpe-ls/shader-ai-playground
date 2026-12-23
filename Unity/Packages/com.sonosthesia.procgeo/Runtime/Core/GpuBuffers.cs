using System.Runtime.InteropServices;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Creates structured buffers that are registered with the leak tracker.</summary>
    public static class GpuBuffers
    {
        public static GraphicsBuffer Upload<T>(T[] values, string name, object owner)
            where T : struct
        {
            GraphicsBuffer buffer = Structured<T>(values.Length, name, owner);
            buffer.SetData(values);
            return buffer;
        }

        public static GraphicsBuffer Structured<T>(int count, string name, object owner)
            where T : struct =>
            Structured(name, owner, Mathf.Max(1, count), Marshal.SizeOf<T>());

        /// <summary>For elements that have no C# type; <paramref name="count"/> must not be 0.</summary>
        public static GraphicsBuffer Structured(string name, object owner, int count, int stride)
        {
            GraphicsBuffer buffer = new(GraphicsBuffer.Target.Structured, count, stride);
            GpuBufferRegistry.Register(buffer, name, owner);
            return buffer;
        }
    }
}
