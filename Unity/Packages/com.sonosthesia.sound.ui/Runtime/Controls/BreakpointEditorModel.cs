// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12). The segment shape restates the
// definition in the header of the core package's BreakpointEnvelope.cs (the normalised exponential
// (e^(k u) - 1) / (e^k - 1), k = 6 × curve); this file shares no code with it.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    /// <summary>What a gesture on a <see cref="BreakpointEditor"/> changed.</summary>
    public enum BreakpointField
    {
        /// <summary>The number of points.</summary>
        Count,
        /// <summary>The sustain point (-1 for none).</summary>
        Sustain,
        /// <summary>The loop's first point (-1 for none).</summary>
        LoopStart,
        /// <summary>The loop's last point (-1 for none).</summary>
        LoopEnd,
        /// <summary>A point's time from the point before, in seconds.</summary>
        Time,
        /// <summary>A point's level, 0 to 1.</summary>
        Level,
        /// <summary>The curve of the segment that ends at a point, -1 to 1.</summary>
        Curve,
    }

    /// <summary>One change: the field and, for a point's field, the point (0-based); -1 otherwise.</summary>
    public readonly struct BreakpointChange : IEquatable<BreakpointChange>
    {
        public readonly BreakpointField field;
        public readonly int point;

        public BreakpointChange(BreakpointField field, int point = -1)
        {
            this.field = field;
            this.point = point;
        }

        public bool Equals(BreakpointChange other) => field == other.field && point == other.point;
        public override bool Equals(object obj) => obj is BreakpointChange c && Equals(c);
        public override int GetHashCode() => ((int)field * 397) ^ point;
        public override string ToString() => point >= 0 ? field + " " + point : field.ToString();
    }

    /// <summary>What a press on the editor took.</summary>
    public enum BreakpointGrab
    {
        None,
        /// <summary>A point: dragged in time and level (point 0 in level only).</summary>
        Point,
        /// <summary>A segment's middle: dragged up and down, it bends the segment.</summary>
        Curve,
        /// <summary>The loop lane: dragged from one point to another, it sets the loop; a tap clears it.</summary>
        Loop,
        /// <summary>The sustain lane: a tap at a point sets the sustain there, at the sustain point clears it.</summary>
        Sustain,
        /// <summary>The empty area of a detailed editor that shows a part of its envelope: dragged, it scrolls.</summary>
        View,
    }

    /// <summary>
    /// Behaviour and geometry of a <see cref="BreakpointEditor"/> without a visual element (phase 5
    /// plan §5.11). It knows no engine: an envelope of 2 to <see cref="Capacity"/> points, point 0
    /// the level at the start, each later point a time from the one before, a level and the curve
    /// of the segment that ends at it; a sustain point and a loop, each optional (-1). Indices are
    /// 0-based; a binding maps them to its instrument's parameters.
    /// </summary>
    /// <remarks>
    /// The area is split into a loop lane at the top, the curve, and a sustain lane at the bottom.
    /// Time runs left to right, linearly, over a span that fits the envelope with room after it;
    /// the span is kept for the whole of a drag, so nothing rescales under the pointer. Points are
    /// in local coordinates (pixels, y down). The loop is kept at or before the sustain point, as
    /// the engine plays it only so: setting a loop past the sustain moves the sustain to the loop's
    /// end, and setting a sustain before the loop's end clears the loop.
    /// A <see cref="Detailed"/> editor (phase 8, M14) has up to <see cref="Limit"/> points, shows a
    /// part of a long envelope (<see cref="ZoomAt"/>, <see cref="ScrollBy"/>), keeps the point last
    /// pressed as <see cref="Selected"/>, and carries what each point follows (<see cref="SetMacro"/>).
    /// </remarks>
    public sealed class BreakpointEditorModel
    {
        /// <summary>The most points of an editor that is not <see cref="Detailed"/>.</summary>
        public const int MaxPoints = 8;
        /// <summary>The most points of one that is.</summary>
        public const int Limit = 64;
        /// <summary>In a detailed editor a segment narrower than this has no handle of its own.</summary>
        public const float MinHandleWidth = 26f;
        public const int MinPoints = 2;
        public const float Inset = 10f;
        public const float LaneHeight = 18f;
        /// <summary>The gap between the curve and each lane, so a point at level 0 or 1 is not pressed through a lane.</summary>
        public const float LaneGap = 8f;
        public const float HandleHitRadius = 14f;
        /// <summary>The exponent of the steepest curve, as in the engine's breakpoint envelope.</summary>
        public const float CurveExponent = 6f;
        /// <summary>Room after the last point, as a share of the envelope's length.</summary>
        public const float SpanRoom = 0.15f;
        /// <summary>The shortest span shown, in seconds.</summary>
        public const float MinSpanSeconds = 0.05f;
        /// <summary>Movement below which a drag leaves a value as it is (float round trips).</summary>
        public const float PositionTolerance = 1e-5f;

        readonly float[] _time = new float[Limit];
        readonly float[] _level = new float[Limit];
        readonly float[] _curve = new float[Limit];
        readonly int[] _timeMacro = new int[Limit], _levelMacro = new int[Limit];
        readonly float[] _timeAmount = new float[Limit], _levelAmount = new float[Limit];
        bool _detailed;
        float _viewStart, _visible = float.NaN;
        float _grabX, _grabStart;
        int _count = 3;
        int _sustain = -1, _loopStart = -1, _loopEnd = -1;
        float _maxSeconds = 20f;

        int _pointerId = -1;
        Vector2 _grabOffset;
        float _dragSpan;
        int _loopAnchor;
        int _loopTo;

        public BreakpointEditorModel()
        {
            _level[0] = 0f;
            _time[1] = 0.01f; _level[1] = 1f;
            _time[2] = 0.5f; _level[2] = 0f;
            for (int i = 3; i < Limit; i++) _time[i] = 0.1f;
        }

        /// <summary>Up to 64 points, a view that zooms, a selected point, and a grid (phase 8, M14).</summary>
        public bool Detailed
        {
            get => _detailed;
            set
            {
                _detailed = value;
                if (value) return;
                Selected = -1;
                ShowAll();
                SetCount(_count);
            }
        }

        /// <summary>The most points it can have.</summary>
        public int Capacity => _detailed ? Limit : MaxPoints;

        /// <summary>The point last pressed, or whose segment was; -1 for none. Only a detailed editor keeps one.</summary>
        public int Selected { get; private set; } = -1;

        /// <summary>Selects a point, or none (-1). True if it changed.</summary>
        public bool Select(int point)
        {
            point = _detailed && point >= 0 && point < _count ? point : -1;
            if (point == Selected) return false;
            Selected = point;
            return true;
        }

        /// <summary>The number of what a point's time (or its level) follows, from 1, 0 for nothing, and how much: marked on the point, and moved with it.</summary>
        public int MacroOf(int point, bool time, out float amount)
        {
            point = Clamp(point);
            amount = time ? _timeAmount[point] : _levelAmount[point];
            return time ? _timeMacro[point] : _levelMacro[point];
        }

        /// <summary>Sets what a point's time (or its level) follows. True if it changed.</summary>
        public bool SetMacro(int point, bool time, int macro, float amount)
        {
            if ((uint)point >= Limit || float.IsNaN(amount)) return false;
            int[] macros = time ? _timeMacro : _levelMacro;
            float[] amounts = time ? _timeAmount : _levelAmount;
            macro = Mathf.Max(0, macro);
            amount = Mathf.Clamp(amount, -1f, 1f);
            if (macros[point] == macro && amounts[point] == amount) return false;
            macros[point] = macro;
            amounts[point] = amount;
            return true;
        }

        public bool FollowsMacro(int point) =>
            (_timeMacro[point] != 0 && _timeAmount[point] != 0f) || (_levelMacro[point] != 0 && _levelAmount[point] != 0f);

        /// <summary>Distance from a handle within which a press takes it; larger on a phone.</summary>
        public float HitRadius { get; set; } = HandleHitRadius;
        public float Width { get; set; } = 320f;
        public float Height { get; set; } = 160f;

        public int Count => _count;
        public int Sustain => _sustain;
        public int LoopStart => _loopStart;
        public int LoopEnd => _loopEnd;
        public float MaxSeconds => _maxSeconds;
        public float TimeOf(int point) => _time[Clamp(point)];
        public float LevelOf(int point) => _level[Clamp(point)];
        public float CurveOf(int point) => _curve[Clamp(point)];

        /// <summary>A level shown as a line across the curve, from outside (a held note's envelope); NaN for none.</summary>
        public float LiveLevel { get; set; } = float.NaN;

        public BreakpointGrab Grab { get; private set; } = BreakpointGrab.None;
        /// <summary>The point dragged, or the point whose segment is bent; -1 otherwise.</summary>
        public int GrabbedPoint { get; private set; } = -1;
        public bool IsDragging => _pointerId >= 0;
        public int DragPointerId => _pointerId;
        /// <summary>While the loop lane is dragged: the points the loop would span, or -1.</summary>
        public int PendingLoopStart => Grab == BreakpointGrab.Loop ? Mathf.Min(_loopAnchor, _loopTo) : -1;
        public int PendingLoopEnd => Grab == BreakpointGrab.Loop ? Mathf.Max(_loopAnchor, _loopTo) : -1;

        static int Clamp(int point) => Mathf.Clamp(point, 0, Limit - 1);

        /// <summary>The longest time of one point (the engine's: 20 s); times already set are clamped.</summary>
        public void SetMaxSeconds(float seconds)
        {
            _maxSeconds = Mathf.Max(0.001f, seconds);
            for (int i = 0; i < Limit; i++) _time[i] = Mathf.Clamp(_time[i], 0f, _maxSeconds);
        }

        // ------------------------------------------------------------------ values

        /// <summary>Sets the number of points (clamped). True if it changed. Sustain and loop past the last point are cleared.</summary>
        public bool SetCount(int count)
        {
            count = Mathf.Clamp(count, MinPoints, Capacity);
            if (count == _count) return false;
            _count = count;
            if (Selected >= _count) Selected = -1;
            if (_sustain >= _count) _sustain = -1;
            if (_loopEnd >= _count) _loopStart = _loopEnd = -1;
            return true;
        }

        /// <summary>Sets one field of a point (clamped). True if it changed.</summary>
        public bool SetPoint(BreakpointField field, int point, float value)
        {
            if ((uint)point >= (uint)Capacity || float.IsNaN(value)) return false;
            float[] array;
            switch (field)
            {
                case BreakpointField.Time: array = _time; value = Mathf.Clamp(value, 0f, _maxSeconds); break;
                case BreakpointField.Level: array = _level; value = Mathf.Clamp01(value); break;
                case BreakpointField.Curve: array = _curve; value = Mathf.Clamp(value, -1f, 1f); break;
                default: return false;
            }
            if (array[point] == value) return false;
            array[point] = value;
            return true;
        }

        /// <summary>Sets the sustain point as stored, -1 for none (out of range is none). True if it changed. No rule is applied.</summary>
        public bool SetSustain(int point)
        {
            point = point >= 1 && point < Capacity ? point : -1;
            if (point == _sustain) return false;
            _sustain = point;
            return true;
        }

        /// <summary>Sets the loop as stored, -1 for none (start must be before end). True if it changed. No rule is applied.</summary>
        public bool SetLoop(int start, int end)
        {
            if (!(start >= 0 && end > start && end < Capacity)) start = end = -1;
            if (start == _loopStart && end == _loopEnd) return false;
            _loopStart = start;
            _loopEnd = end;
            return true;
        }

        /// <summary>The time of a point from the start, in seconds.</summary>
        public float StartTime(int point)
        {
            float t = 0f;
            for (int i = 1; i <= Mathf.Min(point, _count - 1); i++) t += _time[i];
            return t;
        }

        /// <summary>The span the time axis shows: the envelope with room after it, kept while dragging.</summary>
        public float Span => IsDragging ? _dragSpan : float.IsNaN(FixedSpan) ? NaturalSpan : Mathf.Max(MinSpanSeconds, FixedSpan);

        /// <summary>
        /// A span in seconds that the time axis keeps whatever the points, so that two graphs can be
        /// compared on one axis (sound phase 6, the ShapePlay scene); NaN (the default) fits the envelope.
        /// </summary>
        public float FixedSpan { get; set; } = float.NaN;

        /// <summary>The span that fits the envelope with room after it.</summary>
        public float NaturalSpan => Mathf.Max(MinSpanSeconds, StartTime(_count - 1) * (1f + SpanRoom));

        // ------------------------------------------------------------------ the part shown

        /// <summary>Whether only a part of the span is shown.</summary>
        public bool Zoomed => VisibleSpan < Span;
        /// <summary>How much time the area shows.</summary>
        public float VisibleSpan => float.IsNaN(_visible) ? Span : Mathf.Min(_visible, Span);
        /// <summary>The time at the area's left.</summary>
        public float ViewStart => Zoomed ? Mathf.Clamp(_viewStart, 0f, Span - VisibleSpan) : 0f;

        /// <summary>Shows the whole envelope, whatever becomes of it.</summary>
        public void ShowAll()
        {
            _visible = float.NaN;
            _viewStart = 0f;
        }

        /// <summary>Shows a part of the envelope: detailed editors only.</summary>
        public void ShowPart(float start, float span)
        {
            if (!_detailed || float.IsNaN(start) || float.IsNaN(span)) return;
            if (span >= Span)
            {
                ShowAll();
                return;
            }
            _visible = Mathf.Max(MinSpanSeconds * 0.1f, span);
            _viewStart = Mathf.Clamp(start, 0f, Span - _visible);
        }

        /// <summary>Shows <paramref name="factor"/> times less (above 1) or more, the time under <paramref name="x"/> staying where it is.</summary>
        public void ZoomAt(float factor, float x)
        {
            if (!(factor > 0f) || Area.width <= 0f) return;
            float share = Mathf.Clamp01((x - Area.x) / Area.width);
            float at = ViewStart + share * VisibleSpan, span = VisibleSpan / factor;
            ShowPart(at - share * span, span);
        }

        /// <summary>Scrolls by a share of what is shown.</summary>
        public void ScrollBy(float share) => ShowPart(ViewStart + share * VisibleSpan, VisibleSpan);

        /// <summary>
        /// The distance between two lines of a grid over what is shown, at most ten of them: 1, 2 or
        /// 5 of a power of ten, or for a time counted in beats a power of two.
        /// </summary>
        public float GridStep(bool beats)
        {
            float raw = VisibleSpan / 10f;
            if (beats) return Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(raw, 2f) - 1e-4f));
            float ten = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            foreach (float k in new[] { 1f, 2f, 5f })
                if (k * ten >= raw * 0.9999f) return k * ten;
            return 10f * ten;
        }

        // ------------------------------------------------------------------ geometry

        public Rect Bounds => new Rect(Inset, Inset, Mathf.Max(0f, Width - 2f * Inset), Mathf.Max(0f, Height - 2f * Inset));
        public Rect LoopLane => new Rect(Bounds.x, Bounds.y, Bounds.width, Mathf.Min(LaneHeight, Bounds.height / 4f));
        public Rect SustainLane => new Rect(Bounds.x, Bounds.yMax - LoopLane.height, Bounds.width, LoopLane.height);
        /// <summary>The curve's area, between the lanes, a gap from each.</summary>
        public Rect Area => new Rect(Bounds.x, LoopLane.yMax + LaneGap, Bounds.width, Mathf.Max(0f, SustainLane.y - LoopLane.yMax - 2f * LaneGap));

        /// <summary>Where a time is; of a part shown, beyond the area for a time beyond it.</summary>
        public float TimeX(float seconds) => Area.x + Area.width * (Zoomed ? (seconds - ViewStart) / VisibleSpan : Mathf.Clamp01(seconds / Span));
        /// <summary>The time at a place, within the area.</summary>
        public float TimeAt(float x) => Area.width > 0f ? ViewStart + Mathf.Clamp01((x - Area.x) / Area.width) * VisibleSpan : 0f;
        /// <summary>Whether a place along the time axis is in the area.</summary>
        public bool InView(float x) => x >= Area.xMin - 1f && x <= Area.xMax + 1f;

        /// <summary>The part of the segment that ends at a point that is in the area, as fractions of its time; false for none.</summary>
        public bool PartShown(int point, out float from, out float to)
        {
            from = 0f;
            to = 1f;
            if (!Zoomed) return true;
            float t0 = StartTime(point - 1), t1 = StartTime(point), start = ViewStart, end = start + VisibleSpan;
            if (t1 < start || t0 > end) return false;
            if (t1 <= t0) return true;
            from = Mathf.Clamp01((start - t0) / (t1 - t0));
            to = Mathf.Clamp01((end - t0) / (t1 - t0));
            return to > from;
        }

        /// <summary>Whether the segment that ends at a point shows a handle to bend it by.</summary>
        public bool HasHandle(int point)
        {
            if (!_detailed) return true;
            float x0 = PointPosition(point - 1).x, x1 = PointPosition(point).x;
            return x1 - x0 >= MinHandleWidth && InView(0.5f * (x0 + x1));
        }

        public float LevelY(float level) => Area.yMax - Area.height * level;
        public Vector2 PointPosition(int point) => new Vector2(TimeX(StartTime(point)), LevelY(_level[Clamp(point)]));

        /// <summary>The shape of a segment at a fraction u of its time, for a curve (as the engine).</summary>
        public static float Shape(float u, float curve)
        {
            float k = CurveExponent * Mathf.Clamp(curve, -1f, 1f);
            u = Mathf.Clamp01(u);
            if (Mathf.Abs(k) < 1e-3f) return u;
            return (Mathf.Exp(k * u) - 1f) / (Mathf.Exp(k) - 1f);
        }

        /// <summary>The curve whose segment is at fraction <paramref name="share"/> of its rise half way through its time.</summary>
        public static float CurveForMiddle(float share)
        {
            // Shape(0.5, c) = 1 / (e^(k/2) + 1), so k = 2 ln(1/share - 1).
            share = Mathf.Clamp(share, 0.0005f, 0.9995f);
            return Mathf.Clamp(2f * Mathf.Log(1f / share - 1f) / CurveExponent, -1f, 1f);
        }

        /// <summary>A point of the segment that ends at <paramref name="point"/> (1 or more), at a fraction of its time.</summary>
        public Vector2 SegmentPoint(int point, float u)
        {
            point = Mathf.Clamp(point, 1, _count - 1);
            float t0 = StartTime(point - 1), t1 = StartTime(point);
            float l0 = _level[point - 1], l1 = _level[point];
            return new Vector2(TimeX(Mathf.Lerp(t0, t1, u)), LevelY(l0 + (l1 - l0) * Shape(u, _curve[point])));
        }

        /// <summary>The handle in the middle of a segment's time, where a press bends it.</summary>
        public Vector2 CurveHandle(int point) => SegmentPoint(point, 0.5f);

        /// <summary>The point under a position within <see cref="HitRadius"/>, the nearest; -1 for none.</summary>
        public int PointAt(Vector2 p)
        {
            int best = -1;
            float bestDistance = HitRadius;
            for (int i = 0; i < _count; i++)
            {
                Vector2 at = PointPosition(i);
                float d = Vector2.Distance(at, p);
                if (d <= bestDistance && InView(at.x)) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>The segment whose middle handle is under a position, by the point it ends at; -1 for none.</summary>
        public int CurveAt(Vector2 p)
        {
            int best = -1;
            float bestDistance = HitRadius;
            for (int i = 1; i < _count; i++)
            {
                float d = Vector2.Distance(CurveHandle(i), p);
                if (d <= bestDistance && HasHandle(i)) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>The point nearest a position along the time axis.</summary>
        public int NearestPointInTime(float x)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _count; i++)
            {
                float d = Mathf.Abs(PointPosition(i).x - x);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ gestures

        /// <summary>
        /// A press: takes a point, a segment's middle, or a lane. A tap on the sustain lane acts at
        /// once (<paramref name="changed"/> gets what it set). False when nothing was taken or
        /// another pointer drags.
        /// </summary>
        public bool BeginDrag(int pointerId, Vector2 p, List<BreakpointChange> changed)
        {
            if (_pointerId >= 0) return false;
            if (SustainLane.Contains(p))
            {
                TapSustain(NearestPointInTime(p.x), changed);
                Grab = BreakpointGrab.Sustain;
            }
            else if (LoopLane.Contains(p))
            {
                Grab = BreakpointGrab.Loop;
                _loopAnchor = _loopTo = NearestPointInTime(p.x);
            }
            else
            {
                int point = PointAt(p);
                if (point >= 0)
                {
                    Grab = BreakpointGrab.Point;
                    GrabbedPoint = point;
                    _grabOffset = PointPosition(point) - p;
                }
                else
                {
                    int segment = CurveAt(p);
                    if (segment >= 0)
                    {
                        Grab = BreakpointGrab.Curve;
                        GrabbedPoint = segment;
                    }
                    else if (Zoomed)
                    {
                        Grab = BreakpointGrab.View;
                        _grabX = p.x;
                        _grabStart = ViewStart;
                    }
                    else return false;
                }
                if (GrabbedPoint >= 0) Select(GrabbedPoint);
            }
            _dragSpan = _detailed ? Span : NaturalSpan;
            _pointerId = pointerId;
            return true;
        }

        /// <summary>Moves what the press took and adds what changed to <paramref name="changed"/>.</summary>
        public void Drag(int pointerId, Vector2 p, List<BreakpointChange> changed)
        {
            if (pointerId != _pointerId) return;
            switch (Grab)
            {
                case BreakpointGrab.Point: DragPoint(p + _grabOffset, changed); break;
                case BreakpointGrab.Curve: DragCurve(p, changed); break;
                case BreakpointGrab.Loop: _loopTo = NearestPointInTime(p.x); break;
                case BreakpointGrab.View:
                    if (Area.width > 0f) ShowPart(_grabStart - (p.x - _grabX) / Area.width * VisibleSpan, VisibleSpan);
                    break;
            }
        }

        void Apply(BreakpointField field, int point, float value, List<BreakpointChange> changed)
        {
            if (SetPoint(field, point, value)) changed?.Add(new BreakpointChange(field, point));
        }

        void DragPoint(Vector2 at, List<BreakpointChange> changed)
        {
            int point = GrabbedPoint;
            Rect area = Area;
            if (area.height > 0f)
            {
                float level = Mathf.Clamp01((area.yMax - at.y) / area.height);
                if (Mathf.Abs(level - _level[point]) >= PositionTolerance) Apply(BreakpointField.Level, point, level, changed);
            }
            // Point 0 is at the start: only its level moves. A later point moves in time from the
            // one before; the points after it keep their own times, so they move with it.
            if (point == 0 || area.width <= 0f) return;
            float seconds = TimeAt(at.x) - StartTime(point - 1);
            seconds = Mathf.Clamp(seconds, 0f, _maxSeconds);
            if (Mathf.Abs(seconds - _time[point]) >= PositionTolerance * Span) Apply(BreakpointField.Time, point, seconds, changed);
        }

        void DragCurve(Vector2 p, List<BreakpointChange> changed)
        {
            int point = GrabbedPoint;
            float l0 = _level[point - 1], l1 = _level[point];
            Rect area = Area;
            if (area.height <= 0f) return;
            float level = (area.yMax - p.y) / area.height;
            float curve;
            if (Mathf.Abs(l1 - l0) < 1e-3f)
                curve = 0f; // a flat segment has no bend to show
            else
                curve = CurveForMiddle((level - l0) / (l1 - l0));
            if (Mathf.Abs(curve - _curve[point]) >= PositionTolerance) Apply(BreakpointField.Curve, point, curve, changed);
        }

        /// <summary>Ends a press; a loop drag sets its loop here (a tap on the lane clears it).</summary>
        public bool EndDrag(int pointerId, List<BreakpointChange> changed)
        {
            if (pointerId != _pointerId) return false;
            if (Grab == BreakpointGrab.Loop)
            {
                int start = Mathf.Min(_loopAnchor, _loopTo), end = Mathf.Max(_loopAnchor, _loopTo);
                if (start == end) ClearLoop(changed);
                else SetLoopKeepingRule(start, end, changed);
            }
            _pointerId = -1;
            Grab = BreakpointGrab.None;
            GrabbedPoint = -1;
            return true;
        }

        void ClearLoop(List<BreakpointChange> changed)
        {
            int oldStart = _loopStart, oldEnd = _loopEnd;
            if (!SetLoop(-1, -1)) return;
            if (oldStart != -1) changed?.Add(new BreakpointChange(BreakpointField.LoopStart));
            if (oldEnd != -1) changed?.Add(new BreakpointChange(BreakpointField.LoopEnd));
        }

        /// <summary>Sets a loop and, if it ends past the sustain point, moves the sustain to its end.</summary>
        public void SetLoopKeepingRule(int start, int end, List<BreakpointChange> changed)
        {
            int oldStart = _loopStart, oldEnd = _loopEnd;
            if (SetLoop(start, end))
            {
                if (_loopStart != oldStart) changed?.Add(new BreakpointChange(BreakpointField.LoopStart));
                if (_loopEnd != oldEnd) changed?.Add(new BreakpointChange(BreakpointField.LoopEnd));
            }
            if (_loopEnd >= 0 && _sustain >= 0 && _loopEnd > _sustain && SetSustain(_loopEnd))
                changed?.Add(new BreakpointChange(BreakpointField.Sustain));
        }

        /// <summary>A tap on the sustain lane at a point: sets the sustain there, or clears it if it is there already. Point 0 clears it.</summary>
        public void TapSustain(int point, List<BreakpointChange> changed)
        {
            int target = point == _sustain || point < 1 ? -1 : point;
            if (!SetSustain(target)) return;
            changed?.Add(new BreakpointChange(BreakpointField.Sustain));
            if (_sustain >= 0 && _loopEnd > _sustain) ClearLoop(changed);
        }

        /// <summary>
        /// A double tap: on a point after the first, removes it (if more than <see cref="MinPoints"/>
        /// remain); elsewhere in the curve's area, adds a point there (if fewer than
        /// <see cref="MaxPoints"/>), between the points around it in time, so no other point moves.
        /// True if something changed.
        /// </summary>
        public bool DoubleTap(Vector2 p, List<BreakpointChange> changed)
        {
            if (IsDragging) return false;
            int point = PointAt(p);
            if (point >= 1) return RemovePoint(point, changed);
            if (point == 0 || !Area.Contains(p)) return false;
            return AddPoint(p, changed);
        }

        bool RemovePoint(int point, List<BreakpointChange> changed)
        {
            if (_count <= MinPoints) return false;
            // The next point keeps its place in time by taking the removed point's time.
            if (point + 1 < _count) _time[point + 1] += _time[point];
            for (int i = point; i < _count - 1; i++)
            {
                _time[i] = _time[i + 1];
                _level[i] = _level[i + 1];
                _curve[i] = _curve[i + 1];
                MoveMacros(i + 1, i);
            }
            _count--;
            Selected = -1;
            ShiftMarkers(point, -1, changed);
            changed?.Add(new BreakpointChange(BreakpointField.Count));
            for (int i = point; i < _count; i++) AddPointChanges(i, changed);
            return true;
        }

        bool AddPoint(Vector2 p, List<BreakpointChange> changed)
        {
            if (_count >= Capacity) return false;
            Rect area = Area;
            float at = TimeAt(p.x);
            float level = Mathf.Clamp01((area.yMax - p.y) / area.height);
            // The new point goes after the last point that starts at or before it.
            int index = 1;
            while (index < _count && StartTime(index) <= at) index++;
            float before = StartTime(index - 1);
            for (int i = _count; i > index; i--)
            {
                _time[i] = _time[i - 1];
                _level[i] = _level[i - 1];
                _curve[i] = _curve[i - 1];
                MoveMacros(i - 1, i);
            }
            _time[index] = Mathf.Clamp(at - before, 0f, _maxSeconds);
            _level[index] = level;
            _curve[index] = 0f;
            SetMacro(index, true, 0, 0f);
            SetMacro(index, false, 0, 0f);
            // The point after keeps its place in time.
            if (index + 1 <= _count) _time[index + 1] = Mathf.Max(0f, _time[index + 1] - _time[index]);
            _count++;
            Select(index);
            ShiftMarkers(index, +1, changed);
            changed?.Add(new BreakpointChange(BreakpointField.Count));
            for (int i = index; i < _count; i++) AddPointChanges(i, changed);
            return true;
        }

        void MoveMacros(int from, int to)
        {
            _timeMacro[to] = _timeMacro[from];
            _levelMacro[to] = _levelMacro[from];
            _timeAmount[to] = _timeAmount[from];
            _levelAmount[to] = _levelAmount[from];
        }

        static void AddPointChanges(int point, List<BreakpointChange> changed)
        {
            if (changed == null) return;
            changed.Add(new BreakpointChange(BreakpointField.Time, point));
            changed.Add(new BreakpointChange(BreakpointField.Level, point));
            changed.Add(new BreakpointChange(BreakpointField.Curve, point));
        }

        /// <summary>After a point is added (+1) or removed (-1) at an index, keeps the markers on the same points.</summary>
        void ShiftMarkers(int index, int delta, List<BreakpointChange> changed)
        {
            int Shift(int marker)
            {
                if (marker < 0) return marker;
                if (delta > 0) return marker >= index ? marker + 1 : marker;
                if (marker == index) return -1;
                return marker > index ? marker - 1 : marker;
            }
            int sustain = Shift(_sustain), start = Shift(_loopStart), end = Shift(_loopEnd);
            if (start < 0 || end < 0 || end <= start) start = end = -1;
            if (sustain >= _count) sustain = -1;
            if (end >= _count) start = end = -1;
            int oldSustain = _sustain, oldStart = _loopStart, oldEnd = _loopEnd;
            SetSustain(sustain);
            SetLoop(start, end);
            if (_sustain != oldSustain) changed?.Add(new BreakpointChange(BreakpointField.Sustain));
            if (_loopStart != oldStart) changed?.Add(new BreakpointChange(BreakpointField.LoopStart));
            if (_loopEnd != oldEnd) changed?.Add(new BreakpointChange(BreakpointField.LoopEnd));
        }
    }
}
