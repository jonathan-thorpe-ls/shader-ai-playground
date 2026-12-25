// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.4, M6), reference counted as SynthDirectLink.cs.

using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What the sources of a <see cref="SoundBus"/> send it, in native memory: a pair of channels for
    /// each sender, written whole every block and stamped with the block's time. No two senders write
    /// the same memory, whatever threads Unity runs them on; the bus adds up the pairs that carry the
    /// time of its own block, so a source that stopped or went away counts as silence. The bus and the
    /// control part of every sender hold a reference; the last one frees it.
    /// </summary>
    internal unsafe struct SendLink
    {
        public const int MaxSenders = 32;
        /// <summary>The longest block taken: twice the largest Unity offers on this platform.</summary>
        public const int MaxFrames = 4096;

        int _references;
        fixed int _taken[MaxSenders];
        // The DSP time of the block a pair holds, plus 1, so that 0 is a pair never written.
        fixed long _stamps[MaxSenders];
        float* _samples;

        public static SendLink* Create()
        {
            var link = (SendLink*)UnsafeUtility.Malloc(sizeof(SendLink), 16, Allocator.Persistent);
            *link = default;
            long bytes = sizeof(float) * 2L * MaxFrames * MaxSenders;
            link->_samples = (float*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(link->_samples, bytes);
            link->_references = 1;
            return link;
        }

        public static void AddRef(SendLink* link) => Interlocked.Increment(ref link->_references);

        public static void Release(SendLink* link)
        {
            if (link == null || Interlocked.Decrement(ref link->_references) > 0) return;
            UnsafeUtility.Free(link->_samples, Allocator.Persistent);
            UnsafeUtility.Free(link, Allocator.Persistent);
        }

        /// <summary>A place for a new sender; -1 when all are taken.</summary>
        public int Take()
        {
            for (int i = 0; i < MaxSenders; i++)
                if (Interlocked.CompareExchange(ref _taken[i], 1, 0) == 0) return i;
            return -1;
        }

        public void GiveBack(int sender)
        {
            if ((uint)sender < MaxSenders) Volatile.Write(ref _taken[sender], 0);
        }

        /// <summary>How many senders have a place.</summary>
        public int Senders
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxSenders; i++) n += Volatile.Read(ref _taken[i]);
                return n;
            }
        }

        public float* Channel(int sender, int channel) => _samples + (2L * sender + channel) * MaxFrames;

        /// <summary>After a sender's pair is written: which block it is of.</summary>
        public void Stamp(int sender, ulong dspTime) => Volatile.Write(ref _stamps[sender], (long)dspTime + 1);

        /// <summary>Whether a sender's pair is of the block at <paramref name="dspTime"/>.</summary>
        public bool IsOf(int sender, ulong dspTime) => Volatile.Read(ref _stamps[sender]) == (long)dspTime + 1;
    }
}
