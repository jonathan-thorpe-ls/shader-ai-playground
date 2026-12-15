// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Uniform white noise in [-1, 1), from the xorshift generator of <see cref="Random"/>. The
    /// same seed gives the same sequence; any seed, zero included, is accepted.
    /// </summary>
    public struct WhiteNoise
    {
        Random _random;

        public void Init(uint seed) => _random = Random.CreateFromIndex(seed);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next() => _random.NextFloat(-1f, 1f);

        public unsafe void Process(float* output, int count)
        {
            for (int i = 0; i < count; i++)
                output[i] = Next();
        }
    }
}
