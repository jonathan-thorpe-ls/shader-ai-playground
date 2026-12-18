// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12).

using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Behaviour and geometry of a <see cref="StepEditor"/> without a visual element (phase 5 plan
    /// §5.11): up to <see cref="MaxSteps"/> bars of values from -1 to 1, drawn from a zero line
    /// across the middle. A press sets the bar under it to the pointer's height; a drag paints
    /// across bars, each bar it passes taking the height of the pointer's path where the path
    /// crosses that bar's middle, so a fast stroke leaves no bar out. It knows no engine.
    /// </summary>
    public sealed class StepEditorModel
    {
        public const int MaxSteps = 16;
        public const float Inset = 6f;
        /// <summary>The gap between bars, as a share of a bar's slot.</summary>
        public const float GapShare = 0.15f;

        readonly float[] _values = new float[MaxSteps];
        int _count = 8;
        int _pointerId = -1;
        Vector2 _last;
        int _lastStep;

        public float Width { get; set; } = 320f;
        public float Height { get; set; } = 120f;
        public int Count => _count;
        /// <summary>The step playing, from outside (-1 for none).</summary>
        public int PlayingStep { get; set; } = -1;
        public bool IsDragging => _pointerId >= 0;
        public int DragPointerId => _pointerId;

        public float ValueOf(int step) => _values[Mathf.Clamp(step, 0, MaxSteps - 1)];

        /// <summary>Sets the number of steps, 1 to 16. True if it changed.</summary>
        public bool SetCount(int count)
        {
            count = Mathf.Clamp(count, 1, MaxSteps);
            if (count == _count) return false;
            _count = count;
            return true;
        }

        /// <summary>Sets a step's value, clamped to -1..1. True if it changed.</summary>
        public bool Set(int step, float value)
        {
            if ((uint)step >= MaxSteps || float.IsNaN(value)) return false;
            value = Mathf.Clamp(value, -1f, 1f);
            if (_values[step] == value) return false;
            _values[step] = value;
            return true;
        }

        public Rect Area => new Rect(Inset, Inset, Mathf.Max(0f, Width - 2f * Inset), Mathf.Max(0f, Height - 2f * Inset));
        public float SlotWidth => _count > 0 ? Area.width / _count : 0f;
        public float ZeroY => Area.center.y;

        /// <summary>The bar of a step, from the zero line to its value.</summary>
        public Rect Bar(int step)
        {
            Rect a = Area;
            float slot = SlotWidth, gap = slot * GapShare;
            float x = a.x + slot * step + gap * 0.5f;
            float y = ValueY(ValueOf(step));
            return Rect.MinMaxRect(x, Mathf.Min(y, ZeroY), x + slot - gap, Mathf.Max(y, ZeroY));
        }

        /// <summary>The slot (the full column) of a step.</summary>
        public Rect Slot(int step) => new Rect(Area.x + SlotWidth * step, Area.y, SlotWidth, Area.height);

        public float ValueY(float value) => ZeroY - 0.5f * Area.height * Mathf.Clamp(value, -1f, 1f);
        public float ValueAt(float y) => Area.height > 0f ? Mathf.Clamp((ZeroY - y) / (0.5f * Area.height), -1f, 1f) : 0f;
        public int StepAt(float x) => SlotWidth > 0f ? Mathf.Clamp(Mathf.FloorToInt((x - Area.x) / SlotWidth), 0, _count - 1) : 0;
        float SlotCentre(int step) => Area.x + SlotWidth * (step + 0.5f);

        /// <summary>A press: sets the bar under it. False when another pointer drags or it is outside the area.</summary>
        public bool BeginDrag(int pointerId, Vector2 p, List<int> changed)
        {
            if (_pointerId >= 0 || !Area.Contains(p)) return false;
            _pointerId = pointerId;
            _last = p;
            _lastStep = StepAt(p.x);
            if (Set(_lastStep, ValueAt(p.y))) changed?.Add(_lastStep);
            return true;
        }

        /// <summary>Paints from the last position to this one; adds each step that changed.</summary>
        public void Drag(int pointerId, Vector2 p, List<int> changed)
        {
            if (pointerId != _pointerId) return;
            int step = StepAt(p.x);
            if (step != _lastStep)
            {
                // The bars passed on the way: the path's height at each one's middle.
                int dir = step > _lastStep ? 1 : -1;
                for (int s = _lastStep + dir; s != step; s += dir)
                {
                    float cx = SlotCentre(s);
                    float t = Mathf.Abs(p.x - _last.x) > 1e-4f ? Mathf.Clamp01((cx - _last.x) / (p.x - _last.x)) : 1f;
                    if (Set(s, ValueAt(Mathf.Lerp(_last.y, p.y, t)))) changed?.Add(s);
                }
            }
            if (Set(step, ValueAt(p.y))) changed?.Add(step);
            _last = p;
            _lastStep = step;
        }

        public bool EndDrag(int pointerId)
        {
            if (pointerId != _pointerId) return false;
            _pointerId = -1;
            return true;
        }
    }
}
