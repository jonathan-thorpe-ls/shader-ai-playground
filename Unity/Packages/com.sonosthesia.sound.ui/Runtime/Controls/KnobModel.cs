// SPDX-License-Identifier: MIT

using System;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Behaviour of a <see cref="Knob"/>, without any visual element (phase 2 plan §7.3). The value
    /// is normalised 0..1. Vertical drag: <see cref="DragPixelsFullRange"/> pixels upward cover the
    /// full range, and fine mode divides the travel by <see cref="FineDivisor"/>. A stepped knob
    /// (<see cref="Steps"/> above 0) takes only the values k / Steps; the drag accumulates an
    /// unquantised position so slow drags still reach the next step. Every method that can change
    /// the value returns whether it did.
    /// </summary>
    public sealed class KnobModel
    {
        public const float DragPixelsFullRange = 200f;
        public const float FineDivisor = 10f;
        /// <summary>Change per wheel notch or arrow key on a continuous knob (fine mode divides it by <see cref="FineDivisor"/>).</summary>
        public const float ContinuousIncrement = 0.01f;

        float _value;
        float _defaultValue;
        int _steps;
        int _pointerId = -1;
        float _lastY;
        float _raw;

        public float Value => _value;
        public bool IsDragging => _pointerId >= 0;
        public int DragPointerId => _pointerId;

        /// <summary>The value a double-click returns to.</summary>
        public float DefaultValue
        {
            get => _defaultValue;
            set => _defaultValue = Quantise(value);
        }

        /// <summary>Number of intervals of a stepped knob; 0 for a continuous one.</summary>
        public int Steps
        {
            get => _steps;
            set
            {
                _steps = Math.Max(0, value);
                _defaultValue = Quantise(_defaultValue);
                _value = Quantise(_value);
            }
        }

        /// <summary>Change of one wheel notch or arrow key press.</summary>
        public float Increment(bool fine) =>
            _steps > 0 ? 1f / _steps : fine ? ContinuousIncrement / FineDivisor : ContinuousIncrement;

        public float Quantise(float value)
        {
            float v = float.IsNaN(value) ? 0f : Math.Max(0f, Math.Min(1f, value));
            return _steps > 0 ? (float)Math.Round(v * _steps) / _steps : v;
        }

        /// <summary>Sets the value (clamped and quantised); during a drag the drag continues from it.</summary>
        public bool SetValue(float value)
        {
            float v = Quantise(value);
            _raw = v;
            if (v == _value) return false;
            _value = v;
            return true;
        }

        /// <summary>Starts a drag by a pointer at vertical position <paramref name="y"/> (pixels, growing downward). False if another pointer drags.</summary>
        public bool BeginDrag(int pointerId, float y)
        {
            if (_pointerId >= 0 && _pointerId != pointerId) return false;
            _pointerId = pointerId;
            _lastY = y;
            _raw = _value;
            return true;
        }

        /// <summary>Moves the drag to <paramref name="y"/>; upward travel raises the value.</summary>
        public bool Drag(int pointerId, float y, bool fine)
        {
            if (pointerId != _pointerId) return false;
            float dy = _lastY - y;
            _lastY = y;
            _raw = Math.Max(0f, Math.Min(1f, _raw + dy / DragPixelsFullRange / (fine ? FineDivisor : 1f)));
            float v = Quantise(_raw);
            if (v == _value) return false;
            _value = v;
            return true;
        }

        public void EndDrag(int pointerId)
        {
            if (pointerId == _pointerId) _pointerId = -1;
        }

        /// <summary>Back to <see cref="DefaultValue"/> (double-click).</summary>
        public bool ResetToDefault() => SetValue(_defaultValue);

        /// <summary>
        /// Mouse wheel: <paramref name="notches"/> as UI Toolkit reports them (positive when
        /// scrolling down), so scrolling up raises the value by one increment per notch.
        /// </summary>
        public bool Wheel(float notches, bool fine)
        {
            if (notches == 0f) return false;
            return SetValue(_value - Math.Sign(notches) * Increment(fine));
        }

        /// <summary>Arrow keys: +1 for up or right, -1 for down or left.</summary>
        public bool Step(int direction, bool fine) => direction != 0 && SetValue(_value + Math.Sign(direction) * Increment(fine));
    }
}
