// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8). Velvet noise, impulses of either sign
// at one random place in each of a row of equal stretches, is from M. Karjalainen and H. Järveläinen,
// "Reverberation Modeling Using Velvet Noise" (2007).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Noise from dark to bright, dense or as single impulses. Cells: colour, density, kind.</summary>
    unsafe struct NoiseModule : ISourceModule
    {
        /// <summary>The root mean square of the dense noise: the impulses are as strong, until each would pass 1.</summary>
        const float WhiteRms = 0.57735f;

        NoiseColour _noise;
        Random _random;
        float _sampleRate, _toStretch, _toImpulse;
        bool _velvet;

        public void Init(float* lines, float sampleRate)
        {
            _sampleRate = sampleRate;
            Reset(0);
        }

        public void Reset(uint seed)
        {
            _noise.InitQuick(_sampleRate, seed);
            _random = Random.CreateFromIndex(seed ^ 0x9E3779B9u);
            _toStretch = 0f;
            _toImpulse = 0f;
        }

        public void Begin(in ModuleContext c) => _velvet = c.Choice(2) == 1;

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float x;
                if (_velvet)
                {
                    x = 0f;
                    _toImpulse -= 1f;
                    _toStretch -= 1f;
                    if (_toImpulse <= 0f)
                    {
                        float stretch = _sampleRate / c.At(1, ramp);
                        if (_toStretch > -stretch)
                            x = (_random.NextBool() ? 1f : -1f) * math.min(1f, WhiteRms * math.sqrt(stretch));
                        // The place of the next one, in the stretch that follows this one.
                        _toImpulse = _toStretch + stretch * _random.NextFloat();
                        _toStretch += stretch;
                    }
                }
                else x = _noise.noise.Next();
                float y = _noise.Tilt(x, c.At(0, ramp));
                if (mod != null)
                {
                    float depth = cross + crossSlope * ramp;
                    y *= 1f - depth + depth * mod[s];
                }
                output[s] = y;
            }
        }
    }
}
