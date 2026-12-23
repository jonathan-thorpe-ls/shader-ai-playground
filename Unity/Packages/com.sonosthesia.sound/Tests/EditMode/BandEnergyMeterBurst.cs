// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The band meter through Burst, as the host runs it (phase 4, M7), for tests and measurements.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class BandEnergyMeterBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Process(BandEnergyMeter* meter, float* samples, int count) => meter->Process(samples, count);
    }
}
