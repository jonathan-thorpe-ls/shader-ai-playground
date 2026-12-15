// SPDX-License-Identifier: MIT

namespace Sonosthesia.Sound.Engine
{
    public enum SynthEventKind : byte
    {
        NoteOn,
        NoteOff,
        AllNotesOff,
        SetParameter,
        /// <summary>Sets one expression of one note (phase 2 plan §7.8).</summary>
        NoteExpression,
    }

    public struct SynthEvent
    {
        /// <summary>Absolute engine frame at which the event applies; 0 = as soon as possible.</summary>
        public long time;
        public SynthEventKind kind;
        /// <summary>NoteOn, NoteOff, NoteExpression: chosen by the caller.</summary>
        public int voiceId;
        /// <summary>SetParameter: index into the instrument's parameter table. NoteExpression: the <see cref="Engine.NoteExpression"/>.</summary>
        public int parameter;
        /// <summary>NoteOn: pitch in MIDI note units, fractional allowed. SetParameter: target value. NoteExpression: -1..1.</summary>
        public float value0;
        /// <summary>NoteOn: velocity 0..1.</summary>
        public float value1;

        public static SynthEvent NoteOn(long time, int voiceId, float pitch, float velocity) =>
            new SynthEvent { time = time, kind = SynthEventKind.NoteOn, voiceId = voiceId, value0 = pitch, value1 = velocity };

        public static SynthEvent NoteOff(long time, int voiceId) =>
            new SynthEvent { time = time, kind = SynthEventKind.NoteOff, voiceId = voiceId };

        public static SynthEvent AllNotesOff(long time) =>
            new SynthEvent { time = time, kind = SynthEventKind.AllNotesOff };

        public static SynthEvent SetParameter(long time, SubtractiveParam parameter, float value) =>
            new SynthEvent { time = time, kind = SynthEventKind.SetParameter, parameter = (int)parameter, value0 = value };

        public static SynthEvent Expression(long time, int voiceId, NoteExpression expression, float value) =>
            new SynthEvent { time = time, kind = SynthEventKind.NoteExpression, voiceId = voiceId, parameter = (int)expression, value0 = value };
    }
}
