// SPDX-License-Identifier: MIT

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    public enum VoiceLampState
    {
        Free,
        Sounding,
        Released,
        Stolen,
    }

    /// <summary>
    /// One cell per note slot (phase 2 plan §7.3): free, sounding (brightness from its level),
    /// released (dimmer, also from its level), stolen. Colours: <c>--lamp-free-color</c>,
    /// <c>--lamp-sounding-color</c>, <c>--lamp-released-color</c>, <c>--lamp-stolen-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class VoiceLamps : VisualElement
    {
        public const string UssClassName = "sound-lamps";
        /// <summary>Lowest opacity of a sounding or released cell, so a quiet note still shows.</summary>
        public const float MinimumBrightness = 0.3f;

        readonly CustomStyleProperty<Color> _freeProperty = new CustomStyleProperty<Color>("--lamp-free-color");
        readonly CustomStyleProperty<Color> _soundingProperty = new CustomStyleProperty<Color>("--lamp-sounding-color");
        readonly CustomStyleProperty<Color> _releasedProperty = new CustomStyleProperty<Color>("--lamp-released-color");
        readonly CustomStyleProperty<Color> _stolenProperty = new CustomStyleProperty<Color>("--lamp-stolen-color");

        VoiceLampState[] _states = new VoiceLampState[8];
        float[] _levels = new float[8];
        Color _free = new Color(0.16f, 0.18f, 0.21f);
        Color _sounding = new Color(0.31f, 0.7f, 1f);
        Color _released = new Color(1f, 0.7f, 0.28f);
        Color _stolen = new Color(1f, 0.35f, 0.35f);

        [UxmlAttribute]
        public int count
        {
            get => _states.Length;
            set
            {
                int n = Math.Max(1, Math.Min(64, value));
                if (n == _states.Length) return;
                Array.Resize(ref _states, n);
                Array.Resize(ref _levels, n);
                MarkDirtyRepaint();
            }
        }

        public VoiceLampState State(int index) => _states[index];
        public float Level(int index) => _levels[index];

        public VoiceLamps()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                ICustomStyle s = e.customStyle;
                if (s.TryGetValue(_freeProperty, out Color c)) _free = c;
                if (s.TryGetValue(_soundingProperty, out c)) _sounding = c;
                if (s.TryGetValue(_releasedProperty, out c)) _released = c;
                if (s.TryGetValue(_stolenProperty, out c)) _stolen = c;
                MarkDirtyRepaint();
            });
        }

        /// <summary>Sets one cell; repaints only when something changed.</summary>
        public void SetLamp(int index, VoiceLampState state, float level)
        {
            if (index < 0 || index >= _states.Length) return;
            level = Mathf.Clamp01(level);
            if (_states[index] == state && Mathf.Abs(_levels[index] - level) < 1e-3f) return;
            _states[index] = state;
            _levels[index] = level;
            MarkDirtyRepaint();
        }

        /// <summary>Opacity of a cell's colour over the free colour.</summary>
        public static float Brightness(VoiceLampState state, float level)
        {
            switch (state)
            {
                case VoiceLampState.Sounding:
                case VoiceLampState.Released:
                    return MinimumBrightness + (1f - MinimumBrightness) * Mathf.Clamp01(level);
                case VoiceLampState.Stolen:
                    return 1f;
                default:
                    return 0f;
            }
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            int n = _states.Length;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = context.painter2D;
            const float gap = 3f;
            float w = (r.width - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                VoiceLampState state = _states[i];
                Color on = state == VoiceLampState.Sounding ? _sounding
                         : state == VoiceLampState.Released ? _released
                         : state == VoiceLampState.Stolen ? _stolen : _free;
                p.fillColor = Color.Lerp(_free, on, Brightness(state, _levels[i]));
                p.BeginPath();
                float x = r.xMin + i * (w + gap);
                p.MoveTo(new Vector2(x, r.yMin));
                p.LineTo(new Vector2(x + w, r.yMin));
                p.LineTo(new Vector2(x + w, r.yMax));
                p.LineTo(new Vector2(x, r.yMax));
                p.ClosePath();
                p.Fill();
            }
        }
    }
}
