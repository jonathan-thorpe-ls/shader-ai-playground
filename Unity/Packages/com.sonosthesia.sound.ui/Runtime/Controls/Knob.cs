// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Rotary control over a normalised value 0..1 (phase 2 plan §7.3). Behaviour lives in
    /// <see cref="KnobModel"/>: vertical drag (Shift for fine), double-click to the default, wheel
    /// and arrow keys. Drawn with <see cref="Painter2D"/> as a 270-degree arc, from the start or,
    /// when <see cref="bipolar"/>, from the centre. The label and the value text are supplied by
    /// the binding. What moves the value from elsewhere (a macro through a route) is a ring around the
    /// dial (<see cref="SetReach"/>): how far it can go, and where it is now. Colours and line width come from the USS custom properties
    /// <c>--knob-track-color</c>, <c>--knob-value-color</c>, <c>--knob-pointer-color</c>,
    /// <c>--knob-moved-color</c> and <c>--knob-line-width</c>.
    /// </summary>
    [UxmlElement]
    public partial class Knob : VisualElement, INotifyValueChanged<float>
    {
        public const string UssClassName = "sound-knob";
        public const string LabelUssClassName = UssClassName + "__label";
        public const string EmptyLabelUssClassName = LabelUssClassName + "--empty";
        public const string DialUssClassName = UssClassName + "__dial";
        public const string ValueUssClassName = UssClassName + "__value";
        public const string DraggingUssClassName = UssClassName + "--dragging";
        public const string IdleUssClassName = UssClassName + "--idle";

        /// <summary>Sweep of the arc. It starts at the lower left and turns clockwise over the top.</summary>
        public const float SweepDegrees = 270f;
        const float StartDegrees = 135f;

        readonly CustomStyleProperty<Color> _trackColorProperty = new CustomStyleProperty<Color>("--knob-track-color");
        readonly CustomStyleProperty<Color> _valueColorProperty = new CustomStyleProperty<Color>("--knob-value-color");
        readonly CustomStyleProperty<Color> _pointerColorProperty = new CustomStyleProperty<Color>("--knob-pointer-color");
        readonly CustomStyleProperty<Color> _movedColorProperty = new CustomStyleProperty<Color>("--knob-moved-color");
        readonly CustomStyleProperty<float> _lineWidthProperty = new CustomStyleProperty<float>("--knob-line-width");

        readonly KnobModel _model = new KnobModel();
        readonly Label _label;
        readonly VisualElement _dial;
        readonly Label _valueLabel;
        Color _trackColor = new Color(0.2f, 0.22f, 0.25f);
        Color _valueColor = new Color(0.31f, 0.7f, 1f);
        Color _pointerColor = Color.white;
        Color _movedColor = new Color(1f, 0.7f, 0.28f);
        float _lineWidth = 6f;
        bool _bipolar;

        public KnobModel Model => _model;

        [UxmlAttribute]
        public float value
        {
            get => _model.Value;
            set
            {
                float previous = _model.Value;
                if (!_model.SetValue(value)) return;
                _dial.MarkDirtyRepaint();
                NotifyChange(previous);
            }
        }

        [UxmlAttribute("default-value")]
        public float defaultValue
        {
            get => _model.DefaultValue;
            set => _model.DefaultValue = value;
        }

        [UxmlAttribute]
        public int steps
        {
            get => _model.Steps;
            set
            {
                _model.Steps = value;
                _dial.MarkDirtyRepaint();
            }
        }

        [UxmlAttribute]
        public bool bipolar
        {
            get => _bipolar;
            set
            {
                _bipolar = value;
                _dial.MarkDirtyRepaint();
            }
        }

        [UxmlAttribute]
        public string label
        {
            get => _label.text;
            set
            {
                _label.text = value;
                _label.EnableInClassList(EmptyLabelUssClassName, string.IsNullOrEmpty(value));
            }
        }

        /// <summary>The formatted value shown under the dial; the binding sets it.</summary>
        [UxmlAttribute("value-text")]
        public string valueText
        {
            get => _valueLabel.text;
            set => _valueLabel.text = value;
        }

        /// <summary>Whether turning it moves nothing now: it is dimmed, and still turns.</summary>
        public bool idle
        {
            get => ClassListContains(IdleUssClassName);
            set => EnableInClassList(IdleUssClassName, value);
        }

        /// <summary>Where what moves it takes the value now, normalised; NaN when nothing moves it.</summary>
        public float movedTo { get; private set; } = float.NaN;
        /// <summary>The least and the most it can be taken to, normalised; NaN when nothing moves it.</summary>
        public float reachLow { get; private set; } = float.NaN;
        public float reachHigh { get; private set; } = float.NaN;

        /// <summary>Shows what moves the value besides the knob, all normalised; NaN for nothing. The knob's own value stays.</summary>
        public void SetReach(float now, float low, float high)
        {
            if (now.Equals(movedTo) && low.Equals(reachLow) && high.Equals(reachHigh)) return;
            movedTo = now;
            reachLow = low;
            reachHigh = high;
            _dial.MarkDirtyRepaint();
        }

        public Knob()
        {
            AddToClassList(UssClassName);
            focusable = true;
            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.AddToClassList(LabelUssClassName);
            _dial = new VisualElement { pickingMode = PickingMode.Ignore };
            _dial.AddToClassList(DialUssClassName);
            _dial.generateVisualContent += DrawDial;
            _valueLabel = new Label { pickingMode = PickingMode.Ignore };
            _valueLabel.AddToClassList(ValueUssClassName);
            Add(_label);
            Add(_dial);
            Add(_valueLabel);
            label = null;

            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
        }

        public void SetValueWithoutNotify(float newValue)
        {
            if (_model.SetValue(newValue)) _dial.MarkDirtyRepaint();
        }

        void NotifyChange(float previous)
        {
            using ChangeEvent<float> e = ChangeEvent<float>.GetPooled(previous, _model.Value);
            e.target = this;
            SendEvent(e);
        }

        /// <summary>Applies a model operation and notifies when it changed the value.</summary>
        void Apply(System.Func<bool> operation)
        {
            float previous = _model.Value;
            if (!operation()) return;
            _dial.MarkDirtyRepaint();
            NotifyChange(previous);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0 && e.pointerType == UnityEngine.UIElements.PointerType.mouse) return;
            if (e.clickCount == 2)
            {
                Apply(_model.ResetToDefault);
                e.StopPropagation();
                return;
            }
            if (!_model.BeginDrag(e.pointerId, e.position.y)) return;
            this.CapturePointer(e.pointerId);
            AddToClassList(DraggingUssClassName);
            Focus();
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (_model.DragPointerId != e.pointerId) return;
            Apply(() => _model.Drag(e.pointerId, e.position.y, e.shiftKey));
            e.StopPropagation();
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (_model.DragPointerId != e.pointerId) return;
            _model.EndDrag(e.pointerId);
            RemoveFromClassList(DraggingUssClassName);
            this.ReleasePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnPointerCaptureOut(PointerCaptureOutEvent e)
        {
            _model.EndDrag(e.pointerId);
            RemoveFromClassList(DraggingUssClassName);
        }

        void OnWheel(WheelEvent e)
        {
            Apply(() => _model.Wheel(e.delta.y, e.shiftKey));
            e.StopPropagation();
        }

        void OnKeyDown(KeyDownEvent e)
        {
            int direction = e.keyCode switch
            {
                KeyCode.UpArrow or KeyCode.RightArrow => 1,
                KeyCode.DownArrow or KeyCode.LeftArrow => -1,
                _ => 0,
            };
            if (direction == 0) return;
            Apply(() => _model.Step(direction, e.shiftKey));
            e.StopPropagation();
        }

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            if (e.customStyle.TryGetValue(_trackColorProperty, out Color track)) _trackColor = track;
            if (e.customStyle.TryGetValue(_valueColorProperty, out Color fill)) _valueColor = fill;
            if (e.customStyle.TryGetValue(_pointerColorProperty, out Color pointer)) _pointerColor = pointer;
            if (e.customStyle.TryGetValue(_movedColorProperty, out Color moved)) _movedColor = moved;
            if (e.customStyle.TryGetValue(_lineWidthProperty, out float width)) _lineWidth = width;
            _dial.MarkDirtyRepaint();
        }

        void DrawDial(MeshGenerationContext context)
        {
            Rect r = _dial.contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Vector2 centre = r.center;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - _lineWidth * 0.5f;
            if (radius <= 0f) return;

            Painter2D p = context.painter2D;
            p.lineWidth = _lineWidth;
            p.lineCap = LineCap.Butt;

            p.strokeColor = _trackColor;
            p.BeginPath();
            p.Arc(centre, radius, Angle.Degrees(StartDegrees), Angle.Degrees(StartDegrees + SweepDegrees));
            p.Stroke();

            float from = _bipolar ? 0.5f : 0f;
            float to = _model.Value;
            float angle = StartDegrees + SweepDegrees * to;
            if (Mathf.Abs(to - from) > 1e-4f)
            {
                p.strokeColor = _valueColor;
                p.BeginPath();
                p.Arc(centre, radius, Angle.Degrees(StartDegrees + SweepDegrees * Mathf.Min(from, to)),
                    Angle.Degrees(StartDegrees + SweepDegrees * Mathf.Max(from, to)));
                p.Stroke();
            }

            if (_model.Steps > 0 && _model.Steps <= 24)
            {
                p.strokeColor = _trackColor;
                p.lineWidth = 1.5f;
                p.BeginPath();
                for (int k = 0; k <= _model.Steps; k++)
                {
                    float a = (StartDegrees + SweepDegrees * k / _model.Steps) * Mathf.Deg2Rad;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    p.MoveTo(centre + d * (radius + _lineWidth * 0.5f + 1f));
                    p.LineTo(centre + d * (radius + _lineWidth * 0.5f + 4f));
                }
                p.Stroke();
            }

            if (!float.IsNaN(movedTo)) DrawReach(p, centre, radius + _lineWidth * 0.5f + 2f);

            float rad = angle * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            p.strokeColor = _pointerColor;
            p.lineWidth = Mathf.Max(2f, _lineWidth * 0.4f);
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(centre + dir * radius * 0.25f);
            p.LineTo(centre + dir * (radius - _lineWidth));
            p.Stroke();
        }

        /// <summary>The ring: faint as far as it can go, strong from the knob's value to where it is now, with a dot there.</summary>
        void DrawReach(Painter2D p, Vector2 centre, float radius)
        {
            void Ring(float a, float b, float width, float alpha)
            {
                if (Mathf.Abs(a - b) < 1e-4f) return;
                p.strokeColor = new Color(_movedColor.r, _movedColor.g, _movedColor.b, _movedColor.a * alpha);
                p.lineWidth = width;
                p.BeginPath();
                p.Arc(centre, radius, Angle.Degrees(StartDegrees + SweepDegrees * Mathf.Min(a, b)), Angle.Degrees(StartDegrees + SweepDegrees * Mathf.Max(a, b)));
                p.Stroke();
            }

            Ring(reachLow, reachHigh, 2f, 0.4f);
            if (Mathf.Abs(movedTo - _model.Value) < 1e-3f) return;
            Ring(_model.Value, movedTo, 3f, 1f);
            float a = (StartDegrees + SweepDegrees * movedTo) * Mathf.Deg2Rad;
            p.fillColor = _movedColor;
            p.BeginPath();
            p.Arc(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, 3.5f, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();
        }
    }
}
