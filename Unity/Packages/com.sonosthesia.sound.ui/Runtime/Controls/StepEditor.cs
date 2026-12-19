// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12).

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Up to sixteen bars from -1 to 1 that a drag paints across, with a marker on the step
    /// playing (phase 5 plan §5.11). Behaviour and geometry in <see cref="StepEditorModel"/>.
    /// <see cref="changed"/> is raised once for each step a gesture changes; setting a value from
    /// outside does not raise it. Colours: <c>--steps-bar-color</c>, <c>--steps-grid-color</c>,
    /// <c>--steps-playing-color</c>, <c>--steps-active-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class StepEditor : VisualElement
    {
        public const string UssClassName = "sound-steps";
        public const string DraggingUssClassName = UssClassName + "--dragging";

        readonly CustomStyleProperty<Color> _barProperty = new CustomStyleProperty<Color>("--steps-bar-color");
        readonly CustomStyleProperty<Color> _gridProperty = new CustomStyleProperty<Color>("--steps-grid-color");
        readonly CustomStyleProperty<Color> _playingProperty = new CustomStyleProperty<Color>("--steps-playing-color");
        readonly CustomStyleProperty<Color> _activeProperty = new CustomStyleProperty<Color>("--steps-active-color");

        readonly StepEditorModel _model = new StepEditorModel();
        readonly List<int> _changed = new List<int>(StepEditorModel.MaxSteps);
        Color _bar = new Color(0.31f, 0.7f, 1f);
        Color _grid = new Color(0.22f, 0.24f, 0.28f);
        Color _playing = new Color(1f, 0.7f, 0.28f);
        Color _active = new Color(0.55f, 0.85f, 1f);

        /// <summary>A gesture changed a step: its index and new value.</summary>
        public event Action<int, float> changed;

        public StepEditorModel Model => _model;

        /// <summary>Number of steps, 1 to 16.</summary>
        [UxmlAttribute]
        public int steps
        {
            get => _model.Count;
            set { if (_model.SetCount(value)) MarkDirtyRepaint(); }
        }

        /// <summary>The values as text, for UXML: numbers from -1 to 1 separated by spaces. Invariant culture.</summary>
        [UxmlAttribute]
        public string values
        {
            get
            {
                var parts = new string[_model.Count];
                for (int i = 0; i < parts.Length; i++) parts[i] = _model.ValueOf(i).ToString(CultureInfo.InvariantCulture);
                return string.Join(" ", parts);
            }
            set
            {
                string[] parts = (value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length && i < StepEditorModel.MaxSteps; i++)
                    if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) _model.Set(i, v);
                MarkDirtyRepaint();
            }
        }

        /// <summary>The step playing, from outside; -1 for none.</summary>
        [UxmlAttribute("playing-step")]
        public int playingStep
        {
            get => _model.PlayingStep;
            set
            {
                if (_model.PlayingStep == value) return;
                _model.PlayingStep = value;
                MarkDirtyRepaint();
            }
        }

        public StepEditor()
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

        /// <summary>Sets a step's value (clamped) without raising <see cref="changed"/>, as a binding does.</summary>
        public void SetWithoutNotify(int step, float value)
        {
            if (_model.Set(step, value)) MarkDirtyRepaint();
        }

        void Raise()
        {
            if (_changed.Count == 0) return;
            MarkDirtyRepaint();
            foreach (int s in _changed) changed?.Invoke(s, _model.ValueOf(s));
            _changed.Clear();
        }

        void OnPointerDown(PointerDownEvent e)
        {
            _changed.Clear();
            if (!_model.BeginDrag(e.pointerId, e.localPosition, _changed)) return;
            this.CapturePointer(e.pointerId);
            AddToClassList(DraggingUssClassName);
            MarkDirtyRepaint();
            Raise();
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (_model.DragPointerId != e.pointerId) return;
            _changed.Clear();
            _model.Drag(e.pointerId, e.localPosition, _changed);
            Raise();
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
            if (s.TryGetValue(_barProperty, out Color c)) _bar = c;
            if (s.TryGetValue(_gridProperty, out c)) _grid = c;
            if (s.TryGetValue(_playingProperty, out c)) _playing = c;
            if (s.TryGetValue(_activeProperty, out c)) _active = c;
            MarkDirtyRepaint();
        }

        static void FillRect(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(r.min);
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(r.max);
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }

        void Draw(MeshGenerationContext context)
        {
            StepEditorModel m = _model;
            Rect area = m.Area;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;

            // The step playing: its whole column, faint.
            if (m.PlayingStep >= 0 && m.PlayingStep < m.Count)
            {
                p.fillColor = new Color(_playing.r, _playing.g, _playing.b, 0.2f);
                FillRect(p, m.Slot(m.PlayingStep));
            }

            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(area.xMin, m.ZeroY));
            p.LineTo(new Vector2(area.xMax, m.ZeroY));
            p.Stroke();

            for (int s = 0; s < m.Count; s++)
            {
                Rect bar = m.Bar(s);
                if (bar.height < 1f) bar = new Rect(bar.x, m.ZeroY - 0.5f, bar.width, 1f);
                p.fillColor = s == m.PlayingStep ? _playing : m.IsDragging ? _active : _bar;
                FillRect(p, bar);
            }
        }
    }
}
