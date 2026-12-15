// SPDX-License-Identifier: MIT

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum LfoShape : byte
    {
        Sine,
        Triangle,
    }

    /// <summary>
    /// Low-frequency oscillator advanced once per update (the engine updates it once per control
    /// block). Output in [-1, 1]; both shapes start at 0 rising. Not band-limited.
    /// </summary>
    public struct Lfo
    {
        public Phasor phasor;
        public LfoShape shape;

        /// <param name="updateRate">Updates per second.</param>
        public void Init(float updateRate) => phasor.Init(updateRate);

        public void Reset(float startPhase = 0f) => phasor.Reset(startPhase);

        public void SetRate(float hz) => phasor.SetFrequency(hz);

        /// <summary>Returns the value at the current phase, then advances one update.</summary>
        public float Next()
        {
            float t = phasor.Next();
            if (shape == LfoShape.Sine) return math.sin(2f * math.PI * t);
            float u = t + 0.25f;
            u -= math.floor(u);
            return 1f - 4f * math.abs(u - 0.5f);
        }
    }
}
