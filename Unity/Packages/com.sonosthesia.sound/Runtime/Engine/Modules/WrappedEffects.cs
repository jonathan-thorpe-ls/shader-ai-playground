// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M2): the chorus, delay, reverb and equaliser
// that phases 2 and 5 built, as modules. The sound is their primitives', sample for sample.

using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Cells: rate, depth.</summary>
    unsafe struct ChorusModule : IStereoModule
    {
        StereoChorus _chorus;

        public static long LineFloats(float sampleRate) => 2L * StereoChorus.LineLength(sampleRate);

        public void Init(float* lines, float sampleRate) => _chorus.Init(lines, lines + StereoChorus.LineLength(sampleRate), sampleRate);

        public void Reset() => _chorus.Clear();

        public void Begin(in ModuleContext c) => _chorus.SetRate(c.To(0));

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            StereoChorus chorus = _chorus;
            for (int s = 0; s < n; s++)
            {
                chorus.depth = c.At(1, (step + s + 1) * ModuleContext.InvBlock);
                chorus.Next(left[s], right[s], out left[s], out right[s]);
            }
            _chorus = chorus;
        }
    }

    /// <summary>Cells: time, feedback.</summary>
    unsafe struct DelayModule : IStereoModule
    {
        StereoDelay _delay;

        public static long LineFloats(float sampleRate) => 2L * StereoDelay.LineLength(sampleRate);

        public void Init(float* lines, float sampleRate) => _delay.Init(lines, lines + StereoDelay.LineLength(sampleRate), sampleRate);

        public void Reset() => _delay.Clear();

        public void Begin(in ModuleContext c) { }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            StereoDelay delay = _delay;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                delay.Next(left[s], right[s], c.At(0, ramp) * c.sampleRate, c.At(1, ramp), out left[s], out right[s]);
            }
            _delay = delay;
        }
    }

    /// <summary>Cells: decay, damping. It hears the mid of its two inputs.</summary>
    unsafe struct ReverbModule : IStereoModule
    {
        FdnReverb _reverb;

        public static long LineFloats(float sampleRate) => FdnReverb.RequiredFloats(sampleRate);

        public void Init(float* lines, float sampleRate) => _reverb.Init(lines, sampleRate);

        public void Reset() => _reverb.Clear();

        public void Begin(in ModuleContext c)
        {
            _reverb.SetDecay(c.To(0));
            _reverb.SetDamping(c.To(1));
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            for (int s = 0; s < n; s++) _reverb.Next(0.5f * (left[s] + right[s]), out left[s], out right[s]);
        }
    }

    /// <summary>Cells: low gain, mid frequency, mid gain, high gain.</summary>
    unsafe struct EqualiserModule : IStereoModule
    {
        WavetableEq _eq;

        public void Init(float* lines, float sampleRate) => _eq = default;

        public void Reset() => _eq.Reset();

        public void Begin(in ModuleContext c) => _eq.Set(c.sampleRate, c.To(0), c.To(1), c.To(2), c.To(3));

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            WavetableEq eq = _eq;
            for (int s = 0; s < n; s++) eq.Next(ref left[s], ref right[s]);
            _eq = eq;
        }
    }
}
