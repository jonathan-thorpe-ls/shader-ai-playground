using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Min/max pyramid of one stream. Level 0 has one entry per analysis
    /// frame; each level halves the resolution, so a range of any length is
    /// answered from a few entries.
    /// </summary>
    internal sealed class XasMinMaxPyramid
    {
        private readonly float[][] _min;
        private readonly float[][] _max;

        public float Min { get; }
        public float Max { get; }
        public int Length => _min[0].Length;
        public int Levels => _min.Length;
        public bool Present => !float.IsInfinity(Min);

        public XasMinMaxPyramid(float[] values)
        {
            var mins = new List<float[]> { (float[])values.Clone() };
            var maxs = new List<float[]> { (float[])values.Clone() };
            while (mins[^1].Length > 1)
            {
                float[] previousMin = mins[^1], previousMax = maxs[^1];
                int length = (previousMin.Length + 1) / 2;
                var min = new float[length];
                var max = new float[length];
                for (int index = 0; index < length; index++)
                {
                    int a = index * 2, b = Math.Min(a + 1, previousMin.Length - 1);
                    min[index] = MinIgnoringNaN(previousMin[a], previousMin[b]);
                    max[index] = MaxIgnoringNaN(previousMax[a], previousMax[b]);
                }
                mins.Add(min);
                maxs.Add(max);
            }
            _min = mins.ToArray();
            _max = maxs.ToArray();
            float top = _min[^1].Length > 0 ? _min[^1][0] : float.NaN;
            float topMax = _max[^1].Length > 0 ? _max[^1][0] : float.NaN;
            Min = float.IsNaN(top) ? float.PositiveInfinity : top;
            Max = float.IsNaN(topMax) ? float.NegativeInfinity : topMax;
        }

        public long Bytes
        {
            get
            {
                long total = 0;
                foreach (float[] level in _min)
                    total += level.Length * 2L * sizeof(float);
                return total;
            }
        }

        /// <summary>Level whose entries each cover about <paramref name="framesPerEntry"/> frames (never more).</summary>
        public int LevelFor(double framesPerEntry)
        {
            int level = 0;
            while (level + 1 < Levels && (2 << level) <= framesPerEntry)
                level++;
            return level;
        }

        public float[] LevelMin(int level) => _min[level];
        public float[] LevelMax(int level) => _max[level];

        /// <summary>Min and max over frames [from, to). False when the range holds no value.</summary>
        public bool Range(int from, int to, out float min, out float max)
        {
            min = float.PositiveInfinity;
            max = float.NegativeInfinity;
            from = Math.Max(0, from);
            to = Math.Min(Length, to);
            if (to <= from)
                return false;
            int span = to - from;
            int level = 0;
            while ((2 << level) <= span && level + 1 < Levels)
                level++;
            int start = from >> level;
            int end = (to - 1) >> level;
            float[] levelMin = _min[level], levelMax = _max[level];
            for (int index = start; index <= end && index < levelMin.Length; index++)
            {
                min = MinIgnoringNaN(min, levelMin[index]);
                max = MaxIgnoringNaN(max, levelMax[index]);
            }
            return !float.IsInfinity(min) && !float.IsNaN(min);
        }

        private static float MinIgnoringNaN(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : Math.Min(a, b);
        private static float MaxIgnoringNaN(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : Math.Max(a, b);
    }

    /// <summary>Preview data of one XAS file: stream pyramids and the sorted peak list.</summary>
    internal sealed class XasPreviewData
    {
        public const int Rms = 0, Lows = 1, Mids = 2, Highs = 3;

        public double FramePeriod;
        public double Duration;
        public XasMinMaxPyramid[] Streams;
        public double[] PeakTimes;
        public float[] PeakStrengths;
        public byte[] PeakChannels;
        public float[] ChannelMaxStrength;

        public long Bytes
        {
            get
            {
                long total = 0;
                foreach (XasMinMaxPyramid stream in Streams)
                    total += stream.Bytes;
                return total + PeakTimes.Length * (sizeof(double) + sizeof(float) + 1L);
            }
        }

        public static XasPreviewData From(XasFileContents contents)
        {
            var data = new XasPreviewData
            {
                FramePeriod = contents.FramePeriod,
                Duration = contents.Duration,
                Streams = new XasMinMaxPyramid[4],
                PeakTimes = new double[contents.Peaks.Length],
                PeakStrengths = new float[contents.Peaks.Length],
                PeakChannels = new byte[contents.Peaks.Length],
                ChannelMaxStrength = new float[XasAnalysisSummary.ChannelCount]
            };
            for (int stream = 0; stream < data.Streams.Length; stream++)
                data.Streams[stream] = new XasMinMaxPyramid(contents.Streams[stream]);
            for (int index = 0; index < contents.Peaks.Length; index++)
            {
                XasPeakEvent peak = contents.Peaks[index];
                data.PeakTimes[index] = peak.StartSeconds;
                data.PeakStrengths[index] = peak.Strength;
                data.PeakChannels[index] = (byte)peak.Channel;
                if ((int)peak.Channel < data.ChannelMaxStrength.Length)
                    data.ChannelMaxStrength[(int)peak.Channel] = Math.Max(data.ChannelMaxStrength[(int)peak.Channel], peak.Strength);
            }
            return data;
        }

        /// <summary>First peak index at or after <paramref name="time"/>.</summary>
        public int FirstPeakAtOrAfter(double time)
        {
            int low = 0, high = PeakTimes.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (PeakTimes[middle] < time)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }

    /// <summary>
    /// Editor-only, in-memory cache of preview data, keyed by file path, size
    /// and write time. Built on first use when a preview is drawn; never
    /// touched when the asset's preview mode is Off. Least-recently-used
    /// entries are evicted above <see cref="MemoryBudgetBytes"/>.
    /// </summary>
    internal static class XasPreviewCache
    {
        public const long MemoryBudgetBytes = 32L * 1024 * 1024;

        private sealed class Entry
        {
            public XasPreviewData Data;
            public string Error;
            public long LastUsed;
        }

        private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal);
        private static long _clock;

        public static int Count => Entries.Count;

        public static long Bytes
        {
            get
            {
                long total = 0;
                foreach (Entry entry in Entries.Values)
                    total += entry.Data?.Bytes ?? 0;
                return total;
            }
        }

        /// <summary>Preview data for the asset's file, building it if needed; null with an error when unavailable.</summary>
        public static XasPreviewData Get(XasAnalysisAsset asset, out string error)
        {
            error = null;
            if (asset == null || !asset.IsValid())
            {
                error = "Invalid XAS path.";
                return null;
            }
            string path = asset.ResolvePath();
            if (!File.Exists(path))
            {
                error = "XAS file missing.";
                return null;
            }
            var info = new FileInfo(path);
            string key = $"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            if (!Entries.TryGetValue(key, out Entry entry))
            {
                entry = new Entry();
                try
                {
                    entry.Data = XasPreviewData.From(XasFileContents.Read(path));
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException
                                                      or InvalidOperationException or NotSupportedException)
                {
                    entry.Error = exception.Message;
                }
                Entries[key] = entry;
                Evict(key);
            }
            entry.LastUsed = ++_clock;
            error = entry.Error;
            return entry.Data;
        }

        public static void Invalidate(XasAnalysisAsset asset)
        {
            if (asset == null || !asset.IsValid())
                return;
            string prefix = asset.ResolvePath() + "|";
            var stale = new List<string>();
            foreach (string key in Entries.Keys)
            {
                if (key.StartsWith(prefix, StringComparison.Ordinal))
                    stale.Add(key);
            }
            foreach (string key in stale)
                Entries.Remove(key);
        }

        public static void Clear() => Entries.Clear();

        private static void Evict(string keep)
        {
            while (Bytes > MemoryBudgetBytes && Entries.Count > 1)
            {
                string oldest = null;
                long oldestUse = long.MaxValue;
                foreach (KeyValuePair<string, Entry> pair in Entries)
                {
                    if (pair.Key != keep && pair.Value.LastUsed < oldestUse)
                    {
                        oldest = pair.Key;
                        oldestUse = pair.Value.LastUsed;
                    }
                }
                if (oldest == null)
                    return;
                Entries.Remove(oldest);
            }
        }
    }
}
