// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5). No outside source: white noise, its
// one-pole low-pass at a low split (the dark end) and the rest above a high split (the bright end),
// crossfaded with the power of the mix computed from their correlation with the white noise.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// White noise through a tilt (phase 5 plan §5.5): colour -1 is the noise through a one-pole
    /// low-pass at <see cref="DarkHz"/>, 0 the white noise, 1 the noise less its one-pole low-pass at
    /// <see cref="BrightHz"/> (a one-pole high-pass); between them, crossfades. Each end is scaled
    /// to the white noise's power from the sum of its impulse response's squares, and each mix by
    /// the power of a sum of two correlated signals, so a sweep of the colour keeps the level. No new
    /// noise generator: <see cref="WhiteNoise"/> feeds it.
    /// </summary>
    public struct NoiseColour
    {
        public const float DarkHz = 500f;
        public const float BrightHz = 4000f;

        public WhiteNoise noise;
        OnePoleLowPass _dark, _bright;
        float _darkGain, _brightGain;
        // The correlation of each scaled end with the white noise: its impulse response's first sample times its gain.
        float _darkCorrelation, _brightCorrelation;

        public void Init(float sampleRate, uint seed)
        {
            noise.Init(seed);
            _dark.Init(sampleRate);
            _dark.SetCutoff(DarkHz);
            _bright.Init(sampleRate);
            _bright.SetCutoff(BrightHz);
            Measure(sampleRate, DarkHz, false, out _darkGain, out _darkCorrelation);
            Measure(sampleRate, BrightHz, true, out _brightGain, out _brightCorrelation);
        }

        /// <summary>
        /// The same noise with its gains worked out and not measured, for a noise that starts on the
        /// audio thread (phase 8, M8). The low-pass answers an impulse with G, then 2 G (1 - G) (1 - 2 G)^n,
        /// whose squares sum to G; what it leaves out sums to 1 - G. The gains may differ from
        /// <see cref="Init"/>'s in their last bits.
        /// </summary>
        public void InitQuick(float sampleRate, uint seed)
        {
            noise.Init(seed);
            _dark.Init(sampleRate);
            _dark.SetCutoff(DarkHz);
            _bright.Init(sampleRate);
            _bright.SetCutoff(BrightHz);
            _darkCorrelation = math.sqrt(_dark.Direct);
            _darkGain = 1f / _darkCorrelation;
            _brightCorrelation = math.sqrt(1f - _bright.Direct);
            _brightGain = 1f / _brightCorrelation;
        }

        static void Measure(float sampleRate, float cutoffHz, bool rest, out float gain, out float correlation)
        {
            var probe = new OnePoleLowPass();
            probe.Init(sampleRate);
            probe.SetCutoff(cutoffHz);
            double power = 0, first = 0;
            for (int n = 0; n < 1 << 16; n++)
            {
                float x = n == 0 ? 1f : 0f;
                float low = probe.Next(x);
                double y = rest ? x - low : low;
                if (n == 0) first = y;
                power += y * y;
            }
            gain = (float)(1.0 / math.sqrt(power));
            correlation = (float)(first * gain);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float colour) => Tilt(noise.Next(), colour);

        /// <summary>The tilt on a noise from elsewhere, as white as <see cref="noise"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Tilt(float white, float colour)
        {
            float dark = _dark.Next(white) * _darkGain;
            float bright = (white - _bright.Next(white)) * _brightGain;
            float c = math.clamp(colour, -1f, 1f);
            float a = math.abs(c), w = 1f - a;
            float end = c < 0f ? dark : bright;
            float rho = c < 0f ? _darkCorrelation : _brightCorrelation;
            // The power of w white + a end, both at unit power, correlated by rho.
            float power = w * w + a * a + 2f * w * a * rho;
            return (w * white + a * end) * math.rsqrt(power);
        }
    }
}
