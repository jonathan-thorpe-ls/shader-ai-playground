// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.4, M7). The rings are the classic
// single-producer, single-consumer queue with monotonic indices; the clock is published under a
// sequence lock. Both are textbook constructions, not ported from any source.

using System.Threading;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>How events reach the audio thread (phase 3 plan §5.4, D5).</summary>
    public enum SynthInputPath
    {
        /// <summary>Through the control half and Unity's pipe: they arrive at the next mix cycle.</summary>
        Pipe,
        /// <summary>Through a ring that <c>Process</c> drains at the start of every block.</summary>
        Direct,
    }

    /// <summary>One event in a ring, with what the consumer needs to check and measure it.</summary>
    public struct SynthRingEntry
    {
        public SynthEvent e;
        /// <summary>Profiler timestamp when the producer wrote it.</summary>
        public long sentTicks;
        /// <summary>The instance it was stamped for; another instance drops it.</summary>
        public int generation;
        /// <summary>1: a stamp (measures the delay; not an event).</summary>
        public int flags;
    }

    /// <summary>Counters of one ring. The producer writes some, the consumer the others.</summary>
    public struct SynthRingCounters
    {
        public long written, full, noInstance;
        public long applied, stale, stamps;
    }

    /// <summary>
    /// The shared memory of the direct path (phase 3 plan §5.4, M7): the clock the audio thread
    /// publishes, two single-producer single-consumer rings of events (<see cref="MainRing"/> for
    /// the main thread, <see cref="ThreadRing"/> for one other thread such as MIDI), the
    /// generation of the live instance and the voice identifier counter shared by every thread.
    /// <para>
    /// Owned by reference count: the generator holds one reference, each instance one, a thread
    /// producer one. The last <see cref="Release"/> frees it, so it outlives every reader. Only
    /// <see cref="Interlocked"/> operations cross threads; the audio thread takes no lock.
    /// </para>
    /// </summary>
    public unsafe struct SynthDirectLink
    {
        public const int RingCapacity = 1024;
        const int RingMask = RingCapacity - 1;
        public const int MainRing = 0;
        public const int ThreadRing = 1;
        public const int HistogramBins = 4096;
        /// <summary>Offset of bin 0 in the offset-change histogram, frames.</summary>
        public const int ChangeHistogramLow = -128;
        /// <summary>Offset of bin 0 in the residual histogram, frames.</summary>
        public const int ResidualHistogramLow = -(HistogramBins - 128);
        /// <summary>
        /// How fast the clock's offset may fall, as a fraction of the sample rate (1000 ppm, 48
        /// frames per second at 48 kHz): it follows an audio clock slower than the CPU's, while a
        /// burst of blocks raises it at once.
        /// </summary>
        public const double OffsetDecay = 1e-3;
        /// <summary>
        /// An engine this far behind its clock has stood still and is not merely late: some blocks'
        /// worth, and never under 50 ms, since the blocks of one mix come up to 13 ms apart.
        /// </summary>
        public const int StandstillBlocks = 4, MinStandstillFrames = 2400;
        /// <summary>Until a second block has told how long a block is.</summary>
        const int FirstStandstillFrames = 16384;

        long _refs;
        int _generationCounter;
        int _liveGeneration;
        int _nextVoiceId;
        int _threadProducer;

        // Clock, written by the audio thread under a sequence lock (odd while writing).
        long _seq;
        int _clockGeneration;
        int _clockValid;
        double _framesPerTick;
        double _offset;
        long _lastTicks;
        long _lastFrame;
        long _standstill;
        long _clockBlocks;
        double _largestRise;

        RingState* _rings;
        int* _changeHistogram;
        int* _residualHistogram;

        /// <summary>Allocates a link with one reference (the caller's). Main thread.</summary>
        public static SynthDirectLink* Create()
        {
            var link = (SynthDirectLink*)UnsafeUtility.Malloc(sizeof(SynthDirectLink), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(link, sizeof(SynthDirectLink));
            long ringBytes = sizeof(SynthRingEntry) * (long)RingCapacity;
            link->_rings = (RingState*)UnsafeUtility.Malloc(sizeof(RingState) * 2, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(link->_rings, sizeof(RingState) * 2);
            link->_rings[MainRing].storage = (SynthRingEntry*)UnsafeUtility.Malloc(ringBytes, 16, Allocator.Persistent);
            link->_rings[ThreadRing].storage = (SynthRingEntry*)UnsafeUtility.Malloc(ringBytes, 16, Allocator.Persistent);
            link->_changeHistogram = (int*)UnsafeUtility.Malloc(sizeof(int) * HistogramBins, 16, Allocator.Persistent);
            link->_residualHistogram = (int*)UnsafeUtility.Malloc(sizeof(int) * HistogramBins, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(link->_changeHistogram, sizeof(int) * HistogramBins);
            UnsafeUtility.MemClear(link->_residualHistogram, sizeof(int) * HistogramBins);
            link->_refs = 1;
            return link;
        }

        public static void AddRef(SynthDirectLink* link)
        {
            if (link != null) Interlocked.Increment(ref link->_refs);
        }

        /// <summary>Drops one reference; frees the link with the last. Never on the audio thread.</summary>
        public static void Release(SynthDirectLink* link)
        {
            if (link == null || Interlocked.Decrement(ref link->_refs) != 0) return;
            UnsafeUtility.Free(link->_rings[MainRing].storage, Allocator.Persistent);
            UnsafeUtility.Free(link->_rings[ThreadRing].storage, Allocator.Persistent);
            UnsafeUtility.Free(link->_rings, Allocator.Persistent);
            UnsafeUtility.Free(link->_changeHistogram, Allocator.Persistent);
            UnsafeUtility.Free(link->_residualHistogram, Allocator.Persistent);
            UnsafeUtility.Free(link, Allocator.Persistent);
        }

        public long References => Interlocked.Read(ref _refs);

        // Instances.

        /// <summary>A new instance's generation, now live. Main thread (the generator's <c>CreateInstance</c>).</summary>
        public int BeginInstance()
        {
            int generation = Interlocked.Increment(ref _generationCounter);
            Interlocked.Exchange(ref _liveGeneration, generation);
            return generation;
        }

        /// <summary>The instance of this generation is gone; nothing is live unless a newer one started.</summary>
        public void EndInstance(int generation) => Interlocked.CompareExchange(ref _liveGeneration, 0, generation);

        /// <summary>The live instance's generation; 0 when none.</summary>
        public int LiveGeneration => Volatile.Read(ref _liveGeneration);

        /// <summary>Makes the next identifier follow <paramref name="last"/> (a new link after an old one).</summary>
        public void SeedVoiceIds(int last)
        {
            int current;
            do
            {
                current = Volatile.Read(ref _nextVoiceId);
                if (current >= last) return;
            } while (Interlocked.CompareExchange(ref _nextVoiceId, last, current) != current);
        }

        /// <summary>The last identifier given.</summary>
        public int PeekVoiceId() => Volatile.Read(ref _nextVoiceId);

        /// <summary>A voice identifier unique across every thread that plays this generator.</summary>
        public int NextVoiceId() => Interlocked.Increment(ref _nextVoiceId);

        /// <summary>Claims <see cref="ThreadRing"/> for one producer; false when another holds it.</summary>
        public bool ClaimThreadRing() => Interlocked.CompareExchange(ref _threadProducer, 1, 0) == 0;

        public void ReleaseThreadRing() => Interlocked.Exchange(ref _threadProducer, 0);

        // Clock.

        /// <summary>
        /// Audio thread, at the start of each block: the engine frame and the Profiler timestamp of
        /// the block. The mapping is the upper envelope of (frame − ticks × rate) over the blocks:
        /// a block raises it at once, and it falls by at most <see cref="OffsetDecay"/>. A new
        /// generation starts a new mapping.
        /// <para>
        /// An engine that stood still (its source or the listener was paused) is behind the mapping by
        /// as long as it stood. The mapping then starts again from the block, or what is played after
        /// a pause would sound that much later until the slow fall had made it up (phase 8).
        /// </para>
        /// </summary>
        public void Publish(int generation, long engineFrame, long ticks, double framesPerTick)
        {
            Interlocked.Increment(ref _seq);
            if (_clockGeneration != generation || _clockValid == 0)
            {
                _framesPerTick = framesPerTick;
                _offset = engineFrame - ticks * _framesPerTick;
                _clockGeneration = generation;
                _clockValid = 1;
                _clockBlocks = 0;
                _largestRise = 0;
                _standstill = FirstStandstillFrames;
            }
            else
            {
                double predicted = ticks * _framesPerTick + _offset;
                double observed = engineFrame - ticks * _framesPerTick;
                double decayed = _offset - OffsetDecay * math.max(0L, ticks - _lastTicks) * _framesPerTick;
                _standstill = math.max(MinStandstillFrames, StandstillBlocks * (engineFrame - _lastFrame));
                double next = observed < decayed - _standstill ? observed : math.max(observed, decayed);
                double change = next - _offset;
                if (change > _largestRise) _largestRise = change;
                Count(_changeHistogram, (int)math.round(change) - ChangeHistogramLow);
                Count(_residualHistogram, (int)math.round(engineFrame - predicted) - ResidualHistogramLow);
                _offset = next;
                _clockBlocks++;
            }
            _lastTicks = ticks;
            _lastFrame = engineFrame;
            Interlocked.Increment(ref _seq);
        }

        static void Count(int* histogram, int bin) => histogram[math.clamp(bin, 0, HistogramBins - 1)]++;

        /// <summary>
        /// The frame for an event whose input arrived at clock frame <paramref name="arrivalFrame"/>:
        /// <paramref name="latencyFrames"/> after its arrival, and never less than
        /// <paramref name="marginFrames"/> after now, so an input handled late (a key press seen a
        /// frame after it happened) is played at once rather than counted late (phase 3, M9). Any thread.
        /// </summary>
        public static long Lead(SynthDirectLink* link, long arrivalFrame, int latencyFrames, int marginFrames)
        {
            long at = arrivalFrame + latencyFrames;
            if (link->TryFrameAt(ProfilerUnsafeUtility.Timestamp, out long now, out _)) at = math.max(at, now + marginFrames);
            return at;
        }

        /// <summary>
        /// The engine frame the clock maps <paramref name="ticks"/> to, and the generation it
        /// belongs to. False before the live instance's first block. Any thread; never blocks the
        /// writer (it retries a read that overlapped a write). While no block comes it stops a few
        /// blocks after the last one, so that what is sent during a pause is played when it ends.
        /// </summary>
        public bool TryFrameAt(long ticks, out long frame, out int generation)
        {
            for (int attempt = 0; attempt < 64; attempt++)
            {
                long before = Interlocked.Read(ref _seq);
                if ((before & 1) != 0) continue;
                int valid = _clockValid;
                int g = _clockGeneration;
                double offset = _offset, rate = _framesPerTick;
                long furthest = _lastFrame + _standstill;
                Interlocked.MemoryBarrier();
                if (Interlocked.Read(ref _seq) != before) continue;
                frame = math.min((long)math.floor(ticks * rate + offset), furthest);
                generation = g;
                return valid != 0 && g == LiveGeneration;
            }
            frame = 0;
            generation = 0;
            return false;
        }

        /// <summary>Blocks the clock has mapped since its generation started, and the largest rise of its offset, frames.</summary>
        public long ClockBlocks => Interlocked.Read(ref _clockBlocks);
        public double LargestRise => _largestRise;
        /// <summary>Engine frames per Profiler timestamp tick at a sample rate. Main thread (the Profiler's ratio is not read under Burst).</summary>
        public static double FramesPerTickAt(int sampleRate)
        {
            var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return sampleRate * ((double)ratio.Numerator / ratio.Denominator) * 1e-9;
        }

        /// <summary>The clock's frames per Profiler tick (0 before the first block).</summary>
        public double FramesPerTick => _framesPerTick;

        /// <summary>Copies the histogram of the per-block change of the clock's offset (bin i: <see cref="ChangeHistogramLow"/> + i frames).</summary>
        public void CopyChangeHistogram(int[] destination) => Copy(_changeHistogram, destination);

        /// <summary>Copies the histogram of the block's frame minus the clock's prediction for it (bin i: <see cref="ResidualHistogramLow"/> + i).</summary>
        public void CopyResidualHistogram(int[] destination) => Copy(_residualHistogram, destination);

        public void ClearHistograms()
        {
            UnsafeUtility.MemClear(_changeHistogram, sizeof(int) * HistogramBins);
            UnsafeUtility.MemClear(_residualHistogram, sizeof(int) * HistogramBins);
        }

        static void Copy(int* source, int[] destination)
        {
            if (destination == null) return;
            int n = math.min(destination.Length, HistogramBins);
            for (int i = 0; i < n; i++) destination[i] = source[i];
        }

        // Rings.

        struct RingState
        {
            public long write, read;
            public SynthRingCounters counters;
            public SynthRingEntry* storage;
        }

        /// <summary>The counters of a ring, read without a lock (each is a 64-bit word).</summary>
        public SynthRingCounters ReadCounters(int ring) => _rings[ring].counters;

        /// <summary>
        /// Producer of <paramref name="ring"/> only. False when the ring is full (the event is
        /// counted and dropped) or no instance is live (counted).
        /// </summary>
        public bool Write(int ring, in SynthEvent e, int generation, long sentTicks, int flags = 0)
        {
            RingState* s = _rings + ring;
            if (generation == 0)
            {
                s->counters.noInstance++;
                return false;
            }
            long w = s->write;
            if (w - Interlocked.Read(ref s->read) >= RingCapacity)
            {
                s->counters.full++;
                return false;
            }
            s->storage[w & RingMask] = new SynthRingEntry { e = e, sentTicks = sentTicks, generation = generation, flags = flags };
            Interlocked.Exchange(ref s->write, w + 1);
            s->counters.written++;
            return true;
        }

        /// <summary>
        /// Consumer (the audio thread): takes every entry of <paramref name="ring"/> written so far,
        /// up to <paramref name="capacity"/>. Entries of another generation are dropped and counted.
        /// </summary>
        public int Drain(int ring, int generation, SynthRingEntry* destination, int capacity)
        {
            RingState* s = _rings + ring;
            long r = s->read;
            long w = Interlocked.Read(ref s->write);
            int n = 0;
            while (r < w && n < capacity)
            {
                SynthRingEntry entry = s->storage[r & RingMask];
                r++;
                if (entry.generation != generation)
                {
                    s->counters.stale++;
                    continue;
                }
                if ((entry.flags & 1) != 0) s->counters.stamps++;
                else s->counters.applied++;
                destination[n++] = entry;
            }
            Interlocked.Exchange(ref s->read, r);
            return n;
        }
    }
}
