// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M11).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The drawing of an envelope of up to 64 points (phase 8 plan §5.5): times from the point
    /// before, in seconds or in beats, levels and curves as <see cref="BreakpointEnvelope"/> has
    /// them, a sustain, a loop, a retrigger, and for each point a macro its time or its level can
    /// follow. It is data and not parameters: the control side writes one into native memory and an
    /// event names it (<see cref="SynthEventKind.EnvelopeShape"/>).
    /// </summary>
    public unsafe struct EnvelopeShape
    {
        public const int MaxPoints = 64;
        /// <summary>The longest a segment may take.</summary>
        public const float MaxSeconds = 120f;
        /// <summary>A macro at 1 makes a time up to this many octaves longer or shorter.</summary>
        public const float MacroOctaves = 4f;

        public int count;
        /// <summary>Points, from 0; -1 for none.</summary>
        public int sustain, loopStart, loopEnd;
        /// <summary>The times are in beats of the instrument's tempo, not in seconds.</summary>
        public bool beats;
        /// <summary>While the note is held the envelope starts again this often, in beats; 0 for never.</summary>
        public float retriggerBeats;
        public fixed float time[MaxPoints];
        public fixed float level[MaxPoints];
        public fixed float curve[MaxPoints];
        /// <summary>The macro a point's time and level follow, from 1; 0 for none.</summary>
        public fixed byte timeMacro[MaxPoints];
        public fixed byte levelMacro[MaxPoints];
        /// <summary>What that macro adds when it is at 1: to the time ± <see cref="MacroOctaves"/> octaves of itself, to the level ± 1.</summary>
        public fixed float timeAmount[MaxPoints];
        public fixed float levelAmount[MaxPoints];

        /// <summary>Whether any point follows a macro.</summary>
        public bool FollowsMacros
        {
            get
            {
                for (int i = 0; i < count; i++)
                    if ((timeMacro[i] != 0 && timeAmount[i] != 0f) || (levelMacro[i] != 0 && levelAmount[i] != 0f)) return true;
                return false;
            }
        }

        /// <summary>The macros that move a point, a bit each from bit 0.</summary>
        public int MovingMacros
        {
            get
            {
                int moving = 0;
                for (int i = 0; i < count; i++)
                {
                    if (timeMacro[i] != 0 && timeAmount[i] != 0f) moving |= 1 << timeMacro[i] - 1;
                    if (levelMacro[i] != 0 && levelAmount[i] != 0f) moving |= 1 << levelMacro[i] - 1;
                }
                return moving;
            }
        }

        public void SetPoint(int index, float seconds, float pointLevel, float pointCurve = 0f)
        {
            if ((uint)index >= MaxPoints) return;
            time[index] = seconds;
            level[index] = pointLevel;
            curve[index] = pointCurve;
        }

        /// <summary>Every number in its range, whatever was written: what an envelope is played from is always one that ends or waits.</summary>
        public void Clamp()
        {
            count = math.clamp(count, 2, MaxPoints);
            if (sustain < 1 || sustain >= count) sustain = -1;
            if (loopStart < 0 || loopEnd <= loopStart || loopEnd >= count) loopStart = loopEnd = -1;
            retriggerBeats = math.isfinite(retriggerBeats) && retriggerBeats > 0f ? math.clamp(retriggerBeats, 1f / 16f, 256f) : 0f;
            for (int i = 0; i < MaxPoints; i++)
            {
                time[i] = math.isfinite(time[i]) ? math.clamp(time[i], 0f, MaxSeconds) : 0f;
                level[i] = math.isfinite(level[i]) ? math.saturate(level[i]) : 0f;
                curve[i] = math.isfinite(curve[i]) ? math.clamp(curve[i], -1f, 1f) : 0f;
                if (timeMacro[i] > SemiModularParameters.Macros) timeMacro[i] = 0;
                if (levelMacro[i] > SemiModularParameters.Macros) levelMacro[i] = 0;
                timeAmount[i] = math.isfinite(timeAmount[i]) ? math.clamp(timeAmount[i], -1f, 1f) : 0f;
                levelAmount[i] = math.isfinite(levelAmount[i]) ? math.clamp(levelAmount[i], -1f, 1f) : 0f;
            }
        }

        /// <summary>
        /// The shape a new patch starts from, the wavetable instrument's: up in 5 ms, down to 0.8 in
        /// 200 ms, held there, then to 0 in 200 ms.
        /// </summary>
        public static EnvelopeShape Default()
        {
            var s = new EnvelopeShape { count = 4, sustain = 2, loopStart = -1, loopEnd = -1 };
            s.SetPoint(0, 0f, 0f);
            s.SetPoint(1, 0.005f, 1f);
            s.SetPoint(2, 0.2f, 0.8f);
            s.SetPoint(3, 0.2f, 0f);
            return s;
        }
    }

    /// <summary>
    /// A shape as the notes play it now: in seconds, its macros followed. The engine works it out
    /// once for every note, at a control update, and only when something it depends on has moved.
    /// </summary>
    public unsafe struct PlayedShape
    {
        fixed float _time[EnvelopeShape.MaxPoints];
        fixed float _level[EnvelopeShape.MaxPoints];
        fixed float _curve[EnvelopeShape.MaxPoints];
        int _count, _sustain, _loopStart, _loopEnd;
        public bool endsAtZero;
        /// <summary>Seconds between two retriggers; 0 for none.</summary>
        public float retriggerSeconds;

        /// <param name="macros">The eight macros' values.</param>
        public void Work(in EnvelopeShape shape, float beatSeconds, float* macros)
        {
            _count = shape.count;
            _sustain = shape.sustain;
            _loopStart = shape.loopStart;
            _loopEnd = shape.loopEnd;
            retriggerSeconds = shape.retriggerBeats * beatSeconds;
            float unit = shape.beats ? beatSeconds : 1f;
            for (int i = 0; i < EnvelopeShape.MaxPoints; i++)
            {
                float t = shape.time[i] * unit, l = shape.level[i];
                int byTime = shape.timeMacro[i], byLevel = shape.levelMacro[i];
                if (byTime > 0 && shape.timeAmount[i] != 0f) t *= math.exp2(EnvelopeShape.MacroOctaves * shape.timeAmount[i] * macros[byTime - 1]);
                if (byLevel > 0 && shape.levelAmount[i] != 0f) l = math.saturate(l + shape.levelAmount[i] * macros[byLevel - 1]);
                _time[i] = t;
                _level[i] = l;
                _curve[i] = shape.curve[i];
            }
        }

        /// <summary>The points, for an <see cref="EnvelopeRun"/>. The shape is in native memory: the addresses hold.</summary>
        public EnvelopePoints Points()
        {
            fixed (float* t = _time, l = _level, c = _curve)
                return new EnvelopePoints
                {
                    time = t, level = l, curve = c, count = _count, sustain = _sustain,
                    loopStart = _loopStart, loopEnd = _loopEnd, maxSeconds = EnvelopeShape.MaxSeconds, endsAtZero = endsAtZero,
                };
        }
    }
}
