// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.4, M4). The curve of a segment is the
// normalised exponential (e^(k u) - 1) / (e^k - 1), a common way to bend an envelope segment;
// no outside source was used.

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// A multi-stage envelope of up to eight points, advanced once per update like
    /// <see cref="AdsrEnvelope"/> (phase 5 plan §5.4). Output in [0, 1].
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Point 0 is the level at the note's start. Each later point has a time from the one
    /// before (0 to 20 s), a level (0 to 1) and a curve (-1 to 1): 0 is a straight line, above 0 the
    /// segment moves slowly at first and fast at its end, below 0 the reverse. A segment of t
    /// seconds takes max(1, round(t × updateRate)) updates.</item>
    /// <item>A <b>sustain</b> point: while the gate is on, the envelope waits there, following
    /// its level. With none, a note runs to the last point whatever the gate (a one-shot).</item>
    /// <item>A <b>loop</b> from a start point to an end point, at or before the sustain point:
    /// while the gate is on, on reaching the end it returns to the start over the start's own
    /// time (point 0's time is used only for this), and goes round until the gate goes off.</item>
    /// <item>Gate off: from where it is, with no jump, to the first point after the sustain point
    /// (with no sustain, after the loop's end) over that point's time, then on to the last. With
    /// neither, the gate off changes nothing. When that point would be past the last (a sustain
    /// or loop end at the last point), it fades to the last point again over its time.
    /// A loop that ends at the sustain point goes round rather than wait there.</item>
    /// <item>With <see cref="endsAtZero"/> (the amplitude envelope) the last point's level is 0
    /// whatever is stored.</item>
    /// <item>A change to a point (level, time or curve) while a segment heads for it re-aims the
    /// segment from the current value over what is left of its time: no jump.</item>
    /// <item>Gate on while running starts again towards point 1 from the current value; from idle,
    /// from point 0's level.</item>
    /// <item><b>Stage factors</b> (sound phase 6, M2): the note's own scaling of its three stages,
    /// set by <see cref="SetStageFactors"/> and never written into the points. The <b>attack</b> is
    /// the first segment after a gate on; the <b>release</b> every segment after a gate off that
    /// had somewhere to go (a sustain or a loop); the <b>decay</b> everything else, a loop's
    /// segments included. A stage's times are multiplied by 2^x (x within
    /// ±<see cref="MaxTimeOctaves"/>), and the attack's and release's curves take a bend added to
    /// their own, the sum within ±1. A change while a segment plays keeps the envelope's value:
    /// a new time keeps the segment's place along its curve and plays the rest at the new speed;
    /// a new bend re-aims the rest of the segment from the present value. With every factor at 0
    /// the arithmetic is the one without factors, bit for bit.</item>
    /// </list>
    /// </remarks>
    public unsafe struct BreakpointEnvelope
    {
        public const int MaxPoints = 8;
        public const float MaxSeconds = 20f;
        /// <summary>The exponent of the steepest curve (curve ±1).</summary>
        public const float CurveExponent = 6f;
        /// <summary>A stage factor's time scale is 2^x with x within ±this (sound phase 6, D3): a sixty-fourth to sixty-four times.</summary>
        public const float MaxTimeOctaves = 6f;
        /// <summary>A curve bend is clamped to ±this before it is added (the sum is then clamped to ±1), so that it can turn a curve of +1 into one of -1.</summary>
        public const float MaxBend = 2f;

        fixed float _time[MaxPoints];
        fixed float _level[MaxPoints];
        fixed float _curve[MaxPoints];
        int _count;
        int _sustain;
        int _loopStart, _loopEnd;
        public bool endsAtZero;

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
        public int Count => _count;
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
            _count = 2;
            _sustain = -1;
            _loopStart = _loopEnd = -1;
            for (int i = 0; i < MaxPoints; i++)
            {
                _time[i] = 0.1f;
                _level[i] = 0f;
                _curve[i] = 0f;
            }
            _level[0] = 0f;
            _level[1] = 1f;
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
        /// by 2^octaves (each within ±<see cref="MaxTimeOctaves"/>), and bends added to the attack's
        /// and the release's curves (each within ±<see cref="MaxBend"/>, the sums within ±1). They
        /// act at the next update, on the segment in progress too, with no jump in the value.
        /// </summary>
        public void SetStageFactors(float attackOctaves, float decayOctaves, float releaseOctaves, float attackBend, float releaseBend)
        {
            _scaleAttack = Scale(attackOctaves);
            _scaleDecay = Scale(decayOctaves);
            _scaleRelease = Scale(releaseOctaves);
            _bendAttack = math.clamp(attackBend, -MaxBend, MaxBend);
            _bendRelease = math.clamp(releaseBend, -MaxBend, MaxBend);
            _factors = _scaleAttack != 1f || _scaleDecay != 1f || _scaleRelease != 1f || _bendAttack != 0f || _bendRelease != 0f;
        }

        static float Scale(float octaves) => octaves == 0f ? 1f : math.exp2(math.clamp(octaves, -MaxTimeOctaves, MaxTimeOctaves));

        float ScaleOf(EnvelopeSegmentStage stage) =>
            stage == EnvelopeSegmentStage.Attack ? _scaleAttack : stage == EnvelopeSegmentStage.Release ? _scaleRelease : _scaleDecay;

        /// <summary>The curve of the segment towards <paramref name="point"/> in a stage, its bend added.</summary>
        float CurveOf(int point, EnvelopeSegmentStage stage)
        {
            float curve = _curve[point];
            if (!_factors) return curve;
            if (stage == EnvelopeSegmentStage.Attack) return math.clamp(curve + _bendAttack, -1f, 1f);
            if (stage == EnvelopeSegmentStage.Release) return math.clamp(curve + _bendRelease, -1f, 1f);
            return curve;
        }

        /// <summary>The updates of a segment of <paramref name="pointUpdates"/> in a stage, its time scale applied.</summary>
        int LengthOf(int pointUpdates, float seconds, EnvelopeSegmentStage stage)
        {
            if (!_factors) return pointUpdates;
            float scale = ScaleOf(stage);
            if (scale == 1f) return pointUpdates;
            return math.max(1, (int)math.round(math.clamp(seconds, 0f, MaxSeconds) * scale * _updateRate));
        }

        /// <summary>
        /// The time of the segment towards <paramref name="point"/> in seconds, as this note plays
        /// it in a stage (phase 6; the scene's graph and tests).
        /// </summary>
        public float EffectiveTime(int point, EnvelopeSegmentStage stage)
        {
            int index = math.clamp(point, 0, MaxPoints - 1);
            float seconds = _time[index];
            return LengthOf(Updates(seconds), seconds, stage) / _updateRate;
        }

        /// <summary>The curve of the segment towards <paramref name="point"/> as this note plays it in a stage (phase 6).</summary>
        public float EffectiveCurve(int point, EnvelopeSegmentStage stage) => CurveOf(math.clamp(point, 0, MaxPoints - 1), stage);

        public int Updates(float seconds) => math.max(1, (int)math.round(math.clamp(seconds, 0f, MaxSeconds) * _updateRate));

        public void SetCount(int count) => _count = math.clamp(count, 2, MaxPoints);

        public void SetPoint(int index, float seconds, float level, float curve)
        {
            if ((uint)index >= MaxPoints) return;
            _time[index] = math.clamp(seconds, 0f, MaxSeconds);
            _level[index] = math.saturate(level);
            _curve[index] = math.clamp(curve, -1f, 1f);
        }

        public float TimeOf(int index) => _time[math.clamp(index, 0, MaxPoints - 1)];
        public float LevelOf(int index) => _level[math.clamp(index, 0, MaxPoints - 1)];

        /// <summary>The sustain point, or -1 for none.</summary>
        public void SetSustain(int index) => _sustain = index >= 1 && index < MaxPoints ? index : -1;

        /// <summary>The loop's start and end (start before end), or -1 for none.</summary>
        public void SetLoop(int start, int end)
        {
            if (start >= 0 && end > start && end < MaxPoints) { _loopStart = start; _loopEnd = end; }
            else _loopStart = _loopEnd = -1;
        }

        int Last => _count - 1;
        int Sustain => _sustain >= 1 && _sustain < _count ? _sustain : -1;
        bool HasLoop => _loopEnd > _loopStart && _loopStart >= 0 && _loopEnd < _count && (Sustain < 0 || _loopEnd <= Sustain);

        float LiveLevel(int point) => endsAtZero && point == Last ? 0f : _level[point];

        public void GateOn()
        {
            if (!_active) _value = _level[0];
            _active = true;
            _gate = true;
            Head(1, _time[1], EnvelopeSegmentStage.Attack);
        }

        public void GateOff()
        {
            if (!_active || !_gate) return;
            _gate = false;
            int sustain = Sustain;
            int after = sustain >= 0 ? sustain + 1 : HasLoop ? _loopEnd + 1 : -1;
            if (after < 0) return;
            // The sustain or loop end is the last point: fade to it again (to 0 for the amplitude) over its time.
            if (after > Last) after = Last;
            Head(after, _time[after], EnvelopeSegmentStage.Release);
        }

        void Head(int point, float seconds, EnvelopeSegmentStage stage)
        {
            _target = point;
            _stage = stage;
            _waiting = false;
            _from = _value;
            _elapsed = 0;
            _spent = 0;
            _aimPointLength = Updates(seconds);
            _length = LengthOf(_aimPointLength, seconds, stage);
            _aimLevel = LiveLevel(point);
            _aimCurve = CurveOf(point, stage);
            _aimLength = _length;
        }

        void Finish()
        {
            _value = LiveLevel(Last);
            _active = false;
            _waiting = false;
        }

        static float Shape(float u, float curve)
        {
            float k = CurveExponent * curve;
            // Near zero the curve is a straight line, and exp(k) - 1 loses its precision in floats.
            if (math.abs(k) < 1e-3f) return u;
            return (math.exp(k * u) - 1f) / (math.exp(k) - 1f);
        }

        /// <summary>Advances one update and returns the new value.</summary>
        public float Next()
        {
            if (!_active) return _value;
            if (_waiting)
            {
                _value = LiveLevel(_target);
                return _value;
            }

            // A change to the point aimed at re-aims the rest of the segment from where it is.
            float level = LiveLevel(_target), curve = CurveOf(_target, _stage);
            int pointLength = Updates(_time[_target]);
            int length = LengthOf(pointLength, _time[_target], _stage);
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
            if (_gate && HasLoop && _target == _loopEnd)
            {
                Head(_loopStart, _time[_loopStart], EnvelopeSegmentStage.Decay);
                return _value;
            }
            if (_gate && _target == Sustain)
            {
                _waiting = true;
                return _value;
            }
            if (_target >= Last)
            {
                Finish();
                return _value;
            }
            Head(_target + 1, _time[_target + 1], _stage == EnvelopeSegmentStage.Release ? EnvelopeSegmentStage.Release : EnvelopeSegmentStage.Decay);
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
