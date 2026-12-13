// SPDX-License-Identifier: MIT
//
// Stereo feedback delay: per channel, a delay line whose output is fed back through a one-pole
// low-pass, so each repeat is darker than the one before (the tape-echo arrangement described in
// J. Dattorro, "Effect Design, Part 2", 1997, §1). The one-pole has unity gain at DC, so the
// repeats' sums fall by exactly the feedback gain per pass.

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Two feedback delay lines up to <see cref="MaxSeconds"/>. The wet output of a frame is the
    /// line read <c>delay</c> samples back (fractional); the line is then written with the input
    /// plus <c>feedback</c> times the low-passed wet. Memory is the caller's.
    /// </summary>
    public unsafe struct StereoDelay
    {
        public const float MaxSeconds = 2f;
        /// <summary>Cutoff of the low-pass in the feedback loop.</summary>
        public const float LoopCutoffHz = 6000f;
        /// <summary>Added on each write, so a decaying loop never reaches denormal range (phase 1, M4).</summary>
        const float AntiDenormal = 1e-18f;

        DelayLine _left, _right;
        OnePoleLowPass _loopLeft, _loopRight;

        public static int LineLength(float sampleRate) => DelayLine.LengthFor((int)(MaxSeconds * sampleRate) + 2);

        public void Init(float* left, float* right, float sampleRate)
        {
            int length = LineLength(sampleRate);
            _left.Init(left, length);
            _right.Init(right, length);
            _loopLeft.Init(sampleRate);
            _loopRight.Init(sampleRate);
            _loopLeft.SetCutoff(LoopCutoffHz);
            _loopRight.SetCutoff(LoopCutoffHz);
        }

        public void Clear()
        {
            _left.Clear();
            _right.Clear();
            _loopLeft.Reset();
            _loopRight.Reset();
        }

        /// <param name="delaySamples">Delay in samples, at least 2.</param>
        /// <param name="feedback">Gain of the loop, below 1.</param>
        public void Next(float left, float right, float delaySamples, float feedback, out float wetLeft, out float wetRight)
        {
            // The newest stored sample is the previous frame's, so a delay of d frames reads d - 1 back.
            wetLeft = _left.Read(delaySamples - 1f);
            wetRight = _right.Read(delaySamples - 1f);
            _left.Write(left + feedback * _loopLeft.Next(wetLeft) + AntiDenormal);
            _right.Write(right + feedback * _loopRight.Next(wetRight) + AntiDenormal);
        }
    }
}
