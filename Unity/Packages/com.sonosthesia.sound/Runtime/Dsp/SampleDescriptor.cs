// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9). The levels are those of
// WavetableDescriptor, each at half the rate of the one before; the reads are DelayLine's four
// points and WavetableKernel's twelve.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Where a sample is, for the audio thread: native memory with the sound and copies of it at a
    /// half, a quarter and so on of its rate, so that one played high does not alias. Written whole
    /// on the main thread before an instance reads it, and never rewritten while one can. With no
    /// samples it is empty, and silent.
    /// </summary>
    public unsafe struct SampleDescriptor
    {
        /// <summary>The sound, and five halvings: five octaves above its own rate.</summary>
        public const int LevelCount = 6;
        /// <summary>Samples before the first and after the last of every level, for the reads.</summary>
        public const int Pad = 8;
        /// <summary>What follows the end at level 0, so that every level has its <see cref="Pad"/> after it: a loop goes on there.</summary>
        public const int Guard = Pad << (LevelCount - 1);

        public float* samples;
        /// <summary>The length played, in frames of level 0: to the end of the loop when there is one.</summary>
        public int frames;
        /// <summary>Where the loop starts; -1 for none. It ends at <see cref="frames"/>.</summary>
        public int loopStart;
        public float sampleRate;
        /// <summary>The frequency the sample was recorded at.</summary>
        public float rootHz;

        public bool IsEmpty => samples == null || frames <= 0;
        public bool IsLooped => loopStart >= 0;

        /// <summary>Samples of a level, its pads counted.</summary>
        public static int LevelLength(int frames, int level) => ((frames + Guard) >> level) + 1 + 2 * Pad;

        public static long TotalLength(int frames)
        {
            long total = 0;
            for (int l = 0; l < LevelCount; l++) total += LevelLength(frames, l);
            return total;
        }

        /// <summary>The first sample of a level: what is before it is the pad.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float* Level(int level)
        {
            long at = Pad;
            for (int l = 0; l < level; l++) at += LevelLength(frames, l);
            return samples + at;
        }

        /// <summary>Frames of level 0 a sample of the output passes when the sample sounds at <paramref name="hz"/>.</summary>
        public float Step(float hz, float outputRate) => hz / rootHz * sampleRate / outputRate;

        /// <summary>
        /// The level coordinate of a read, as <see cref="WavetableOscillator.LevelFor"/> gives an
        /// oscillator's: what folds lands above 20 kHz.
        /// </summary>
        public static float LevelFor(float step, float outputRate)
        {
            float limit = 2f * math.max(0.5f, (outputRate - 20000f) / outputRate);
            return math.log2(math.max(step, 1e-6f) / limit);
        }

        /// <summary>The level to read for a coordinate, and how much of the next one, so that a rising note changes level without a jump.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Split(float coordinate, out float upper)
        {
            upper = 0f;
            if (coordinate <= 0f) return 0;
            int level = (int)math.ceil(coordinate);
            if (level >= LevelCount - 1) return LevelCount - 1;
            upper = math.saturate(2f * (coordinate - (level - 1)) - 1f);
            return level;
        }

        /// <summary>A level at a frame of level 0, through four points. From 0 to <see cref="frames"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Read4(float* level, double at)
        {
            int i = (int)at;
            float f = (float)(at - i);
            float y0 = level[i - 1], y1 = level[i], y2 = level[i + 1], y3 = level[i + 2];
            float c1 = 0.5f * (y2 - y0), c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3, c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * f + c2) * f + c1) * f + y1;
        }

        /// <summary>The same through the twelve points of <paramref name="kernel"/> (<see cref="WavetableKernel"/>).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Read12(float* level, double at, float* kernel)
        {
            int i = (int)at;
            float jf = (float)(at - i) * WavetableKernel.Phases;
            int j = math.min((int)jf, WavetableKernel.Phases - 1);
            float g = jf - j;
            float4* r0 = (float4*)(kernel + j * WavetableKernel.Taps), r1 = (float4*)(kernel + (j + 1) * WavetableKernel.Taps);
            float4* x = (float4*)(level + i - WavetableKernel.Centre);
            return math.csum(math.lerp(r0[0], r1[0], g) * x[0] + math.lerp(r0[1], r1[1], g) * x[1] + math.lerp(r0[2], r1[2], g) * x[2]);
        }
    }
}
