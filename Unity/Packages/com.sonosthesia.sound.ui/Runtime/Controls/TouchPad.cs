// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M9).

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// A surface on which every pointer is a touch (phase 4 plan §5.5). Behaviour in
    /// <see cref="TouchPadModel"/>: up to ten touches, each with its position, speed, pressure and
    /// tap state. A press captures its pointer, so a touch that leaves the pad lasts until it
    /// lifts. Draws a grid whose lines are set from outside (<see cref="SetGrid"/>: a line per
    /// semitone or per mode), and each touch as a mark with a short trail, whose size and colour
    /// are set from outside (<see cref="SetMark"/>), so a binding can show the state of what the
    /// touch plays. <see cref="Flush"/> raises the moves once per frame. Knows no engine.
    /// Colours: <c>--pad-line-color</c>, <c>--pad-accent-line-color</c>, <c>--pad-mark-color</c>,
    /// <c>--pad-wave-color</c> (the curve of <see cref="SetWave"/>, phase 4, M14).
    /// </summary>
    [UxmlElement]
    public partial class TouchPad : VisualElement
    {
        public const string UssClassName = "sound-pad";

        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--pad-line-color");
        readonly CustomStyleProperty<Color> _accentProperty = new CustomStyleProperty<Color>("--pad-accent-line-color");
        readonly CustomStyleProperty<Color> _markProperty = new CustomStyleProperty<Color>("--pad-mark-color");
        readonly CustomStyleProperty<Color> _waveProperty = new CustomStyleProperty<Color>("--pad-wave-color");

        readonly TouchPadModel _model = new TouchPadModel();
        readonly List<float> _vertical = new List<float>();
        readonly List<float> _horizontal = new List<float>();
        readonly List<float> _accents = new List<float>();
        Color _line = new Color(0.22f, 0.24f, 0.28f);
        Color _accent = new Color(0.36f, 0.39f, 0.45f);
        Color _mark = new Color(0.31f, 0.7f, 1f);
        Color _waveColour = new Color(0.31f, 0.7f, 1f, 0.55f);
        float[] _wave = Array.Empty<float>();
        int _waveCount;

        /// <summary>The clock of the touches' times, in seconds; the realtime clock unless a test sets another.</summary>
        public Func<double> clock = () => Time.realtimeSinceStartupAsDouble;

        public TouchPadModel Model => _model;

        /// <summary>Radius of a mark of size 1, in pixels.</summary>
        [UxmlAttribute("mark-radius")]
        public float markRadius { get; set; } = 22f;

        public TouchPad()
        {
            AddToClassList(UssClassName);
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                _model.Width = contentRect.width;
                _model.Height = contentRect.height;
            });
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            RegisterCallback<DetachFromPanelEvent>(_ => ReleaseAll());
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
        }

        /// <summary>
        /// The grid: vertical and horizontal lines at positions in 0..1 (x to the right, y
        /// upwards), and which of the vertical ones are drawn stronger (for example octaves).
        /// </summary>
        public void SetGrid(IEnumerable<float> vertical, IEnumerable<float> horizontal = null, IEnumerable<float> accents = null)
        {
            _vertical.Clear();
            _horizontal.Clear();
            _accents.Clear();
            if (vertical != null) _vertical.AddRange(vertical);
            if (horizontal != null) _horizontal.AddRange(horizontal);
            if (accents != null) _accents.AddRange(accents);
            MarkDirtyRepaint();
        }

        /// <summary>
        /// A curve across the pad behind the marks (phase 4, M14: the resonator's standing wave):
        /// <paramref name="count"/> values in -1..1, evenly spaced from the left edge to the right,
        /// drawn about the middle line, 1 at the top. Copied; allocates only when a longer curve
        /// than any before is given. A count under 2 hides it.
        /// </summary>
        public void SetWave(float[] values, int count)
        {
            count = values == null ? 0 : Math.Min(count, values.Length);
            if (count > _wave.Length) _wave = new float[count];
            for (int i = 0; i < count; i++) _wave[i] = values[i];
            _waveCount = count;
            MarkDirtyRepaint();
        }

        /// <summary>Points of the curve shown; 0 when there is none.</summary>
        public int WaveCount => _waveCount >= 2 ? _waveCount : 0;

        /// <summary>A point of the curve, -1..1.</summary>
        public float WaveAt(int index) => _wave[index];

        public IReadOnlyList<float> VerticalLines => _vertical;
        public IReadOnlyList<float> HorizontalLines => _horizontal;

        /// <summary>The size (a factor of <see cref="markRadius"/>) and colour (null for the pad's) of a touch's mark; false when the pointer has no touch.</summary>
        public bool SetMark(int pointerId, float size, Color? color)
        {
            PadTouch touch = _model.Find(pointerId);
            if (touch == null) return false;
            touch.markSize = Mathf.Max(0f, size);
            touch.markColor = color;
            MarkDirtyRepaint();
            return true;
        }

        /// <summary>A pointer pressed at a point in local coordinates: what a pointer-down does, without capturing the pointer.</summary>
        public PadTouch Press(int pointerId, Vector2 local, float pressure = 1f)
        {
            PadTouch touch = _model.Press(pointerId, local, clock(), pressure);
            if (touch != null) MarkDirtyRepaint();
            return touch;
        }

        public PadTouch Move(int pointerId, Vector2 local, float pressure = 1f)
        {
            PadTouch touch = _model.Move(pointerId, local, clock(), pressure);
            if (touch != null) MarkDirtyRepaint();
            return touch;
        }

        public PadTouch Release(int pointerId)
        {
            PadTouch touch = _model.Release(pointerId, clock());
            if (touch == null) return null;
            ReleaseCapture(pointerId);
            MarkDirtyRepaint();
            return touch;
        }

        /// <summary>Ends every touch.</summary>
        public void ReleaseAll()
        {
            foreach (PadTouch t in _model.ReleaseAll(clock())) ReleaseCapture(t.pointerId);
            MarkDirtyRepaint();
        }

        /// <summary>Once per frame: raises the model's moves and lets still touches slow down.</summary>
        public void Flush()
        {
            if (_model.Touches.Count == 0) return;
            _model.Flush(clock());
            MarkDirtyRepaint();
        }

        // Touches made through the model directly may carry ids outside the panel's pointer range.
        void ReleaseCapture(int pointerId)
        {
            if (pointerId >= 0 && pointerId < PointerId.maxPointers && this.HasPointerCapture(pointerId))
                this.ReleasePointer(pointerId);
        }

        /// <summary>A mouse reports no pressure of its own; a touch or a pen reporting none counts as 1.</summary>
        static float Pressure(IPointerEvent e) =>
            e.pointerType == UnityEngine.UIElements.PointerType.mouse || e.pressure <= 0f ? 1f : Mathf.Clamp01(e.pressure);

        Vector2 Local(Vector3 panelPosition) => this.WorldToLocal(panelPosition);

        void OnPointerDown(PointerDownEvent e)
        {
            if (Press(e.pointerId, Local(e.position), Pressure(e)) == null) return;
            this.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e) => Move(e.pointerId, Local(e.position), Pressure(e));

        void OnPointerUp(PointerUpEvent e) => Release(e.pointerId);

        void OnPointerCancel(PointerCancelEvent e) => Release(e.pointerId);

        void OnPointerCaptureOut(PointerCaptureOutEvent e) => Release(e.pointerId);

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            ICustomStyle s = e.customStyle;
            if (s.TryGetValue(_lineProperty, out Color c)) _line = c;
            if (s.TryGetValue(_accentProperty, out c)) _accent = c;
            if (s.TryGetValue(_markProperty, out c)) _mark = c;
            if (s.TryGetValue(_waveProperty, out c)) _waveColour = c;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect area = contentRect;
            if (!(area.width >= 1f) || !(area.height >= 1f)) return;
            Painter2D p = context.painter2D;
            p.lineWidth = 1f;
            p.strokeColor = _line;
            foreach (float x in _vertical) Line(p, new Vector2(x * area.width, 0f), new Vector2(x * area.width, area.height));
            foreach (float y in _horizontal) Line(p, new Vector2(0f, (1f - y) * area.height), new Vector2(area.width, (1f - y) * area.height));
            p.lineWidth = 2f;
            p.strokeColor = _accent;
            foreach (float x in _accents) Line(p, new Vector2(x * area.width, 0f), new Vector2(x * area.width, area.height));

            if (_waveCount >= 2)
            {
                p.lineWidth = 2f;
                p.lineJoin = LineJoin.Round;
                p.strokeColor = _waveColour;
                p.BeginPath();
                for (int i = 0; i < _waveCount; i++)
                {
                    var point = new Vector2(area.width * i / (_waveCount - 1), area.height * 0.5f * (1f - Mathf.Clamp(_wave[i], -1f, 1f)));
                    if (i == 0) p.MoveTo(point);
                    else p.LineTo(point);
                }
                p.Stroke();
            }

            foreach (PadTouch t in _model.Touches)
            {
                Color colour = t.markColor ?? _mark;
                List<Vector2> trail = t.trail;
                if (trail.Count > 1)
                {
                    p.lineWidth = 3f;
                    p.lineCap = LineCap.Round;
                    p.lineJoin = LineJoin.Round;
                    p.strokeColor = new Color(colour.r, colour.g, colour.b, colour.a * 0.45f);
                    p.BeginPath();
                    p.MoveTo(_model.Local(trail[0]));
                    for (int i = 1; i < trail.Count; i++) p.LineTo(_model.Local(trail[i]));
                    p.Stroke();
                }
                Vector2 centre = _model.Local(t.position);
                float radius = Mathf.Max(2f, markRadius * t.markSize);
                p.fillColor = new Color(colour.r, colour.g, colour.b, colour.a * 0.35f);
                p.BeginPath();
                p.Arc(centre, radius, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.lineWidth = 3f;
                p.strokeColor = colour;
                p.BeginPath();
                p.Arc(centre, radius, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Stroke();
            }
        }

        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }
    }
}
