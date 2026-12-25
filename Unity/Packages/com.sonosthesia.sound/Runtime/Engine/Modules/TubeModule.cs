// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M4) from J. O. Smith, "Physical Audio Signal
// Processing", the chapters on digital waveguides [memory]: an ideal string or tube is two waves
// going opposite ways, and a point along it hears the sum of both. The two waves are kept in one
// loop, and the place where the sound enters is moved out of the loop into a comb before it (the
// commuted form), so the module needs two delay lines.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A resonating length that the sound enters at one point and leaves at two. Cells: tune,
    /// feedback, damping, input, left pickup, right pickup, ends (alike, or one inverted: the odd
    /// harmonics alone, an octave down).
    /// </summary>
    unsafe struct TubeModule : IStereoModule
    {
        public const float MinHz = 20f, MaxFeedback = 0.985f;

        DelayLine _input, _loop;
        float _low, _coefficient;
        float _lengthFrom, _lengthTo;

        static int Length(float sampleRate) => DelayLine.LengthFor((int)(sampleRate / MinHz) + 8);

        public static long LineFloats(float sampleRate) => 2L * Length(sampleRate);

        public void Init(float* lines, float sampleRate)
        {
            _input.Init(lines, Length(sampleRate));
            _loop.Init(lines + Length(sampleRate), Length(sampleRate));
        }

        public void Reset()
        {
            _input.Clear();
            _loop.Clear();
            _low = 0f;
        }

        public void Begin(in ModuleContext c)
        {
            float cutoff = math.min(c.To(2), 0.45f * c.sampleRate);
            _coefficient = 1f - math.exp(-2f * math.PI * cutoff / c.sampleRate);
            // The loop's low-pass delays by about (1 - a) / a samples, which the length gives back.
            float length = math.max(8f, c.sampleRate / c.To(0) - (1f - _coefficient) / _coefficient);
            _lengthFrom = c.fresh ? length : _lengthTo;
            _lengthTo = length;
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            DelayLine input = _input, loop = _loop;
            float end = c.Choice(6) == 1 ? -1f : 1f;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float length = _lengthFrom + (_lengthTo - _lengthFrom) * ramp, feedback = MaxFeedback * c.At(1, ramp);
                input.Write(0.5f * (left[s] + right[s]));
                // Entering at a point is entering twice: at once, and again off the near end.
                float x = input.Tap(0) - input.Read(math.max(1f, length * c.At(3, ramp)));
                _low += _coefficient * (loop.Read(length - 1f) - _low);
                loop.Write(x + end * feedback * _low + 1e-18f);
                float gain = 0.5f * math.sqrt(1f - feedback * feedback);
                float a = length * c.At(4, ramp), b = length * c.At(5, ramp);
                left[s] = gain * (loop.Read(math.max(1f, 0.5f * a)) - end * loop.Read(math.max(1f, length - 0.5f * a - 1f)));
                right[s] = gain * (loop.Read(math.max(1f, 0.5f * b)) - end * loop.Read(math.max(1f, length - 0.5f * b - 1f)));
            }
            _input = input;
            _loop = loop;
        }
    }
}
