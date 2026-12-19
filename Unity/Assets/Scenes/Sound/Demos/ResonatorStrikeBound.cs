// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16: the resonator's periodic bound).

using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The largest strike strength an environment sends a resonator, as its decay time rises
    /// (phase 5 plan §5.13). Strikes repeated at one of the body's modes' periods build that mode
    /// up, and a long decay lets them build further; phase 4's bound (strikes every 10 ms at random
    /// places) did not cover it. <c>ResonatorPeriodicBoundTests</c> measured the worst peak of
    /// full-strength strikes repeated at each of the first eight modes' periods for ten seconds, at
    /// the extremes of phase 4's rule 8 (every shape, brightness -1 and 1) and the default master
    /// gain of -12 dB, without the limiter (M16, 2026-12-18): 0.73 at a decay of 1 s, 1.44 at 2 s,
    /// 7.1 at 10 s, 13.8 at 20 s, always the first mode of the bar at brightness -1. The worst
    /// peak grows in proportion to the decay, so <see cref="Scale"/> is
    /// <see cref="ReferenceDecaySeconds"/> over the decay, at most 1, which keeps every measured
    /// case at 0.9 or under. The engine is not changed (phase 5 plan §3, rule 3): the scenes scale
    /// their strikes.
    /// </summary>
    public static class ResonatorStrikeBound
    {
        /// <summary>The master gain the bound was measured at, in dB (the resonator's default).</summary>
        public const float MeasuredMasterDb = -12f;
        /// <summary>The peak the scale keeps the worst case at or under.</summary>
        public const float TargetPeak = 0.9f;
        /// <summary>The decay time, in seconds, up to which strikes keep their full strength.</summary>
        public const float ReferenceDecaySeconds = 1.2f;

        /// <summary>
        /// The factor to multiply a strike's strength by for a body of this decay time at this
        /// master gain: <see cref="ReferenceDecaySeconds"/> over the decay, made smaller by a master
        /// gain above -12 dB (the engine is linear), and never above 1.
        /// </summary>
        public static float Scale(float decaySeconds, float masterGainDb = MeasuredMasterDb)
        {
            float scale = ReferenceDecaySeconds / Mathf.Max(decaySeconds, 1e-4f);
            if (masterGainDb > MeasuredMasterDb) scale *= Mathf.Pow(10f, (MeasuredMasterDb - masterGainDb) / 20f);
            return Mathf.Min(1f, scale);
        }
    }
}
