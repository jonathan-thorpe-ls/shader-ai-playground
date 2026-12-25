// SPDX-License-Identifier: MIT
//
// Feedback delay network reverb, promoted from the phase 1 comparison kernel K3 and written from
// J.-M. Jot and A. Chaigne, "Digital delay networks for designing artificial reverberators",
// AES 90th Convention, 1991, and G. Smith, "Let's Write A Reverb" (Signalsmith Audio, 2021):
//   - eight delay lines of mutually prime lengths, mixed by the 8 x 8 Hadamard matrix scaled by
//     1 / sqrt(8), which is orthogonal, so the loop alone neither gains nor loses energy;
//   - each line gets the gain 10^(-3 L / (fs T60)) (Jot), so every line loses 60 dB in T60 seconds
//     whatever its length, and a one-pole low-pass (damping) that shortens the decay of high
//     frequencies;
//   - input diffusion before the network: four Schroeder all-pass filters in series, with the
//     delays and gains of the input diffusers in J. Dattorro, "Effect Design, Part 1: Reverberator
//     and Other Filters", J. Audio Eng. Soc. 45(9), 1997 (142, 107, 379, 277 samples at
//     29.761 kHz; gains 0.75, 0.75, 0.625, 0.625), scaled to the sample rate;
//   - two outputs from orthogonal sign patterns over the lines, one per channel.

using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Stereo-out, mono-in feedback delay network. Set <see cref="SetDecay"/> and
    /// <see cref="SetDamping"/>, then call <see cref="Next"/> per frame. Memory is the caller's:
    /// <see cref="RequiredFloats"/> floats. A constant of 1e-18 enters the loop with the input so
    /// the decaying state never reaches denormal range (phase 1, M4).
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe struct FdnReverb
    {
        public const int Lines = 8;
        const int Diffusers = 4;
        const float AntiDenormal = 1e-18f;
        const float InvSqrt8 = 0.35355339f;
        /// <summary>Line lengths at 48 kHz (the K3 lengths, primes from 67 to 130 ms).</summary>
        static readonly int[] LineSamples48k = { 3203, 3733, 4111, 4507, 4799, 5309, 5791, 6217 };
        static readonly int[] DiffuserSamplesDattorro = { 142, 107, 379, 277 };
        static readonly float[] DiffuserGains = { 0.75f, 0.75f, 0.625f, 0.625f };
        const float DattorroRate = 29761f;

        fixed int _length[Lines];
        fixed float _gain[Lines];
        fixed float _damp[Lines];       // one-pole state per line
        fixed int _diffuserLength[Diffusers];
        fixed float _diffuserGain[Diffusers];
        DelayLine _l0, _l1, _l2, _l3, _l4, _l5, _l6, _l7;
        DelayLine _d0, _d1, _d2, _d3;
        float _sampleRate;
        float _dampCoefficient;
        float _decaySeconds;

        static int Scaled(int samples48k, float sampleRate) => math.max(2, (int)math.round(samples48k * sampleRate / 48000f));

        static int LineLength(int line, float sampleRate) => DelayLine.LengthFor(Scaled(LineSamples48k[line], sampleRate));

        static int DiffuserLength(int d, float sampleRate) =>
            DelayLine.LengthFor(math.max(2, (int)math.round(DiffuserSamplesDattorro[d] * sampleRate / DattorroRate)));

        public static int RequiredFloats(float sampleRate)
        {
            int n = 0;
            for (int j = 0; j < Lines; j++) n += LineLength(j, sampleRate);
            for (int d = 0; d < Diffusers; d++) n += DiffuserLength(d, sampleRate);
            return n;
        }

        static ref DelayLine Line(ref FdnReverb r, int j)
        {
            switch (j)
            {
                case 0: return ref r._l0;
                case 1: return ref r._l1;
                case 2: return ref r._l2;
                case 3: return ref r._l3;
                case 4: return ref r._l4;
                case 5: return ref r._l5;
                case 6: return ref r._l6;
                default: return ref r._l7;
            }
        }

        static ref DelayLine Diffuser(ref FdnReverb r, int d)
        {
            switch (d)
            {
                case 0: return ref r._d0;
                case 1: return ref r._d1;
                case 2: return ref r._d2;
                default: return ref r._d3;
            }
        }

        /// <param name="memory"><see cref="RequiredFloats"/> floats.</param>
        public void Init(float* memory, float sampleRate)
        {
            _sampleRate = sampleRate;
            float* p = memory;
            for (int j = 0; j < Lines; j++)
            {
                int length = LineLength(j, sampleRate);
                Line(ref this, j).Init(p, length);
                p += length;
                _length[j] = Scaled(LineSamples48k[j], sampleRate);
            }
            for (int d = 0; d < Diffusers; d++)
            {
                int length = DiffuserLength(d, sampleRate);
                Diffuser(ref this, d).Init(p, length);
                p += length;
                _diffuserLength[d] = math.max(2, (int)math.round(DiffuserSamplesDattorro[d] * sampleRate / DattorroRate));
                _diffuserGain[d] = DiffuserGains[d];
            }
            SetDecay(2f);
            SetDamping(0f);
            Clear();
        }

        public void Clear()
        {
            for (int j = 0; j < Lines; j++)
            {
                Line(ref this, j).Clear();
                _damp[j] = 0f;
            }
            for (int d = 0; d < Diffusers; d++) Diffuser(ref this, d).Clear();
        }

        /// <summary>Time for the network to fall by 60 dB, in seconds.</summary>
        public void SetDecay(float seconds)
        {
            seconds = math.max(0.01f, seconds);
            if (seconds == _decaySeconds) return;
            _decaySeconds = seconds;
            for (int j = 0; j < Lines; j++)
                _gain[j] = math.pow(10f, -3f * _length[j] / (_sampleRate * seconds));
        }

        /// <summary>0: no damping filter at all; above 0, a one-pole low-pass in each line from 20 kHz (clamped below Nyquist) at 0 down to 625 Hz at 1, exponentially.</summary>
        public void SetDamping(float damping)
        {
            if (damping <= 0f)
            {
                _dampCoefficient = 1f;
                return;
            }
            float cutoff = math.min(20000f * math.exp2(-5f * math.saturate(damping)), 0.49f * _sampleRate);
            _dampCoefficient = 1f - math.exp(-2f * math.PI * cutoff / _sampleRate);
        }

        public float DecaySeconds => _decaySeconds;

        /// <summary>One frame: mono input in, two channels of reverberation out.</summary>
        public void Next(float input, out float left, out float right)
        {
            // Input diffusion: four Schroeder all-passes in series.
            float x = input;
            for (int d = 0; d < Diffusers; d++)
            {
                ref DelayLine line = ref Diffuser(ref this, d);
                float g = _diffuserGain[d];
                float delayed = line.Tap(_diffuserLength[d] - 1);
                float v = x + g * delayed;
                line.Write(v);
                x = delayed - g * v;
            }

            float* y = stackalloc float[Lines];
            for (int j = 0; j < Lines; j++)
            {
                float s = Line(ref this, j).Tap(_length[j] - 1) * _gain[j];
                _damp[j] += _dampCoefficient * (s - _damp[j]);
                y[j] = _damp[j];
            }

            // Hadamard 8 x 8 by three butterfly stages.
            float a0 = y[0] + y[1], a1 = y[0] - y[1], a2 = y[2] + y[3], a3 = y[2] - y[3];
            float a4 = y[4] + y[5], a5 = y[4] - y[5], a6 = y[6] + y[7], a7 = y[6] - y[7];
            float b0 = a0 + a2, b1 = a1 + a3, b2 = a0 - a2, b3 = a1 - a3;
            float b4 = a4 + a6, b5 = a5 + a7, b6 = a4 - a6, b7 = a5 - a7;
            float in8 = x * InvSqrt8 + AntiDenormal;
            Line(ref this, 0).Write((b0 + b4) * InvSqrt8 + in8);
            Line(ref this, 1).Write((b1 + b5) * InvSqrt8 - in8);
            Line(ref this, 2).Write((b2 + b6) * InvSqrt8 + in8);
            Line(ref this, 3).Write((b3 + b7) * InvSqrt8 - in8);
            Line(ref this, 4).Write((b0 - b4) * InvSqrt8 + in8);
            Line(ref this, 5).Write((b1 - b5) * InvSqrt8 - in8);
            Line(ref this, 6).Write((b2 - b6) * InvSqrt8 + in8);
            Line(ref this, 7).Write((b3 - b7) * InvSqrt8 - in8);

            // Two orthogonal sign patterns over the lines' outputs.
            left = (y[0] + y[1] + y[2] + y[3] + y[4] + y[5] + y[6] + y[7]) * InvSqrt8;
            right = (y[0] - y[1] + y[2] - y[3] - y[4] + y[5] - y[6] + y[7]) * InvSqrt8;
        }
    }
}
