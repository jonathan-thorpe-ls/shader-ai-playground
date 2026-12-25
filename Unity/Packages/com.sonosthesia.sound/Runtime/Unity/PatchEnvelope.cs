// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M13).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>One point of a stored envelope: see <see cref="EnvelopeShape"/>.</summary>
    [Serializable]
    public struct PatchPoint
    {
        public float time, level, curve;
        /// <summary>The macros the time and the level follow, from 1; 0 for none.</summary>
        public int timeMacro, levelMacro;
        public float timeAmount, levelAmount;
    }

    /// <summary>An <see cref="EnvelopeShape"/> as a patch stores it (phase 8, M13).</summary>
    [Serializable]
    public sealed class PatchEnvelope
    {
        /// <summary>Points, from 0; -1 for none.</summary>
        public int sustain = -1, loopStart = -1, loopEnd = -1;
        public bool beats;
        public float retriggerBeats;
        public List<PatchPoint> points = new List<PatchPoint>();

        public unsafe PatchEnvelope(in EnvelopeShape shape)
        {
            sustain = shape.sustain;
            loopStart = shape.loopStart;
            loopEnd = shape.loopEnd;
            beats = shape.beats;
            retriggerBeats = shape.retriggerBeats;
            for (int i = 0; i < shape.count; i++)
                points.Add(new PatchPoint
                {
                    time = shape.time[i], level = shape.level[i], curve = shape.curve[i],
                    timeMacro = shape.timeMacro[i], levelMacro = shape.levelMacro[i], timeAmount = shape.timeAmount[i], levelAmount = shape.levelAmount[i],
                });
        }

        public PatchEnvelope() { }

        public PatchEnvelope Clone() => new PatchEnvelope { sustain = sustain, loopStart = loopStart, loopEnd = loopEnd, beats = beats, retriggerBeats = retriggerBeats, points = new List<PatchPoint>(points) };

        /// <summary>The shape, with every number in its range; the default for an envelope of fewer than two points.</summary>
        public unsafe EnvelopeShape ToShape()
        {
            if (points == null || points.Count < 2) return EnvelopeShape.Default();
            var s = new EnvelopeShape { count = points.Count, sustain = sustain, loopStart = loopStart, loopEnd = loopEnd, beats = beats, retriggerBeats = retriggerBeats };
            for (int i = 0; i < points.Count && i < EnvelopeShape.MaxPoints; i++)
            {
                PatchPoint p = points[i];
                s.SetPoint(i, p.time, p.level, p.curve);
                s.timeMacro[i] = MacroOf(p.timeMacro);
                s.levelMacro[i] = MacroOf(p.levelMacro);
                s.timeAmount[i] = p.timeAmount;
                s.levelAmount[i] = p.levelAmount;
            }
            s.Clamp();
            return s;
        }

        static byte MacroOf(int macro) => macro >= 1 && macro <= SemiModularParameters.Macros ? (byte)macro : (byte)0;
    }
}
