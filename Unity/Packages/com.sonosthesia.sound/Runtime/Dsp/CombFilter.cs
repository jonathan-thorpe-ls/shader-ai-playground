// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.5, M5). The feedback comb with a damping
// filter in its loop as in J. O. Smith, "Physical Audio Signal Processing" (the feedback comb
// filter and the lowpass-feedback comb of the Schroeder and Freeverb reverberators) [memory]; the
// delay is read by DelayLine's Hermite interpolation. The compensation of the loop filter's phase
// delay at the tuned frequency is derived here from the bilinear one-pole's response.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// A feedback comb tuned by frequency (phase 5 plan §5.5): y[n] = x[n] + fb · LP(y[n - D]),
    /// with D = fs / f less the phase delay of the loop's one-pole at f, so the first peaks sit at
    /// multiples of f. Feedback up to <see cref="MaxFeedback"/>; the delay, feedback and damping
    /// ramp per sample across a control block. The caller owns the delay's memory:
    /// <see cref="BufferLength"/> floats, which hold the delay of <see cref="MinHz"/> at 48 kHz.
    /// </summary>
    public unsafe struct CombFilter
    {
        public const int MaxDelay = 2048;
        public const float MaxFeedback = 0.98f;
        public static int BufferLength => DelayLine.LengthFor(MaxDelay);
        /// <summary>The lowest frequency at 48 kHz: 48000 / 2048, about 23.4 Hz.</summary>
        public const float MinHz = 48000f / MaxDelay;
        /// <summary>Added on each write, so a decaying loop never reaches denormal range (as `StereoDelay` does).</summary>
        const float AntiDenormal = 1e-18f;

        DelayLine _line;
        float _sampleRate;
        float _damp; // the one-pole's state
        float _delayFrom, _delayTo, _fbFrom, _fbTo, _gFrom, _gTo;
        bool _started;

        public void Init(float* buffer, float sampleRate)
        {
            _line.Init(buffer, BufferLength);
            _sampleRate = sampleRate;
            _started = false;
            Reset();
        }

        public void Reset()
        {
            _line.Clear();
            _damp = 0f;
        }

        /// <summary>The loop's one-pole coefficient G = g / (1 + g), g = tan(π fc / fs).</summary>
        float G(float dampHz)
        {
            float fc = math.clamp(dampHz, 20f, 0.49f * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            return g / (1f + g);
        }

        /// <summary>
        /// The delay in samples that tunes the comb to <paramref name="hz"/> with a loop low-pass at
        /// <paramref name="dampHz"/>: the period less the one-pole's phase delay there,
        /// atan(tan(ω/2) / g) / ω for the bilinear one-pole.
        /// </summary>
        public float DelayFor(float hz, float dampHz)
        {
            float period = _sampleRate / math.max(hz, 1f);
            float fc = math.clamp(dampHz, 20f, 0.49f * _sampleRate);
            float g = math.tan(math.PI * fc / _sampleRate);
            float w = 2f * math.PI * math.max(hz, 1f) / _sampleRate;
            float phaseDelay = math.atan(math.tan(0.5f * w) / g) / w;
            // DelayLine.Read(d) is the sample d before the newest written, so a loop of D samples reads D - 1.
            return math.clamp(period - phaseDelay, 2f, MaxDelay - 4);
        }

        /// <summary>The values the next control block ramps to: tuning, feedback (0..1 of the maximum) and the damping cutoff.</summary>
        public void SetBlock(float hz, float feedback, float dampHz, bool jump = false)
        {
            float delay = DelayFor(hz, dampHz);
            float fb = math.clamp(feedback, -1f, 1f) * MaxFeedback;
            float g = G(dampHz);
            if (jump || !_started)
            {
                _delayFrom = delay;
                _fbFrom = fb;
                _gFrom = g;
                _started = true;
            }
            else
            {
                _delayFrom = _delayTo;
                _fbFrom = _fbTo;
                _gFrom = _gTo;
            }
            _delayTo = delay;
            _fbTo = fb;
            _gTo = g;
        }

        /// <summary>One sample; <paramref name="ramp"/> (0..1] is how far through the block.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x, float ramp)
        {
            float delay = _delayFrom + (_delayTo - _delayFrom) * ramp;
            float fb = _fbFrom + (_fbTo - _fbFrom) * ramp;
            float g = _gFrom + (_gTo - _gFrom) * ramp;
            float back = _line.Read(delay - 1f);
            // The trapezoidal one-pole in the loop (OnePoleLowPass).
            float v = (back - _damp) * g;
            float low = v + _damp;
            _damp = low + v;
            float y = x + fb * low;
            _line.Write(y + AntiDenormal);
            return y;
        }

        /// <summary>
        /// One sample with the delay multiplied by <paramref name="delayScale"/> (frequency
        /// modulation of the tuning, phase 5 plan §5.6, M7). The loop filter's phase delay is not
        /// recomputed, so a modulated comb is in tune at scale 1 only.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float x, float ramp, float delayScale)
        {
            float delay = math.clamp((_delayFrom + (_delayTo - _delayFrom) * ramp) * delayScale, 2f, MaxDelay - 4);
            float fb = _fbFrom + (_fbTo - _fbFrom) * ramp;
            float g = _gFrom + (_gTo - _gFrom) * ramp;
            float back = _line.Read(delay - 1f);
            float v = (back - _damp) * g;
            float low = v + _damp;
            _damp = low + v;
            float y = x + fb * low;
            _line.Write(y + AntiDenormal);
            return y;
        }
    }
}
