// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 7 plan §6, M3).

using System;
using System.Diagnostics;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// A guard against a slower render that does not depend on the machine's state (phase 7, M3):
    /// the time of a render over the time of a fixed piece of arithmetic, both the best of
    /// interleaved rounds of one session. A busy or throttled machine slows both. It is not a
    /// budget: budgets in multiples of real time are explicit tests of the category
    /// <c>SoundPerformance</c>, for an idle machine.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public static class TimeGuard
    {
        const int ReferenceFrames = 480000;

        /// <summary>Eight resonant two-pole filters with a rational saturator over a ramp: the kind of work a voice does, and no code of the engine.</summary>
        [BurstCompile(CompileSynchronously = true)]
        static float Reference(int frames)
        {
            float4 a1 = 0f, a2 = 0f, b1 = 0f, b2 = 0f, phaseA = new float4(0f, 0.1f, 0.2f, 0.3f), phaseB = phaseA + 0.4f;
            float4 stepA = new float4(0.001f, 0.0013f, 0.0017f, 0.0021f), stepB = stepA * 1.31f;
            float sum = 0f;
            for (int i = 0; i < frames; i++)
            {
                phaseA = math.frac(phaseA + stepA);
                phaseB = math.frac(phaseB + stepB);
                float4 xa = 2f * phaseA - 1f - 0.4f * a2, xb = 2f * phaseB - 1f - 0.4f * b2;
                xa *= (27f + xa * xa) / (27f + 9f * xa * xa);
                xb *= (27f + xb * xb) / (27f + 9f * xb * xb);
                a1 += 0.12f * (xa - a1);
                a2 += 0.12f * (a1 - a2);
                b1 += 0.12f * (xb - b1);
                b2 += 0.12f * (b1 - b2);
                sum += math.csum(a2 + b2);
            }
            return sum;
        }

        /// <summary>The best time of <paramref name="render"/> over the best time of the reference, and both in milliseconds. The first round warms up and is not counted.</summary>
        public static double AgainstReference(Action render, out double renderMs, out double referenceMs, int rounds = 5)
        {
            renderMs = referenceMs = double.MaxValue;
            float sink = 0f;
            for (int round = 0; round <= rounds; round++)
            {
                var watch = Stopwatch.StartNew();
                sink += Reference(ReferenceFrames);
                double reference = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                render();
                double time = watch.Elapsed.TotalMilliseconds;
                if (round == 0) continue;
                referenceMs = Math.Min(referenceMs, reference);
                renderMs = Math.Min(renderMs, time);
            }
            if (float.IsNaN(sink)) throw new InvalidOperationException("the reference is not finite");
            return renderMs / referenceMs;
        }
    }
}
