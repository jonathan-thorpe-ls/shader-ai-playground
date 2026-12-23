// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.12, M15).

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Draws, over a <see cref="TouchPad"/>, one cycle of a wavetable at each of up to
    /// <see cref="TouchPadModel.MaxTouches"/> points (phase 5 plan §5.12): the cycle at a table
    /// position, as <see cref="WavetableView"/> draws its front cycle, centred on the point, wider
    /// than the mark. Takes no pointer. Main thread only.
    /// </summary>
    public sealed class TouchCycleLayer : VisualElement
    {
        public const string UssClassName = "sound-pad-cycles";
        /// <summary>Points drawn per cycle.</summary>
        public const int Points = 64;

        readonly WavetableViewModel _table = new WavetableViewModel();
        readonly Vector2[] _centres = new Vector2[TouchPadModel.MaxTouches];
        readonly float[] _positions = new float[TouchPadModel.MaxTouches];
        readonly Color[] _colours = new Color[TouchPadModel.MaxTouches];
        int _count;

        /// <summary>The pad's mark radius: a cycle is 3 radii wide on each side of its point, 1.2 high.</summary>
        public float MarkRadius { get; set; } = 22f;
        /// <summary>Cycles to draw this frame.</summary>
        public int Count => _count;
        /// <summary>The table position of a cycle to draw.</summary>
        public float PositionAt(int index) => _positions[index];
        /// <summary>Whether a table is set.</summary>
        public bool HasTable => !_table.IsEmpty;

        public TouchCycleLayer()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += Draw;
        }

        /// <summary>Sets the table (see <see cref="WavetableViewModel.SetFrames"/>).</summary>
        public void SetFrames(float[] samples, int frameCount, int frameLength)
        {
            _table.SetFrames(samples, frameCount, frameLength);
            MarkDirtyRepaint();
        }

        public void ClearCycles() => _count = 0;

        /// <summary>A cycle at <paramref name="padPosition"/> (0..1, y up, as a touch's) of the table at <paramref name="tablePosition"/> (0..1).</summary>
        public void Add(Vector2 padPosition, float tablePosition, Color colour)
        {
            if (_count >= _centres.Length) return;
            _centres[_count] = padPosition;
            _positions[_count] = Mathf.Clamp01(tablePosition);
            _colours[_count] = colour;
            _count++;
        }

        void Draw(MeshGenerationContext context)
        {
            if (_count == 0 || _table.IsEmpty) return;
            Rect area = contentRect;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;
            float halfWidth = 3f * MarkRadius, halfHeight = 1.2f * MarkRadius;
            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            for (int k = 0; k < _count; k++)
            {
                Vector2 c = new Vector2(_centres[k].x * area.width, (1f - _centres[k].y) * area.height);
                Color colour = _colours[k];
                p.strokeColor = new Color(colour.r, colour.g, colour.b, 0.8f);
                p.BeginPath();
                for (int j = 0; j < Points; j++)
                {
                    float phase = j / (float)(Points - 1);
                    float v = Mathf.Clamp(_table.Sample(_positions[k], phase), -1f, 1f);
                    var point = new Vector2(c.x - halfWidth + 2f * halfWidth * phase, c.y - halfHeight * v);
                    if (j == 0) p.MoveTo(point);
                    else p.LineTo(point);
                }
                p.Stroke();
            }
        }
    }
}
