// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §2.2, D3 and D4, M3).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// What a note can change about one of its envelopes (sound phase 6): the time of each of its
    /// three stages, the bend of the attack's and the release's curves, and its peak level. Each
    /// is a destination of the instrument, so a route or a per-voice offset reaches it. 0 is "as
    /// the patch".
    /// </summary>
    public enum StageFactor
    {
        /// <summary>The attack's time, in octaves: × 2^x.</summary>
        Attack,
        /// <summary>The decay's time (every segment from the attack to the sustain, a loop's included), in octaves.</summary>
        Decay,
        /// <summary>The release's time (every segment after the gate goes off), in octaves.</summary>
        Release,
        /// <summary>Added to the attack's curve; the sum within ±1.</summary>
        AttackCurve,
        /// <summary>Added to the release's curve; the sum within ±1.</summary>
        ReleaseCurve,
        /// <summary>The envelope's output × max(0, 1 + v), v within ±1; on the amplitude envelope, added to <c>Level</c>.</summary>
        Peak,
    }

    /// <summary>The units and limits of the stage factors (sound phase 6, D3).</summary>
    public static class StageFactors
    {
        public static bool IsTime(StageFactor f) => f <= StageFactor.Release;
        public static bool IsCurve(StageFactor f) => f == StageFactor.AttackCurve || f == StageFactor.ReleaseCurve;

        /// <summary>The range a per-voice offset on a factor is clamped to: ±6 octaves, a bend ±2, a peak ±1.</summary>
        public static float OffsetLimit(StageFactor f) =>
            IsTime(f) ? BreakpointEnvelope.MaxTimeOctaves : IsCurve(f) ? BreakpointEnvelope.MaxBend : 1f;

        /// <summary>A peak factor as the gain it applies: max(0, 1 + v), v within ±1.</summary>
        public static float PeakGain(float v) => math.max(0f, 1f + math.clamp(v, -1f, 1f));
    }
}
