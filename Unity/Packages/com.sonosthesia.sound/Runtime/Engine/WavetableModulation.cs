// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.4 and §5.7, M8): the units of the wavetable
// synthesizer's destinations, the limits of its per-voice offsets, and its modulators (an LFO or
// a step sequence, free-running or restarted by each note), shared by the synthesizer and its voice.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// One modulator of the wavetable synthesizer (plan §5.4): an <see cref="Lfo"/> or a
    /// <see cref="StepModulator"/>, by its <c>Kind</c>, at a free rate or a tempo division. The
    /// synthesizer runs the free-running ones once for every note; each voice runs its own
    /// note-triggered ones, restarted with the note.
    /// </summary>
    public unsafe struct WavetableModulator
    {
        public Lfo lfo;
        public StepModulator steps;
        float _stepRate;

        public void Init(float updateRate)
        {
            lfo.Init(updateRate);
            steps.Init(updateRate);
            _stepRate = -1f;
        }

        /// <summary>From the start of its cycle, its random shapes seeded (a note-triggered modulator, at each note).</summary>
        public void Restart(uint seed)
        {
            lfo.Reset();
            lfo.Seed(seed);
            steps.Reset();
            _stepRate = -1f;
        }

        public static ModulatorKind Kind(float* values, int k) => (ModulatorKind)(int)values[(int)WavetableParameters.ModulatorBase(k)];
        public static ModulatorTrigger Trigger(float* values, int k) => (ModulatorTrigger)(int)values[(int)WavetableParameters.ModulatorBase(k) + 5];

        /// <summary>Cycles (an LFO) or steps (a sequence) a second: <c>Rate</c>, or with <c>Sync</c> one division of <c>Tempo</c>; times 2^<paramref name="octaves"/>.</summary>
        public static float Hz(float* values, int k, float octaves)
        {
            int b = (int)WavetableParameters.ModulatorBase(k);
            float hz = values[b + 3] >= 0.5f
                ? SyncDivisions.Hz((SyncDivision)math.clamp((int)values[b + 4], 0, SyncDivisions.Count - 1), values[(int)WavetableParam.Tempo])
                : values[b + 2];
            return octaves == 0f ? hz : hz * math.exp2(octaves);
        }

        /// <summary>Reads modulator <paramref name="k"/>'s settings, sets its rate, returns its value at this update and advances it one update.</summary>
        public float Next(float* values, int k, float octaves)
        {
            int b = (int)WavetableParameters.ModulatorBase(k);
            float hz = Hz(values, k, octaves);
            if (Kind(values, k) == ModulatorKind.Lfo)
            {
                lfo.shape = (LfoShape)math.clamp((int)values[b + 1], 0, (int)LfoShape.SmoothRandom);
                lfo.SetRate(hz);
                return lfo.Next();
            }
            steps.SetCount((int)values[b + 6]);
            steps.glide = values[b + 7];
            for (int s = 0; s < steps.Count; s++) steps.SetStep(s, values[b + WavetableParameters.ModulatorHeader + s]);
            // A step sequence keeps its place from a count of updates: its rate is set only when it changes.
            if (hz != _stepRate)
            {
                steps.SetRate(hz);
                _stepRate = hz;
            }
            return steps.Next();
        }
    }

    /// <summary>The units of the wavetable synthesizer's destinations (plan §5.7, M8).</summary>
    public static class WavetableModulation
    {
        /// <summary>
        /// What a route's whole amount (1) is in the destination's real unit, the unit of its
        /// per-voice offset: 24 semitones for a pitch, 8 octaves for a cutoff, 4 octaves for a
        /// modulator's rate, 50 cents for the unison detune, the parameter's own range otherwise.
        /// </summary>
        public static float Unit(WavetableDestination destination)
        {
            switch (destination)
            {
                case WavetableDestination.Pitch:
                case WavetableDestination.Osc1Pitch:
                case WavetableDestination.Osc2Pitch:
                case WavetableDestination.Osc3Pitch:
                case WavetableDestination.ModOscPitch: return 24f;
                case WavetableDestination.Cutoff:
                case WavetableDestination.Filter1Cutoff:
                case WavetableDestination.Filter2Cutoff: return 8f;
                case WavetableDestination.UnisonDetune: return 50f;
                case WavetableDestination.Modulator1Rate:
                case WavetableDestination.Modulator2Rate:
                case WavetableDestination.Modulator3Rate:
                case WavetableDestination.Modulator4Rate: return 4f;
                case WavetableDestination.None: return 0f;
                default: return 1f;
            }
        }

        /// <summary>
        /// The range a per-voice offset is clamped to when it is sent, in the destination's real
        /// unit: pitch ±96 semitones (an oscillator's or the modulation oscillator's ±48), cutoff
        /// ±10 octaves, a modulator's rate ±8 octaves, detune ±50 cents, pan and noise colour ±2,
        /// warp ±2, level −1..1, the rest ±1.
        /// </summary>
        public static void OffsetLimits(WavetableDestination destination, out float min, out float max)
        {
            float m;
            switch (destination)
            {
                case WavetableDestination.Pitch: m = 96f; break;
                case WavetableDestination.Osc1Pitch:
                case WavetableDestination.Osc2Pitch:
                case WavetableDestination.Osc3Pitch:
                case WavetableDestination.ModOscPitch: m = 48f; break;
                case WavetableDestination.Cutoff:
                case WavetableDestination.Filter1Cutoff:
                case WavetableDestination.Filter2Cutoff: m = 10f; break;
                case WavetableDestination.Modulator1Rate:
                case WavetableDestination.Modulator2Rate:
                case WavetableDestination.Modulator3Rate:
                case WavetableDestination.Modulator4Rate: m = 8f; break;
                case WavetableDestination.UnisonDetune: m = 50f; break;
                case WavetableDestination.Pan:
                case WavetableDestination.NoiseColour:
                case WavetableDestination.Osc1Warp:
                case WavetableDestination.Osc2Warp:
                case WavetableDestination.Osc3Warp: m = 2f; break;
                case WavetableDestination.None: m = 0f; break;
                default: m = 1f; break;
            }
            min = -m;
            max = m;
        }

        /// <summary>Whether a source is the same for every note (the mod wheel, the macros); the free-running modulators are too, when free.</summary>
        public static bool IsGlobal(WavetableSource source) =>
            source == WavetableSource.ModWheel || (source >= WavetableSource.Macro1 && source <= WavetableSource.Macro8);
    }
}
