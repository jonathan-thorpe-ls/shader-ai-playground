// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3). Trapezoidal one-pole all-passes in a row
// with their feedback solved in the same sample, as V. Zavalishin, "The Art of VA Filter Design",
// chapters 3 and 5, solves a ladder's.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Cells: centre, feedback, depth, rate, stages, spread. The output is the all-passed signal
    /// alone: the notches come from the slot's mix, deepest at one half.
    /// </summary>
    unsafe struct PhaserModule : IStereoModule
    {
        public const int MaxStages = 12;
        /// <summary>The sweep at a depth of 1: this many octaves either side of the centre.</summary>
        const float DepthOctaves = 3f;

        fixed float _stateL[MaxStages], _stateR[MaxStages];
        double _phase;
        float _fromL, _toL, _fromR, _toR;
        int _stages;

        public void Init(float* lines, float sampleRate) => Reset();

        public void Reset()
        {
            for (int i = 0; i < MaxStages; i++) _stateL[i] = _stateR[i] = 0f;
            _phase = 0;
        }

        /// <summary>G = g / (1 + g) of the stages at a phase of the sweep.</summary>
        internal static float Coefficient(in ModuleContext c, float phase)
        {
            float hz = c.To(0) * math.exp2(DepthOctaves * c.To(2) * math.sin(2f * math.PI * phase));
            float g = math.tan(math.PI * math.clamp(hz, 20f, 0.45f * c.sampleRate) / c.sampleRate);
            return g / (1f + g);
        }

        public void Begin(in ModuleContext c)
        {
            _stages = 2 * (c.Choice(4) + 1);
            _phase += c.To(3) * EngineLimits.ControlBlockFrames / c.sampleRate;
            _phase -= math.floor(_phase);
            float left = Coefficient(c, (float)_phase), right = Coefficient(c, (float)_phase + 0.5f * c.To(5));
            _fromL = c.fresh ? left : _toL;
            _fromR = c.fresh ? right : _toR;
            _toL = left;
            _toR = right;
        }

        /// <summary>One sample through <paramref name="stages"/> all-passes with feedback, G ramped.</summary>
        internal static float Next(float* state, int stages, float x, float G, float feedback)
        {
            // A stage: y = (2G - 1) x + 2 (1 - G) s. In a row: y = a^N x + S. With u = x + k y, y is solved at once.
            float a = 2f * G - 1f, b = 2f * (1f - G);
            float whole = 1f, sum = 0f;
            for (int i = 0; i < stages; i++)
            {
                whole *= a;
                sum = a * sum + b * state[i];
            }
            float u = x + feedback * (whole * x + sum) / (1f - feedback * whole);
            for (int i = 0; i < stages; i++)
            {
                float v = (u - state[i]) * G;
                float low = v + state[i];
                state[i] = low + v;
                u = 2f * low - u;
            }
            return u;
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            fixed (float* l = _stateL)
            fixed (float* r = _stateR)
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    float feedback = c.At(1, ramp);
                    // The resonances rise as 1 / (1 - k): this keeps their loudness near the dry sound's.
                    float gain = math.sqrt(1f - feedback * feedback);
                    left[s] = gain * Next(l, _stages, left[s] + 1e-18f, _fromL + (_toL - _fromL) * ramp, feedback);
                    right[s] = gain * Next(r, _stages, right[s] + 1e-18f, _fromR + (_toR - _fromR) * ramp, feedback);
                }
        }
    }
}
