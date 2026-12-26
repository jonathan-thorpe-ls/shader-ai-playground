// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12). A position reads the two frames either
// side of position × (frames - 1), crossfaded, as the core package's wavetable oscillator does; this
// file shares no code with it.

using System;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Behaviour and geometry of a <see cref="WavetableView"/> without a visual element (phase 5
    /// plan §5.11). It knows no engine: a table is a run of frames of one cycle each, set from
    /// outside as floats, and a position from 0 (the first frame) to 1 (the last).
    /// </summary>
    /// <remarks>
    /// The frames are drawn as a stack going back diagonally, the first at the front, bottom left,
    /// the last at the back, top right; the cycle at the position is drawn in front of them, at its
    /// depth. A drag moves the position by the pointer's movement along the stack's diagonal
    /// (right or up for more), relative to where it was, so a press never makes it jump.
    /// </remarks>
    public sealed class WavetableViewModel
    {
        public const float Inset = 8f;
        /// <summary>How far back the stack goes, as a share of the width and of the height.</summary>
        public const float StackShareX = 0.25f, StackShareY = 0.4f;
        /// <summary>The most frames drawn behind the cycle (the first and the last always among them).</summary>
        public const int MaxDrawnFrames = 16;
        /// <summary>Points drawn per cycle.</summary>
        public const int PointsPerCycle = 128;
        /// <summary>The shortest pointer movement, in px, that moves the position across its whole range.</summary>
        public const float MinDragLength = 120f;

        float[] _samples = Array.Empty<float>();
        int _frameCount, _frameLength;
        float _scale = 1f;
        float _position;
        int _pointerId = -1;
        Vector2 _last;
        readonly int[] _drawn = new int[MaxDrawnFrames];
        int _drawnCount;

        public float Width { get; set; } = 240f;
        public float Height { get; set; } = 160f;
        public int FrameCount => _frameCount;
        public int FrameLength => _frameLength;
        public bool IsEmpty => _frameCount <= 0 || _frameLength <= 0;
        public float Position => _position;
        public bool IsDragging => _pointerId >= 0;
        public int DragPointerId => _pointerId;

        /// <summary>
        /// Sets the table: <paramref name="frameCount"/> frames of <paramref name="frameLength"/>
        /// samples, one after the other. The samples are copied; drawing scales them to their peak.
        /// Allocates when the size grows: call it when the table changes, not every frame.
        /// </summary>
        public void SetFrames(float[] samples, int frameCount, int frameLength)
        {
            if (samples == null || frameCount <= 0 || frameLength <= 0 || samples.Length < frameCount * frameLength)
            {
                _frameCount = _frameLength = 0;
                _drawnCount = 0;
                return;
            }
            int n = frameCount * frameLength;
            if (_samples.Length < n) _samples = new float[n];
            Array.Copy(samples, _samples, n);
            _frameCount = frameCount;
            _frameLength = frameLength;
            float peak = 0f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(_samples[i]));
            _scale = peak > 1e-6f ? 1f / peak : 1f;

            _drawnCount = Mathf.Min(frameCount, MaxDrawnFrames);
            for (int k = 0; k < _drawnCount; k++)
                _drawn[k] = _drawnCount == 1 ? 0 : Mathf.RoundToInt(k * (frameCount - 1) / (float)(_drawnCount - 1));
        }

        /// <summary>Sets the position, clamped to 0..1. True if it changed.</summary>
        public bool SetPosition(float position)
        {
            if (float.IsNaN(position)) return false;
            position = Mathf.Clamp01(position);
            if (position == _position) return false;
            _position = position;
            return true;
        }

        /// <summary>The frames drawn behind the cycle, front to back.</summary>
        public ReadOnlySpan<int> DrawnFrames => new ReadOnlySpan<int>(_drawn, 0, _drawnCount);

        /// <summary>A frame's sample at a phase 0..1 (linear between samples, wrapping).</summary>
        public float FrameSample(int frame, float phase)
        {
            if (IsEmpty) return 0f;
            frame = Mathf.Clamp(frame, 0, _frameCount - 1);
            float x = Mathf.Repeat(phase, 1f) * _frameLength;
            int i0 = Mathf.FloorToInt(x) % _frameLength;
            int i1 = (i0 + 1) % _frameLength;
            float f = x - Mathf.Floor(x);
            int b = frame * _frameLength;
            return _samples[b + i0] + (_samples[b + i1] - _samples[b + i0]) * f;
        }

        /// <summary>The cycle at a position: the frames either side of position × (frames - 1), crossfaded.</summary>
        public float Sample(float position, float phase)
        {
            if (IsEmpty) return 0f;
            float fp = Mathf.Clamp01(position) * (_frameCount - 1);
            int f0 = Mathf.Min(Mathf.FloorToInt(fp), _frameCount - 1);
            int f1 = Mathf.Min(f0 + 1, _frameCount - 1);
            float t = fp - f0;
            float a = FrameSample(f0, phase);
            return t <= 0f ? a : a + (FrameSample(f1, phase) - a) * t;
        }

        // ------------------------------------------------------------------ geometry

        public Rect Area => new Rect(Inset, Inset, Mathf.Max(0f, Width - 2f * Inset), Mathf.Max(0f, Height - 2f * Inset));

        /// <summary>The box one cycle is drawn in, at a depth 0 (front) to 1 (back).</summary>
        public Rect CycleBox(float depth)
        {
            Rect a = Area;
            float w = a.width * (1f - StackShareX), h = a.height * (1f - StackShareY);
            depth = Mathf.Clamp01(depth);
            return new Rect(a.x + a.width * StackShareX * depth, a.yMax - h - a.height * StackShareY * depth, w, h);
        }

        /// <summary>The stack's diagonal, from the front box's bottom-left corner to the back box's.</summary>
        public Vector2 Diagonal => new Vector2(Area.width * StackShareX, -Area.height * StackShareY);

        /// <summary>Point <paramref name="j"/> of <see cref="PointsPerCycle"/> of a cycle given by its values, at a depth.</summary>
        public Vector2 CyclePoint(Rect box, int j, float value)
        {
            float x = box.x + box.width * j / (PointsPerCycle - 1);
            float y = box.center.y - 0.5f * box.height * Mathf.Clamp(value * _scale, -1f, 1f);
            return new Vector2(x, y);
        }

        /// <summary>Point j of frame <paramref name="frame"/>, drawn at that frame's depth.</summary>
        public Vector2 FramePoint(int frame, int j)
        {
            float depth = _frameCount <= 1 ? 0f : frame / (float)(_frameCount - 1);
            return CyclePoint(CycleBox(depth), j, FrameSample(frame, j / (float)(PointsPerCycle - 1)));
        }

        /// <summary>Point j of the cycle at the position, drawn at the position's depth.</summary>
        public Vector2 CurrentPoint(int j) =>
            CyclePoint(CycleBox(_position), j, Sample(_position, j / (float)(PointsPerCycle - 1)));

        /// <summary>The marker of the position: on the diagonal along the stack's bottom-left corners.</summary>
        public Vector2 Marker => MarkerAt(_position);

        /// <summary>The place of a position on that diagonal.</summary>
        public Vector2 MarkerAt(float position)
        {
            Rect front = CycleBox(0f);
            return new Vector2(front.xMin, front.yMax) + Diagonal * position;
        }

        // ------------------------------------------------------------------ gestures

        /// <summary>Starts a drag. False when another pointer drags or there is no table.</summary>
        public bool BeginDrag(int pointerId, Vector2 p)
        {
            if (_pointerId >= 0 || IsEmpty) return false;
            _pointerId = pointerId;
            _last = p;
            return true;
        }

        /// <summary>Moves the position by the movement along the diagonal. True if it changed.</summary>
        public bool Drag(int pointerId, Vector2 p)
        {
            if (pointerId != _pointerId) return false;
            Vector2 delta = p - _last;
            _last = p;
            Vector2 diagonal = Diagonal;
            float length = diagonal.magnitude;
            if (length <= 0f) return false;
            float along = Vector2.Dot(delta, diagonal / length);
            return SetPosition(_position + along / Mathf.Max(MinDragLength, length));
        }

        public bool EndDrag(int pointerId)
        {
            if (pointerId != _pointerId) return false;
            _pointerId = -1;
            return true;
        }
    }
}
