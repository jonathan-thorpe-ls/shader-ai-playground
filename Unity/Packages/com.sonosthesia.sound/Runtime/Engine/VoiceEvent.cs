// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M6).

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What happened to a note (phase 4 plan §5.4). New kinds are appended.</summary>
    public enum VoiceEventKind : byte
    {
        /// <summary>The note's first sample: its note-on's frame, or the sample after the steal fade it waited for. Carries pitch and velocity.</summary>
        Started,
        /// <summary>The frame of its note-off (or all-notes-off) while it sounded unreleased.</summary>
        Released,
        /// <summary>The first silent frame: the control update that found its envelope finished, or the sample after a steal's fade.</summary>
        Ended,
        /// <summary>The frame another note took it; <see cref="VoiceEvent.otherVoiceId"/> is the note that took it.</summary>
        Stolen,
        /// <summary>The scraped resonator (phase 4, M12): a strike's first sample; <see cref="VoiceEvent.value0"/> its position, <see cref="VoiceEvent.value1"/> its strength.</summary>
        Struck,
    }

    /// <summary>
    /// One thing that happened to a note, at the engine frame it happened (phase 4 plan §5.4, M6).
    /// The engine records them as it renders; the list is the same for every host block size.
    /// </summary>
    public struct VoiceEvent
    {
        public long frame;
        public int voiceId;
        public VoiceEventKind kind;
        /// <summary>The slot the note is in.</summary>
        public int slot;
        /// <summary><see cref="VoiceEventKind.Started"/>: the pitch (MIDI note units).</summary>
        public float value0;
        /// <summary><see cref="VoiceEventKind.Started"/>: the velocity, 0..1.</summary>
        public float value1;
        /// <summary><see cref="VoiceEventKind.Stolen"/>: the note that took the slot; otherwise -1.</summary>
        public int otherVoiceId;

        public static VoiceEvent Make(VoiceEventKind kind, long frame, int voiceId, int slot, float value0 = 0f, float value1 = 0f, int other = -1) =>
            new VoiceEvent { kind = kind, frame = frame, voiceId = voiceId, slot = slot, value0 = value0, value1 = value1, otherVoiceId = other };

        public override string ToString() =>
            kind == VoiceEventKind.Started ? FormattableStringInvariant($"{frame} {kind} {voiceId} slot {slot} pitch {value0} velocity {value1}")
            : kind == VoiceEventKind.Stolen ? FormattableStringInvariant($"{frame} {kind} {voiceId} slot {slot} by {otherVoiceId}")
            : FormattableStringInvariant($"{frame} {kind} {voiceId} slot {slot}");

        static string FormattableStringInvariant(System.FormattableString s) => System.FormattableString.Invariant(s);
    }

    /// <summary>
    /// The engine's buffer of voice events (phase 4 plan §5.4, M6): filled while rendering, emptied
    /// by the host after each block. Fixed capacity; an event that does not fit is dropped and counted.
    /// </summary>
    public unsafe struct VoiceEventSink
    {
        public const int Capacity = 512;

        internal VoiceEvent* items;
        internal int count;
        internal long dropped;

        public int Count => count;
        public long Dropped => dropped;

        /// <summary>An event by its place; after <see cref="SortReady"/> the ready ones are first.</summary>
        public VoiceEvent this[int index] => items[index];

        /// <summary>An empty buffer in native memory, for an engine to keep; <see cref="Destroy"/> frees it.</summary>
        public static VoiceEventSink* Create()
        {
            VoiceEventSink* sink = EngineMemory.Alloc<VoiceEventSink>(1);
            sink->items = EngineMemory.Alloc<VoiceEvent>(Capacity);
            return sink;
        }

        public static void Destroy(VoiceEventSink* sink)
        {
            if (sink == null) return;
            EngineMemory.Free(sink->items);
            EngineMemory.Free(sink);
        }

        public void Add(in VoiceEvent e)
        {
            if (count >= Capacity)
            {
                dropped++;
                return;
            }
            items[count++] = e;
        }

        /// <summary>
        /// Orders the events with a frame before <paramref name="frame"/> (those that can no longer be
        /// joined by another of the same frame) by frame, then slot, keeping the order they happened in
        /// for one slot and frame, and moves them to the front. Returns how many. Insertion sort: there
        /// are a few per block.
        /// </summary>
        public int SortReady(long frame)
        {
            int ready = 0;
            // Ready ones first, in their recorded order (stable partition).
            for (int i = 0; i < count; i++)
            {
                if (items[i].frame >= frame) continue;
                VoiceEvent e = items[i];
                for (int j = i; j > ready; j--) items[j] = items[j - 1];
                items[ready++] = e;
            }
            for (int i = 1; i < ready; i++)
            {
                VoiceEvent e = items[i];
                int j = i - 1;
                while (j >= 0 && (items[j].frame > e.frame || (items[j].frame == e.frame && items[j].slot > e.slot)))
                {
                    items[j + 1] = items[j];
                    j--;
                }
                items[j + 1] = e;
            }
            return ready;
        }

        /// <summary>Keeps the first <paramref name="n"/> events, in the order they came, and forgets the rest.</summary>
        public void Truncate(int n)
        {
            if (n >= 0 && n < count) count = n;
        }

        /// <summary>Removes the first <paramref name="n"/> events.</summary>
        public void Consume(int n)
        {
            if (n <= 0) return;
            if (n >= count)
            {
                count = 0;
                return;
            }
            for (int i = n; i < count; i++) items[i - n] = items[i];
            count -= n;
        }
    }
}
