// SPDX-License-Identifier: MIT

using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Moves a value linearly to a target, advanced once per update (the engine updates it once
    /// per control block).
    /// </summary>
    /// <remarks>
    /// A new target starts a ramp from the current value lasting n = round(seconds * updateRate)
    /// updates; after update n the value equals the target exactly, and no update overshoots it.
    /// n = 0 (a time of 0, or under half an update) jumps to the target at once. Setting the
    /// target it already moves towards changes nothing.
    /// </remarks>
    public struct LinearSmoother
    {
        float _updateRate;
        float _seconds;
        float _value;
        float _target;
        float _step;
        int _remaining;

        public float Value => _value;
        public float Target => _target;
        public bool IsMoving => _remaining > 0;

        /// <param name="updateRate">Updates per second.</param>
        public void Init(float updateRate, float seconds, float value)
        {
            _updateRate = updateRate;
            _seconds = seconds;
            Reset(value);
        }

        /// <summary>Jumps to <paramref name="value"/> and stops any ramp.</summary>
        public void Reset(float value)
        {
            _value = value;
            _target = value;
            _remaining = 0;
        }

        /// <summary>Ramp time for the next target.</summary>
        public void SetTime(float seconds) => _seconds = seconds;

        public void SetTarget(float target)
        {
            if (target == _target) return;
            _target = target;
            int n = (int)math.round(math.max(0f, _seconds) * _updateRate);
            if (n <= 0)
            {
                _value = target;
                _remaining = 0;
                return;
            }
            _step = (target - _value) / n;
            _remaining = n;
        }

        /// <summary>
        /// A new target reached after exactly <paramref name="updates"/> updates (at least one), for
        /// this move only: the ramp time of <see cref="SetTarget"/> is unchanged (phase 4 plan §5.2,
        /// M2). The ramp starts from the current value, so a move that interrupts another does not
        /// jump. Setting the target it already moves towards changes nothing.
        /// </summary>
        public void SetTargetOver(float target, int updates)
        {
            if (target == _target) return;
            _target = target;
            int n = math.max(1, updates);
            _step = (target - _value) / n;
            _remaining = n;
        }

        /// <summary>Advances one update and returns the new value.</summary>
        public float Next()
        {
            if (_remaining <= 0) return _value;
            if (--_remaining == 0)
            {
                _value = _target;
            }
            else
            {
                float next = _value + _step;
                // Rounding must not carry the value past the target before the last update.
                _value = _step > 0f ? math.min(next, _target) : math.max(next, _target);
            }
            return _value;
        }
    }
}
