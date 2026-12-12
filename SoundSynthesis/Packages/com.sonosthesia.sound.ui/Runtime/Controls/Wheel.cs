// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Pitch or modulation wheel: a vertical strip (phase 2 plan §7.3). Behaviour in
    /// <see cref="WheelModel"/>. Colours from <c>--wheel-track-color</c> and
    /// <c>--wheel-value-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class Wheel : VisualElement, INotifyValueChanged<float>
    {
        public const string UssClassName = "sound-wheel";
        public const string StripUssClassName = UssClassName + "__strip";
        public const string LabelUssClassName = UssClassName + "__label";

        readonly CustomStyleProperty<Color> _trackColorProperty = new CustomStyleProperty<Color>("--wheel-track-color");
        readonly CustomStyleProperty<Color> _valueColorProperty = new CustomStyleProperty<Color>("--wheel-value-color");

        readonly WheelModel _model = new WheelModel();
        readonly VisualElement _strip;
        readonly Label _label;
        Color _trackColor = new Color(0.16f, 0.18f, 0.21f);
        Color _valueColor = new Color(0.31f, 0.7f, 1f);

        public WheelModel Model => _model;

        [UxmlAttribute]
        public float value
        {
            get => _model.Value;
            set
            {
                float previous = _model.Value;
                if (!_model.SetValue(value)) return;
                _strip.MarkDirtyRepaint();
                Notify(previous);
            }
        }

        [UxmlAttribute]
        public bool bipolar
        {
            get => _model.Bipolar;
            set
            {
                _model.Bipolar = value;
                _model.SetValue(_model.Value);
                _strip.MarkDirtyRepaint();
            }
        }

        [UxmlAttribute("spring-back")]
        public bool springBack
        {
            get => _model.SpringBack;
            set => _model.SpringBack = value;
        }

        [UxmlAttribute]
        public string label
        {
            get => _label.text;
            set => _label.text = value;
        }

        public Wheel()
        {
            AddToClassList(UssClassName);
            _strip = new VisualElement();
            _strip.AddToClassList(StripUssClassName);
            _strip.generateVisualContent += Draw;
            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.AddToClassList(LabelUssClassName);
            Add(_strip);
            Add(_label);
            _strip.RegisterCallback<GeometryChangedEvent>(_ => _model.Length = _strip.contentRect.height);
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
            _strip.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _strip.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _strip.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _strip.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            _strip.RegisterCallback<PointerCaptureOutEvent>(e => End(e.pointerId));
        }

        public void SetValueWithoutNotify(float newValue)
        {
            if (_model.SetValue(newValue)) _strip.MarkDirtyRepaint();
        }

        void Notify(float previous)
        {
            using ChangeEvent<float> e = ChangeEvent<float>.GetPooled(previous, _model.Value);
            e.target = this;
            SendEvent(e);
        }

        void Changed(float previous)
        {
            _strip.MarkDirtyRepaint();
            Notify(previous);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (!_model.BeginDrag(e.pointerId, e.position.y)) return;
            _strip.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            float previous = _model.Value;
            if (_model.Drag(e.pointerId, e.position.y)) Changed(previous);
        }

        void End(int pointerId)
        {
            float previous = _model.Value;
            bool dragging = _model.IsDragging;
            if (_model.EndDrag(pointerId)) Changed(previous);
            if (dragging && !_model.IsDragging && _strip.HasPointerCapture(pointerId)) _strip.ReleasePointer(pointerId);
        }

        void OnPointerUp(PointerUpEvent e) => End(e.pointerId);

        void OnPointerCancel(PointerCancelEvent e) => End(e.pointerId);

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            if (e.customStyle.TryGetValue(_trackColorProperty, out Color track)) _trackColor = track;
            if (e.customStyle.TryGetValue(_valueColorProperty, out Color fill)) _valueColor = fill;
            _strip.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = _strip.contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = context.painter2D;
            p.fillColor = _trackColor;
            Rectangle(p, r);
            p.Fill();

            float min = _model.Min;
            float Y(float v) => r.yMax - (v - min) / (1f - min) * r.height;
            float rest = Y(_model.Rest), at = Y(_model.Value);
            p.fillColor = _valueColor;
            Rectangle(p, Rect.MinMaxRect(r.xMin, Mathf.Min(rest, at), r.xMax, Mathf.Max(rest, at)));
            p.Fill();

            p.strokeColor = _valueColor;
            p.lineWidth = 3f;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, at));
            p.LineTo(new Vector2(r.xMax, at));
            p.Stroke();
        }

        static void Rectangle(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
        }
    }
}
