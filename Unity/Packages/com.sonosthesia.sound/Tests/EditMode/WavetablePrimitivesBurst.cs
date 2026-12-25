// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.3, M3).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// Burst entry points for phase 5's primitives, so their tests and cost measurements run the
    /// compiled code (as <see cref="ResonatorPrimitivesBurst"/> does for phase 4's).
    /// </summary>
    [BurstCompile]
    public static unsafe class WavetablePrimitivesBurst
    {
        /// <summary>
        /// <paramref name="frames"/> samples of one oscillator in control blocks of
        /// <paramref name="block"/>, the frequency, position and warp amount held.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessOscillator(WavetableOscillator* osc, float* output, int frames, int block,
            float frequencyHz, float position, float warpAmount)
        {
            for (int start = 0; start < frames; start += block)
            {
                int n = frames - start < block ? frames - start : block;
                osc->SetBlock(frequencyHz, position, warpAmount);
                float step = 1f / n;
                for (int i = 0; i < n; i++) output[start + i] = osc->Next((i + 1) * step);
            }
        }

        /// <summary>The comb in control blocks, tuning, feedback and damping held (M5).</summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessComb(CombFilter* comb, float* io, int frames, int block, float hz, float feedback, float dampHz)
        {
            for (int start = 0; start < frames; start += block)
            {
                int n = frames - start < block ? frames - start : block;
                comb->SetBlock(hz, feedback, dampHz);
                float step = 1f / n;
                for (int i = 0; i < n; i++) io[start + i] = comb->Next(io[start + i], (i + 1) * step);
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessDriveFilter(DriveFilter* filter, float* io, int frames)
        {
            for (int i = 0; i < frames; i++) io[i] = filter->Next(io[i]);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessShaper(Shaper* shaper, float* io, int frames, float drive, float holdRatio, float bits)
        {
            for (int i = 0; i < frames; i++) io[i] = shaper->Next(io[i], drive, holdRatio, bits);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessShaperTwice(Shaper* shaper, float* io, int frames, float drive, float wet)
        {
            for (int i = 0; i < frames; i++) io[i] = shaper->NextTwice(io[i], drive, wet);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessBiquad(Biquad* biquad, float* io, int frames)
        {
            for (int i = 0; i < frames; i++) io[i] = biquad->Next(io[i]);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static void ProcessNoiseColour(NoiseColour* noise, float* output, int frames, float colour)
        {
            for (int i = 0; i < frames; i++) output[i] = noise->Next(colour);
        }
    }
}
