// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M11), derived here rather than from a
// source. The idea that a scraped surface is a rough profile read at the contact's speed, so that
// its grain and brightness rise with speed, is the one of K. van den Doel, P. Kry and D. Pai,
// "FoleyAutomatic" (SIGGRAPH 2001), named by the plan; that paper was read after this file was
// written (Docs/Sound/Design.md says what differs), and
// the profile here is not theirs: white noise (WhiteNoise.cs) held for 1 / rate seconds, with a
// rate that rises with speed, crossfaded with the raw noise, then the one-pole low-pass of this
// package (OnePoleLowPass.cs: Zavalishin's trapezoidal one-pole) with a cutoff that rises with
// speed, and a gain of pressure x speed.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The excitation of one contact scraping a body (phase 4 plan §5.6). White noise is sampled
    /// and held at a rate that rises with the speed, from <see cref="MinHoldHz"/> at speed 0 over
    /// <see cref="HoldOctaves"/> octaves at speed 1, and crossfaded with the raw noise by the
    /// roughness (0 the raw noise, a smooth hiss; 1 only the held noise, coarse). A one-pole
    /// low-pass follows, whose cutoff rises from <see cref="MinCutoffHz"/> over
    /// <see cref="CutoffOctaves"/> octaves with the speed; then a gain of pressure × speed. Speed
    /// and pressure are clamped to 0..1 and move linearly across each call to
    /// <see cref="Process"/>, from the last call's values to the new ones, so the gain and the hold
    /// rate have no step at a call boundary; the cutoff and the roughness are set once per call.
    /// At speed 0 (or pressure 0) the output is exactly 0. The same seed gives the same output.
    /// </summary>
    public unsafe struct ScrapeExciter
    {
        public const float MinHoldHz = 60f;
        public const float HoldOctaves = 8f;
        public const float MinCutoffHz = 200f;
        public const float CutoffOctaves = 6.5f;

        WhiteNoise _noise;
        OnePoleLowPass _lowPass;
        float _sampleRate;
        float _held, _phase;
        float _speed, _pressure;
        // The block in progress: from and to values, the step per sample and the samples done.
        float _s0, _s1, _p0, _p1, _rate0, _rate1, _rough, _step;
        int _index;

        public float Speed => _speed;
        public float Pressure => _pressure;

        /// <summary>Hold rate in hertz at a speed in 0..1.</summary>
        public static float HoldHz(float speed) => MinHoldHz * math.exp2(HoldOctaves * math.saturate(speed));

        /// <summary>Low-pass cutoff in hertz at a speed in 0..1 (before the filter's clamp to 0.49 fs).</summary>
        public static float CutoffHz(float speed) => MinCutoffHz * math.exp2(CutoffOctaves * math.saturate(speed));

        public void Init(float sampleRate, uint seed)
        {
            _sampleRate = sampleRate;
            _noise.Init(seed);
            _lowPass.Init(sampleRate);
            Reset();
        }

        /// <summary>Speed and pressure to 0, the filter and the held sample cleared. The noise sequence goes on.</summary>
        public void Reset()
        {
            _lowPass.Reset();
            _held = 0f;
            _phase = 1f; // the first sample is held
            _speed = 0f;
            _pressure = 0f;
            _s0 = _s1 = _p0 = _p1 = 0f;
            _rate0 = _rate1 = HoldHz(0f) / _sampleRate;
            _rough = 0f;
            _step = 1f;
            _index = 0;
        }

        /// <summary>
        /// Writes <paramref name="frames"/> samples, speed and pressure moving linearly from their
        /// last values to <paramref name="speed"/> and <paramref name="pressure"/> (reached at the
        /// last sample): <see cref="Begin"/> and <see cref="Render"/> of one whole block.
        /// <paramref name="gainTrace"/>, when not null, receives the gain applied to each sample
        /// (pressure × speed), for tests.
        /// </summary>
        public void Process(float* output, int frames, float speed, float pressure, float roughness, float* gainTrace = null)
        {
            if (frames <= 0) return;
            Begin(speed, pressure, roughness, frames);
            Render(output, frames, gainTrace);
        }

        /// <summary>
        /// Starts a block of <paramref name="blockFrames"/> samples over which speed and pressure move
        /// linearly from their last values to these (reached at the block's last sample). The block
        /// is then rendered by one or more calls to <see cref="Render"/>, so a host that cuts its
        /// blocks elsewhere gets the same samples.
        /// </summary>
        public void Begin(float speed, float pressure, float roughness, int blockFrames)
        {
            _s0 = _speed;
            _s1 = math.saturate(speed);
            _p0 = _pressure;
            _p1 = math.saturate(pressure);
            _rough = math.saturate(roughness);
            float invRate = 1f / _sampleRate;
            _rate0 = HoldHz(_s0) * invRate;
            _rate1 = HoldHz(_s1) * invRate;
            _lowPass.SetCutoff(CutoffHz(_s1));
            _step = 1f / math.max(1, blockFrames);
            _index = 0;
            _speed = _s1;
            _pressure = _p1;
        }

        /// <summary>The next <paramref name="count"/> samples of the block <see cref="Begin"/> started (past its end, the end values hold).</summary>
        public void Render(float* output, int count, float* gainTrace = null)
        {
            float s0 = _s0, ds = _s1 - _s0, p0 = _p0, dp = _p1 - _p0, r0 = _rate0, dr = _rate1 - _rate0, rough = _rough, step = _step;
            for (int n = 0; n < count; n++)
            {
                float t = math.min(1f, (_index + n + 1) * step);
                float s = s0 + ds * t;
                float p = p0 + dp * t;
                float gain = s * p;
                float raw = _noise.Next();
                _phase += r0 + dr * t;
                if (_phase >= 1f)
                {
                    _phase -= math.floor(_phase);
                    _held = raw;
                }
                float x = raw + (_held - raw) * rough;
                output[n] = _lowPass.Next(x) * gain;
                if (gainTrace != null) gainTrace[n] = gain;
            }
            _index += count;
        }
    }
}
