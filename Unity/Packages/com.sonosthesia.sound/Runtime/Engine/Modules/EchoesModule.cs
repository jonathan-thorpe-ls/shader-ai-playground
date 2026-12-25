// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3): a multi-tap delay; the loop's filters are
// one-poles.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Three echoes of one line, the last of them fed back, so that the pattern repeats. Cells:
    /// time, feedback, spacing, low cut, high cut, width, wobble, and whether the time is in seconds
    /// or in beats. It hears the mid of its two inputs and spreads the echoes left, right and centre.
    /// </summary>
    unsafe struct EchoesModule : IStereoModule
    {
        /// <summary>The longest any tap reaches.</summary>
        public const float MaxSeconds = 5.4f;
        const float WobbleSeconds = 0.003f, WobbleHz = 0.7f;

        DelayLine _line;
        double _phase;
        float _low, _high, _lowCoefficient, _highCoefficient;
        float _timeFrom, _timeTo;

        static int Length(float sampleRate) => DelayLine.LengthFor((int)((MaxSeconds + 2f * WobbleSeconds) * sampleRate) + 4);

        public static long LineFloats(float sampleRate) => Length(sampleRate);

        public void Init(float* lines, float sampleRate) => _line.Init(lines, Length(sampleRate));

        public void Reset()
        {
            _line.Clear();
            _phase = 0;
            _low = _high = 0f;
        }

        public void Begin(in ModuleContext c)
        {
            float time = c.To(0) * (c.Choice(7) == 1 ? c.beatSeconds : 1f);
            _timeFrom = c.fresh ? time : _timeTo;
            _timeTo = time;
            _lowCoefficient = 1f - math.exp(-2f * math.PI * c.To(3) / c.sampleRate);
            _highCoefficient = 1f - math.exp(-2f * math.PI * math.min(c.To(4), 0.49f * c.sampleRate) / c.sampleRate);
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            DelayLine line = _line;
            float longest = MaxSeconds * c.sampleRate, shortest = 2f + 2f * WobbleSeconds * c.sampleRate;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float time = (_timeFrom + (_timeTo - _timeFrom) * ramp) * c.sampleRate, gap = time * c.At(2, ramp);
                _phase += WobbleHz / c.sampleRate;
                if (_phase >= 1.0) _phase -= 1.0;
                float angle = 2f * math.PI * (float)_phase, wobble = c.At(6, ramp) * WobbleSeconds * c.sampleRate;
                float a = line.Read(math.clamp(time, shortest, longest) + wobble * math.sin(angle));
                float b = line.Read(math.clamp(time + gap, shortest, longest) + wobble * math.sin(angle + 2.1f));
                float d = line.Read(math.clamp(time + 2f * gap, shortest, longest) + wobble * math.sin(angle + 4.2f));
                // What goes round loses its lows and its highs at every turn.
                float x = 0.5f * (left[s] + right[s]) + c.At(1, ramp) * d;
                _low += _lowCoefficient * (x - _low);
                _high += _highCoefficient * (x - _low - _high);
                line.Write(_high + 1e-18f);
                // Three gains that add to 1.41 at most on a side: left, right, centre.
                float near = 0.5f + 0.5f * c.At(5, ramp), far = 1f - near;
                left[s] = 0.8f * (near * a + far * b) + 0.4f * d;
                right[s] = 0.8f * (far * a + near * b) + 0.4f * d;
            }
            _line = line;
        }
    }
}
