// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.4, M4). No outside source.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The beat divisions a synced modulator's cycle (or step) can last (phase 5 plan §5.4): four
    /// bars to a 32nd, with dotted and triplet values. New ones are appended.
    /// </summary>
    public enum SyncDivision : byte
    {
        FourBars, TwoBars, OneBar, Half, Quarter, Eighth, Sixteenth, ThirtySecond,
        HalfDotted, QuarterDotted, EighthDotted, SixteenthDotted,
        HalfTriplet, QuarterTriplet, EighthTriplet, SixteenthTriplet,
    }

    public static class SyncDivisions
    {
        public const int Count = 16;

        /// <summary>Quarter-note beats in one division (a bar is four).</summary>
        public static float Beats(SyncDivision division)
        {
            switch (division)
            {
                case SyncDivision.FourBars: return 16f;
                case SyncDivision.TwoBars: return 8f;
                case SyncDivision.OneBar: return 4f;
                case SyncDivision.Half: return 2f;
                case SyncDivision.Quarter: return 1f;
                case SyncDivision.Eighth: return 0.5f;
                case SyncDivision.Sixteenth: return 0.25f;
                case SyncDivision.ThirtySecond: return 0.125f;
                case SyncDivision.HalfDotted: return 3f;
                case SyncDivision.QuarterDotted: return 1.5f;
                case SyncDivision.EighthDotted: return 0.75f;
                case SyncDivision.SixteenthDotted: return 0.375f;
                case SyncDivision.HalfTriplet: return 4f / 3f;
                case SyncDivision.QuarterTriplet: return 2f / 3f;
                case SyncDivision.EighthTriplet: return 1f / 3f;
                default: return 1f / 6f;
            }
        }

        /// <summary>The rate in hertz of one division at a tempo in beats a minute.</summary>
        public static float Hz(SyncDivision division, float tempo) => math.max(1f, tempo) / 60f / Beats(division);
    }

    /// <summary>
    /// A step modulator (phase 5 plan §5.4), advanced once per update: one to sixteen steps of -1
    /// to 1, played at a rate of steps a second, with a glide from 0 (each step held) to 1 (a
    /// straight line to the next step across the whole step). With glide g, the last g of each
    /// step moves in a straight line to the next step's value. The first value after
    /// <see cref="Reset"/> is step 0's. Steps land on their times: step k starts at update
    /// k / (rate / updateRate), rounded down, whatever the rate's history (the position is the
    /// count of updates since the last change of rate times the rate, in double precision).
    /// </summary>
    public unsafe struct StepModulator
    {
        public const int MaxSteps = 16;

        fixed float _steps[MaxSteps];
        int _count;
        public float glide;
        double _base;
        long _updates;
        double _increment;
        float _updateRate;

        public int Count => _count;
        /// <summary>Steps played since the reset, with the fraction of the current one.</summary>
        public double Position => _base + _updates * _increment;

        /// <summary>The step whose value <see cref="Next"/> returned last, from 0 (phase 7, for a display).</summary>
        public int Playing => (int)(math.floor(_base + math.max(_updates - 1, 0L) * _increment) % _count);

        public void Init(float updateRate)
        {
            _updateRate = updateRate;
            _count = 1;
            glide = 0f;
            Reset();
        }

        public void Reset(double position = 0)
        {
            _base = position;
            _updates = 0;
        }

        public void SetCount(int count) => _count = math.clamp(count, 1, MaxSteps);

        public void SetStep(int index, float value)
        {
            if ((uint)index < MaxSteps) _steps[index] = math.clamp(value, -1f, 1f);
        }

        public float GetStep(int index) => (uint)index < MaxSteps ? _steps[index] : 0f;

        /// <summary>Steps a second.</summary>
        public void SetRate(float stepsPerSecond)
        {
            // The position so far becomes the base, so a new rate takes over from where the steps are.
            _base = Position;
            _updates = 0;
            _increment = stepsPerSecond / (double)_updateRate;
        }

        /// <summary>Returns the value at the current position, then advances one update.</summary>
        public float Next()
        {
            double position = Position;
            double whole = math.floor(position);
            float u = (float)(position - whole);
            int k = (int)(whole % _count);
            float value = _steps[k];
            float g = math.saturate(glide);
            if (g > 0f && u > 1f - g)
            {
                float next = _steps[(k + 1) % _count];
                value += (next - value) * ((u - (1f - g)) / g);
            }
            _updates++;
            return value;
        }
    }
}
