// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M7), on the state variable filter of this
// package (StateVariableFilter.cs: Simper's linear trapezoidal SVF).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The energy of a signal in eight octave bands (phase 4 plan §5.4, M7): eight state variable
    /// filters in band-pass mode, centred at 62.5 Hz to 8 kHz an octave apart (nominally 63, 125,
    /// 250, 500, 1000, 2000, 4000, 8000), Q 1.41, each scaled by 1 / Q so its gain at the centre is
    /// 1, and the mean square of each band's output over the samples since the last
    /// <see cref="Take"/>. A band whose centre is above 0.45 of the sample rate is left at 0. Equal
    /// Q: each band is twice as wide as the one below, so white noise reads 3 dB more per octave.
    /// </summary>
    public unsafe struct BandEnergyMeter
    {
        public const int Bands = 8;
        public const float Q = 1.41f;
        /// <summary>A band centred above this fraction of the sample rate is not computed.</summary>
        public const float MaxCentreRatio = 0.45f;

        StateVariableFilter _f0, _f1, _f2, _f3, _f4, _f5, _f6, _f7;
        fixed float _sums[Bands];
        int _count;
        /// <summary>Bands computed: those centred at or below <see cref="MaxCentreRatio"/> of the sample rate.</summary>
        int _active;

        /// <summary>The centre of band <paramref name="band"/>: 1000 Hz × 2^(band − 4).</summary>
        public static float Centre(int band) => 1000f * math.exp2(band - 4);

        public int ActiveBands => _active;

        public void Init(float sampleRate)
        {
            _active = 0;
            fixed (StateVariableFilter* f = &_f0)
            {
                for (int b = 0; b < Bands; b++)
                {
                    f[b].Init(sampleRate);
                    f[b].mode = SvfMode.BandPass;
                    f[b].SetCoefficients(Centre(b), Q);
                    if (Centre(b) <= MaxCentreRatio * sampleRate) _active = b + 1;
                }
            }
            Reset();
        }

        /// <summary>Clears the filters and the sums.</summary>
        public void Reset()
        {
            fixed (StateVariableFilter* f = &_f0)
                for (int b = 0; b < Bands; b++) f[b].Reset();
            for (int b = 0; b < Bands; b++) _sums[b] = 0f;
            _count = 0;
        }

        /// <summary>Adds <paramref name="count"/> samples to each band's sum.</summary>
        public void Process(float* samples, int count)
        {
            const float scale = 1f / Q;
            fixed (StateVariableFilter* f = &_f0)
            {
                for (int b = 0; b < _active; b++)
                {
                    ref StateVariableFilter filter = ref f[b];
                    float sum = 0f;
                    for (int i = 0; i < count; i++)
                    {
                        filter.Next(samples[i], out _, out float band, out _);
                        float y = band * scale;
                        sum += y * y;
                    }
                    _sums[b] += sum;
                }
            }
            _count += count;
        }

        /// <summary>Writes the mean square of each band since the last call (0 for a band not computed, or with no sample), then clears the sums.</summary>
        public void Take(float* means)
        {
            float inv = _count > 0 ? 1f / _count : 0f;
            for (int b = 0; b < Bands; b++)
            {
                means[b] = _sums[b] * inv;
                _sums[b] = 0f;
            }
            _count = 0;
        }
    }
}
