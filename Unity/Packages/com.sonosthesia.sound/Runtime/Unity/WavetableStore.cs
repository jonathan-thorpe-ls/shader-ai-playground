// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// One native copy of each wavetable in use, reference counted (phase 5 plan §5.2), so the
    /// instances of an environment share their tables. Main thread only. A holder (an instance's
    /// bank) acquires a table when it is first chosen and releases it when the holder is disposed;
    /// the copy is freed after the last release.
    /// </summary>
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static unsafe class WavetableStore
    {
        sealed class Entry
        {
            public float* samples;
            public int frameCount;
            public long bytes;
            public int references;
        }

        static readonly Dictionary<WavetableAsset, Entry> Entries = new Dictionary<WavetableAsset, Entry>();

        /// <summary>A bank whose generator went while an instance still held it, and the tables written into it.</summary>
        sealed class PendingBank
        {
            public WavetableBank* bank;
            public WavetableAsset[] assets;
        }

        static readonly List<PendingBank> Pending = new List<PendingBank>();
#if UNITY_EDITOR
        static bool _hooked;
#endif

        /// <summary>Tables with a native copy now.</summary>
        public static int Count => Entries.Count;

        /// <summary>The bytes of every native copy.</summary>
        public static long NativeBytes
        {
            get
            {
                long b = 0;
                foreach (Entry e in Entries.Values) b += e.bytes;
                return b;
            }
        }

        /// <summary>The holders of a table's copy; 0 when it has none.</summary>
        public static int References(WavetableAsset asset)
        {
            Settle();
            return asset != null && Entries.TryGetValue(asset, out Entry e) ? e.references : 0;
        }

        /// <summary>Banks handed over by <see cref="ReleaseWhenFree"/> that an instance still holds.</summary>
        public static int PendingBanks => Pending.Count;

        /// <summary>
        /// Takes a generator's bank that an instance still holds when the generator goes (phase 5,
        /// M10): the generator's reference to the bank and the bank's tables are released once the
        /// instance has let go, the next time the store is used or settled (every frame of any
        /// wavetable generator, and in the Editor every Editor update).
        /// </summary>
        public static void ReleaseWhenFree(WavetableBank* bank, WavetableAsset[] assets)
        {
            if (bank == null) return;
            Hook();
            Pending.Add(new PendingBank { bank = bank, assets = assets });
            Settle();
        }

        /// <summary>Releases the handed-over banks whose instance has let go. No allocation.</summary>
        public static void Settle()
        {
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                PendingBank p = Pending[i];
                if (p.bank->References > 1) continue;
                Pending.RemoveAt(i);
                foreach (WavetableAsset a in p.assets)
                    if (a != null) Release(a);
                WavetableBank.Release(p.bank);
            }
        }

        /// <summary>
        /// A descriptor of the table's native copy, made if this is its first holder, and one more
        /// reference to it. False for a missing or invalid asset (the descriptor is then empty).
        /// </summary>
        public static bool Acquire(WavetableAsset asset, out WavetableDescriptor descriptor)
        {
            descriptor = default;
            if (asset == null || !asset.IsValid) return false;
            Hook();
            Settle();
            if (!Entries.TryGetValue(asset, out Entry e))
            {
                long bytes = asset.Bytes;
                e = new Entry
                {
                    samples = (float*)UnsafeUtility.Malloc(bytes, 64, Allocator.Persistent),
                    frameCount = asset.frameCount,
                    bytes = bytes,
                };
                fixed (float* source = asset.samples) UnsafeUtility.MemCpy(e.samples, source, bytes);
                Entries[asset] = e;
            }
            e.references++;
            descriptor = new WavetableDescriptor { samples = e.samples, frameCount = e.frameCount };
            return true;
        }

        /// <summary>One holder lets go; the copy is freed after the last.</summary>
        public static void Release(WavetableAsset asset)
        {
            if (asset is null || !Entries.TryGetValue(asset, out Entry e)) return;
            if (--e.references > 0) return;
            UnsafeUtility.Free(e.samples, Allocator.Persistent);
            Entries.Remove(asset);
        }

        static void Hook()
        {
#if UNITY_EDITOR
            if (_hooked) return;
            _hooked = true;
            // A domain reload loses the dictionary: free the copies before it, as the instances holding them are disposed with it.
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += FreeAll;
            UnityEditor.EditorApplication.update += () =>
            {
                if (Pending.Count > 0) Settle();
            };
#endif
        }

        static void FreeAll()
        {
            foreach (Entry e in Entries.Values)
                if (e.samples != null) UnsafeUtility.Free(e.samples, Allocator.Persistent);
            Entries.Clear();
            // The instances holding these banks are disposed with the domain; the banks themselves are small and left to them.
            Pending.Clear();
        }
    }
}
