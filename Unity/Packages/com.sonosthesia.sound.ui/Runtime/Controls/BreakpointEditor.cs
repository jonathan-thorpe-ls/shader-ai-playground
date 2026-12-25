// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12). Draws the segments of
// BreakpointEditorModel, whose shape restates the header of the core package's BreakpointEnvelope.cs.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// An editor of a breakpoint envelope of up to eight points (phase 5 plan §5.11). Behaviour
    /// and geometry in <see cref="BreakpointEditorModel"/>: a point drags in time and level, a
    /// segment's middle drags its curve, a double tap adds or removes a point, a tap on the bottom
    /// lane sets or clears the sustain point and a drag along the top lane sets the loop (a tap
    /// clears it). <see cref="changed"/> is raised once for each value a gesture changes; setting
    /// a value from outside does not raise it. <see cref="liveLevel"/> draws a line where a held
    /// note's envelope is. A <see cref="detailed"/> one (phase 8, M14) has up to 64 points, a grid of
    /// its time, a wheel that zooms and a drag of its empty area that scrolls. Colours: <c>--envelope-line-color</c>, <c>--envelope-fill-color</c>,
    /// <c>--envelope-grid-color</c>, <c>--envelope-handle-color</c>, <c>--envelope-active-color</c>,
    /// <c>--envelope-marker-color</c>, shared with <see cref="EnvelopeGraph"/>.
    /// </summary>
    [UxmlElement]
    public partial class BreakpointEditor : VisualElement
    {
        public const string UssClassName = "sound-breakpoints";
        public const string DraggingUssClassName = UssClassName + "--dragging";
        /// <summary>Steps a segment is drawn in; fewer in an envelope of many.</summary>
        const int StepsPerSegment = 24, FewSteps = 8, ManyPoints = 16;
        const float LabelSize = 11f;

        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--envelope-line-color");
        readonly CustomStyleProperty<Color> _fillProperty = new CustomStyleProperty<Color>("--envelope-fill-color");
        readonly CustomStyleProperty<Color> _gridProperty = new CustomStyleProperty<Color>("--envelope-grid-color");
        readonly CustomStyleProperty<Color> _handleProperty = new CustomStyleProperty<Color>("--envelope-handle-color");
        readonly CustomStyleProperty<Color> _activeProperty = new CustomStyleProperty<Color>("--envelope-active-color");
        readonly CustomStyleProperty<Color> _markerProperty = new CustomStyleProperty<Color>("--envelope-marker-color");

        readonly BreakpointEditorModel _model = new BreakpointEditorModel();
        readonly List<BreakpointChange> _changed = new List<BreakpointChange>(32);
        Color _line = new Color(0.31f, 0.7f, 1f);
        Color _fill = new Color(0.31f, 0.7f, 1f, 0.18f);
        Color _grid = new Color(0.22f, 0.24f, 0.28f);
        Color _handle = new Color(0.89f, 0.9f, 0.92f);
        Color _active = new Color(1f, 0.7f, 0.28f);
        Color _marker = new Color(0.2f, 0.85f, 0.75f);

        /// <summary>A gesture changed one value: which, for which point (-1 for none), and its new value.</summary>
        public event Action<BreakpointChange, float> changed;
        /// <summary>A gesture changed something: raised once, after <see cref="changed"/> was for each value.</summary>
        public event Action edited;
        /// <summary>Another point was selected, or none; only a <see cref="detailed"/> editor selects.</summary>
        public event Action selectionChanged;

        /// <summary>Up to 64 points, a grid, a wheel that zooms, and a selected point (phase 8, M14).</summary>
        [UxmlAttribute]
        public bool detailed
        {
            get => _model.Detailed;
            set
            {
                if (_model.Detailed == value) return;
                _model.Detailed = value;
                MarkDirtyRepaint();
            }
        }

        bool _beats;

        /// <summary>The times are beats: the grid and its numbers count them, and not seconds.</summary>
        [UxmlAttribute]
        public bool beats
        {
            get => _beats;
            set
            {
                if (_beats == value) return;
                _beats = value;
                MarkDirtyRepaint();
            }
        }

        public BreakpointEditorModel Model => _model;

        /// <summary>Number of points, 2 to 8.</summary>
        [UxmlAttribute]
        public int points
        {
            get => _model.Count;
            set { if (_model.SetCount(value)) MarkDirtyRepaint(); }
        }

        /// <summary>The sustain point (0-based), -1 for none.</summary>
        [UxmlAttribute]
        public int sustain
        {
            get => _model.Sustain;
            set { if (_model.SetSustain(value)) MarkDirtyRepaint(); }
        }

        /// <summary>The loop as "start end" (0-based points), empty for none. One attribute, so UXML's order does not matter.</summary>
        [UxmlAttribute]
        public string loop
        {
            get => _model.LoopStart < 0 ? "" : FormattableString.Invariant($"{_model.LoopStart} {_model.LoopEnd}");
            set
            {
                string[] f = (value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int start = -1, end = -1;
                if (f.Length == 2)
                {
                    int.TryParse(f[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out start);
                    int.TryParse(f[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out end);
                }
                if (_model.SetLoop(start, end)) MarkDirtyRepaint();
            }
        }

        /// <summary>
        /// The points as text, for UXML: "time level curve" per point, separated by ';' (point 0's
        /// time is ignored by the curve). Invariant culture.
        /// </summary>
        [UxmlAttribute("point-values")]
        public string pointValues
        {
            get
            {
                var parts = new string[_model.Count];
                for (int i = 0; i < _model.Count; i++)
                    parts[i] = FormattableString.Invariant($"{_model.TimeOf(i)} {_model.LevelOf(i)} {_model.CurveOf(i)}");
                return string.Join(";", parts);
            }
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                string[] parts = value.Split(';');
                _model.SetCount(parts.Length);
                for (int i = 0; i < parts.Length && i < BreakpointEditorModel.MaxPoints; i++)
                {
                    string[] f = parts[i].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length > 0 && float.TryParse(f[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t)) _model.SetPoint(BreakpointField.Time, i, t);
                    if (f.Length > 1 && float.TryParse(f[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l)) _model.SetPoint(BreakpointField.Level, i, l);
                    if (f.Length > 2 && float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float c)) _model.SetPoint(BreakpointField.Curve, i, c);
                }
                MarkDirtyRepaint();
            }
        }

        /// <summary>A level drawn across the curve (a held note's envelope, from outside); NaN for none.</summary>
        public float liveLevel
        {
            get => _model.LiveLevel;
            set
            {
                if (_model.LiveLevel.Equals(value)) return;
                _model.LiveLevel = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>A fixed span of the time axis in seconds, or NaN to fit the envelope (sound phase 6).</summary>
        public float fixedSpan
        {
            get => _model.FixedSpan;
            set
            {
                _model.FixedSpan = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>Distance in px from a handle within which a press takes it.</summary>
        [UxmlAttribute("handle-hit-radius")]
        public float handleHitRadius
        {
            get => _model.HitRadius;
            set => _model.HitRadius = Mathf.Max(1f, value);
        }

        public BreakpointEditor()
        {
            AddToClassList(UssClassName);
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                _model.Width = contentRect.width;
                _model.Height = contentRect.height;
            });
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(e => End(e.pointerId));
            RegisterCallback<PointerCancelEvent>(e => End(e.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(e => End(e.pointerId));
            RegisterCallback<WheelEvent>(OnWheel);
        }

        /// <summary>Sets a point's field (clamped) without raising <see cref="changed"/>, as a binding does.</summary>
        public void SetPointWithoutNotify(BreakpointField field, int point, float value)
        {
            if (_model.SetPoint(field, point, value)) MarkDirtyRepaint();
        }

        /// <summary>Sets the count, sustain or loop from stored values without raising <see cref="changed"/>.</summary>
        public void SetStructureWithoutNotify(int count, int sustainPoint, int loopStartPoint, int loopEndPoint)
        {
            bool dirty = _model.SetCount(count);
            dirty |= _model.SetSustain(sustainPoint);
            dirty |= _model.SetLoop(loopStartPoint, loopEndPoint);
            if (dirty) MarkDirtyRepaint();
        }

        /// <summary>The value a change refers to, after it.</summary>
        public float ValueOf(BreakpointChange change)
        {
            switch (change.field)
            {
                case BreakpointField.Count: return _model.Count;
                case BreakpointField.Sustain: return _model.Sustain;
                case BreakpointField.LoopStart: return _model.LoopStart;
                case BreakpointField.LoopEnd: return _model.LoopEnd;
                case BreakpointField.Time: return _model.TimeOf(change.point);
                case BreakpointField.Level: return _model.LevelOf(change.point);
                default: return _model.CurveOf(change.point);
            }
        }

        void Raise()
        {
            if (_changed.Count == 0) return;
            MarkDirtyRepaint();
            foreach (BreakpointChange c in _changed) changed?.Invoke(c, ValueOf(c));
            _changed.Clear();
            edited?.Invoke();
        }

        /// <summary>A wheel zooms about the pointer, and moved sideways it scrolls; otherwise the page has it.</summary>
        void OnWheel(WheelEvent e)
        {
            if (!_model.Detailed || _model.IsDragging) return;
            if (Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y)) _model.ScrollBy(e.delta.x * 0.02f);
            else _model.ZoomAt(Mathf.Exp(-0.05f * Mathf.Clamp(e.delta.y, -20f, 20f)), e.localMousePosition.x);
            MarkDirtyRepaint();
            e.StopPropagation();
        }

        /// <summary>Zooms about the middle of what is shown: a button's.</summary>
        public void Zoom(float factor)
        {
            _model.ZoomAt(factor, _model.Area.center.x);
            MarkDirtyRepaint();
        }

        /// <summary>Shows the whole envelope.</summary>
        public void ShowAll()
        {
            _model.ShowAll();
            MarkDirtyRepaint();
        }

        /// <summary>Selects a point, or none (-1).</summary>
        public void Select(int point)
        {
            if (!_model.Select(point)) return;
            MarkDirtyRepaint();
            selectionChanged?.Invoke();
        }

        /// <summary>Sets what a point's time or level follows without raising anything, as a binding does.</summary>
        public void SetMacroWithoutNotify(int point, bool time, int macro, float amount)
        {
            if (_model.SetMacro(point, time, macro, amount)) MarkDirtyRepaint();
        }

        void OnPointerDown(PointerDownEvent e)
        {
            _changed.Clear();
            int selected = _model.Selected;
            if (e.clickCount == 2 && _model.DoubleTap(e.localPosition, _changed))
            {
                Raise();
                if (_model.Detailed) selectionChanged?.Invoke();
                e.StopPropagation();
                return;
            }
            if (!_model.BeginDrag(e.pointerId, e.localPosition, _changed)) return;
            this.CapturePointer(e.pointerId);
            AddToClassList(DraggingUssClassName);
            MarkDirtyRepaint();
            Raise();
            if (_model.Selected != selected) selectionChanged?.Invoke();
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (_model.DragPointerId != e.pointerId) return;
            _changed.Clear();
            BreakpointGrab grab = _model.Grab;
            _model.Drag(e.pointerId, e.localPosition, _changed);
            if (grab == BreakpointGrab.Loop || grab == BreakpointGrab.View) MarkDirtyRepaint();
            Raise();
        }

        void End(int pointerId)
        {
            _changed.Clear();
            if (!_model.EndDrag(pointerId, _changed)) return;
            if (this.HasPointerCapture(pointerId)) this.ReleasePointer(pointerId);
            RemoveFromClassList(DraggingUssClassName);
            MarkDirtyRepaint();
            Raise();
        }

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            ICustomStyle s = e.customStyle;
            if (s.TryGetValue(_lineProperty, out Color c)) _line = c;
            if (s.TryGetValue(_fillProperty, out c)) _fill = c;
            if (s.TryGetValue(_gridProperty, out c)) _grid = c;
            if (s.TryGetValue(_handleProperty, out c)) _handle = c;
            if (s.TryGetValue(_activeProperty, out c)) _active = c;
            if (s.TryGetValue(_markerProperty, out c)) _marker = c;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            BreakpointEditorModel m = _model;
            Rect area = m.Area;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;
            int count = m.Count;

            // Lanes and a line under each point.
            p.fillColor = new Color(_grid.r, _grid.g, _grid.b, 0.35f);
            foreach (Rect lane in new[] { m.LoopLane, m.SustainLane })
            {
                p.BeginPath();
                p.MoveTo(lane.min);
                p.LineTo(new Vector2(lane.xMax, lane.yMin));
                p.LineTo(lane.max);
                p.LineTo(new Vector2(lane.xMin, lane.yMax));
                p.ClosePath();
                p.Fill();
            }
            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            for (int i = 0; i < count && !m.Detailed; i++)
            {
                float x = m.PointPosition(i).x;
                p.MoveTo(new Vector2(x, area.yMin));
                p.LineTo(new Vector2(x, area.yMax));
            }
            p.MoveTo(new Vector2(area.xMin, area.yMax));
            p.LineTo(new Vector2(area.xMax, area.yMax));
            p.Stroke();

            if (m.Detailed) DrawGrid(context, area);

            // Loop: a bar across the loop lane from its start to its end (the pending one while dragged).
            int loopStart = m.Grab == BreakpointGrab.Loop ? m.PendingLoopStart : m.LoopStart;
            int loopEnd = m.Grab == BreakpointGrab.Loop ? m.PendingLoopEnd : m.LoopEnd;
            if (loopStart >= 0 && loopEnd > loopStart)
            {
                Rect lane = m.LoopLane;
                float x0 = m.PointPosition(loopStart).x, x1 = m.PointPosition(loopEnd).x;
                bool startShown = m.InView(x0), endShown = m.InView(x1);
                x0 = Mathf.Clamp(x0, area.xMin, area.xMax);
                x1 = Mathf.Clamp(x1, area.xMin, area.xMax);
                p.strokeColor = m.Grab == BreakpointGrab.Loop ? _active : _marker;
                p.lineWidth = 3f;
                p.BeginPath();
                p.MoveTo(new Vector2(x0, startShown ? lane.yMax : lane.center.y));
                p.LineTo(new Vector2(x0, lane.center.y));
                p.LineTo(new Vector2(x1, lane.center.y));
                p.LineTo(new Vector2(x1, endShown ? lane.yMax : lane.center.y));
                p.Stroke();
            }

            // Sustain: a triangle in the sustain lane under its point.
            if (m.Sustain >= 0 && m.Sustain < count && m.InView(m.PointPosition(m.Sustain).x))
            {
                Rect lane = m.SustainLane;
                float x = m.PointPosition(m.Sustain).x, h = lane.height * 0.8f;
                p.fillColor = _marker;
                p.BeginPath();
                p.MoveTo(new Vector2(x, lane.yMin + 1f));
                p.LineTo(new Vector2(x + h * 0.6f, lane.yMin + 1f + h));
                p.LineTo(new Vector2(x - h * 0.6f, lane.yMin + 1f + h));
                p.ClosePath();
                p.Fill();
            }

            // Area under the curve, then the curve.
            _drawn.Clear();
            int steps = count > ManyPoints ? FewSteps : StepsPerSegment;
            for (int seg = 1; seg < count; seg++)
            {
                if (!m.PartShown(seg, out float from, out float to)) continue;
                if (_drawn.Count == 0) _drawn.Add(m.SegmentPoint(seg, from));
                for (int k = 1; k <= steps; k++) _drawn.Add(m.SegmentPoint(seg, Mathf.Lerp(from, to, k / (float)steps)));
            }
            if (_drawn.Count > 1)
            {
                p.fillColor = _fill;
                p.BeginPath();
                p.MoveTo(new Vector2(_drawn[0].x, area.yMax));
                foreach (Vector2 v in _drawn) p.LineTo(v);
                p.LineTo(new Vector2(_drawn[_drawn.Count - 1].x, area.yMax));
                p.ClosePath();
                p.Fill();
            }

            p.strokeColor = _line;
            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            if (_drawn.Count > 1)
            {
                p.BeginPath();
                p.MoveTo(_drawn[0]);
                for (int i = 1; i < _drawn.Count; i++) p.LineTo(_drawn[i]);
                p.Stroke();
            }

            // A held note's level.
            if (!float.IsNaN(m.LiveLevel))
            {
                float y = m.LevelY(Mathf.Clamp01(m.LiveLevel));
                p.strokeColor = _active;
                p.lineWidth = 1.5f;
                p.BeginPath();
                p.MoveTo(new Vector2(area.xMin, y));
                p.LineTo(new Vector2(area.xMax, y));
                p.Stroke();
            }

            // Curve handles (hollow), then points (filled).
            p.lineWidth = 1.5f;
            for (int seg = 1; seg < count; seg++)
            {
                if (!m.HasHandle(seg)) continue;
                bool active = m.Grab == BreakpointGrab.Curve && m.GrabbedPoint == seg;
                p.strokeColor = active ? _active : _handle;
                p.BeginPath();
                p.Arc(m.CurveHandle(seg), 4f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Stroke();
            }
            for (int i = 0; i < count; i++)
            {
                Vector2 at = m.PointPosition(i);
                if (!m.InView(at.x)) continue;
                bool active = (m.Grab == BreakpointGrab.Point && m.GrabbedPoint == i) || m.Selected == i;
                p.fillColor = active ? _active : _handle;
                p.BeginPath();
                p.Arc(at, 6f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                if (!m.Detailed || !m.FollowsMacro(i)) continue;
                // A point that follows a macro has a ring.
                p.strokeColor = _marker;
                p.lineWidth = 2f;
                p.BeginPath();
                p.Arc(at, 10f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Stroke();
            }
        }

        readonly List<Vector2> _drawn = new List<Vector2>(256);

        /// <summary>Lines at round times over what is shown, numbered along the top of the curve.</summary>
        void DrawGrid(MeshGenerationContext context, Rect area)
        {
            BreakpointEditorModel m = _model;
            Painter2D p = context.painter2D;
            float step = m.GridStep(_beats), start = m.ViewStart, end = start + m.VisibleSpan;
            if (!(step > 0f)) return;
            int first = Mathf.CeilToInt(start / step - 1e-3f);
            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            for (int k = first; k * step <= end && k < first + 20; k++)
            {
                float x = m.TimeX(k * step);
                p.MoveTo(new Vector2(x, area.yMin));
                p.LineTo(new Vector2(x, area.yMax));
            }
            p.Stroke();
            var dim = new Color(_handle.r, _handle.g, _handle.b, 0.5f);
            for (int k = first; k * step <= end && k < first + 20; k++)
            {
                float x = m.TimeX(k * step);
                if (x > area.xMax - 40f) break;
                context.DrawText((k * step).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + (_beats ? "" : " s"),
                    new Vector2(x + 3f, area.yMin), LabelSize, dim);
            }
        }
    }
}
