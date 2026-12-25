// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Burst;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The reverb's loop through Burst, for its timing test (phase 7, M3).</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class FdnReverbBurst
    {
        /// <summary>An impulse of <paramref name="first"/>, then silence; the sum of both outputs.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public static float Run(FdnReverb* reverb, float first, int frames)
        {
            float sum = 0f;
            for (int i = 0; i < frames; i++)
            {
                reverb->Next(i == 0 ? first : 0f, out float a, out float b);
                sum += a + b;
            }
            return sum;
        }
    }
}
