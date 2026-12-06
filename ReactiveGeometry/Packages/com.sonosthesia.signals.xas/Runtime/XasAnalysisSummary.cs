using System;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>What a XAS clip draws in the Timeline and the asset preview.</summary>
    public enum XasPreviewMode
    {
        /// <summary>Nothing is drawn and no preview data is built.</summary>
        Off = 0,
        Rms = 1,
        Peaks = 2,
        RmsAndPeaks = 3,
        /// <summary>Lows, mids and highs as three lanes, with peaks.</summary>
        Bands = 4
    }

    [Flags]
    public enum XasPeakChannelMask
    {
        None = 0,
        Main = 1 << 0,
        Lows = 1 << 1,
        Mids = 1 << 2,
        Highs = 1 << 3,
        All = Main | Lows | Mids | Highs
    }

    /// <summary>Min, max and mean of one continuous stream.</summary>
    [Serializable]
    public struct XasStreamStatistics
    {
        public bool present;
        public float min;
        public float max;
        public float mean;
    }

    /// <summary>Statistics of the peaks of one channel.</summary>
    [Serializable]
    public struct XasPeakStatistics
    {
        public int count;
        public float perSecond;
        public float strengthMin;
        public float strengthMax;
        public float strengthMean;
        public float magnitudeMax;
        public double first;
        public double last;
        public double longestDuration;
    }

    /// <summary>
    /// Summary of a XAS file, computed by an editor scan and serialized on
    /// the <see cref="XasAnalysisAsset"/> so it is available without the file.
    /// </summary>
    [Serializable]
    public sealed class XasAnalysisSummary
    {
        public const int StreamCount = 5;
        public const int ChannelCount = 4;
        public static readonly string[] StreamNames = { "rms", "lows", "mids", "highs", "centroid" };
        public static readonly string[] ChannelNames = { "main", "lows", "mids", "highs" };

        public bool valid;
        public string error;

        // Freshness: the file the summary was computed from.
        public long fileSize;
        public long fileWriteTimeUtcTicks;

        // File details.
        public int formatVersion;
        public int sampleRate;
        public int analysisHop;
        public long ticksPerSecond;
        public double framePeriodSeconds;
        public int frameCount;
        public int continuousChunkCount;
        public int eventChunkCount;
        public double timelineOriginSeconds;
        public double durationSeconds;

        public XasStreamStatistics[] streams = new XasStreamStatistics[StreamCount];
        public XasPeakStatistics[] peaks = new XasPeakStatistics[ChannelCount];

        public int TotalPeakCount
        {
            get
            {
                int total = 0;
                if (peaks != null)
                    foreach (XasPeakStatistics channel in peaks)
                        total += channel.count;
                return total;
            }
        }

        public XasStreamStatistics Stream(int index) =>
            streams != null && (uint)index < (uint)streams.Length ? streams[index] : default;

        public XasPeakStatistics Peaks(int channel) =>
            peaks != null && (uint)channel < (uint)peaks.Length ? peaks[channel] : default;
    }
}
