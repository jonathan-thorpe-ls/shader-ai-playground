// SPDX-License-Identifier: MIT

using System;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>What <see cref="MidiSynthMapper"/> drives: the synthesizer component, or a fake in tests.</summary>
    public interface ISynthTarget
    {
        /// <summary>Returns the voice identifier, or -1.</summary>
        int NoteOn(float pitch, float velocity);
        void NoteOff(int voiceId);
        void AllNotesOff();
        void SetParameter(SubtractiveParam parameter, float value);
    }

    /// <summary>
    /// Maps MIDI messages to synthesizer calls: notes with voice identifiers kept per channel and
    /// key; pitch bend to <see cref="SubtractiveParam.PitchBendSemitones"/>; CC 1 (modulation
    /// wheel) to <see cref="SubtractiveParam.LfoToPitchSemitones"/>; CC 74 to
    /// <see cref="SubtractiveParam.CutoffHz"/> (exponential); CC 7 to
    /// <see cref="SubtractiveParam.MasterGainDb"/>; CC 123 to all notes off.
    /// </summary>
    public sealed class MidiSynthMapper
    {
        public const float MinCutoffHz = 20f;
        public const float MaxCutoffHz = 20000f;
        public const float MinGainDb = -96f;

        /// <summary>Semitones at full pitch bend.</summary>
        public float bendRangeSemitones = 2f;
        /// <summary>Vibrato depth at full modulation wheel.</summary>
        public float modWheelSemitones = 1f;

        readonly int[] _voices = new int[16 * 128];

        public MidiSynthMapper()
        {
            Clear();
        }

        /// <summary>Forgets every held note without sending anything.</summary>
        public void Clear()
        {
            for (int i = 0; i < _voices.Length; i++) _voices[i] = -1;
        }

        /// <summary>Sends a note-off for every note still held, then forgets them.</summary>
        public void ReleaseHeld(ISynthTarget target)
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i] >= 0) target.NoteOff(_voices[i]);
                _voices[i] = -1;
            }
        }

        /// <summary>CC 74: 0 maps to 20 Hz and 127 to 20 kHz, exponentially.</summary>
        public static float CutoffFromController(int value) =>
            MinCutoffHz * (float)Math.Pow(MaxCutoffHz / MinCutoffHz, value / 127.0);

        /// <summary>
        /// Master gain at CC 7 = 127. Kept at the safe default (plan §2, rule 7), so a controller
        /// that sends full volume on connection does not raise the output above -12 dB.
        /// </summary>
        public float maxGainDb = -12f;

        /// <summary>CC 7: <see cref="maxGainDb"/> plus the General MIDI volume curve, 40 log10(value / 127) dB; 0 maps to -96 dB.</summary>
        public float GainDbFromController(int value) =>
            value <= 0 ? MinGainDb : Math.Max(MinGainDb, maxGainDb + 40f * (float)Math.Log10(value / 127.0));

        public void Apply(in MidiMessage m, ISynthTarget target)
        {
            int slot = m.channel * 128 + m.data1;
            switch (m.kind)
            {
                case MidiMessageKind.NoteOn:
                    if (_voices[slot] >= 0) target.NoteOff(_voices[slot]);
                    _voices[slot] = target.NoteOn(m.data1, m.data2 / 127f);
                    break;
                case MidiMessageKind.NoteOff:
                    if (_voices[slot] >= 0)
                    {
                        target.NoteOff(_voices[slot]);
                        _voices[slot] = -1;
                    }
                    break;
                case MidiMessageKind.PitchBend:
                    target.SetParameter(SubtractiveParam.PitchBendSemitones,
                        bendRangeSemitones * (m.bend >= 0 ? m.bend / 8191f : m.bend / 8192f));
                    break;
                case MidiMessageKind.ControlChange:
                    switch (m.data1)
                    {
                        case 1:
                            target.SetParameter(SubtractiveParam.LfoToPitchSemitones, modWheelSemitones * m.data2 / 127f);
                            break;
                        case 7:
                            target.SetParameter(SubtractiveParam.MasterGainDb, GainDbFromController(m.data2));
                            break;
                        case 74:
                            target.SetParameter(SubtractiveParam.CutoffHz, CutoffFromController(m.data2));
                            break;
                        case 123:
                            target.AllNotesOff();
                            Clear();
                            break;
                    }
                    break;
            }
        }
    }
}
