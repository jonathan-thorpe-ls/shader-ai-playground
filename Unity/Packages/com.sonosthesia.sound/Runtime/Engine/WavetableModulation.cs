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

        // Every method takes a modulator's own twenty-four parameters (phase 8, M11), or an instrument's
        // values and the modulator's number.

        public static ModulatorKind Kind(float* p) => (ModulatorKind)(int)p[0];
        public static ModulatorTrigger Trigger(float* p) => (ModulatorTrigger)(int)p[5];
        public static ModulatorTrigger Trigger(float* values, int k) => Trigger(Of(values, k));
        static float* Of(float* values, int k) => values + (int)WavetableParameters.ModulatorBase(k);

        /// <summary>The step playing, from 0, or -1 for an LFO (phase 7, for a display).</summary>
        public int PlayingStep(float* p) => Kind(p) == ModulatorKind.Steps ? steps.Playing : -1;
        public int PlayingStep(float* values, int k) => PlayingStep(Of(values, k));

        /// <summary>Cycles (an LFO) or steps (a sequence) a second: <c>Rate</c>, or with <c>Sync</c> one division of <paramref name="tempo"/>; times 2^<paramref name="octaves"/>.</summary>
        public static float Hz(float* p, float tempo, float octaves)
        {
            float hz = p[3] >= 0.5f
                ? SyncDivisions.Hz((SyncDivision)math.clamp((int)p[4], 0, SyncDivisions.Count - 1), tempo)
                : p[2];
            return octaves == 0f ? hz : hz * math.exp2(octaves);
        }

        public float Next(float* values, int k, float octaves) => Next(Of(values, k), values[(int)WavetableParam.Tempo], octaves);

        /// <summary>Reads the modulator's settings, sets its rate, returns its value at this update and advances it one update.</summary>
        public float Next(float* p, float tempo, float octaves)
        {
            float hz = Hz(p, tempo, octaves);
            if (Kind(p) == ModulatorKind.Lfo)
            {
                lfo.shape = (LfoShape)math.clamp((int)p[1], 0, (int)LfoShape.SmoothRandom);
                lfo.SetRate(hz);
                return lfo.Next();
            }
            steps.SetCount((int)p[6]);
            steps.glide = p[7];
            for (int s = 0; s < steps.Count; s++) steps.SetStep(s, p[WavetableParameters.ModulatorHeader + s]);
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
                default:
                    // A stage time (phase 6): a whole amount is the whole range, 6 octaves.
                    if (WavetableParameters.IsStageFactor(destination, out _, out StageFactor f) && StageFactors.IsTime(f))
                        return BreakpointEnvelope.MaxTimeOctaves;
                    return 1f;
            }
        }

        /// <summary>
        /// The range a per-voice offset is clamped to when it is sent, in the destination's real
        /// unit: a stage time ±6 octaves, a curve bend ±2, a peak level ±1 (phase 6); pitch ±96 semitones (an oscillator's or the modulation oscillator's ±48), cutoff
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
                default:
                    if (WavetableParameters.IsStageFactor(destination, out _, out StageFactor f)) m = StageFactors.OffsetLimit(f);
                    else m = 1f;
                    break;
            }
            min = -m;
            max = m;
        }

        /// <summary>
        /// The parameters a note's absolute value of <paramref name="destination"/> replaces (sound
        /// phase 6, M5, D9): <paramref name="count"/> of them from <paramref name="first"/>, one
        /// <paramref name="stride"/> apart (<c>Position</c> and <c>Cutoff</c> reach every
        /// oscillator's or filter's; the specific destinations are written after them, so they
        /// win). False for <c>Pitch</c>, whose base is the note's pitch, and for the stage factors,
        /// whose base is 0.
        /// </summary>
        public static bool BaseParameters(WavetableDestination destination, out WavetableParam first, out int count, out int stride)
        {
            count = 1;
            stride = 0;
            first = WavetableParam.MasterGainDb;
            switch (destination)
            {
                case WavetableDestination.Osc1Pitch:
                case WavetableDestination.Osc2Pitch:
                case WavetableDestination.Osc3Pitch:
                    first = WavetableParameters.Osc(destination - WavetableDestination.Osc1Pitch, WavetableParam.Osc1Pitch); return true;
                case WavetableDestination.ModOscPitch: first = WavetableParam.ModOscPitch; return true;
                case WavetableDestination.Position:
                    first = WavetableParam.Osc1Position;
                    count = WavetableParameters.Oscillators;
                    stride = WavetableParameters.OscillatorStride;
                    return true;
                case WavetableDestination.Osc1Position:
                case WavetableDestination.Osc2Position:
                case WavetableDestination.Osc3Position:
                    first = WavetableParameters.Osc(destination - WavetableDestination.Osc1Position, WavetableParam.Osc1Position); return true;
                case WavetableDestination.Osc1Warp:
                case WavetableDestination.Osc2Warp:
                case WavetableDestination.Osc3Warp:
                    first = WavetableParameters.Osc(destination - WavetableDestination.Osc1Warp, WavetableParam.Osc1WarpAmount); return true;
                case WavetableDestination.Osc1Level:
                case WavetableDestination.Osc2Level:
                case WavetableDestination.Osc3Level:
                    first = WavetableParameters.Osc(destination - WavetableDestination.Osc1Level, WavetableParam.Osc1Level); return true;
                case WavetableDestination.NoiseLevel: first = WavetableParam.NoiseLevel; return true;
                case WavetableDestination.NoiseColour: first = WavetableParam.NoiseColour; return true;
                case WavetableDestination.RingAmount: first = WavetableParam.RingAmount; return true;
                case WavetableDestination.PhaseAmount: first = WavetableParam.PhaseAmount; return true;
                case WavetableDestination.PositionAmount: first = WavetableParam.PositionAmount; return true;
                case WavetableDestination.FilterFmAmount: first = WavetableParam.FilterFmAmount; return true;
                case WavetableDestination.Cutoff:
                    first = WavetableParam.Filter1Cutoff;
                    count = WavetableParameters.Filters;
                    stride = WavetableParameters.FilterStride;
                    return true;
                case WavetableDestination.Filter1Cutoff:
                case WavetableDestination.Filter2Cutoff:
                    first = WavetableParameters.Filter(destination - WavetableDestination.Filter1Cutoff, WavetableParam.Filter1Cutoff); return true;
                case WavetableDestination.Filter1Resonance:
                case WavetableDestination.Filter2Resonance:
                    first = WavetableParameters.Filter(destination - WavetableDestination.Filter1Resonance, WavetableParam.Filter1Resonance); return true;
                case WavetableDestination.FilterSerial: first = WavetableParam.FilterSerial; return true;
                case WavetableDestination.FilterMix: first = WavetableParam.FilterMix; return true;
                case WavetableDestination.FeedbackAmount: first = WavetableParam.FeedbackAmount; return true;
                case WavetableDestination.Insert1Amount:
                case WavetableDestination.Insert2Amount:
                    first = WavetableParameters.Insert(destination - WavetableDestination.Insert1Amount, WavetableParam.Insert1Amount); return true;
                case WavetableDestination.Level: first = WavetableParam.AmpLevel; return true;
                case WavetableDestination.Pan: first = WavetableParam.Pan; return true;
                case WavetableDestination.UnisonDetune: first = WavetableParam.UnisonDetuneCents; return true;
                case WavetableDestination.Modulator1Rate:
                case WavetableDestination.Modulator2Rate:
                case WavetableDestination.Modulator3Rate:
                case WavetableDestination.Modulator4Rate:
                    first = WavetableParameters.ModulatorBase(destination - WavetableDestination.Modulator1Rate) + 2; return true;
                default: return false;
            }
        }

        /// <summary>The highest pitch an absolute <c>Pitch</c> may take, in MIDI note units (the lowest is 0).</summary>
        public const float MaxAbsolutePitch = 135f;

        /// <summary>
        /// An absolute value of <paramref name="destination"/> clamped to what it may be (sound phase
        /// 6, M5): its parameter's range, a pitch 0 to <see cref="MaxAbsolutePitch"/>, a stage factor
        /// its offset limits. The value is returned unchanged for None.
        /// </summary>
        public static float ClampAbsolute(WavetableDestination destination, float value)
        {
            if (destination == WavetableDestination.Pitch) return math.clamp(value, 0f, MaxAbsolutePitch);
            if (BaseParameters(destination, out WavetableParam first, out _, out _)) return WavetableParameters.Spec(first).Clamp(value);
            if (WavetableParameters.IsStageFactor(destination, out _, out StageFactor f))
            {
                float m = StageFactors.OffsetLimit(f);
                return math.clamp(value, -m, m);
            }
            return value;
        }

        /// <summary>A source as a route's scale: a macro below 0 closes the route (Virtual Instrument phase 4, D7).</summary>
        public static float AsScale(int source, float value) =>
            source >= (int)WavetableSource.Macro1 && source <= (int)WavetableSource.Macro8 ? VoiceMacros.AsScale(value) : value;

        /// <summary>Whether a source is the same for every note (the mod wheel, the macros); the free-running modulators are too, when free.</summary>
        public static bool IsGlobal(WavetableSource source) =>
            source == WavetableSource.ModWheel || (source >= WavetableSource.Macro1 && source <= WavetableSource.Macro8);
    }
}
