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
        /// <summary>
        /// A global parameter moves linearly to <c>value0</c> over <c>value1</c> frames instead of its
        /// smoothing time, for this move only (phase 4 plan §5.2, M2). The ramp is rounded up to whole
        /// control blocks, one at least, and begins at the first control update at or after the
        /// event; a parameter that is not smoothed changes at once.
        /// </summary>
        RampParameter,
        /// <summary>
        /// The offset of one modulation destination (<c>parameter</c>, a <see cref="ModDestination"/>)
        /// on one note moves linearly to <c>value0</c>, in the destination's real unit, over
        /// <c>value1</c> frames (phase 4 plan §5.2, M3).
        /// </summary>
        VoiceParameter,
        /// <summary>
        /// The scraped resonator (phase 4 plan §5.6, M12): a strike at exactly this frame;
        /// <c>value0</c> the position 0..1, <c>value1</c> the strength 0..1. The synth ignores it.
        /// </summary>
        Strike,
        /// <summary>
        /// One note's own base value of a destination (<c>parameter</c>), in the unit of the
        /// parameter it replaces, in place of the patch's (sound phase 6, M5, D9): <c>value0</c>
        /// the value, or NaN to return the note to the patch; <c>value1</c> the ramp in frames.
        /// Routes and offsets still add to it.
        /// </summary>
        VoiceValue,
        /// <summary>
        /// The semi-modular instrument (phase 8, M11): envelope <c>parameter</c> takes the shape in
        /// cell <c>value0</c> of the instrument's bank.
        /// </summary>
        EnvelopeShape,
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

        /// <summary>A global parameter ramps to <paramref name="value"/> over <paramref name="rampFrames"/> (phase 4, M2).</summary>
        public static SynthEvent Ramp(long time, SubtractiveParam parameter, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.RampParameter, parameter = (int)parameter, value0 = value, value1 = rampFrames };

        /// <summary>One note's offset on a destination ramps to <paramref name="value"/> over <paramref name="rampFrames"/> (phase 4, M3).</summary>
        public static SynthEvent VoiceParameter(long time, int voiceId, ModDestination destination, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = voiceId, parameter = (int)destination, value0 = value, value1 = rampFrames };

        /// <summary>One note's own base value of a destination, by index, ramping over <paramref name="rampFrames"/> (sound phase 6, M5).</summary>
        public static SynthEvent VoiceValue(long time, int voiceId, int destination, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceValue, voiceId = voiceId, parameter = destination, value0 = value, value1 = rampFrames };

        /// <summary>One note returns to the patch's value of a destination, by index (sound phase 6, M5).</summary>
        public static SynthEvent ClearVoiceValue(long time, int voiceId, int destination) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceValue, voiceId = voiceId, parameter = destination, value0 = float.NaN };
    }
}
