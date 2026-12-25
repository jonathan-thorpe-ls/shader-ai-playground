// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.4, M4; taken out of BreakpointEnvelope in phase
// 8, M11, with its arithmetic unchanged, so that points kept anywhere can be played).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// The points an <see cref="EnvelopeRun"/> plays, wherever they are kept: times in seconds from
    /// the point before, levels 0 to 1 and curves -1 to 1, with the sustain point and the loop
    /// (-1 for none). The rules are those of <see cref="BreakpointEnvelope"/>.
    /// </summary>
    public unsafe struct EnvelopePoints
    {
        public float* time;
        public float* level;
        public float* curve;
        public int count, sustain, loopStart, loopEnd;
        /// <summary>The longest a segment may take before its stage's factor.</summary>
        public float maxSeconds;
        /// <summary>The last point's level is 0 whatever is stored: an amplitude.</summary>
        public bool endsAtZero;

        public int Last => count - 1;
        public int Sustain => sustain >= 1 && sustain < count ? sustain : -1;
        public bool HasLoop => loopEnd > loopStart && loopStart >= 0 && loopEnd < count && (Sustain < 0 || loopEnd <= Sustain);
        public float LiveLevel(int point) => endsAtZero && point == Last ? 0f : level[point];
    }

    /// <summary>
    /// An envelope of points being played (phase 8, M11): where it is, and the note's stage factors.
    /// It keeps no points: each call is given them, and a point that has changed since is followed
    /// without a jump. <see cref="BreakpointEnvelope"/> says how it moves, and is this with eight
    /// points of its own.
    /// </summary>
    public unsafe struct EnvelopeRun
    {
        float _updateRate;
        bool _active, _gate, _waiting;
        int _target;
        float _value, _from;
        int _elapsed, _length, _spent;
        // What the segment in progress was started with, to see a change.
        float _aimLevel, _aimCurve;
        int _aimLength;

        // Stage factors (phase 6, M2): each stage's time scale, the attack's and release's bends, and
        // the stage of the segment in progress. _factors is clear while all are neutral.
        float _scaleAttack, _scaleDecay, _scaleRelease;
        float _bendAttack, _bendRelease;
        bool _factors;
        EnvelopeSegmentStage _stage;
        /// <summary>The segment's length in updates before its stage's time scale: tells a change of the point's time from a change of the scale.</summary>
        int _aimPointLength;

        public float Value => _value;
        public bool IsActive => _active;
        public bool Gate => _gate;
        /// <summary>The point the envelope is heading for, or waiting at.</summary>
        public int TargetPoint => _target;
        /// <summary>The stage of the segment in progress (phase 6): attack, decay or release.</summary>
        public EnvelopeSegmentStage SegmentStage => _stage;
        /// <summary>Whether any stage factor is not neutral.</summary>
        public bool HasStageFactors => _factors;
        public float AttackScale => _scaleAttack;
        public float DecayScale => _scaleDecay;
        public float ReleaseScale => _scaleRelease;

        public void Init(float updateRate)
        {
            _updateRate = updateRate;
            Reset();
        }

        /// <summary>Idle at 0, with no stage factor.</summary>
        public void Reset()
        {
            _active = _gate = _waiting = false;
            _value = 0f;
            _target = 0;
            ClearStageFactors();
        }

        /// <summary>Every stage factor neutral (phase 6). A segment in progress continues at the speed and curve it then has.</summary>
        public void ClearStageFactors() => SetStageFactors(0f, 0f, 0f, 0f, 0f);

        /// <summary>
        /// The note's stage factors (sound phase 6, D3): the attack, decay and release times scaled
        /// by 2^octaves (each within ±<see cref="BreakpointEnvelope.MaxTimeOctaves"/>), and bends added to the attack's
        /// and the release's curves (each within ±<see cref="BreakpointEnvelope.MaxBend"/>, the sums within ±1). They
        /// act at the next update, on the segment in progress too, with no jump in the value.
        /// </summary>
        public void SetStageFactors(float attackOctaves, float decayOctaves, float releaseOctaves, float attackBend, float releaseBend)
        {
            _scaleAttack = Scale(attackOctaves);
            _scaleDecay = Scale(decayOctaves);
            _scaleRelease = Scale(releaseOctaves);
            _bendAttack = math.clamp(attackBend, -BreakpointEnvelope.MaxBend, BreakpointEnvelope.MaxBend);
            _bendRelease = math.clamp(releaseBend, -BreakpointEnvelope.MaxBend, BreakpointEnvelope.MaxBend);
            _factors = _scaleAttack != 1f || _scaleDecay != 1f || _scaleRelease != 1f || _bendAttack != 0f || _bendRelease != 0f;
        }

        static float Scale(float octaves) => octaves == 0f ? 1f : math.exp2(math.clamp(octaves, -BreakpointEnvelope.MaxTimeOctaves, BreakpointEnvelope.MaxTimeOctaves));

        float ScaleOf(EnvelopeSegmentStage stage) =>
            stage == EnvelopeSegmentStage.Attack ? _scaleAttack : stage == EnvelopeSegmentStage.Release ? _scaleRelease : _scaleDecay;

        /// <summary>The curve of the segment towards <paramref name="point"/> in a stage, its bend added.</summary>
        float CurveOf(in EnvelopePoints p, int point, EnvelopeSegmentStage stage)
        {
            float curve = p.curve[point];
            if (!_factors) return curve;
            if (stage == EnvelopeSegmentStage.Attack) return math.clamp(curve + _bendAttack, -1f, 1f);
            if (stage == EnvelopeSegmentStage.Release) return math.clamp(curve + _bendRelease, -1f, 1f);
            return curve;
        }

        /// <summary>The updates of a segment of <paramref name="pointUpdates"/> in a stage, its time scale applied.</summary>
        int LengthOf(in EnvelopePoints p, int pointUpdates, float seconds, EnvelopeSegmentStage stage)
        {
            if (!_factors) return pointUpdates;
            float scale = ScaleOf(stage);
            if (scale == 1f) return pointUpdates;
            return math.max(1, (int)math.round(math.clamp(seconds, 0f, p.maxSeconds) * scale * _updateRate));
        }

        /// <summary>
        /// The time of the segment towards <paramref name="point"/> in seconds, as this note plays
        /// it in a stage (phase 6; the scene's graph and tests).
        /// </summary>
        public float EffectiveTime(in EnvelopePoints p, int point, EnvelopeSegmentStage stage)
        {
            float seconds = p.time[point];
            return LengthOf(p, Updates(p, seconds), seconds, stage) / _updateRate;
        }

        /// <summary>The curve of the segment towards <paramref name="point"/> as this note plays it in a stage (phase 6).</summary>
        public float EffectiveCurve(in EnvelopePoints p, int point, EnvelopeSegmentStage stage) => CurveOf(p, point, stage);

        public int Updates(in EnvelopePoints p, float seconds) => math.max(1, (int)math.round(math.clamp(seconds, 0f, p.maxSeconds) * _updateRate));

        public void GateOn(in EnvelopePoints p)
        {
            if (!_active) _value = p.level[0];
            _active = true;
            _gate = true;
            Head(p, 1, p.time[1], EnvelopeSegmentStage.Attack);
        }

        public void GateOff(in EnvelopePoints p)
        {
            if (!_active || !_gate) return;
            _gate = false;
            int sustain = p.Sustain;
            int after = sustain >= 0 ? sustain + 1 : p.HasLoop ? p.loopEnd + 1 : -1;
            if (after < 0) return;
            // The sustain or loop end is the last point: fade to it again (to 0 for the amplitude) over its time.
            if (after > p.Last) after = p.Last;
            Head(p, after, p.time[after], EnvelopeSegmentStage.Release);
        }

        void Head(in EnvelopePoints p, int point, float seconds, EnvelopeSegmentStage stage)
        {
            _target = point;
            _stage = stage;
            _waiting = false;
            _from = _value;
            _elapsed = 0;
            _spent = 0;
            _aimPointLength = Updates(p, seconds);
            _length = LengthOf(p, _aimPointLength, seconds, stage);
            _aimLevel = p.LiveLevel(point);
            _aimCurve = CurveOf(p, point, stage);
            _aimLength = _length;
        }

        void Finish(in EnvelopePoints p)
        {
            _value = p.LiveLevel(p.Last);
            _active = false;
            _waiting = false;
        }

        static float Shape(float u, float curve)
        {
            float k = BreakpointEnvelope.CurveExponent * curve;
            // Near zero the curve is a straight line, and exp(k) - 1 loses its precision in floats.
            if (math.abs(k) < 1e-3f) return u;
            return (math.exp(k * u) - 1f) / (math.exp(k) - 1f);
        }

        /// <summary>Advances one update and returns the new value.</summary>
        public float Next(in EnvelopePoints p)
        {
            if (!_active) return _value;
            if (_waiting)
            {
                _value = p.LiveLevel(_target);
                return _value;
            }

            // A change to the point aimed at re-aims the rest of the segment from where it is.
            float level = p.LiveLevel(_target), curve = CurveOf(p, _target, _stage);
            int pointLength = Updates(p, p.time[_target]);
            int length = LengthOf(p, pointLength, p.time[_target], _stage);
            if (level != _aimLevel || curve != _aimCurve || length != _aimLength)
            {
                if (level == _aimLevel && curve == _aimCurve && pointLength == _aimPointLength)
                {
                    // Only the stage's time scale moved (phase 6): the same place along the same
                    // curve, the rest played at the new speed.
                    float ratio = length / (float)_aimLength;
                    if (_spent == _elapsed)
                    {
                        _elapsed = (int)math.round(_elapsed * ratio);
                        _length = length;
                    }
                    else
                    {
                        _elapsed = (int)math.round(_elapsed * ratio);
                        _length = math.max(1, (int)math.round(_length * ratio));
                    }
                    _spent = (int)math.round(_spent * ratio);
                    if (_elapsed >= _length) _elapsed = _length - 1;
                    _aimLength = length;
                }
                else
                {
                    _from = _value;
                    _elapsed = 0;
                    _length = math.max(1, length - _spent);
                    _aimLevel = level;
                    _aimCurve = curve;
                    _aimLength = length;
                    _aimPointLength = pointLength;
                }
            }

            _elapsed++;
            _spent++;
            _value = _elapsed >= _length ? level : _from + (level - _from) * Shape(_elapsed / (float)_length, curve);
            if (_elapsed < _length) return _value;

            // The point is reached.
            _value = level;
            // A loop ending at the sustain point goes round rather than wait there.
            if (_gate && p.HasLoop && _target == p.loopEnd)
            {
                Head(p, p.loopStart, p.time[p.loopStart], EnvelopeSegmentStage.Decay);
                return _value;
            }
            if (_gate && _target == p.Sustain)
            {
                _waiting = true;
                return _value;
            }
            if (_target >= p.Last)
            {
                Finish(p);
                return _value;
            }
            Head(p, _target + 1, p.time[_target + 1], _stage == EnvelopeSegmentStage.Release ? EnvelopeSegmentStage.Release : EnvelopeSegmentStage.Decay);
            return _value;
        }
    }

    /// <summary>The stage a segment of a <see cref="BreakpointEnvelope"/> belongs to (sound phase 6, D2).</summary>
    public enum EnvelopeSegmentStage : byte
    {
        Attack,
        Decay,
        Release,
    }
}
