// SPDX-License-Identifier: MIT

using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>The native memory an engine lives in: cleared, aligned for vectors, kept until freed. Control side only.</summary>
    public static unsafe class EngineMemory
    {
        public static T* Alloc<T>(long count) where T : unmanaged
        {
            long bytes = sizeof(T) * count;
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        public static void Free(void* p)
        {
            if (p != null) UnsafeUtility.Free(p, Allocator.Persistent);
        }
    }
}
