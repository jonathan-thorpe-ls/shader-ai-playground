// SPDX-License-Identifier: MIT

using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Probe
{
    /// <summary>One entry per rendered block, written by the real-time part.</summary>
    public struct ProbeBlockRecord
    {
        public ulong dspTime;
        public int frames;
        public uint mxcsr;
        /// <summary>Profiler timestamps (<c>ProfilerUnsafeUtility.Timestamp</c>) at the start and end of <c>Process</c>.</summary>
        public long startTicks;
        public long endTicks;
    }

    /// <summary>
    /// Native recording of the probe's output, block history and message delays, plus a scratch
    /// buffer. Allocated on the control side, written by <c>Process</c> until full, read by tests
    /// while the instance still exists, freed in the control <c>Dispose</c>.
    /// </summary>
    public unsafe struct ProbeCapture
    {
        public float* samples;
        public int sampleCapacity;
        public int samplesWritten;

        public ProbeBlockRecord* blocks;
        public int blockCapacity;
        public int blocksWritten;

        /// <summary>Profiler ticks from a stamped message's send to the start of the block that applied it.</summary>
        public long* delays;
        public int delayCapacity;
        public int delaysWritten;

        public float* scratch;
        public int scratchCapacity;

        public static ProbeCapture* Create(int sampleCapacity, int blockCapacity, int delayCapacity, int scratchCapacity)
        {
            var capture = (ProbeCapture*)Alloc(sizeof(ProbeCapture));
            *capture = default;
            capture->sampleCapacity = sampleCapacity;
            capture->blockCapacity = blockCapacity;
            capture->delayCapacity = delayCapacity;
            capture->scratchCapacity = scratchCapacity;
            capture->samples = (float*)Alloc(sizeof(float) * (long)sampleCapacity);
            capture->blocks = (ProbeBlockRecord*)Alloc(sizeof(ProbeBlockRecord) * (long)blockCapacity);
            capture->delays = (long*)Alloc(sizeof(long) * (long)delayCapacity);
            capture->scratch = (float*)Alloc(sizeof(float) * (long)scratchCapacity);
            return capture;
        }

        public static void Destroy(ProbeCapture* capture)
        {
            if (capture == null) return;
            Free(capture->samples);
            Free(capture->blocks);
            Free(capture->delays);
            Free(capture->scratch);
            Free(capture);
        }

        static void* Alloc(long bytes)
        {
            if (bytes <= 0) return null;
            ProbeAllocationCounter.Add("ALLOC", 1);
            return UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
        }

        static void Free(void* pointer)
        {
            if (pointer == null) return;
            ProbeAllocationCounter.Add("FREE", 1);
            UnsafeUtility.Free(pointer, Allocator.Persistent);
        }

        public void WriteSample(float sample)
        {
            if (samplesWritten < sampleCapacity)
                samples[samplesWritten++] = sample;
        }

        public void WriteBlock(in ProbeBlockRecord record)
        {
            if (blocksWritten < blockCapacity)
                blocks[blocksWritten++] = record;
        }

        public void WriteDelay(long ticks)
        {
            if (delaysWritten < delayCapacity)
                delays[delaysWritten++] = ticks;
        }
    }

    /// <summary>
    /// Counts the probe's native allocations and frees in process environment variables, so the
    /// counts survive a domain reload. Main thread only.
    /// </summary>
    public static class ProbeAllocationCounter
    {
        const string Prefix = "SONOSTHESIA_PROBE_";

        public static long Get(string name) =>
            long.TryParse(Environment.GetEnvironmentVariable(Prefix + name), out long value) ? value : 0;

        public static void Add(string name, long delta) =>
            Environment.SetEnvironmentVariable(Prefix + name, (Get(name) + delta).ToString());

        public static long Allocations => Get("ALLOC");
        public static long Frees => Get("FREE");
    }
}
