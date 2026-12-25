// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M11), derived here rather than from a
// source: each mode is a decaying complex phasor, z[n] = r e^(i w) z[n-1] + g x[n], with output
// y[n] = Re z[n]. The update is a rotation by w scaled by r, so |z| does not depend on w and a
// frequency change moves the phase without touching the amplitude (unlike the direct form
// y[n] = 2 r cos w y[n-1] - r^2 y[n-2] + x[n], whose stored samples imply an amplitude for the
// old w). This is the "coupled form" / complex one-pole resonator the plan names (Mathews and
// Smith, 2003); that paper was read after this file was written: same rotation, heard as Im z. r = 10^(-3 / (T60 fs)) gives a fall of
// 60 dB in T60. An impulse of 1 gives y[0] = g and |y[n]| = g r^n |cos(w n)| after, so the
// peak is g. Modal synthesis as a method: J.-M. Adrien (1991), P. Cook, "Real Sound Synthesis
// for Interactive Applications" (2002); neither was followed for code.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// A bank of up to <see cref="MaxModes"/> two-pole resonators (modes), each with a frequency,
    /// a decay time and a gain, over memory the caller supplies, four modes per <c>float4</c>
    /// lane group. Each mode is driven by a weighted sum of up to <see cref="MaxInputs"/> input
    /// signals (the weight of input <c>c</c> on mode <c>k</c>, for example sin(π k x) for a contact
    /// at position x), and added to the left and right outputs with its own pan gains. A mode at or
    /// above <see cref="MaxFrequencyRatio"/> of the sample rate, or at 0 Hz or below, is silent. The
    /// bank keeps each mode's peak since <see cref="ClearPeaks"/>. Coefficients may change between
    /// calls to <see cref="Process"/> while the modes ring (a sweep), with no jump in amplitude.
    /// </summary>
    public unsafe struct ModalBank
    {
        public const int MaxModes = 32;
        public const int MaxInputs = 8;
        /// <summary>A mode at or above this fraction of the sample rate is silent.</summary>
        public const float MaxFrequencyRatio = 0.45f;
        /// <summary>States smaller than this after a block are set to 0, so a tail never reaches denormal range.</summary>
        public const float FlushBelow = 1e-20f;

        // Per group of four modes: the state (re, im), the rotation (c = r cos w, s = r sin w),
        // the input gain, the pan gains, the peak; then one weight row per input (the weight's
        // target), then one delta row per input (the ramp's step: the weight sounding at a sample
        // is target - delta * the ramp's samples still to go after it).
        const int Re = 0, Im = 1, C = 2, S = 3, Gain = 4, Left = 5, Right = 6, PeakField = 7, Fields = 8;

        float4* _m;
        int _modes, _groups, _inputs, _stride;
        /// <summary>Samples left in the weights' ramp (<see cref="StartRamps"/>).</summary>
        int _rampLeft;
        float _sampleRate;

        public static int Groups(int modes) => (math.clamp(modes, 1, MaxModes) + 3) / 4;

        /// <summary>The number of <c>float4</c>s the bank needs for this many modes and inputs.</summary>
        public static int Float4sFor(int modes, int inputs) => Groups(modes) * (Fields + 2 * math.clamp(inputs, 1, MaxInputs));

        public int Modes => _modes;
        public int Inputs => _inputs;
        public float SampleRate => _sampleRate;

        /// <summary>
        /// Uses <paramref name="memory"/> (<see cref="Float4sFor"/> <c>float4</c>s, 16-byte aligned) for
        /// <paramref name="modes"/> modes and <paramref name="inputs"/> inputs. Every mode starts
        /// silent (0 Hz, gain 0), panned 1 to both sides, with every weight 0.
        /// </summary>
        public void Init(float4* memory, int modes, int inputs, float sampleRate)
        {
            _m = memory;
            _modes = math.clamp(modes, 1, MaxModes);
            _inputs = math.clamp(inputs, 1, MaxInputs);
            _groups = Groups(_modes);
            _stride = Fields + 2 * _inputs;
            _rampLeft = 0;
            _sampleRate = sampleRate;
            for (int i = 0; i < _groups * _stride; i++) _m[i] = float4.zero;
            for (int g = 0; g < _groups; g++)
            {
                _m[g * _stride + Left] = 1f;
                _m[g * _stride + Right] = 1f;
            }
        }

        /// <summary>Silences every mode now (the states, not the settings) and clears the peaks.</summary>
        public void Reset()
        {
            for (int g = 0; g < _groups; g++)
            {
                float4* m = _m + g * _stride;
                m[Re] = float4.zero;
                m[Im] = float4.zero;
                m[PeakField] = float4.zero;
            }
        }

        /// <summary>
        /// Mode <paramref name="k"/>: rings at <paramref name="frequencyHz"/>, falls by 60 dB in
        /// <paramref name="decaySeconds"/> (at least one sample), and an impulse of 1 at its input
        /// gives a peak of <paramref name="gain"/>. Silent at or above
        /// <see cref="MaxFrequencyRatio"/> of the sample rate or at 0 Hz or below.
        /// </summary>
        public void SetMode(int k, float frequencyHz, float decaySeconds, float gain)
        {
            if ((uint)k >= (uint)_modes) return;
            float4* m = _m + (k >> 2) * _stride;
            int lane = k & 3;
            if (!(frequencyHz > 0f) || frequencyHz >= MaxFrequencyRatio * _sampleRate)
            {
                m[C][lane] = 0f;
                m[S][lane] = 0f;
                m[Gain][lane] = 0f;
                return;
            }
            double w = 2.0 * math.PI_DBL * frequencyHz / _sampleRate;
            double r = math.pow(10.0, -3.0 / (math.max(decaySeconds * (double)_sampleRate, 1.0)));
            m[C][lane] = (float)(r * math.cos(w));
            m[S][lane] = (float)(r * math.sin(w));
            m[Gain][lane] = gain;
        }

        /// <summary>The gains of mode <paramref name="k"/> into the left and right outputs (1 and 1 at first).</summary>
        public void SetPan(int k, float left, float right)
        {
            if ((uint)k >= (uint)_modes) return;
            float4* m = _m + (k >> 2) * _stride;
            m[Left][k & 3] = left;
            m[Right][k & 3] = right;
        }

        /// <summary>The weight of input <paramref name="input"/> on mode <paramref name="k"/> (0 at first), from the next sample, ending any ramp of it.</summary>
        public void SetWeight(int input, int k, float weight)
        {
            if ((uint)k >= (uint)_modes || (uint)input >= (uint)_inputs) return;
            float4* m = _m + (k >> 2) * _stride;
            m[Fields + input][k & 3] = weight;
            m[Fields + _inputs + input][k & 3] = 0f;
        }

        /// <summary>
        /// Starts a ramp of <paramref name="frames"/> samples for the weights given to
        /// <see cref="RampWeight"/> until the next call: each moves linearly from where it is to
        /// its target, reached at the ramp's last sample, across however many calls to
        /// <see cref="Process"/>. Any ramp still running ends at its target now.
        /// </summary>
        public void StartRamps(int frames)
        {
            int rows = _inputs;
            for (int g = 0; g < _groups; g++)
            {
                float4* d = _m + g * _stride + Fields + rows;
                for (int ch = 0; ch < rows; ch++) d[ch] = float4.zero;
            }
            _rampLeft = math.max(0, frames);
        }

        /// <summary>The weight of input <paramref name="input"/> on mode <paramref name="k"/> moves to <paramref name="target"/> over the ramp <see cref="StartRamps"/> started (at once with no ramp running).</summary>
        public void RampWeight(int input, int k, float target)
        {
            if ((uint)k >= (uint)_modes || (uint)input >= (uint)_inputs) return;
            float4* m = _m + (k >> 2) * _stride;
            int lane = k & 3;
            float current = m[Fields + input][lane] - m[Fields + _inputs + input][lane] * _rampLeft;
            m[Fields + input][lane] = target;
            m[Fields + _inputs + input][lane] = _rampLeft > 0 ? (target - current) / _rampLeft : 0f;
        }

        /// <summary>The weight sounding now (during a ramp, the one reached so far).</summary>
        public float Weight(int input, int k)
        {
            if ((uint)k >= (uint)_modes || (uint)input >= (uint)_inputs) return 0f;
            float4* m = _m + (k >> 2) * _stride;
            return m[Fields + input][k & 3] - m[Fields + _inputs + input][k & 3] * _rampLeft;
        }

        /// <summary>Samples left in the weights' ramp.</summary>
        public int RampLeft => _rampLeft;

        /// <summary>For tests of a host's safety stage: the first mode's state becomes NaN, so the output is not finite until <see cref="Reset"/>.</summary>
        public void PoisonForTest() => _m[Re] = new float4(float.NaN, 0f, 0f, 0f);

        /// <summary>The largest |output| of mode <paramref name="k"/> since <see cref="ClearPeaks"/>, before its pan gains.</summary>
        public float Peak(int k) => (uint)k < (uint)_modes ? _m[(k >> 2) * _stride + PeakField][k & 3] : 0f;

        public void ClearPeaks()
        {
            for (int g = 0; g < _groups; g++) _m[g * _stride + PeakField] = float4.zero;
        }

        /// <summary>
        /// Renders <paramref name="frames"/> samples, writing (not adding) the left and right sums.
        /// <paramref name="input"/> holds the inputs one after the other,
        /// <paramref name="inputStride"/> floats apart: input <c>c</c>, sample <c>n</c> is
        /// <c>input[c * inputStride + n]</c>. With <paramref name="input"/> null the modes ring
        /// with no input.
        /// </summary>
        public void Process(float* input, int inputStride, float* left, float* right, int frames)
        {
            for (int n = 0; n < frames; n++)
            {
                left[n] = 0f;
                right[n] = 0f;
            }
            int* active = stackalloc int[MaxInputs];
            int rampLeft = _rampLeft;
            // Samples of this call that are inside the ramp; the weight at sample n is target - delta * (rampLeft - n - 1).
            int rampFrames = math.min(frames, rampLeft);
            for (int g = 0; g < _groups; g++)
            {
                float4* m = _m + g * _stride;
                float4* delta = m + Fields + _inputs;
                float4 re = m[Re], im = m[Im], c = m[C], s = m[S], gain = m[Gain];
                float4 l = m[Left], r = m[Right], peak = m[PeakField];
                // Only the inputs with a weight on this group's sounding modes are read.
                int count = 0;
                bool ramping = false;
                if (input != null && math.any(gain != 0f))
                    for (int ch = 0; ch < _inputs; ch++)
                    {
                        bool moving = rampFrames > 0 && math.any(delta[ch] != 0f);
                        if (math.any(m[Fields + ch] != 0f) || moving) active[count++] = ch;
                        ramping |= moving;
                    }
                for (int n = 0; n < frames; n++)
                {
                    float4 x = float4.zero;
                    if (ramping && n < rampFrames)
                    {
                        float togo = rampLeft - n - 1;
                        for (int a = 0; a < count; a++)
                        {
                            int ch = active[a];
                            x += (m[Fields + ch] - delta[ch] * togo) * input[ch * inputStride + n];
                        }
                    }
                    else
                        for (int a = 0; a < count; a++)
                        {
                            int ch = active[a];
                            x += m[Fields + ch] * input[ch * inputStride + n];
                        }
                    float4 nre = c * re - s * im + gain * x;
                    im = s * re + c * im;
                    re = nre;
                    left[n] += math.csum(l * re);
                    right[n] += math.csum(r * re);
                    peak = math.max(peak, math.abs(re));
                }
                bool4 tiny = (math.abs(re) < FlushBelow) & (math.abs(im) < FlushBelow);
                m[Re] = math.select(re, float4.zero, tiny);
                m[Im] = math.select(im, float4.zero, tiny);
                m[PeakField] = peak;
            }
            _rampLeft = rampLeft - rampFrames;
        }
    }
}
