using System;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Draws what a clip of an XAS version 2 analysis shows: section blocks
    /// coloured by repetition letter, bar lines when there is room for them,
    /// and the loudness curve. Everything comes from data prepared at import
    /// (<see cref="Xas2PreviewData"/>); drawing reads no stream. Work is
    /// bounded by the rect's pixel width.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class Xas2PreviewRenderer
    {
        /// <summary>Bar lines are drawn when bars are at least this many pixels apart.</summary>
        public const float MinimumBarSpacing = 6f;
        /// <summary>A section shows its letter when it is at least this wide.</summary>
        public const float MinimumLabelWidth = 14f;

        public static readonly Color CurveColor = new(0.92f, 0.92f, 0.95f, 0.55f);
        public static readonly Color BarColor = new(1f, 1f, 1f, 0.16f);
        public static readonly Color BoundaryColor = new(1f, 1f, 1f, 0.5f);

        /// <summary>One colour per repetition letter; later letters cycle.</summary>
        public static readonly Color[] SectionColors =
        {
            new(0.85f, 0.33f, 0.24f, 0.5f),
            new(0.22f, 0.55f, 0.85f, 0.5f),
            new(0.35f, 0.72f, 0.35f, 0.5f),
            new(0.86f, 0.68f, 0.2f, 0.5f),
            new(0.62f, 0.4f, 0.82f, 0.5f),
            new(0.2f, 0.72f, 0.7f, 0.5f),
            new(0.86f, 0.45f, 0.65f, 0.5f),
            new(0.55f, 0.55f, 0.6f, 0.5f)
        };

        private static Material _material;
        private static GUIStyle _labelStyle;
        private static float[] _low = Array.Empty<float>();
        private static float[] _high = Array.Empty<float>();

        private static Material Material
        {
            get
            {
                if (_material != null)
                    return _material;
                _material = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                _material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                _material.SetInt("_ZWrite", 0);
                _material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                return _material;
            }
        }

        public static Color SectionColor(int letter) => SectionColors[((letter % SectionColors.Length) + SectionColors.Length) % SectionColors.Length];

        /// <summary>
        /// Per pixel column, the minimum and maximum (0..1) of the curve over
        /// the source time the column covers; NaN outside the file. Reads the
        /// pyramid level with about one bucket per column.
        /// </summary>
        public static void ComputeCurve(Xas2PreviewData data, double duration, double sourceStart, double sourceEnd,
            int columns, float[] low, float[] high)
        {
            double span = sourceEnd - sourceStart;
            if (data == null || data.CurveBuckets <= 0 || duration <= 0 || !(span > 0))
            {
                for (int column = 0; column < columns; column++)
                    low[column] = high[column] = float.NaN;
                return;
            }
            // The coarsest level whose buckets are no wider than a column.
            double bucketsPerColumn = span / duration * data.CurveBuckets / columns;
            int level = 0;
            while (level + 1 < data.CurveLevels && bucketsPerColumn >= 2.0)
            {
                level++;
                bucketsPerColumn *= 0.5;
            }
            int offset = data.LevelOffset(level);
            int buckets = data.LevelBuckets(level);
            double bucketDuration = duration / buckets;
            double perColumn = span / bucketDuration / columns;
            double first = sourceStart / bucketDuration;
            float[] minimum = data.CurveMinimum, maximum = data.CurveMaximum;
            // This loop runs once per pixel column of every visible clip on each repaint: no calls in it.
            for (int column = 0; column < columns; column++)
            {
                double fromPosition = first + perColumn * column;
                double toPosition = fromPosition + perColumn;
                if (toPosition <= 0 || fromPosition >= buckets)
                {
                    low[column] = high[column] = float.NaN;
                    continue;
                }
                // from < to always: from is at most buckets - 1 and at most (int)toPosition.
                int from = offset + (fromPosition > 0 ? (int)fromPosition : 0);
                int to = (int)toPosition + 1;
                to = offset + (to < buckets ? to : buckets);
                float min = minimum[from], max = maximum[from];
                for (int bucket = from + 1; bucket < to; bucket++)
                {
                    float lo = minimum[bucket], hi = maximum[bucket];
                    if (lo < min) min = lo;
                    if (hi > max) max = hi;
                }
                low[column] = min < 0f ? 0f : min > 1f ? 1f : min;
                high[column] = max < 0f ? 0f : max > 1f ? 1f : max;
            }
        }

        /// <summary>The sections overlapping a source time range, as [first, last).</summary>
        public static void VisibleSections(Xas2PreviewData data, double sourceStart, double sourceEnd, out int first, out int last)
        {
            first = last = 0;
            if (data == null)
                return;
            int count = data.SectionStarts.Length;
            while (first < count && data.SectionEnds[first] <= sourceStart)
                first++;
            last = first;
            while (last < count && data.SectionStarts[last] < sourceEnd)
                last++;
        }

        /// <summary>The bar lines inside a source time range, as [first, last) of <see cref="Xas2PreviewData.BarTimes"/>.</summary>
        public static void VisibleBars(Xas2PreviewData data, double sourceStart, double sourceEnd, out int first, out int last)
        {
            first = last = 0;
            if (data == null)
                return;
            float[] bars = data.BarTimes;
            int low = 0, high = bars.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (bars[middle] < sourceStart) low = middle + 1;
                else high = middle;
            }
            first = low;
            high = bars.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (bars[middle] <= sourceEnd) low = middle + 1;
                else high = middle;
            }
            last = low;
        }

        /// <summary>True when the bars of a range are far enough apart on screen to be drawn.</summary>
        public static bool BarsFit(int barCount, float width) => barCount > 0 && width / barCount >= MinimumBarSpacing;

        /// <summary>Draws over <paramref name="rect"/> the source time [start, end]. Repaint events only.</summary>
        public static void Draw(Rect rect, Xas2PreviewData data, Xas2PreviewMode mode, double sourceStart, double sourceEnd)
        {
            if (mode == Xas2PreviewMode.None || data == null || Event.current.type != EventType.Repaint)
                return;
            double span = sourceEnd - sourceStart;
            if (!(span > 0) || rect.width < 1f)
                return;
            bool sections = mode == Xas2PreviewMode.SectionsAndLoudness || mode == Xas2PreviewMode.Sections;
            bool curve = mode == Xas2PreviewMode.SectionsAndLoudness || mode == Xas2PreviewMode.Loudness;
            double duration = data.Duration;
            float scale = (float)(rect.width / span);

            VisibleSections(data, sourceStart, sourceEnd, out int firstSection, out int lastSection);
            if (!Material.SetPass(0))
                return;
            GL.PushMatrix();
            GL.Begin(GL.QUADS);
            if (sections)
            {
                for (int index = firstSection; index < lastSection; index++)
                {
                    float x0 = rect.x + Mathf.Max(0f, (float)(data.SectionStarts[index] - sourceStart) * scale);
                    float x1 = rect.x + Mathf.Min(rect.width, (float)(data.SectionEnds[index] - sourceStart) * scale);
                    Quad(x0, rect.y, x1, rect.yMax, SectionColor(data.SectionColours[index]));
                    if (data.SectionStarts[index] > sourceStart)
                        Quad(x0, rect.y, x0 + 1f, rect.yMax, BoundaryColor);
                }
                VisibleBars(data, sourceStart, sourceEnd, out int firstBar, out int lastBar);
                if (BarsFit(lastBar - firstBar, rect.width))
                {
                    for (int index = firstBar; index < lastBar; index++)
                    {
                        float x = rect.x + (float)(data.BarTimes[index] - sourceStart) * scale;
                        Quad(x, rect.y, x + 1f, rect.yMax, BarColor);
                    }
                }
            }
            if (curve && data.CurveBuckets > 0)
            {
                int columns = Mathf.Clamp(Mathf.CeilToInt(rect.width), 1, 8192);
                if (_low.Length < columns)
                {
                    _low = new float[columns];
                    _high = new float[columns];
                }
                ComputeCurve(data, duration, sourceStart, sourceEnd, columns, _low, _high);
                float step = rect.width / columns;
                for (int column = 0; column < columns; column++)
                {
                    if (float.IsNaN(_low[column]))
                        continue;
                    float x = rect.x + column * step;
                    float bottom = rect.yMax - rect.height * _low[column];
                    float top = rect.yMax - rect.height * _high[column];
                    Quad(x, bottom, x + step, rect.yMax, new Color(CurveColor.r, CurveColor.g, CurveColor.b, CurveColor.a * 0.4f));
                    Quad(x, Mathf.Min(top, bottom - 1f), x + step, bottom, CurveColor);
                }
            }
            GL.End();
            GL.PopMatrix();

            if (!sections)
                return;
            _labelStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.UpperLeft, normal = { textColor = Color.white } };
            for (int index = firstSection; index < lastSection; index++)
            {
                float x0 = rect.x + Mathf.Max(0f, (float)(data.SectionStarts[index] - sourceStart) * scale);
                float x1 = rect.x + Mathf.Min(rect.width, (float)(data.SectionEnds[index] - sourceStart) * scale);
                if (x1 - x0 < MinimumLabelWidth)
                    continue;
                GUI.Label(new Rect(x0 + 3f, rect.y + 1f, x1 - x0 - 3f, 14f), data.SectionLabels[index], _labelStyle);
            }
        }

        private static void Quad(float x0, float y0, float x1, float y1, Color color)
        {
            GL.Color(color);
            GL.Vertex3(x0, y0, 0f);
            GL.Vertex3(x1, y0, 0f);
            GL.Vertex3(x1, y1, 0f);
            GL.Vertex3(x0, y1, 0f);
        }
    }
}
