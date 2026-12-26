// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M10), after WavetableSynth's note handling,
// which stays as it is: the rules are the same, for any voice that has this interface.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What a <see cref="NoteAllocator{TVoice}"/> asks of a voice: a <see cref="NoteSlot"/> and the sound around it.</summary>
    public interface INoteVoice
    {
        bool IsActive { get; }
        bool IsFading { get; }
        bool HasPending { get; }
        /// <summary>Released or finished: the first choice when a note must go.</summary>
        bool IsReleased { get; }
        long Age { get; }
        long PendingAge { get; }
        /// <summary>The note in the slot, also while it fades; -1 when free.</summary>
        int SlotNoteId { get; }
        /// <summary>The note sounding; -1 when free or fading.</summary>
        int Id { get; }

        void Start(int id, float pitch, float velocity, long age, float glideFrom);
        /// <summary>Another note in the same slot, gliding there.</summary>
        void Retarget(int id, float pitch, float velocity, long age, bool restart);
        void Fade();
        void SetPending(int id, float pitch, float velocity, long age, float glideFrom);
        bool NoteOff(int id);
        bool AllNotesOff();
        void MarkStart(long frame);
        void Emit(VoiceEventKind kind, long frame, int id, float value0 = 0f, float value1 = 0f, int other = -1);
    }

    /// <summary>
    /// Which slot a note goes to (phase 8, M10): eight notes in nine slots, the oldest released note
    /// giving way, else the oldest, and the mono and legato modes with the notes held. The wavetable
    /// instrument's rules, for a voice of any kind: a generic struct, so Burst calls the voice directly.
    /// </summary>
    public unsafe struct NoteAllocator<TVoice> where TVoice : unmanaged, INoteVoice
    {
        const int Slots = EngineLimits.SlotCount;
        /// <summary>Notes held in mono and legato modes, newest last.</summary>
        public const int StackDepth = 8;

        public TVoice* voices;
        long _age;
        float _lastPitch;
        bool _hasLastPitch;
        public long steals;
        public long firstSteal;
        fixed int _heldId[StackDepth];
        fixed float _heldPitch[StackDepth];
        fixed float _heldVelocity[StackDepth];
        int _held;

        public int Held => _held;

        public void Init(TVoice* slots)
        {
            voices = slots;
            firstSteal = -1;
        }

        /// <summary>Every voice was silenced.</summary>
        public void Forget() => _held = 0;

        public void NoteOn(WavetableVoiceMode mode, long frame, int id, float pitch, float velocity)
        {
            if (mode == WavetableVoiceMode.Poly) Poly(frame, id, pitch, velocity);
            else Mono(mode, frame, id, pitch, velocity);
        }

        public void NoteOff(WavetableVoiceMode mode, long frame, int id)
        {
            if (Release(id, out bool newest) && newest && _held > 0 && mode != WavetableVoiceMode.Poly)
            {
                // The note sounding was released while others are held: return to the newest of them.
                int slot = Sounding();
                if (slot >= 0 && voices[slot].Id == id)
                {
                    int top = _held - 1;
                    Retarget(slot, frame, _heldId[top], _heldPitch[top], _heldVelocity[top], mode == WavetableVoiceMode.Mono);
                    return;
                }
            }
            for (int v = 0; v < Slots; v++)
                if (voices[v].NoteOff(id)) voices[v].Emit(VoiceEventKind.Released, frame, id);
        }

        public void AllNotesOff(long frame)
        {
            _held = 0;
            for (int v = 0; v < Slots; v++)
                if (voices[v].AllNotesOff()) voices[v].Emit(VoiceEventKind.Released, frame, voices[v].SlotNoteId);
        }

        float GlideFrom(float pitch)
        {
            float from = _hasLastPitch ? _lastPitch : pitch;
            _lastPitch = pitch;
            _hasLastPitch = true;
            return from;
        }

        void StartIn(int slot, long frame, int id, float pitch, float velocity, long age, float glideFrom)
        {
            voices[slot].Start(id, pitch, velocity, age, glideFrom);
            voices[slot].MarkStart(frame);
            voices[slot].Emit(VoiceEventKind.Started, frame, id, pitch, math.saturate(velocity));
        }

        void Poly(long frame, int id, float pitch, float velocity)
        {
            long age = ++_age;
            float glideFrom = GlideFrom(pitch);
            int free = -1, notes = 0;
            for (int v = 0; v < Slots; v++)
            {
                if (!voices[v].IsActive)
                {
                    if (free < 0) free = v;
                    continue;
                }
                if (!voices[v].IsFading) notes++;
                if (voices[v].HasPending) notes++;
            }
            if (notes < EngineLimits.MaxVoices)
            {
                if (free >= 0)
                {
                    StartIn(free, frame, id, pitch, velocity, age, glideFrom);
                    return;
                }
                for (int v = 0; v < Slots; v++)
                {
                    if (!voices[v].IsFading || voices[v].HasPending) continue;
                    voices[v].SetPending(id, pitch, velocity, age, glideFrom);
                    return;
                }
            }

            steals++;
            if (firstSteal < 0) firstSteal = frame;
            int victim = -1;
            bool victimReleased = false;
            for (int v = 0; v < Slots; v++)
            {
                if (!voices[v].IsActive || voices[v].IsFading) continue;
                bool released = voices[v].IsReleased;
                if (victim < 0 || (released && !victimReleased) || (released == victimReleased && voices[v].Age < voices[victim].Age))
                {
                    victim = v;
                    victimReleased = released;
                }
            }
            if (victim >= 0)
            {
                voices[victim].Emit(VoiceEventKind.Stolen, frame, voices[victim].SlotNoteId, other: id);
                voices[victim].Fade();
                if (free >= 0) StartIn(free, frame, id, pitch, velocity, age, glideFrom);
                else voices[victim].SetPending(id, pitch, velocity, age, glideFrom);
                return;
            }
            int replace = 0;
            for (int v = 0; v < Slots; v++)
                if (voices[v].HasPending && (!voices[replace].HasPending || voices[v].PendingAge < voices[replace].PendingAge)) replace = v;
            voices[replace].SetPending(id, pitch, velocity, age, glideFrom);
        }

        // ------------------------------------------------------------------ mono and legato

        /// <summary>The slot of the newest note sounding and not fading, or -1.</summary>
        int Sounding()
        {
            int best = -1;
            for (int v = 0; v < Slots; v++)
                if (voices[v].IsActive && !voices[v].IsFading && (best < 0 || voices[v].Age > voices[best].Age)) best = v;
            return best;
        }

        /// <summary>Takes a note from those held. True when it was there; <paramref name="newest"/> when it was the last to come.</summary>
        bool Release(int id, out bool newest)
        {
            newest = false;
            for (int k = 0; k < _held; k++)
            {
                if (_heldId[k] != id) continue;
                newest = k == _held - 1;
                for (int j = k + 1; j < _held; j++)
                {
                    _heldId[j - 1] = _heldId[j];
                    _heldPitch[j - 1] = _heldPitch[j];
                    _heldVelocity[j - 1] = _heldVelocity[j];
                }
                _held--;
                return true;
            }
            return false;
        }

        void Hold(int id, float pitch, float velocity)
        {
            Release(id, out _);
            if (_held == StackDepth) Release(_heldId[0], out _);
            _heldId[_held] = id;
            _heldPitch[_held] = pitch;
            _heldVelocity[_held] = velocity;
            _held++;
        }

        /// <summary>Mono restarts the envelopes; legato keeps them while a note is held, and restarts them when the note that sounds was released.</summary>
        void Mono(WavetableVoiceMode mode, long frame, int id, float pitch, float velocity)
        {
            bool anyHeld = _held > 0;
            Hold(id, pitch, velocity);
            float glideFrom = GlideFrom(pitch);
            int slot = Sounding();
            if (slot >= 0)
            {
                Retarget(slot, frame, id, pitch, velocity, mode == WavetableVoiceMode.Mono || !anyHeld || voices[slot].IsReleased);
                return;
            }
            for (int v = 0; v < Slots; v++)
                if (!voices[v].IsActive)
                {
                    StartIn(v, frame, id, pitch, velocity, ++_age, glideFrom);
                    return;
                }
            // Every slot fades (a switch from poly): wait for one.
            for (int v = 0; v < Slots; v++)
                if (!voices[v].HasPending)
                {
                    voices[v].SetPending(id, pitch, velocity, ++_age, glideFrom);
                    return;
                }
        }

        void Retarget(int slot, long frame, int id, float pitch, float velocity, bool restart)
        {
            int old = voices[slot].SlotNoteId;
            if (old == id)
            {
                voices[slot].Retarget(id, pitch, velocity, voices[slot].Age, restart);
                return;
            }
            // The note that sounded ends here and the new one starts in the same slot.
            if (old >= 0) voices[slot].Emit(VoiceEventKind.Ended, frame, old);
            voices[slot].Retarget(id, pitch, velocity, ++_age, restart);
            voices[slot].MarkStart(frame);
            voices[slot].Emit(VoiceEventKind.Started, frame, id, pitch, math.saturate(velocity));
        }
    }
}
