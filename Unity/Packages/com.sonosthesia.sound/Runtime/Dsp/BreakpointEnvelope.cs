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
    /// </list>
    /// </remarks>
    public unsafe struct BreakpointEnvelope
    {
        public const int MaxPoints = 8;
        public const float MaxSeconds = 20f;
        /// <summary>The exponent of the steepest curve (curve ±1).</summary>
        public const float CurveExponent = 6f;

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

        public float Value => _value;
        public bool IsActive => _active;
        public bool Gate => _gate;
        /// <summary>The point the envelope is heading for, or waiting at.</summary>
        public int TargetPoint => _target;
        public int Count => _count;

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

        public void Reset()
        {
            _active = _gate = _waiting = false;
            _value = 0f;
            _target = 0;
        }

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
            Head(1, _time[1]);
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
            Head(after, _time[after]);
        }

        void Head(int point, float seconds)
        {
            _target = point;
            _waiting = false;
            _from = _value;
            _elapsed = 0;
            _spent = 0;
            _length = Updates(seconds);
            _aimLevel = LiveLevel(point);
            _aimCurve = _curve[point];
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
            float level = LiveLevel(_target), curve = _curve[_target];
            int length = Updates(_time[_target]);
            if (level != _aimLevel || curve != _aimCurve || length != _aimLength)
            {
                _from = _value;
                _elapsed = 0;
                _length = math.max(1, length - _spent);
                _aimLevel = level;
                _aimCurve = curve;
                _aimLength = length;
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
                Head(_loopStart, _time[_loopStart]);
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
            Head(_target + 1, _time[_target + 1]);
            return _value;
        }
    }
}
