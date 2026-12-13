// SPDX-License-Identifier: MIT
//
// Stereo chorus written from J. Dattorro, "Effect Design, Part 2: Delay-Line Modulation and
// Chorus", J. Audio Eng. Soc. 45(10), 1997: a delay of a few milliseconds whose tap is swept by
// a low-frequency oscillator. Two taps, one per channel, are swept by the sine and cosine of one
// LFO (quadrature), which decorrelates the channels. The wet signal is the tap alone; the caller
// mixes it with the dry signal.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Two delay lines, each read at <see cref="BaseDelaySeconds"/> plus up to ±<see cref="MaxSweepSeconds"/>
    /// times <see cref="depth"/>, swept at <see cref="rateHz"/>; left by the sine of the LFO, right
    /// by its cosine. The LFO advances one step per processed frame. Memory is the caller's.
    /// </summary>
    public unsafe struct StereoChorus
    {
        public const float BaseDelaySeconds = 0.008f;
        public const float MaxSweepSeconds = 0.005f;

        DelayLine _left, _right;
        // The LFO phase is kept in double: a float phase advanced by 1e-5 per frame loses about
        // 0.3 % of its rate to rounding, which moves a 240-sample sweep by several samples.
        double _phase, _increment;
        float _sampleRate;

        /// <summary>Sweep depth, 0..1 of <see cref="MaxSweepSeconds"/>.</summary>
        public float depth;

        public static int LineLength(float sampleRate) =>
            DelayLine.LengthFor((int)math.ceil((BaseDelaySeconds + MaxSweepSeconds) * sampleRate) + 2);

        /// <param name="left">, <paramref name="right"/>: <see cref="LineLength"/> floats each.</param>
        public void Init(float* left, float* right, float sampleRate)
        {
            _sampleRate = sampleRate;
            int length = LineLength(sampleRate);
            _left.Init(left, length);
            _right.Init(right, length);
            _phase = 0;
            depth = 0.5f;
            SetRate(0.8f);
        }

        public void SetRate(float hz) => _increment = (double)hz / _sampleRate;

        /// <summary>Empties the lines and restarts the LFO at phase 0.</summary>
        public void Clear()
        {
            _left.Clear();
            _right.Clear();
            _phase = 0;
        }

        /// <summary>Delay in samples of a channel's tap at an LFO phase (0..1): for tests and displays.</summary>
        public float DelayAt(float phase, int channel)
        {
            float angle = 2f * math.PI * phase;
            float mod = channel == 0 ? math.sin(angle) : math.cos(angle);
            return (BaseDelaySeconds + MaxSweepSeconds * math.saturate(depth) * mod) * _sampleRate;
        }

        /// <summary>Writes one frame and returns the two taps.</summary>
        public void Next(float left, float right, out float wetLeft, out float wetRight)
        {
            float t = (float)_phase;
            _phase += _increment;
            if (_phase >= 1.0) _phase -= 1.0;
            math.sincos(2f * math.PI * t, out float s, out float c);
            float sweep = MaxSweepSeconds * math.saturate(depth) * _sampleRate;
            float centre = BaseDelaySeconds * _sampleRate;
            _left.Write(left);
            _right.Write(right);
            wetLeft = _left.Read(centre + sweep * s);
            wetRight = _right.Read(centre + sweep * c);
        }
    }
}
