// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// On and off state of one effect: processed while <see cref="active"/>; the wet part follows
    /// <see cref="level"/>, which moves over <see cref="EngineLimits.EffectFadeSeconds"/>.
    /// </summary>
    struct EffectGate
    {
        public bool on;
        public bool active;
        public float level;

        /// <summary>An effect switched on starts with its wet part at 0. Its state was cleared when it last stopped.</summary>
        public void Switch(bool isOn)
        {
            on = isOn;
            if (on && !active)
            {
                active = true;
                level = 0f;
            }
        }

        public void Close()
        {
            active = false;
            level = 0f;
        }

        /// <summary>Moves one frame towards on or off; false once an off gate has faded out: it is closed, and the caller clears the effect.</summary>
        public bool Step(float step)
        {
            if (on) level = math.min(1f, level + step);
            else
            {
                level -= step;
                if (level <= 0f)
                {
                    Close();
                    return false;
                }
            }
            return true;
        }

        /// <summary>The change of <see cref="level"/> per frame.</summary>
        public static float StepFor(float sampleRate) => 1f / math.max(1f, EngineLimits.EffectFadeSeconds * sampleRate);
    }

    /// <summary>
    /// Chorus, delay and reverb in series (phase 2 plan §7.7), with their gates and their memory:
    /// what follows the notes in both note instruments. It reads its twelve parameters from the
    /// instrument's values, where they follow each other from <c>ChorusOn</c> in the order of the
    /// constants below (<c>EffectRackTests</c> checks both instruments).
    /// </summary>
    unsafe struct EffectRack
    {
        public const int ChorusOn = 0, ChorusRateHz = 1, ChorusDepth = 2, ChorusMix = 3;
        public const int DelayOn = 4, DelayTimeSeconds = 5, DelayFeedback = 6, DelayMix = 7;
        public const int ReverbOn = 8, ReverbDecaySeconds = 9, ReverbDamping = 10, ReverbMix = 11;

        StereoChorus _chorus;
        StereoDelay _delay;
        FdnReverb _reverb;
        EffectGate _chorusGate, _delayGate, _reverbGate;
        float* _memory;
        float _step;
        float _sampleRate;

        /// <summary>Floats of native memory the three effects' lines take.</summary>
        public static long FloatsFor(float sampleRate) =>
            2L * StereoChorus.LineLength(sampleRate) + 2L * StereoDelay.LineLength(sampleRate) + FdnReverb.RequiredFloats(sampleRate);

        public void Allocate(float sampleRate)
        {
            _sampleRate = sampleRate;
            int chorus = StereoChorus.LineLength(sampleRate), delay = StereoDelay.LineLength(sampleRate);
            _memory = EngineMemory.Alloc<float>(FloatsFor(sampleRate));
            float* m = _memory;
            _chorus.Init(m, m + chorus, sampleRate);
            m += 2 * chorus;
            _delay.Init(m, m + delay, sampleRate);
            m += 2 * delay;
            _reverb.Init(m, sampleRate);
            _step = EffectGate.StepFor(sampleRate);
        }

        public void Free() => EngineMemory.Free(_memory);

        /// <summary>Whether an effect is processed (on, or fading out): 0 chorus, 1 delay, 2 reverb.</summary>
        public bool IsActive(int effect) => effect == 0 ? _chorusGate.active : effect == 1 ? _delayGate.active : _reverbGate.active;

        /// <summary>Stops the three effects at once and clears them.</summary>
        public void Clear()
        {
            _chorusGate.Close();
            _delayGate.Close();
            _reverbGate.Close();
            _chorus.Clear();
            _delay.Clear();
            _reverb.Clear();
        }

        /// <summary>At each global update. <paramref name="p"/> points at the instrument's <c>ChorusOn</c>.</summary>
        public void Update(float* p)
        {
            _chorusGate.Switch(p[ChorusOn] >= 0.5f);
            _delayGate.Switch(p[DelayOn] >= 0.5f);
            _reverbGate.Switch(p[ReverbOn] >= 0.5f);
            _chorus.SetRate(p[ChorusRateHz]);
            _chorus.depth = p[ChorusDepth];
            _reverb.SetDecay(p[ReverbDecaySeconds]);
            _reverb.SetDamping(p[ReverbDamping]);
        }

        /// <summary>The effects in series, in place. A skipped effect leaves the samples untouched. <paramref name="p"/> as in <see cref="Update"/>.</summary>
        public void Process(float* p, float* l, float* r, int n)
        {
            if (_chorusGate.active)
            {
                float mix = p[ChorusMix];
                for (int i = 0; i < n; i++)
                {
                    if (!_chorusGate.Step(_step)) { _chorus.Clear(); break; }
                    _chorus.Next(l[i], r[i], out float wl, out float wr);
                    float m = mix * _chorusGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
            if (_delayGate.active)
            {
                float mix = p[DelayMix];
                float time = p[DelayTimeSeconds] * _sampleRate;
                float feedback = p[DelayFeedback];
                for (int i = 0; i < n; i++)
                {
                    if (!_delayGate.Step(_step)) { _delay.Clear(); break; }
                    _delay.Next(l[i], r[i], time, feedback, out float wl, out float wr);
                    float m = mix * _delayGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
            if (_reverbGate.active)
            {
                float mix = p[ReverbMix];
                for (int i = 0; i < n; i++)
                {
                    if (!_reverbGate.Step(_step)) { _reverb.Clear(); break; }
                    _reverb.Next(0.5f * (l[i] + r[i]), out float wl, out float wr);
                    float m = mix * _reverbGate.level;
                    l[i] = l[i] * (1f - m) + wl * m;
                    r[i] = r[i] * (1f - m) + wr * m;
                }
            }
        }
    }
}
