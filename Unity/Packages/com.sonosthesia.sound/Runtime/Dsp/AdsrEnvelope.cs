// SPDX-License-Identifier: MIT
//
// ADSR with exponential-approach segments. Each segment approaches an aim point beyond its
// target, as an analog envelope charging a capacitor towards a voltage beyond its threshold
// does (the overshoot ratio idea of N. Redmon, "Envelope generators", EarLevel Engineering,
// 2013), but its coefficient is chosen per segment so that the segment always ends at its
// target after exactly its stated time, whatever value it starts from.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    public enum EnvelopeStage : byte
    {
        Idle,
        Attack,
        Decay,
        Sustain,
        Release,
    }

    /// <summary>
    /// ADSR envelope advanced once per update (the engine updates it once per control block).
    /// Output in [0, 1].
    /// </summary>
    /// <remarks>
    /// Definition of the times. A segment from value v0 to target T lasting t seconds takes
    /// n = max(1, round(t * updateRate)) updates. After update k (1 &lt;= k &lt;= n) the value is
    /// A + (v0 - A) c^k, with aim A = T + r (T - v0) and c = (r / (1 + r))^(1/n), which makes the
    /// value equal T at k = n; it is then set to T exactly and the next stage starts.
    /// <list type="bullet">
    /// <item>Attack: from the current value to 1 in <see cref="attackSeconds"/>, r = 0.3.</item>
    /// <item>Decay: from 1 to the sustain level in <see cref="decaySeconds"/>, r = 0.001.</item>
    /// <item>Sustain: holds <see cref="sustainLevel"/>, following changes to it.</item>
    /// <item>Release: from the current value, in whatever stage, to 0 in
    /// <see cref="releaseSeconds"/>, r = 0.001; then idle at exactly 0.</item>
    /// </list>
    /// A gate on in any stage restarts the attack from the current value, so retriggering is
    /// continuous. Times are read when a segment starts. A change of the sustain level during the
    /// decay re-aims the decay at the new level from the current value, keeping its end update;
    /// during the sustain the value follows the level.
    /// <para><b>Time scales</b> (sound phase 6, M4): the note's own factors on the attack, decay
    /// and release times (<see cref="SetTimeScales"/>), 2^x with x within
    /// ±<see cref="BreakpointEnvelope.MaxTimeOctaves"/>. A segment starts with its stage's scale;
    /// a scale that changes while its segment runs re-aims the segment from the current value over
    /// what is left of it, scaled by the change, so the value does not jump. With every scale at 1
    /// the arithmetic is the one without scales, bit for bit.</para>
    /// </remarks>
    public struct AdsrEnvelope
    {
        public const float AttackOvershoot = 0.3f;
        public const float DecayReleaseOvershoot = 0.001f;

        public float attackSeconds;
        public float decaySeconds;
        public float sustainLevel;
        public float releaseSeconds;

        float _updateRate;
        EnvelopeStage _stage;
        float _value;
        float _target;
        float _aim;
        float _coefficient;
        int _remaining;
        float _scaleAttack, _scaleDecay, _scaleRelease;
        /// <summary>The scale the segment in progress runs at.</summary>
        float _segmentScale;

        public float AttackScale => _scaleAttack;
        public float DecayScale => _scaleDecay;
        public float ReleaseScale => _scaleRelease;

        public EnvelopeStage Stage => _stage;
        public float Value => _value;
        public bool IsActive => _stage != EnvelopeStage.Idle;

        /// <param name="updateRate">Updates per second.</param>
        public void Init(float updateRate)
        {
            _updateRate = updateRate;
            attackSeconds = 0.01f;
            decaySeconds = 0.1f;
            sustainLevel = 1f;
            releaseSeconds = 0.1f;
            Reset();
        }

        /// <summary>Idle at 0, every time scale at 1.</summary>
        public void Reset()
        {
            _stage = EnvelopeStage.Idle;
            _value = 0f;
            _scaleAttack = _scaleDecay = _scaleRelease = _segmentScale = 1f;
        }

        /// <summary>
        /// The note's time factors in octaves (sound phase 6): each stage's time × 2^x, x within
        /// ±<see cref="BreakpointEnvelope.MaxTimeOctaves"/>. The segment in progress takes its
        /// stage's new scale at once, from its current value.
        /// </summary>
        public void SetTimeScales(float attackOctaves, float decayOctaves, float releaseOctaves)
        {
            _scaleAttack = Scale(attackOctaves);
            _scaleDecay = Scale(decayOctaves);
            _scaleRelease = Scale(releaseOctaves);
            float scale = ScaleOf(_stage);
            if (scale == _segmentScale) return;
            if (_stage == EnvelopeStage.Attack || _stage == EnvelopeStage.Decay || _stage == EnvelopeStage.Release)
            {
                int remaining = math.max(1, (int)math.round(_remaining * (scale / _segmentScale)));
                Enter(_stage, _target, remaining, _stage == EnvelopeStage.Attack ? AttackOvershoot : DecayReleaseOvershoot);
            }
            _segmentScale = scale;
        }

        static float Scale(float octaves) =>
            octaves == 0f ? 1f : math.exp2(math.clamp(octaves, -BreakpointEnvelope.MaxTimeOctaves, BreakpointEnvelope.MaxTimeOctaves));

        float ScaleOf(EnvelopeStage stage) =>
            stage == EnvelopeStage.Attack ? _scaleAttack : stage == EnvelopeStage.Release ? _scaleRelease : _scaleDecay;

        /// <summary>A stage's time as this note plays it (phase 6; tests and graphs).</summary>
        public float EffectiveSeconds(EnvelopeStage stage)
        {
            float seconds = stage == EnvelopeStage.Attack ? attackSeconds : stage == EnvelopeStage.Release ? releaseSeconds : decaySeconds;
            float scale = ScaleOf(stage);
            return scale == 1f ? seconds : seconds * scale;
        }

        /// <summary>Number of updates a segment of <paramref name="seconds"/> lasts.</summary>
        public int Updates(float seconds) => math.max(1, (int)math.round(math.max(0f, seconds) * _updateRate));

        public void GateOn() => Enter(EnvelopeStage.Attack, 1f, attackSeconds, AttackOvershoot);

        public void GateOff()
        {
            if (_stage != EnvelopeStage.Idle && _stage != EnvelopeStage.Release)
                Enter(EnvelopeStage.Release, 0f, releaseSeconds, DecayReleaseOvershoot);
        }

        void Enter(EnvelopeStage stage, float target, float seconds, float overshoot)
        {
            float scale = ScaleOf(stage);
            _segmentScale = scale;
            Enter(stage, target, Updates(scale == 1f ? seconds : seconds * scale), overshoot);
        }

        void Enter(EnvelopeStage stage, float target, int n, float overshoot)
        {
            _stage = stage;
            _target = target;
            _aim = target + overshoot * (target - _value);
            _coefficient = math.pow(overshoot / (1f + overshoot), 1f / n);
            _remaining = n;
        }

        /// <summary>Advances one update and returns the new value.</summary>
        public float Next()
        {
            switch (_stage)
            {
                case EnvelopeStage.Idle:
                    return 0f;
                case EnvelopeStage.Sustain:
                    _value = math.clamp(sustainLevel, 0f, 1f);
                    return _value;
                case EnvelopeStage.Decay:
                    // The sustain level moved during the decay: aim at the new level, ending at the same update.
                    float sustain = math.clamp(sustainLevel, 0f, 1f);
                    if (sustain != _target) Enter(EnvelopeStage.Decay, sustain, _remaining, DecayReleaseOvershoot);
                    break;
            }

            _value = _aim + (_value - _aim) * _coefficient;
            // Rounding over a long segment must not carry the value past its target early.
            _value = _aim > _target ? math.min(_value, _target) : math.max(_value, _target);
            if (--_remaining > 0) return _value;

            _value = _target;
            switch (_stage)
            {
                case EnvelopeStage.Attack:
                    Enter(EnvelopeStage.Decay, math.clamp(sustainLevel, 0f, 1f), decaySeconds, DecayReleaseOvershoot);
                    break;
                case EnvelopeStage.Decay:
                    _stage = EnvelopeStage.Sustain;
                    break;
                default:
                    _stage = EnvelopeStage.Idle;
                    _value = 0f;
                    break;
            }
            return _value;
        }
    }
}
