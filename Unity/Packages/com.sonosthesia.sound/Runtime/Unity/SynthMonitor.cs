// SPDX-License-Identifier: MIT

using System;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Display feedback from the audio thread (phase 2 plan §7.4): the last
    /// <see cref="RingLength"/> output samples with a write counter, the state of every note
    /// slot, the peak of each channel per block, and the clamp count. Created by the control part
    /// and freed in its <c>Dispose</c>; the real-time part writes it every block and the main
    /// thread reads it without a lock. It is for display: a read that overlaps a write may mix
    /// two blocks, and that is accepted. The main thread never writes it, so each reader keeps
    /// its own position (see <see cref="ReadPeaks"/>).
    /// </summary>
    public unsafe struct SynthMonitor
    {
        public const int RingLength = 4096;
        public const int BlockRingLength = 64;
        public const int MaxChannels = 2;

        float* _ring;
        long _samplesWritten;
        float* _blockPeaks;
        long _blocksWritten;
        long _clamped;
        VoiceState* _slots;

        public static SynthMonitor* Create()
        {
            var m = (SynthMonitor*)Alloc(sizeof(SynthMonitor));
            *m = default;
            m->_ring = (float*)Alloc(sizeof(float) * RingLength);
            m->_blockPeaks = (float*)Alloc(sizeof(float) * BlockRingLength * MaxChannels);
            m->_slots = (VoiceState*)Alloc(sizeof(VoiceState) * SubtractiveSynth.MaxVoices);
            for (int v = 0; v < SubtractiveSynth.MaxVoices; v++) m->_slots[v] = new VoiceState { voiceId = -1 };
            return m;
        }

        public static void Destroy(SynthMonitor* m)
        {
            if (m == null) return;
            UnsafeUtility.Free(m->_ring, Allocator.Persistent);
            UnsafeUtility.Free(m->_blockPeaks, Allocator.Persistent);
            UnsafeUtility.Free(m->_slots, Allocator.Persistent);
            UnsafeUtility.Free(m, Allocator.Persistent);
        }

        static void* Alloc(long bytes)
        {
            void* p = UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        // Real-time side.

        /// <summary>Adds one output sample (mono sum) to the ring.</summary>
        public void WriteSample(float s)
        {
            _ring[_samplesWritten & (RingLength - 1)] = s;
            _samplesWritten++;
        }

        /// <summary>Ends a block: its peak per channel, the total clamp count and every slot's state.</summary>
        public void EndBlock(float peakLeft, float peakRight, long clamped, SubtractiveSynth* synth)
        {
            long slot = (_blocksWritten & (BlockRingLength - 1)) * MaxChannels;
            _blockPeaks[slot] = peakLeft;
            _blockPeaks[slot + 1] = peakRight;
            _clamped = clamped;
            if (synth != null)
                for (int v = 0; v < SubtractiveSynth.MaxVoices; v++) _slots[v] = synth->VoiceStateAt(v);
            _blocksWritten++;
        }

        // Main-thread side.

        public long SamplesWritten => _samplesWritten;
        public long BlocksWritten => _blocksWritten;
        public long ClampedSamples => _clamped;

        /// <summary>
        /// Copies the latest samples, oldest first, into <paramref name="destination"/> (at most
        /// <see cref="RingLength"/>). Returns how many were copied: fewer when fewer were written.
        /// </summary>
        public int CopyLatest(Span<float> destination, out long samplesWritten)
        {
            samplesWritten = _samplesWritten;
            int count = (int)math.min(math.min((long)destination.Length, RingLength), samplesWritten);
            long first = samplesWritten - count;
            for (int i = 0; i < count; i++) destination[i] = _ring[(first + i) & (RingLength - 1)];
            return count;
        }

        /// <summary>The peak of one channel in one block, if that block is still in the block ring.</summary>
        public bool TryBlockPeak(long block, int channel, out float peak)
        {
            peak = 0f;
            long written = _blocksWritten;
            if (block < 0 || block >= written || block < written - BlockRingLength || channel < 0 || channel >= MaxChannels) return false;
            peak = _blockPeaks[(block & (BlockRingLength - 1)) * MaxChannels + channel];
            return true;
        }

        /// <summary>
        /// The peak of each channel over the blocks written since <paramref name="cursor"/>
        /// (the reader's own position; at most the last <see cref="BlockRingLength"/> blocks),
        /// and moves the cursor to the latest block. 0 when no block was written since.
        /// </summary>
        public void ReadPeaks(ref long cursor, out float left, out float right)
        {
            long written = _blocksWritten;
            long from = math.max(cursor, written - BlockRingLength);
            left = right = 0f;
            for (long b = math.max(0L, from); b < written; b++)
            {
                long i = (b & (BlockRingLength - 1)) * MaxChannels;
                left = math.max(left, _blockPeaks[i]);
                right = math.max(right, _blockPeaks[i + 1]);
            }
            cursor = written;
        }

        /// <summary>Copies the state of each note slot (up to <see cref="SubtractiveSynth.MaxVoices"/>); returns the count.</summary>
        public int CopySlots(Span<VoiceState> destination)
        {
            int n = math.min(destination.Length, SubtractiveSynth.MaxVoices);
            for (int v = 0; v < n; v++) destination[v] = _slots[v];
            return n;
        }
    }
}
