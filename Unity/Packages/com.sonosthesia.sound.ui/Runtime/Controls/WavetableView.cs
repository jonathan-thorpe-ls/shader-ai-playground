// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12).

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// A wavetable seen as a stack of frames, with the cycle at a position drawn in front and a
    /// marker of the position (phase 5 plan §5.11). Behaviour and geometry in
    /// <see cref="WavetableViewModel"/>. The frames are set from outside
    /// (<see cref="SetFrames"/>); a drag along the stack moves the position and raises
    /// <see cref="changed"/>; setting <see cref="position"/> does not. Colours:
    /// <c>--wavetable-line-color</c>, <c>--wavetable-stack-color</c>, <c>--wavetable-grid-color</c>,
    /// <c>--wavetable-active-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class WavetableView : VisualElement
    {
        public const string UssClassName = "sound-wavetable";
        public const string DraggingUssClassName = UssClassName + "--dragging";

        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--wavetable-line-color");
        readonly CustomStyleProperty<Color> _stackProperty = new CustomStyleProperty<Color>("--wavetable-stack-color");
        readonly CustomStyleProperty<Color> _gridProperty = new CustomStyleProperty<Color>("--wavetable-grid-color");
        readonly CustomStyleProperty<Color> _activeProperty = new CustomStyleProperty<Color>("--wavetable-active-color");

        readonly WavetableViewModel _model = new WavetableViewModel();
        Color _line = new Color(0.31f, 0.7f, 1f);
        Color _stack = new Color(0.55f, 0.6f, 0.7f);
        Color _grid = new Color(0.22f, 0.24f, 0.28f);
        Color _active = new Color(1f, 0.7f, 0.28f);

        /// <summary>A drag moved the position: its new value, 0 to 1.</summary>
        public event Action<float> changed;

        public WavetableViewModel Model => _model;

        /// <summary>The position along the frames, 0 to 1.</summary>
        [UxmlAttribute]
        public float position
        {
            get => _model.Position;
            set { if (_model.SetPosition(value)) MarkDirtyRepaint(); }
        }

        /// <summary>Where what moves it takes the position now, and how far it can, 0 to 1; NaN when nothing moves it.</summary>
        public float movedTo { get; private set; } = float.NaN;
        public float reachLow { get; private set; } = float.NaN;
        public float reachHigh { get; private set; } = float.NaN;

        /// <summary>Shows what moves the position besides a drag, as <see cref="Knob.SetReach"/>.</summary>
        public void SetReach(float now, float low, float high)
        {
            if (now.Equals(movedTo) && low.Equals(reachLow) && high.Equals(reachHigh)) return;
            movedTo = now;
            reachLow = low;
            reachHigh = high;
            MarkDirtyRepaint();
        }

        public WavetableView()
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
        }

        /// <summary>Sets the table (see <see cref="WavetableViewModel.SetFrames"/>).</summary>
        public void SetFrames(float[] samples, int frameCount, int frameLength)
        {
            _model.SetFrames(samples, frameCount, frameLength);
            MarkDirtyRepaint();
        }

        /// <summary>Sets the position and raises <see cref="changed"/> if it changed, as a drag does.</summary>
        public void SetValue(float value)
        {
            if (!_model.SetPosition(value)) return;
            MarkDirtyRepaint();
            changed?.Invoke(_model.Position);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (!_model.BeginDrag(e.pointerId, e.localPosition)) return;
            this.CapturePointer(e.pointerId);
            AddToClassList(DraggingUssClassName);
            MarkDirtyRepaint();
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (_model.DragPointerId != e.pointerId) return;
            if (!_model.Drag(e.pointerId, e.localPosition)) return;
            MarkDirtyRepaint();
            changed?.Invoke(_model.Position);
        }

        void End(int pointerId)
        {
            if (!_model.EndDrag(pointerId)) return;
            if (this.HasPointerCapture(pointerId)) this.ReleasePointer(pointerId);
            RemoveFromClassList(DraggingUssClassName);
            MarkDirtyRepaint();
        }

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            ICustomStyle s = e.customStyle;
            if (s.TryGetValue(_lineProperty, out Color c)) _line = c;
            if (s.TryGetValue(_stackProperty, out c)) _stack = c;
            if (s.TryGetValue(_gridProperty, out c)) _grid = c;
            if (s.TryGetValue(_activeProperty, out c)) _active = c;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            WavetableViewModel m = _model;
            Rect area = m.Area;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;

            // The rail of the position, along the stack's corners.
            Rect front = m.CycleBox(0f);
            Vector2 railStart = new Vector2(front.xMin, front.yMax);
            p.strokeColor = _grid;
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(railStart);
            p.LineTo(railStart + m.Diagonal);
            p.Stroke();
            if (!float.IsNaN(movedTo))
            {
                p.strokeColor = new Color(_active.r, _active.g, _active.b, _active.a * 0.5f);
                p.BeginPath();
                p.MoveTo(m.MarkerAt(reachLow));
                p.LineTo(m.MarkerAt(reachHigh));
                p.Stroke();
            }
            if (m.IsEmpty) return;

            // The frames, back to front, faded by depth.
            ReadOnlySpan<int> drawn = m.DrawnFrames;
            p.lineWidth = 1f;
            for (int k = drawn.Length - 1; k >= 0; k--)
            {
                int frame = drawn[k];
                float depth = m.FrameCount <= 1 ? 0f : frame / (float)(m.FrameCount - 1);
                p.strokeColor = new Color(_stack.r, _stack.g, _stack.b, Mathf.Lerp(0.3f, 0.06f, depth));
                p.BeginPath();
                p.MoveTo(m.FramePoint(frame, 0));
                for (int j = 1; j < WavetableViewModel.PointsPerCycle; j++) p.LineTo(m.FramePoint(frame, j));
                p.Stroke();
            }

            // The cycle at the position, with its zero line.
            Rect box = m.CycleBox(m.Position);
            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(box.xMin, box.center.y));
            p.LineTo(new Vector2(box.xMax, box.center.y));
            p.Stroke();
            p.strokeColor = m.IsDragging ? _active : _line;
            p.lineWidth = 2.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(m.CurrentPoint(0));
            for (int j = 1; j < WavetableViewModel.PointsPerCycle; j++) p.LineTo(m.CurrentPoint(j));
            p.Stroke();

            // The marker.
            p.fillColor = m.IsDragging ? _active : _line;
            p.BeginPath();
            p.Arc(m.Marker, 5f, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();

            // Where the macros and the wheel take it.
            if (float.IsNaN(movedTo) || Mathf.Abs(movedTo - m.Position) < 1e-3f) return;
            p.fillColor = _active;
            p.BeginPath();
            p.Arc(m.MarkerAt(movedTo), 4f, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();
        }
    }
}
