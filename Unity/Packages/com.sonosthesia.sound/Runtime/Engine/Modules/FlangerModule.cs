// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3): a modulated comb (J. Dattorro, "Effect
// Design, Part 2: Delay-Line Modulation and Chorus", JAES 45(10), 1997 [memory]), with feedback of
// either sign.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Cells: delay, feedback, depth, rate, spread. The combing comes from the slot's mix, deepest at one half.</summary>
    unsafe struct FlangerModule : IStereoModule
    {
        const float MaxDelaySeconds = 0.01f;
        /// <summary>How much of the delay a depth of 1 sweeps, either side.</summary>
        const float Sweep = 0.95f;

        DelayLine _left, _right;
        double _phase;

        static int Length(float sampleRate) => DelayLine.LengthFor((int)(2f * MaxDelaySeconds * sampleRate) + 4);

        public static long LineFloats(float sampleRate) => 2L * Length(sampleRate);

        public void Init(float* lines, float sampleRate)
        {
            _left.Init(lines, Length(sampleRate));
            _right.Init(lines + Length(sampleRate), Length(sampleRate));
        }

        public void Reset()
        {
            _left.Clear();
            _right.Clear();
            _phase = 0;
        }

        public void Begin(in ModuleContext c) { }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            DelayLine a = _left, b = _right;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                float delay = c.At(0, ramp) * c.sampleRate, feedback = c.At(1, ramp), depth = Sweep * c.At(2, ramp);
                _phase += c.At(3, ramp) / c.sampleRate;
                if (_phase >= 1.0) _phase -= 1.0;
                float angle = 2f * math.PI * (float)_phase;
                float gain = math.sqrt(1f - feedback * feedback);
                // The line gives its newest sample at 0: read before the write, a delay of d is d - 1 back.
                float l = a.Read(delay * (1f + depth * math.sin(angle)) - 1f);
                float r = b.Read(delay * (1f + depth * math.sin(angle + math.PI * c.At(4, ramp))) - 1f);
                a.Write(left[s] + feedback * l + 1e-18f);
                b.Write(right[s] + feedback * r + 1e-18f);
                left[s] = gain * l;
                right[s] = gain * r;
            }
            _left = a;
            _right = b;
        }
    }
}
