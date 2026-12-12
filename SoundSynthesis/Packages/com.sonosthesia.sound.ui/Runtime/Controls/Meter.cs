// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Peak meter with hold and a clip lamp (phase 2 plan §7.3); behaviour in
    /// <see cref="MeterModel"/>. Vertical bars, one per channel, from -60 dB to 0 dB; a click
    /// clears the clip lamp. Colours: <c>--meter-track-color</c>, <c>--meter-level-color</c>,
    /// <c>--meter-hot-color</c> (above -6 dB), <c>--meter-hold-color</c>, <c>--meter-clip-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class Meter : VisualElement
    {
        public const string UssClassName = "sound-meter";
        public const string ClipUssClassName = UssClassName + "__clip";
        public const string ClipLitUssClassName = UssClassName + "__clip--lit";
        public const string BarsUssClassName = UssClassName + "__bars";
        const float HotDb = -6f;

        readonly CustomStyleProperty<Color> _trackProperty = new CustomStyleProperty<Color>("--meter-track-color");
        readonly CustomStyleProperty<Color> _levelProperty = new CustomStyleProperty<Color>("--meter-level-color");
        readonly CustomStyleProperty<Color> _hotProperty = new CustomStyleProperty<Color>("--meter-hot-color");
        readonly CustomStyleProperty<Color> _holdProperty = new CustomStyleProperty<Color>("--meter-hold-color");

        readonly MeterModel _model = new MeterModel();
        readonly VisualElement _clip;
        readonly VisualElement _bars;
        int _channels = 2;
        Color _track = new Color(0.16f, 0.18f, 0.21f);
        Color _level = new Color(0.31f, 0.7f, 1f);
        Color _hot = new Color(1f, 0.7f, 0.28f);
        Color _hold = new Color(0.89f, 0.9f, 0.92f);

        public MeterModel Model => _model;

        [UxmlAttribute]
        public int channels
        {
            get => _channels;
            set
            {
                _channels = Mathf.Clamp(value, 1, MeterModel.MaxChannels);
                _bars.MarkDirtyRepaint();
            }
        }

        public Meter()
        {
            AddToClassList(UssClassName);
            _clip = new VisualElement { name = "clip" };
            _clip.AddToClassList(ClipUssClassName);
            _bars = new VisualElement { name = "bars" };
            _bars.AddToClassList(BarsUssClassName);
            _bars.generateVisualContent += Draw;
            Add(_clip);
            Add(_bars);
            RegisterCallback<PointerDownEvent>(_ => ResetClip());
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                ICustomStyle s = e.customStyle;
                if (s.TryGetValue(_trackProperty, out Color c)) _track = c;
                if (s.TryGetValue(_levelProperty, out c)) _level = c;
                if (s.TryGetValue(_hotProperty, out c)) _hot = c;
                if (s.TryGetValue(_holdProperty, out c)) _hold = c;
                _bars.MarkDirtyRepaint();
            });
        }

        /// <summary>Feeds the peaks since the last call (see <see cref="MeterModel.Feed"/>).</summary>
        public void Feed(float peakLeft, float peakRight, long clampedSamples, float seconds)
        {
            _model.Feed(peakLeft, peakRight, clampedSamples, seconds);
            _clip.EnableInClassList(ClipLitUssClassName, _model.Clip);
            _bars.MarkDirtyRepaint();
        }

        public void ResetClip()
        {
            _model.ResetClip();
            _clip.EnableInClassList(ClipLitUssClassName, false);
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = _bars.contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = context.painter2D;
            const float gap = 2f;
            float w = (r.width - gap * (_channels - 1)) / _channels;
            float hotY = r.yMax - r.height * MeterModel.Position(HotDb);
            for (int c = 0; c < _channels; c++)
            {
                float x = r.xMin + c * (w + gap);
                Fill(p, _track, new Rect(x, r.yMin, w, r.height));
                float top = r.yMax - r.height * MeterModel.Position(_model.LevelDb(c));
                if (top < r.yMax)
                {
                    Fill(p, _level, Rect.MinMaxRect(x, Mathf.Max(top, hotY), x + w, r.yMax));
                    if (top < hotY) Fill(p, _hot, Rect.MinMaxRect(x, top, x + w, hotY));
                }
                float hold = _model.HoldDb(c);
                if (hold > MeterModel.FloorDb)
                {
                    float y = r.yMax - r.height * MeterModel.Position(hold);
                    Fill(p, _hold, new Rect(x, Mathf.Max(r.yMin, y - 1f), w, 2f));
                }
            }
        }

        static void Fill(Painter2D p, Color color, Rect r)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }
    }
}
