// SPDX-License-Identifier: MIT

using System;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Behaviour of a <see cref="Wheel"/> without a visual element (phase 2 plan §7.3): a vertical
    /// strip whose value is -1..1 (<see cref="Bipolar"/>) or 0..1. Dragging moves the value by the
    /// pointer's travel: the strip's whole <see cref="Length"/> covers the whole range, upward
    /// raising it. A spring-loaded wheel (the pitch wheel) returns to 0 on release; otherwise
    /// the value stays (the modulation wheel).
    /// </summary>
    public sealed class WheelModel
    {
        int _pointerId = -1;
        float _startY;
        float _startValue;

        public bool Bipolar { get; set; }
        public bool SpringBack { get; set; }
        /// <summary>Length of the strip in pixels.</summary>
        public float Length { get; set; } = 160f;
        public float Value { get; private set; }
        public bool IsDragging => _pointerId >= 0;
        public float Min => Bipolar ? -1f : 0f;
        public float Rest => 0f;

        public bool SetValue(float value)
        {
            float v = float.IsNaN(value) ? Rest : Math.Max(Min, Math.Min(1f, value));
            if (v == Value) return false;
            Value = v;
            return true;
        }

        public bool BeginDrag(int pointerId, float y)
        {
            if (_pointerId >= 0 && _pointerId != pointerId) return false;
            _pointerId = pointerId;
            _startY = y;
            _startValue = Value;
            return true;
        }

        public bool Drag(int pointerId, float y)
        {
            if (pointerId != _pointerId || Length <= 0f) return false;
            return SetValue(_startValue + (_startY - y) / Length * (1f - Min));
        }

        /// <summary>Ends the drag; a spring-loaded wheel returns to rest. True if the value changed.</summary>
        public bool EndDrag(int pointerId)
        {
            if (pointerId != _pointerId) return false;
            _pointerId = -1;
            return SpringBack && SetValue(Rest);
        }
    }
}
