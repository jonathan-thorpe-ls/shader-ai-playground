// SPDX-License-Identifier: MIT

using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>One entry per rendered block.</summary>
    public struct SynthBlockRecord
    {
        public long engineFrame;
        public ulong dspTime;
        public int frames;
        public int voicesActive;
        /// <summary>Profiler timestamps (QueryPerformanceCounter ticks) at the start and end of <c>Process</c>.</summary>
        public long startTicks;
        public long endTicks;
    }

    /// <summary>
    /// Optional native recording for tests and measurements: the output after the safety stage,
    /// the block history, the delay of stamped messages, and for each event the frames between
    /// its arrival and its time. Allocated on the control side, written by the real-time part
    /// until full, read while the instance exists, freed in the control <c>Dispose</c>.
    /// </summary>
    public unsafe struct SynthCapture
    {
        /// <summary>Left channel, one sample per frame.</summary>
        public float* samples;
        /// <summary>Right channel.</summary>
        public float* samplesRight;
        /// <summary>Frames that fit.</summary>
        public int sampleCapacity;
        /// <summary>Frames written.</summary>
        public int samplesWritten;

        public SynthBlockRecord* blocks;
        public int blockCapacity;
        public int blocksWritten;

        /// <summary>Ticks from a <see cref="SynthStamp"/> send to the start of the block after its arrival.</summary>
        public long* delays;
        public int delayCapacity;
        public int delaysWritten;

        /// <summary>Event time minus the engine frame when the event arrived (negative: late). Events with time 0 are not recorded.</summary>
        public long* margins;
        public int marginCapacity;
        public int marginsWritten;

        public static SynthCapture* Create(int samples, int blocks, int delays, int margins)
        {
            var c = (SynthCapture*)Alloc(sizeof(SynthCapture));
            *c = default;
            c->sampleCapacity = samples;
            c->blockCapacity = blocks;
            c->delayCapacity = delays;
            c->marginCapacity = margins;
            c->samples = (float*)Alloc(sizeof(float) * (long)samples);
            c->samplesRight = (float*)Alloc(sizeof(float) * (long)samples);
            c->blocks = (SynthBlockRecord*)Alloc(sizeof(SynthBlockRecord) * (long)blocks);
            c->delays = (long*)Alloc(sizeof(long) * (long)delays);
            c->margins = (long*)Alloc(sizeof(long) * (long)margins);
            return c;
        }

        public static void Destroy(SynthCapture* c)
        {
            if (c == null) return;
            Free(c->samples);
            Free(c->samplesRight);
            Free(c->blocks);
            Free(c->delays);
            Free(c->margins);
            Free(c);
        }

        static void* Alloc(long bytes) => bytes > 0 ? UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent) : null;

        static void Free(void* p)
        {
            if (p != null) UnsafeUtility.Free(p, Allocator.Persistent);
        }

        public void WriteFrame(float left, float right)
        {
            if (samplesWritten >= sampleCapacity) return;
            samples[samplesWritten] = left;
            samplesRight[samplesWritten] = right;
            samplesWritten++;
        }

        public void WriteBlock(in SynthBlockRecord r)
        {
            if (blocksWritten < blockCapacity) blocks[blocksWritten++] = r;
        }

        public void WriteDelay(long ticks)
        {
            if (delaysWritten < delayCapacity) delays[delaysWritten++] = ticks;
        }

        public void WriteMargin(long frames)
        {
            if (marginsWritten < marginCapacity) margins[marginsWritten++] = frames;
        }
    }
}
