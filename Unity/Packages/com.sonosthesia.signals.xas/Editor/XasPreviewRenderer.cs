using System;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Draws a XAS preview into a rect: RMS or band envelopes, and peak
    /// markers. Work is bounded by the rect's pixel width: envelopes read a
    /// pyramid level close to one frame per pixel, and at most one peak (the
    /// strongest) is drawn per pixel column.
    /// </summary>
    internal static class XasPreviewRenderer
    {
        public static readonly Color RmsColor = new(0.08f, 0.14f, 0.26f, 0.75f);
        public static readonly Color[] BandColors =
        {
            new(0.75f, 0.25f, 0.08f, 0.75f), // lows
            new(0.15f, 0.5f, 0.12f, 0.75f),  // mids
            new(0.1f, 0.3f, 0.7f, 0.75f)     // highs
        };
        public static readonly Color[] PeakColors =
        {
            new(1f, 1f, 1f, 0.95f),        // main
            new(1f, 0.5f, 0.3f, 0.95f),    // lows
            new(0.5f, 0.95f, 0.45f, 0.95f),// mids
            new(0.45f, 0.75f, 1f, 0.95f)   // highs
        };

        private static Material _material;

        /// <summary>Unlit vertex-colour material with alpha blending, for GL quads in IMGUI.</summary>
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

        // Scratch buffers, reused between draws (editor main thread only).
        private static float[] _low = Array.Empty<float>();
        private static float[] _high = Array.Empty<float>();
        private static float[] _peakHeight = Array.Empty<float>();
        private static byte[] _peakChannel = Array.Empty<byte>();

        /// <summary>
        /// Per pixel column, the normalised (0..1) min and max of a stream over
        /// the source time the column covers; NaN where there is no data.
        /// </summary>
        public static void ComputeEnvelope(
            XasMinMaxPyramid stream, double framePeriod, double sourceStart, double sourceEnd,
            int columns, float[] low, float[] high)
        {
            double span = sourceEnd - sourceStart;
            if (!stream.Present || framePeriod <= 0 || span <= 0 || stream.Length == 0)
            {
                for (int column = 0; column < columns; column++)
                    low[column] = high[column] = float.NaN;
                return;
            }
            float floor = stream.Min;
            float range = stream.Max - stream.Min;
            float scale = range > 1e-6f ? 1f / range : 0f;
            float flat = range > 1e-6f ? 0f : 0.5f;
            // One level for the whole draw: each entry covers at most one column's frames.
            double framesPerColumn = span / framePeriod / columns;
            int level = stream.LevelFor(framesPerColumn);
            float[] mins = stream.LevelMin(level), maxs = stream.LevelMax(level);
            double entryDuration = framePeriod * (1 << level);
            double entriesPerColumn = span / entryDuration / columns;
            double firstEntry = sourceStart / entryDuration;
            int count = mins.Length;
            for (int column = 0; column < columns; column++)
            {
                int from = (int)(firstEntry + entriesPerColumn * column);
                int to = (int)(firstEntry + entriesPerColumn * (column + 1)) + 1;
                if (from < 0) from = 0;
                if (to > count) to = count;
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                for (int index = from; index < to; index++)
                {
                    // NaN (no frame) fails both comparisons and is skipped.
                    float lo = mins[index], hi = maxs[index];
                    if (lo < min) min = lo;
                    if (hi > max) max = hi;
                }
                if (min > max)
                {
                    low[column] = high[column] = float.NaN;
                    continue;
                }
                low[column] = flat + (min - floor) * scale;
                high[column] = flat + (max - floor) * scale;
            }
        }

        /// <summary>
        /// Per pixel column, the height (0..1, relative to its channel's strongest
        /// peak) and channel of the strongest visible peak; 0 where there is none.
        /// </summary>
        public static int ComputePeaks(
            XasPreviewData data, XasPeakChannelMask mask, float minimumStrength,
            double sourceStart, double sourceEnd, int columns, float[] height, byte[] channel)
        {
            Array.Clear(height, 0, columns);
            double span = sourceEnd - sourceStart;
            if (span <= 0 || mask == XasPeakChannelMask.None)
                return 0;
            int drawn = 0;
            for (int index = data.FirstPeakAtOrAfter(sourceStart); index < data.PeakTimes.Length; index++)
            {
                double time = data.PeakTimes[index];
                if (time > sourceEnd)
                    break;
                int peakChannel = data.PeakChannels[index];
                if (peakChannel >= data.ChannelMaxStrength.Length || (mask & (XasPeakChannelMask)(1 << peakChannel)) == 0)
                    continue;
                float strongest = data.ChannelMaxStrength[peakChannel];
                float relative = strongest > 0f ? data.PeakStrengths[index] / strongest : 1f;
                if (relative < minimumStrength)
                    continue;
                int column = Math.Min(columns - 1, (int)((time - sourceStart) / span * columns));
                if (relative > height[column])
                {
                    if (height[column] <= 0f)
                        drawn++;
                    height[column] = relative;
                    channel[column] = (byte)peakChannel;
                }
            }
            return drawn;
        }

        /// <summary>Draws the asset's preview mode over <paramref name="rect"/> for source time [start, end]. Repaint events only.</summary>
        public static void Draw(
            Rect rect, XasAnalysisAsset asset, XasPreviewData data, double sourceStart, double sourceEnd, bool eventsEnabled)
        {
            XasPreviewMode mode = asset.PreviewMode;
            if (mode == XasPreviewMode.Off || data == null || Event.current.type != EventType.Repaint)
                return;
            int columns = Mathf.Clamp(Mathf.CeilToInt(rect.width), 1, 8192);
            EnsureCapacity(columns);

            if (!Material.SetPass(0))
                return;
            GL.PushMatrix();
            GL.Begin(GL.QUADS);
            if (mode == XasPreviewMode.Rms || mode == XasPreviewMode.RmsAndPeaks)
            {
                ComputeEnvelope(data.Streams[XasPreviewData.Rms], data.FramePeriod, sourceStart, sourceEnd, columns, _low, _high);
                Envelope(rect, columns, RmsColor);
            }
            else if (mode == XasPreviewMode.Bands)
            {
                float laneHeight = rect.height / 3f;
                for (int band = 0; band < 3; band++)
                {
                    // Highs on top, lows at the bottom.
                    var lane = new Rect(rect.x, rect.yMax - laneHeight * (band + 1), rect.width, laneHeight);
                    ComputeEnvelope(data.Streams[XasPreviewData.Lows + band], data.FramePeriod, sourceStart, sourceEnd, columns, _low, _high);
                    Envelope(lane, columns, BandColors[band]);
                }
            }
            if (mode != XasPreviewMode.Rms)
            {
                ComputePeaks(data, asset.PreviewPeakChannels, asset.PreviewMinimumPeakStrength,
                    sourceStart, sourceEnd, columns, _peakHeight, _peakChannel);
                for (int column = 0; column < columns; column++)
                {
                    if (_peakHeight[column] <= 0f)
                        continue;
                    Color color = PeakColors[_peakChannel[column]];
                    if (!eventsEnabled)
                        color.a *= 0.3f;
                    float x = rect.x + column * rect.width / columns;
                    float top = rect.yMax - rect.height * Mathf.Max(0.15f, _peakHeight[column]);
                    Quad(x, top, x + 1.5f, rect.yMax, color);
                }
            }
            GL.End();
            GL.PopMatrix();
        }

        private static void Envelope(Rect rect, int columns, Color color)
        {
            float step = rect.width / columns;
            for (int column = 0; column < columns; column++)
            {
                if (float.IsNaN(_low[column]))
                    continue;
                float x = rect.x + column * step;
                float bottom = rect.yMax - rect.height * _low[column];
                float top = rect.yMax - rect.height * _high[column];
                // Fill from the floor so the envelope reads as a level, with the min..max band brighter.
                Quad(x, bottom, x + step, rect.yMax, new Color(color.r, color.g, color.b, color.a * 0.45f));
                Quad(x, Mathf.Min(top, bottom - 1f), x + step, bottom, color);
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

        private static void EnsureCapacity(int columns)
        {
            if (_low.Length >= columns)
                return;
            _low = new float[columns];
            _high = new float[columns];
            _peakHeight = new float[columns];
            _peakChannel = new byte[columns];
        }
    }
}
