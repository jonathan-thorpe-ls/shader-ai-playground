// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Sine oscillator over a <see cref="Phasor"/>. Output in [-1, 1].
    /// </summary>
    public struct SineOscillator
    {
        public Phasor phasor;

        public void Init(float sampleRate) => phasor.Init(sampleRate);

        public void Reset(float startPhase = 0f) => phasor.Reset(startPhase);

        public void SetFrequency(float hz) => phasor.SetFrequency(hz);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next() => math.sin(2f * math.PI * phasor.Next());

        /// <summary>Writes <paramref name="count"/> samples to <paramref name="output"/>.</summary>
        public unsafe void Process(float* output, int count)
        {
            for (int i = 0; i < count; i++)
                output[i] = Next();
        }
    }
}
