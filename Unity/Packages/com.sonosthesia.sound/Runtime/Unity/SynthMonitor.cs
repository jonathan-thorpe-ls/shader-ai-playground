// SPDX-License-Identifier: MIT

using System;
using System.Threading;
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
    /// its own position (see <see cref="ReadPeaks"/>). The slots are the exception to mixing:
    /// they are written under a version counter, and <see cref="CopySlots"/> returns the slots of
    /// one block (phase 4, M5).
    /// </summary>
    public unsafe struct SynthMonitor
    {
        public const int RingLength = 4096;
        public const int BlockRingLength = 64;
        public const int MaxChannels = 2;
        /// <summary>Voice events kept for readers (phase 4, M6).</summary>
        public const int EventRingLength = 256;
        /// <summary>The resonator's contact slots and modes the monitor keeps (phase 4, M13).</summary>
        public const int ContactSlots = ScrapedResonator.ContactSlots;
        public const int MaxModes = Dsp.ModalBank.MaxModes;

        float* _ring;
        long _samplesWritten;
        float* _blockPeaks;
        long _blocksWritten;
        long _clamped;
        VoiceState* _slots;
        /// <summary>Odd while the slots are being written; advanced twice per block.</summary>
        int _slotsVersion;
        /// <summary>The engine frame at the end of the block the slots belong to.</summary>
        long _slotsFrame;
        VoiceEvent* _events;
        long _eventsWritten;
        /// <summary>Band energies (phase 4, M7): eight mean squares and the block they belong to, under their own version counter.</summary>
        float* _bands;
        long _bandsBlock;
        int _bandsVersion;
        /// <summary>The scraped resonator's state (phase 4, M13): each contact slot, each mode's peak and frequency, under their own version counter.</summary>
        ContactState* _contacts;
        float* _modeLevels;
        float* _modeFrequencies;
        int _modeCount;
        long _resonatorFrame;
        int _resonatorVersion;
        /// <summary>An effect's report (phase 8, M5): its <c>Process</c> is given no pipe to send one through.</summary>
        SynthReport _report;
        int _reportVersion;

        public static SynthMonitor* Create()
        {
            var m = (SynthMonitor*)Alloc(sizeof(SynthMonitor));
            *m = default;
            m->_ring = (float*)Alloc(sizeof(float) * RingLength);
            m->_blockPeaks = (float*)Alloc(sizeof(float) * BlockRingLength * MaxChannels);
            m->_slots = (VoiceState*)Alloc(sizeof(VoiceState) * EngineLimits.SlotCount);
            m->_events = (VoiceEvent*)Alloc(sizeof(VoiceEvent) * EventRingLength);
            m->_bands = (float*)Alloc(sizeof(float) * Dsp.BandEnergyMeter.Bands);
            m->_bandsBlock = -1;
            m->_contacts = (ContactState*)Alloc(sizeof(ContactState) * ContactSlots);
            m->_modeLevels = (float*)Alloc(sizeof(float) * MaxModes);
            m->_modeFrequencies = (float*)Alloc(sizeof(float) * MaxModes);
            for (int c = 0; c < ContactSlots; c++) m->_contacts[c] = new ContactState { contactId = -1 };
            for (int v = 0; v < EngineLimits.SlotCount; v++) m->_slots[v] = new VoiceState { voiceId = -1 };
            return m;
        }

        public static void Destroy(SynthMonitor* m)
        {
            if (m == null) return;
            UnsafeUtility.Free(m->_ring, Allocator.Persistent);
            UnsafeUtility.Free(m->_blockPeaks, Allocator.Persistent);
            UnsafeUtility.Free(m->_slots, Allocator.Persistent);
            UnsafeUtility.Free(m->_events, Allocator.Persistent);
            UnsafeUtility.Free(m->_bands, Allocator.Persistent);
            UnsafeUtility.Free(m->_contacts, Allocator.Persistent);
            UnsafeUtility.Free(m->_modeLevels, Allocator.Persistent);
            UnsafeUtility.Free(m->_modeFrequencies, Allocator.Persistent);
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

        /// <summary>Ends a block of the subtractive synth: every slot's state, then <see cref="EndBlock(float, float, long)"/>.</summary>
        public void EndBlock(float peakLeft, float peakRight, long clamped, SubtractiveSynth* synth)
        {
            if (synth != null) WriteSlots(synth);
            EndBlock(peakLeft, peakRight, clamped);
        }

        /// <summary>Ends a block of the wavetable synth (phase 5, M10): its note slots have the subtractive synth's shape.</summary>
        public void EndBlock(float peakLeft, float peakRight, long clamped, WavetableSynth* synth)
        {
            if (synth != null) WriteSlots(synth);
            EndBlock(peakLeft, peakRight, clamped);
        }

        /// <summary>Ends a block of the semi-modular synth (phase 8, M13).</summary>
        public void EndBlock(float peakLeft, float peakRight, long clamped, SemiModularSynth* synth)
        {
            if (synth != null) WriteSlots(synth);
            EndBlock(peakLeft, peakRight, clamped);
        }

        /// <summary>Ends a block, whatever the instrument (phase 4, M13): its peak per channel and the total clamp count.</summary>
        public void EndBlock(float peakLeft, float peakRight, long clamped)
        {
            long slot = (_blocksWritten & (BlockRingLength - 1)) * MaxChannels;
            _blockPeaks[slot] = peakLeft;
            _blockPeaks[slot + 1] = peakRight;
            _clamped = clamped;
            _blocksWritten++;
        }

        /// <summary>The subtractive synth's note slots. Each slot's peak is taken, which clears it: the next block starts from 0 (phase 4, M5).</summary>
        public void WriteSlots(SubtractiveSynth* synth)
        {
            Interlocked.Increment(ref _slotsVersion);
            for (int v = 0; v < EngineLimits.SlotCount; v++) _slots[v] = synth->TakeVoiceState(v);
            _slotsFrame = synth->Frame;
            Interlocked.Increment(ref _slotsVersion);
        }

        /// <summary>The wavetable synth's note slots (phase 5, M10), as <see cref="WriteSlots(SubtractiveSynth*)"/>.</summary>
        public void WriteSlots(WavetableSynth* synth)
        {
            Interlocked.Increment(ref _slotsVersion);
            for (int v = 0; v < EngineLimits.SlotCount; v++) _slots[v] = synth->TakeVoiceState(v);
            _slotsFrame = synth->Frame;
            Interlocked.Increment(ref _slotsVersion);
        }

        /// <summary>The semi-modular synth's note slots (phase 8, M13), as <see cref="WriteSlots(SubtractiveSynth*)"/>.</summary>
        public void WriteSlots(SemiModularSynth* synth)
        {
            Interlocked.Increment(ref _slotsVersion);
            for (int v = 0; v < EngineLimits.SlotCount; v++) _slots[v] = synth->TakeVoiceState(v);
            _slotsFrame = synth->Frame;
            Interlocked.Increment(ref _slotsVersion);
        }

        /// <summary>
        /// The note slots of any engine: <see cref="EngineLimits.SlotCount"/> states at
        /// <paramref name="states"/>, as they are at <paramref name="frame"/>, the end of the block.
        /// </summary>
        public void WriteSlots(VoiceState* states, long frame)
        {
            Interlocked.Increment(ref _slotsVersion);
            for (int v = 0; v < EngineLimits.SlotCount; v++) _slots[v] = states[v];
            _slotsFrame = frame;
            Interlocked.Increment(ref _slotsVersion);
        }

        /// <summary>
        /// The resonator's state (phase 4, M13): each contact slot and each mode's peak and
        /// frequency. The contacts' and modes' peaks are taken, which clears them.
        /// </summary>
        public void WriteResonator(ScrapedResonator* resonator)
        {
            Interlocked.Increment(ref _resonatorVersion);
            for (int c = 0; c < ContactSlots; c++) _contacts[c] = resonator->TakeContactState(c);
            for (int k = 0; k < MaxModes; k++)
            {
                _modeLevels[k] = resonator->ModePeak(k);
                _modeFrequencies[k] = resonator->ModeFrequency(k);
            }
            resonator->TakeModePeaks();
            _modeCount = resonator->ModeCount;
            _resonatorFrame = resonator->Frame;
            Interlocked.Increment(ref _resonatorVersion);
        }

        /// <summary>An effect's report of its block (phase 8, M5), under its own version counter.</summary>
        public void WriteReport(in SynthReport report)
        {
            Interlocked.Increment(ref _reportVersion);
            _report = report;
            Interlocked.Increment(ref _reportVersion);
        }

        void AddEvent(in VoiceEvent e)
        {
            _events[_eventsWritten & (EventRingLength - 1)] = e;
            Volatile.Write(ref _eventsWritten, _eventsWritten + 1);
        }

        /// <summary>
        /// Moves an engine's complete voice events (those before <paramref name="frame"/>, its next
        /// one) into the ring (phase 4, M6), oldest first. Each entry is written before the count
        /// that publishes it; the oldest are overwritten.
        /// </summary>
        public void TakeEvents(VoiceEventSink* sink, long frame)
        {
            int ready = sink->SortReady(frame);
            for (int i = 0; i < ready; i++) AddEvent((*sink)[i]);
            sink->Consume(ready);
        }

        /// <summary>
        /// Copies the resonator's contact slots, all from one block, and the engine frame at the end
        /// of that block (phase 4, M13). Returns the count (at most <see cref="ContactSlots"/>).
        /// </summary>
        public int CopyContacts(Span<ContactState> destination, out long engineFrame)
        {
            int n = math.min(destination.Length, ContactSlots);
            engineFrame = 0;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int before = Volatile.Read(ref _resonatorVersion);
                if ((before & 1) != 0) { Thread.SpinWait(16); continue; }
                for (int c = 0; c < n; c++) destination[c] = _contacts[c];
                engineFrame = _resonatorFrame;
                Thread.MemoryBarrier();
                if (Volatile.Read(ref _resonatorVersion) == before) break;
            }
            return n;
        }

        /// <summary>
        /// Copies each mode's peak over the last block and its frequency, all from one block
        /// (phase 4, M13). Returns the modes sounding (the <c>Modes</c> parameter as applied); the
        /// destinations receive up to <see cref="MaxModes"/>.
        /// </summary>
        public int CopyModes(Span<float> levels, Span<float> frequencies, out long engineFrame)
        {
            int n = math.min(math.min(levels.Length, frequencies.Length), MaxModes);
            int count = 0;
            engineFrame = 0;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int before = Volatile.Read(ref _resonatorVersion);
                if ((before & 1) != 0) { Thread.SpinWait(16); continue; }
                for (int k = 0; k < n; k++)
                {
                    levels[k] = _modeLevels[k];
                    frequencies[k] = _modeFrequencies[k];
                }
                count = _modeCount;
                engineFrame = _resonatorFrame;
                Thread.MemoryBarrier();
                if (Volatile.Read(ref _resonatorVersion) == before) break;
            }
            return count;
        }

        /// <summary>Writes the band energies of block <paramref name="block"/> (phase 4, M7).</summary>
        public void WriteBands(float* means, long block)
        {
            Interlocked.Increment(ref _bandsVersion);
            for (int b = 0; b < Dsp.BandEnergyMeter.Bands; b++) _bands[b] = means[b];
            _bandsBlock = block;
            Interlocked.Increment(ref _bandsVersion);
        }

        // Main-thread side.

        /// <summary>
        /// Copies the latest band energies (eight mean squares, all of one block) and the number of
        /// the block they belong to (phase 4, M7); false, with <paramref name="block"/> -1, before any
        /// was written. The block number advances only while band energies are asked for.
        /// </summary>
        public bool ReadBands(Span<float> destination, out long block)
        {
            int n = math.min(destination.Length, Dsp.BandEnergyMeter.Bands);
            block = -1;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int before = Volatile.Read(ref _bandsVersion);
                if ((before & 1) != 0) { Thread.SpinWait(16); continue; }
                for (int b = 0; b < n; b++) destination[b] = _bands[b];
                block = _bandsBlock;
                Thread.MemoryBarrier();
                if (Volatile.Read(ref _bandsVersion) == before) break;
            }
            return block >= 0;
        }

        /// <summary>Voice events written since the monitor was created.</summary>
        public long EventsWritten => Volatile.Read(ref _eventsWritten);

        /// <summary>
        /// Copies the voice events written since <paramref name="cursor"/> (the reader's own
        /// position; start it at 0 or at <see cref="EventsWritten"/>), oldest first, as many as
        /// <paramref name="destination"/> holds, and moves the cursor past them (phase 4, M6).
        /// <paramref name="lost"/> counts the events the reader was too far behind to get: those
        /// overwritten before it read them, including any overwritten while it copied. Returns the
        /// number copied. A cursor past the count (another monitor's) starts again from 0.
        /// </summary>
        public int ReadEvents(ref long cursor, Span<VoiceEvent> destination, out long lost)
        {
            lost = 0;
            long written = Volatile.Read(ref _eventsWritten);
            if (cursor > written) cursor = 0;
            long from = math.max(cursor, written - EventRingLength);
            lost = from - cursor;
            int n = (int)math.min(written - from, destination.Length);
            for (int i = 0; i < n; i++) destination[i] = _events[(from + i) & (EventRingLength - 1)];
            Thread.MemoryBarrier();
            // Entries the writer reached again while they were copied are not trusted.
            long after = Volatile.Read(ref _eventsWritten);
            long firstSafe = after - EventRingLength;
            int skip = (int)math.clamp(firstSafe - from, 0, n);
            if (skip > 0)
            {
                for (int i = skip; i < n; i++) destination[i - skip] = destination[i];
                n -= skip;
                lost += skip;
            }
            cursor = from + skip + n;
            return n;
        }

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

        /// <summary>Copies the state of each note slot (up to <see cref="EngineLimits.SlotCount"/>); returns the count.</summary>
        public int CopySlots(Span<VoiceState> destination) => CopySlots(destination, out _);

        /// <summary>
        /// Copies the state of each note slot, all from one block, and the engine frame at the end of
        /// that block (phase 4, M5). A copy that overlaps a write is made again, a few times at most;
        /// the block is written in microseconds every few milliseconds, so a retry is rare.
        /// </summary>
        public int CopySlots(Span<VoiceState> destination, out long engineFrame)
        {
            int n = math.min(destination.Length, EngineLimits.SlotCount);
            engineFrame = 0;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int before = Volatile.Read(ref _slotsVersion);
                if ((before & 1) != 0) { Thread.SpinWait(16); continue; }
                for (int v = 0; v < n; v++) destination[v] = _slots[v];
                engineFrame = _slotsFrame;
                Thread.MemoryBarrier();
                if (Volatile.Read(ref _slotsVersion) == before) break;
            }
            return n;
        }

        /// <summary>The last report written, whole; false before the first (phase 8, M5).</summary>
        public bool ReadReport(out SynthReport report)
        {
            report = default;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int before = Volatile.Read(ref _reportVersion);
                if (before == 0) return false;
                if ((before & 1) != 0) { Thread.SpinWait(16); continue; }
                report = _report;
                Thread.MemoryBarrier();
                if (Volatile.Read(ref _reportVersion) == before) return true;
            }
            return false;
        }

        /// <summary>The engine frame at the end of the last block written (0 before one).</summary>
        public long SlotsFrame => _slotsFrame;
    }
}
