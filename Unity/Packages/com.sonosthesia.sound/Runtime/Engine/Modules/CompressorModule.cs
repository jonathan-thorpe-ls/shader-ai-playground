// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3) from D. Giannoulis, M. Massberg and
// J. D. Reiss, "Digital Dynamic Range Compressor Design - A Tutorial and Analysis", JAES 60(6),
// 2012 [memory]: the feed-forward design they recommend, a soft-knee gain computer in decibels
// followed by the smooth, decoupled peak detector. Both sides share one gain.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Cells: threshold, ratio, make-up, attack, release, knee.</summary>
    unsafe struct CompressorModule : IStereoModule
    {
        const float FloorDb = -120f;
        const float DbPerOctave = 6.0205999f;

        float _held, _reduction, _attack, _release;

        /// <summary>The gain taken away now, in decibels, 0 or more.</summary>
        public float ReductionDb => _reduction;

        public void Init(float* lines, float sampleRate) => Reset();

        public void Reset() => _held = _reduction = 0f;

        public void Begin(in ModuleContext c)
        {
            _attack = math.exp(-1f / math.max(1f, c.To(3) * c.sampleRate));
            _release = math.exp(-1f / math.max(1f, c.To(4) * c.sampleRate));
        }

        /// <summary>How far a level over the threshold by <paramref name="over"/> is brought down, both in decibels.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Reduction(float over, float slope, float knee)
        {
            float into = over + 0.5f * knee;
            if (into <= 0f) return 0f;
            if (into >= knee) return slope * over;
            return slope * into * into / (2f * knee);
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            float held = _held, reduction = _reduction, attack = _attack, release = _release;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float peak = math.max(math.abs(left[s]), math.abs(right[s]));
                float level = peak > 1e-6f ? DbPerOctave * math.log2(peak) : FloorDb;
                float wanted = Reduction(level - c.At(0, ramp), 1f - 1f / c.At(1, ramp), c.At(5, ramp));
                // Decoupled: the release holds the peak, the attack smooths what is held.
                held = math.max(wanted, release * held + (1f - release) * wanted);
                reduction = attack * reduction + (1f - attack) * held;
                float gain = math.exp2((c.At(2, ramp) - reduction) * (1f / DbPerOctave));
                left[s] *= gain;
                right[s] *= gain;
            }
            // Under a ten-thousandth of a decibel nothing is left to release.
            _held = held < 1e-4f ? 0f : held;
            _reduction = reduction < 1e-4f && _held == 0f ? 0f : reduction;
        }
    }
}
