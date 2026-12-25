// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2; taken out of WavetableStore for samples,
// phase 8, M9).

using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// One native copy of each asset in use, reference counted, so the instances of an environment
    /// share them. Main thread only. The copy is freed after the last release.
    /// </summary>
    sealed unsafe class NativeCopies<T> where T : Object
    {
        sealed class Entry
        {
            public float* samples;
            public long bytes;
            public int references;
        }

        readonly Dictionary<T, Entry> _entries = new Dictionary<T, Entry>();
#if UNITY_EDITOR
        bool _hooked;
#endif

        public int Count => _entries.Count;

        public long Bytes
        {
            get
            {
                long b = 0;
                foreach (Entry e in _entries.Values) b += e.bytes;
                return b;
            }
        }

        public int References(T asset) => asset != null && _entries.TryGetValue(asset, out Entry e) ? e.references : 0;

        /// <summary>The copy of what an asset holds, made for its first holder, and one more reference to it.</summary>
        public float* Acquire(T asset, float[] source)
        {
            Hook();
            if (!_entries.TryGetValue(asset, out Entry e))
            {
                long bytes = source.LongLength * sizeof(float);
                e = new Entry { samples = (float*)UnsafeUtility.Malloc(bytes, 64, Allocator.Persistent), bytes = bytes };
                fixed (float* from = source) UnsafeUtility.MemCpy(e.samples, from, bytes);
                _entries[asset] = e;
            }
            e.references++;
            return e.samples;
        }

        /// <summary>One holder lets go.</summary>
        public void Release(T asset)
        {
            // A destroyed asset still names its copy.
            if (asset is null || !_entries.TryGetValue(asset, out Entry e) || --e.references > 0) return;
            UnsafeUtility.Free(e.samples, Allocator.Persistent);
            _entries.Remove(asset);
        }

        void Hook()
        {
#if UNITY_EDITOR
            if (_hooked) return;
            _hooked = true;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
#endif
        }

        /// <summary>
        /// A domain reload loses the list, so the copies are freed before it, unless something plays. A
        /// script saved in Play Mode reloads the domain while the audio thread still runs the
        /// instances, and reading a freed table took the Editor down with it (phase 8, M8): then
        /// the copies are left to the process, a few megabytes each time.
        /// </summary>
        void BeforeReload()
        {
            if (!Application.isPlaying)
                foreach (Entry e in _entries.Values) UnsafeUtility.Free(e.samples, Allocator.Persistent);
            _entries.Clear();
        }
    }
}
