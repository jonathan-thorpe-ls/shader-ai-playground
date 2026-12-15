// SPDX-License-Identifier: MIT

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Oscilloscope (phase 2 plan §7.3): draws the latest samples it is given, from -1 at the
    /// bottom to 1 at the top, starting at a rising zero crossing when there is one so a steady
    /// tone stands still. Colours: <c>--scope-line-color</c>, <c>--scope-grid-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class Scope : VisualElement
    {
        public const string UssClassName = "sound-scope";

        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--scope-line-color");
        readonly CustomStyleProperty<Color> _gridProperty = new CustomStyleProperty<Color>("--scope-grid-color");

        float[] _samples = Array.Empty<float>();
        int _count;
        int _start;
        int _window = 1024;
        Color _line = new Color(0.31f, 0.7f, 1f);
        Color _grid = new Color(0.22f, 0.24f, 0.28f);

        /// <summary>Samples shown across the width.</summary>
        [UxmlAttribute("window-samples")]
        public int windowSamples
        {
            get => _window;
            set
            {
                _window = Math.Max(8, value);
                SetSamples(_samples, _count);
            }
        }

        /// <summary>Index of the first sample drawn in the last samples given.</summary>
        public int DrawStart => _start;
        public int DrawCount => Math.Min(_window, _count - _start);

        public Scope()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (e.customStyle.TryGetValue(_lineProperty, out Color c)) _line = c;
                if (e.customStyle.TryGetValue(_gridProperty, out c)) _grid = c;
                MarkDirtyRepaint();
            });
        }

        /// <summary>Shows the first <paramref name="count"/> samples of <paramref name="samples"/>, oldest first (copied).</summary>
        public void SetSamples(float[] samples, int count)
        {
            count = samples == null ? 0 : Math.Max(0, Math.Min(count, samples.Length));
            if (_samples.Length < count) _samples = new float[count];
            if (samples != null && samples != _samples) Array.Copy(samples, _samples, count);
            _count = count;
            int trigger = TriggerIndex(_samples, _count, _window);
            _start = trigger >= 0 ? trigger : Math.Max(0, _count - _window);
            MarkDirtyRepaint();
        }

        /// <summary>
        /// The latest rising zero crossing (a sample at or above 0 after one below it) that leaves
        /// <paramref name="window"/> samples to draw; -1 when there is none.
        /// </summary>
        public static int TriggerIndex(float[] samples, int count, int window)
        {
            for (int i = count - window; i >= 1; i--)
                if (samples[i - 1] < 0f && samples[i] >= 0f) return i;
            return -1;
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = context.painter2D;
            p.strokeColor = _grid;
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.center.y));
            p.LineTo(new Vector2(r.xMax, r.center.y));
            p.Stroke();

            int n = DrawCount;
            if (n < 2) return;
            p.strokeColor = _line;
            p.lineWidth = 1.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            float dx = r.width / (_window - 1);
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Clamp(_samples[_start + i], -1f, 1f);
                var at = new Vector2(r.xMin + i * dx, r.center.y - s * r.height * 0.5f);
                if (i == 0) p.MoveTo(at);
                else p.LineTo(at);
            }
            p.Stroke();
        }
    }
}
