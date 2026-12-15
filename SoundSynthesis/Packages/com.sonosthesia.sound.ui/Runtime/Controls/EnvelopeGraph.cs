// SPDX-License-Identifier: MIT
//
// Draws the segments of EnvelopeGraphModel, whose shapes restate the definition in the header of
// the core package's AdsrEnvelope.cs.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// ADSR graph with three draggable handles (phase 2 plan §7.3). Behaviour and geometry in
    /// <see cref="EnvelopeGraphModel"/>. <see cref="changed"/> is raised once for each value a
    /// drag changes; setting a property does not raise it. Colours: <c>--envelope-line-color</c>,
    /// <c>--envelope-fill-color</c>, <c>--envelope-grid-color</c>, <c>--envelope-handle-color</c>,
    /// <c>--envelope-active-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class EnvelopeGraph : VisualElement
    {
        public const string UssClassName = "sound-envelope";
        public const string DraggingUssClassName = UssClassName + "--dragging";
        const int StepsPerSegment = 32;

        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--envelope-line-color");
        readonly CustomStyleProperty<Color> _fillProperty = new CustomStyleProperty<Color>("--envelope-fill-color");
        readonly CustomStyleProperty<Color> _gridProperty = new CustomStyleProperty<Color>("--envelope-grid-color");
        readonly CustomStyleProperty<Color> _handleProperty = new CustomStyleProperty<Color>("--envelope-handle-color");
        readonly CustomStyleProperty<Color> _activeProperty = new CustomStyleProperty<Color>("--envelope-active-color");

        readonly EnvelopeGraphModel _model = new EnvelopeGraphModel();
        readonly List<EnvelopeField> _changed = new List<EnvelopeField>(2);
        Color _line = new Color(0.31f, 0.7f, 1f);
        Color _fill = new Color(0.31f, 0.7f, 1f, 0.18f);
        Color _grid = new Color(0.22f, 0.24f, 0.28f);
        Color _handle = new Color(0.89f, 0.9f, 0.92f);
        Color _active = new Color(1f, 0.7f, 0.28f);

        /// <summary>A drag changed one value: the field and its new value.</summary>
        public event Action<EnvelopeField, float> changed;

        public EnvelopeGraphModel Model => _model;

        [UxmlAttribute]
        public float attack
        {
            get => _model.Attack;
            set => SetWithoutNotify(EnvelopeField.Attack, value);
        }

        [UxmlAttribute]
        public float decay
        {
            get => _model.Decay;
            set => SetWithoutNotify(EnvelopeField.Decay, value);
        }

        [UxmlAttribute]
        public float sustain
        {
            get => _model.Sustain;
            set => SetWithoutNotify(EnvelopeField.Sustain, value);
        }

        [UxmlAttribute]
        public float release
        {
            get => _model.Release;
            set => SetWithoutNotify(EnvelopeField.Release, value);
        }

        /// <summary>Distance in px from a handle within which a press takes it (phase 3, M5).</summary>
        [UxmlAttribute("handle-hit-radius")]
        public float handleHitRadius
        {
            get => _model.HitRadius;
            set => _model.HitRadius = Mathf.Max(1f, value);
        }

        public EnvelopeGraph()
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

        /// <summary>Sets a value (clamped) and raises <see cref="changed"/> if it changed, as a drag does.</summary>
        public void SetValue(EnvelopeField field, float value)
        {
            if (!_model.Set(field, value)) return;
            MarkDirtyRepaint();
            changed?.Invoke(field, _model.Get(field));
        }

        /// <summary>Sets a value (clamped) without raising <see cref="changed"/>, as a binding does.</summary>
        public void SetWithoutNotify(EnvelopeField field, float value)
        {
            if (_model.Set(field, value)) MarkDirtyRepaint();
        }

        /// <summary>Sets the time range and taper (see <see cref="EnvelopeGraphModel.SetTimeScale"/>).</summary>
        public void SetTimeScale(float minSeconds, float maxSeconds, Func<float, float> toNormalised, Func<float, float> fromNormalised)
        {
            _model.SetTimeScale(minSeconds, maxSeconds, toNormalised, fromNormalised);
            MarkDirtyRepaint();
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
            _changed.Clear();
            _model.Drag(e.pointerId, e.localPosition, _changed);
            if (_changed.Count == 0) return;
            MarkDirtyRepaint();
            foreach (EnvelopeField f in _changed) changed?.Invoke(f, _model.Get(f));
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
            if (s.TryGetValue(_fillProperty, out c)) _fill = c;
            if (s.TryGetValue(_gridProperty, out c)) _grid = c;
            if (s.TryGetValue(_handleProperty, out c)) _handle = c;
            if (s.TryGetValue(_activeProperty, out c)) _active = c;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect area = _model.Area;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;

            // Share boundaries and the zero line.
            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            foreach (float share in new[] { EnvelopeGraphModel.TimeShare, 2f * EnvelopeGraphModel.TimeShare, 1f - EnvelopeGraphModel.TimeShare })
            {
                float x = area.x + area.width * share;
                p.MoveTo(new Vector2(x, area.yMin));
                p.LineTo(new Vector2(x, area.yMax));
            }
            p.MoveTo(new Vector2(area.xMin, area.yMax));
            p.LineTo(new Vector2(area.xMax, area.yMax));
            p.Stroke();

            IReadOnlyList<EnvelopeSegment> segments = _model.Segments;

            // Area under the curve.
            p.fillColor = _fill;
            p.BeginPath();
            p.MoveTo(new Vector2(area.xMin, area.yMax));
            foreach (EnvelopeSegment s in segments)
                for (int k = 1; k <= StepsPerSegment; k++)
                    p.LineTo(_model.SegmentPoint(s, k / (float)StepsPerSegment));
            p.ClosePath();
            p.Fill();

            // The curve.
            p.strokeColor = _line;
            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(_model.SegmentPoint(segments[0], 0f));
            foreach (EnvelopeSegment s in segments)
                for (int k = 1; k <= StepsPerSegment; k++)
                    p.LineTo(_model.SegmentPoint(s, k / (float)StepsPerSegment));
            p.Stroke();

            foreach (EnvelopeHandle h in new[] { EnvelopeHandle.Attack, EnvelopeHandle.DecaySustain, EnvelopeHandle.Release })
            {
                p.fillColor = h == _model.ActiveHandle ? _active : _handle;
                p.BeginPath();
                p.Arc(_model.HandlePosition(h), 6f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }
        }
    }
}
