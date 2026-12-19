// SPDX-License-Identifier: MIT

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>The LFO's shapes. New ones are appended (phase 5, M4 added the five after <see cref="Triangle"/>).</summary>
    public enum LfoShape : byte
    {
        Sine,
        Triangle,
        /// <summary>A rising ramp, starting at 0 (phase 5).</summary>
        RampUp,
        /// <summary>A falling ramp, starting at 0 (phase 5).</summary>
        RampDown,
        /// <summary>+1 for the first half of the cycle, -1 for the second (phase 5).</summary>
        Square,
        /// <summary>A new random value at each cycle, held through it (phase 5).</summary>
        SampleAndHold,
        /// <summary>A new random value at each cycle, reached by a half cosine from the last (phase 5).</summary>
        SmoothRandom,
    }

    /// <summary>
    /// Low-frequency oscillator advanced once per update (the engine updates it once per control
    /// block). Output in [-1, 1]; sine, triangle and the ramps start at 0, the first three rising.
    /// Not band-limited. The random shapes draw from their own generator (xorshift32, G. Marsaglia,
    /// "Xorshift RNGs", 2003), seeded by <see cref="Seed"/>: the same seed gives the same values.
    /// </summary>
    public struct Lfo
    {
        public Phasor phasor;
        public LfoShape shape;
        uint _random;
        float _from, _to;
        float _lastPhase;

        /// <param name="updateRate">Updates per second.</param>
        public void Init(float updateRate)
        {
            phasor.Init(updateRate);
            Seed(1);
        }

        public void Reset(float startPhase = 0f)
        {
            phasor.Reset(startPhase);
            _lastPhase = startPhase;
        }

        public void SetRate(float hz) => phasor.SetFrequency(hz);

        /// <summary>Seeds the random shapes and draws their first two values (a note-triggered LFO is seeded per note, M4).</summary>
        public void Seed(uint seed)
        {
            _random = seed == 0 ? 0x9E3779B9u : seed;
            _from = Draw();
            _to = Draw();
        }

        float Draw()
        {
            uint x = _random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _random = x;
            return (x >> 8) * (2f / 16777216f) - 1f;
        }

        /// <summary>Returns the value at the current phase, then advances one update.</summary>
        public float Next()
        {
            float t = phasor.Next();
            if (shape == LfoShape.Sine) return math.sin(2f * math.PI * t);
            if (shape == LfoShape.Triangle)
            {
                float u = t + 0.25f;
                u -= math.floor(u);
                return 1f - 4f * math.abs(u - 0.5f);
            }
            // The random shapes move on to a new value when the phase wraps.
            if (t < _lastPhase && (shape == LfoShape.SampleAndHold || shape == LfoShape.SmoothRandom))
            {
                _from = _to;
                _to = Draw();
            }
            _lastPhase = t;
            switch (shape)
            {
                case LfoShape.RampUp:
                {
                    float u = t + 0.5f;
                    return 2f * (u - math.floor(u)) - 1f;
                }
                case LfoShape.RampDown:
                {
                    float u = t + 0.5f;
                    return 1f - 2f * (u - math.floor(u));
                }
                case LfoShape.Square:
                    return t < 0.5f ? 1f : -1f;
                case LfoShape.SampleAndHold:
                    return _from;
                default:
                    return _from + (_to - _from) * (0.5f - 0.5f * math.cos(math.PI * t));
            }
        }
    }
}
