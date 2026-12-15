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
            where T : struct
        {
            GraphicsBuffer buffer = new(
                GraphicsBuffer.Target.Structured,
                Mathf.Max(1, count),
                Marshal.SizeOf<T>());
            GpuBufferRegistry.Register(buffer, name, owner);
            return buffer;
        }
    }
}
