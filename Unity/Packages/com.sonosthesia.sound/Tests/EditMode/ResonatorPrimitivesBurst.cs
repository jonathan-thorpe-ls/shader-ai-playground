// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M11).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The resonator's primitives through Burst (phase 4, M11), as the instrument will run them,
    /// for tests and cost measurements before the instrument exists (M12).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class ResonatorPrimitivesBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessBank(ModalBank* bank, float* input, int inputStride, float* left, float* right, int frames) =>
            bank->Process(input, inputStride, left, right, frames);

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessExciter(ScrapeExciter* exciter, float* output, int frames, float speed, float pressure, float roughness) =>
            exciter->Process(output, frames, speed, pressure, roughness);

        /// <summary>
        /// Four exciters into a bank, in control blocks of <paramref name="block"/> frames: the
        /// shape of the instrument's inner loop (M12), for the cost measurement. The four
        /// excitations are written into <paramref name="scratch"/> (4 × <paramref name="block"/> floats).
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessContacts(ModalBank* bank, ScrapeExciter* exciters, float* scratch, float* left, float* right,
            int frames, int block, float speed, float pressure, float roughness)
        {
            for (int start = 0; start < frames; start += block)
            {
                int n = frames - start < block ? frames - start : block;
                for (int c = 0; c < 4; c++) exciters[c].Process(scratch + c * block, n, speed, pressure, roughness);
                bank->Process(scratch, block, left + start, right + start, n);
            }
        }
    }
}
