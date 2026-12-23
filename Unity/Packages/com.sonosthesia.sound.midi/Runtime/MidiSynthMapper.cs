// SPDX-License-Identifier: MIT

using System;
using Sonosthesia.Midi;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>What <see cref="MidiSynthMapper"/> drives: an instrument, or a fake in tests.</summary>
    public interface ISynthTarget
    {
        /// <summary>Returns the voice identifier, or -1.</summary>
        int NoteOn(float pitch, float velocity);
        void NoteOff(int voiceId);
        void AllNotesOff();
        /// <summary>A performance control, in its own words: a bend from -1 to 1, the wheel from 0 to 1, a gain in dB, a brightness in Hz.</summary>
        void SetPerformance(PerformanceControl control, float value);
    }

    /// <summary>
    /// Maps MIDI messages to an instrument's calls: notes with voice identifiers kept per group
    /// (a port), channel and key; pitch bend to <see cref="PerformanceControl.Bend"/>; CC 1
    /// (modulation wheel) to <see cref="PerformanceControl.ModWheel"/>, a modulation source the
    /// patch routes; CC 74 to <see cref="PerformanceControl.Brightness"/> (exponential); CC 7 to
    /// <see cref="PerformanceControl.GainDb"/>; CC 123 to all notes off.
    /// </summary>
    public sealed class MidiSynthMapper
    {
        public const float MinCutoffHz = 20f;
        public const float MaxCutoffHz = 20000f;
        public const float MinGainDb = -96f;

        readonly int[] _voices = new int[16 * 16 * 128];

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

        /// <summary>A 14-bit bend, centre 8192, as -1 to 1, both ends reached.</summary>
        public static float BendFromValue(int value) => value >= 8192 ? (value - 8192) / 8191f : (value - 8192) / 8192f;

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
            int slot = (m.Group * 16 + m.Channel) * 128 + m.Data1;
            switch (m.Kind)
            {
                case MidiMessageKind.NoteOn when m.Velocity > 0:
                    if (_voices[slot] >= 0) target.NoteOff(_voices[slot]);
                    _voices[slot] = target.NoteOn(m.Key, m.Velocity / 127f);
                    break;
                case MidiMessageKind.NoteOn:
                case MidiMessageKind.NoteOff:
                    if (_voices[slot] >= 0)
                    {
                        target.NoteOff(_voices[slot]);
                        _voices[slot] = -1;
                    }
                    break;
                case MidiMessageKind.PitchBend:
                    target.SetPerformance(PerformanceControl.Bend, BendFromValue(m.PitchBend));
                    break;
                case MidiMessageKind.ControlChange:
                    switch (m.Controller)
                    {
                        case 1:
                            target.SetPerformance(PerformanceControl.ModWheel, m.Value / 127f);
                            break;
                        case 7:
                            target.SetPerformance(PerformanceControl.GainDb, GainDbFromController(m.Value));
                            break;
                        case 74:
                            target.SetPerformance(PerformanceControl.Brightness, CutoffFromController(m.Value));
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
