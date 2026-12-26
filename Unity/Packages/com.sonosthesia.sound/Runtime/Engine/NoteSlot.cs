// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The life of a note in a slot, the same in both note instruments: which note sounds, its fade
    /// when another takes its place, the note that waits for that fade, its expressions, its
    /// absolute values, and what the slot publishes (its events, its peak). The voice that holds it
    /// owns the sound: envelopes, oscillators, filters and offsets.
    /// </summary>
    public unsafe struct NoteSlot
    {
        public int id;
        public bool active;
        public long age;
        public float velocity;
        public LinearSmoother expressionX, expressionY;
        public AbsoluteValues absolute;
        /// <summary>The note's own amount of each macro (Virtual Instrument phase 4, M4).</summary>
        public VoiceMacros macros;

        // The fade of a note whose place was taken.
        public bool fading;
        public int fadeRemaining, fadeFrames;

        // The note waiting for the fade to end.
        public bool hasPending;
        public int pendingId;
        public long pendingAge;
        public float pendingPitch, pendingVelocity, pendingGlideFrom;
        public float pendingX, pendingY;

        /// <summary>The frame of the note's first sample, and the peak of the slot's signal since the host last took it (phase 4, M5).</summary>
        public long startFrame;
        public float peak;
        /// <summary>The engine frame of the first sample of the render in progress.</summary>
        public long renderFrame;
        /// <summary>Where the slot records what happens to its notes (phase 4, M6); null in a voice made alone.</summary>
        VoiceEventSink* _sink;
        int _index;

        /// <summary>Identifier of the note in the slot, also while it fades; -1 when free.</summary>
        public int NoteId => active ? id : -1;
        /// <summary>Identifier of the note sounding, -1 when free or fading.</summary>
        public int SoundingId => active && !fading ? id : -1;
        public int PendingId => hasPending ? pendingId : -1;

        /// <summary>Whether the note with this identifier sounds here, and is not fading.</summary>
        public bool Sounds(int note) => active && !fading && id == note;
        /// <summary>Whether the note with this identifier waits for this slot.</summary>
        public bool Waits(int note) => hasPending && pendingId == note;

        public void Init(float sampleRate, float updateRate, VoiceEventSink* sink, int index)
        {
            _sink = sink;
            _index = index;
            fadeFrames = math.max(1, (int)math.round(EngineLimits.StealFadeSeconds * sampleRate));
            expressionX.Init(updateRate, EngineLimits.ExpressionSeconds, 0f);
            expressionY.Init(updateRate, EngineLimits.ExpressionSeconds, 0f);
        }

        /// <summary>Frees the slot at once, the waiting note with it.</summary>
        public void Reset()
        {
            active = false;
            peak = 0f;
            fading = false;
            hasPending = false;
            id = -1;
            absolute.Reset();
            macros.Clear();
            macros.ClearPending();
        }

        /// <summary>A note starts here, with no expression, no absolute value and no amount of a macro.</summary>
        public void Begin(int note, float noteVelocity, long noteAge)
        {
            active = true;
            fading = false;
            hasPending = false;
            id = note;
            age = noteAge;
            velocity = math.saturate(noteVelocity);
            ClearControls();
        }

        /// <summary>No expression, no absolute value and no amount of a macro, at once.</summary>
        public void ClearControls()
        {
            expressionX.Reset(0f);
            expressionY.Reset(0f);
            absolute.Clear();
            macros.Clear();
        }

        /// <summary>The sounding note fades out over <see cref="EngineLimits.StealFadeSeconds"/> (phase 3, M11).</summary>
        public void Fade()
        {
            if (fading) return;
            fading = true;
            fadeRemaining = fadeFrames;
        }

        /// <summary>This note starts when the fade ends, in place of any that waited.</summary>
        public void SetPending(int note, float pitch, float noteVelocity, long noteAge, float glideFrom)
        {
            hasPending = true;
            pendingId = note;
            pendingPitch = pitch;
            pendingVelocity = noteVelocity;
            pendingAge = noteAge;
            pendingGlideFrom = glideFrom;
            pendingX = pendingY = 0f;
            absolute.ClearPending();
            macros.ClearPending();
        }

        /// <summary>
        /// The fade is over and <paramref name="frame"/> is the note's first silent frame. True when a
        /// note waits: the voice starts it, then calls <see cref="BeginPending"/>. Otherwise the slot is free.
        /// </summary>
        public bool EndFade(long frame)
        {
            fading = false;
            Emit(VoiceEventKind.Ended, frame, id);
            if (hasPending) return true;
            active = false;
            return false;
        }

        /// <summary>
        /// The note that waited has started, its first sample at <paramref name="frame"/>. It moves to
        /// the expressions sent to it while it waited; its absolute values and macros are in force at once.
        /// </summary>
        public void BeginPending(long frame)
        {
            if (pendingX != 0f) expressionX.SetTarget(pendingX);
            if (pendingY != 0f) expressionY.SetTarget(pendingY);
            absolute.TakePending();
            macros.TakePending();
            startFrame = frame;
            Emit(VoiceEventKind.Started, frame, id, pendingPitch, velocity);
        }

        /// <summary>Sets an expression of the note with this identifier, sounding or waiting for this slot.</summary>
        public void SetExpression(int note, int expression, float value)
        {
            value = math.clamp(value, -1f, 1f);
            if (Sounds(note))
            {
                if (expression == (int)NoteExpression.X) expressionX.SetTarget(value);
                else if (expression == (int)NoteExpression.Y) expressionY.SetTarget(value);
            }
            if (Waits(note))
            {
                if (expression == (int)NoteExpression.X) pendingX = value;
                else if (expression == (int)NoteExpression.Y) pendingY = value;
            }
        }

        /// <summary>
        /// Gives the note with this identifier, sounding or waiting, an absolute value, already clamped;
        /// NaN returns it to the patch. <paramref name="current"/> is the value in force without one:
        /// where the first ramp starts. False when no note matches.
        /// </summary>
        public bool SetAbsolute(int note, int destination, float value, int updates, float current)
        {
            bool matched = false;
            if (Sounds(note))
            {
                absolute.Set(destination, value, updates, current);
                matched = true;
            }
            if (Waits(note))
            {
                absolute.SetPending(destination, value);
                matched = true;
            }
            return matched;
        }

        /// <summary>
        /// Gives the note with this identifier, sounding or waiting, its own amount of a macro, within
        /// <see cref="VoiceMacros.Limit"/>, over <paramref name="updates"/> control updates. False when no note matches.
        /// </summary>
        public bool SetMacro(int note, int macro, float amount, int updates)
        {
            if (!math.isfinite(amount)) return false;
            amount = math.clamp(amount, -VoiceMacros.Limit, VoiceMacros.Limit);
            bool matched = false;
            if (Sounds(note))
            {
                macros.Set(macro, amount, updates);
                matched = true;
            }
            if (Waits(note))
            {
                macros.SetPending(macro, amount);
                matched = true;
            }
            return matched;
        }

        /// <summary>A note off: cancels the note if it waits. True when it sounds, and the voice releases it.</summary>
        public bool TakeNoteOff(int note)
        {
            if (Waits(note)) hasPending = false;
            return Sounds(note);
        }

        /// <summary>As <see cref="TakeNoteOff"/>, whatever the notes.</summary>
        public bool TakeAllNotesOff()
        {
            hasPending = false;
            return active && !fading;
        }

        /// <summary>The slot's peak since the last call, which clears it (the host, at the end of each block; phase 4, M5).</summary>
        public float TakePeak()
        {
            float p = peak;
            peak = 0f;
            return p;
        }

        /// <summary>Records a voice event for this slot (phase 4, M6).</summary>
        public void Emit(VoiceEventKind kind, long frame, int note, float value0 = 0f, float value1 = 0f, int other = -1)
        {
            if (_sink != null) _sink->Add(VoiceEvent.Make(kind, frame, note, _index, value0, value1, other));
        }

        /// <param name="released">Whether the note's amplitude envelope was released.</param>
        public VoiceFlags Flags(bool released)
        {
            VoiceFlags flags = VoiceFlags.None;
            if (active) flags |= VoiceFlags.Active;
            if (active && released) flags |= VoiceFlags.Released;
            if (fading) flags |= VoiceFlags.Stolen;
            if (hasPending) flags |= VoiceFlags.Pending;
            return flags;
        }
    }

    /// <summary>
    /// A note's absolute values (sound phase 6, M5, D9), by destination index: the note's own base
    /// in place of the patch's, in the unit of the parameter it replaces, ramped as an offset is.
    /// Destination 0 is none.
    /// </summary>
    public unsafe struct AbsoluteValues
    {
        /// <summary>Destinations an instrument can have, 0 included: one bit each of <see cref="mask"/>.</summary>
        public const int Capacity = 64;

        public fixed float value[Capacity];
        fixed float _target[Capacity];
        fixed float _step[Capacity];
        fixed int _left[Capacity];
        /// <summary>Bit d is set while destination d has an absolute value.</summary>
        public ulong mask;
        // What was sent to the note waiting for the slot.
        fixed float _pending[Capacity];
        ulong _pendingMask;

        public bool Has(int destination) => (mask & (1UL << destination)) != 0;

        public bool TryGet(int destination, out float current)
        {
            current = 0f;
            if (destination <= 0 || destination >= Capacity || !Has(destination)) return false;
            current = value[destination];
            return true;
        }

        public void Reset()
        {
            mask = 0;
            _pendingMask = 0;
        }

        public void Clear() => mask = 0;
        public void ClearPending() => _pendingMask = 0;

        public void Set(int destination, float target, int updates, float current)
        {
            ulong bit = 1UL << destination;
            if (math.isnan(target))
            {
                mask &= ~bit;
                return;
            }
            if ((mask & bit) == 0) value[destination] = current;
            int n = math.max(1, updates);
            _target[destination] = target;
            _step[destination] = (target - value[destination]) / n;
            _left[destination] = n;
            mask |= bit;
        }

        public void SetPending(int destination, float target)
        {
            ulong bit = 1UL << destination;
            if (math.isnan(target))
            {
                _pendingMask &= ~bit;
                return;
            }
            _pending[destination] = target;
            _pendingMask |= bit;
        }

        /// <summary>What was sent to the waiting note is in force from its first sample.</summary>
        public void TakePending()
        {
            mask = _pendingMask;
            for (int d = 1; d < Capacity; d++)
                if ((mask & (1UL << d)) != 0)
                {
                    value[d] = _target[d] = _pending[d];
                    _left[d] = 0;
                }
            _pendingMask = 0;
        }

        /// <summary>One control update.</summary>
        public void Advance()
        {
            if (mask == 0) return;
            for (int d = 1; d < Capacity; d++)
            {
                if ((mask & (1UL << d)) == 0 || _left[d] <= 0) continue;
                value[d] += _step[d];
                if (--_left[d] == 0) value[d] = _target[d];
            }
        }
    }
}
