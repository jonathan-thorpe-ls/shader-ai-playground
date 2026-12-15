using System;
using System.IO;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>Everything read from a XAS file in one pass: continuous frames and peaks.</summary>
    internal sealed class XasFileContents
    {
        public int FormatVersion;
        public long TicksPerSecond;
        public double FramePeriod;
        public double FrameStart;
        public double Duration;
        public int ContinuousChunkCount;
        public int EventChunkCount;
        public XasDescriptor Descriptor;
        /// <summary>Per stream (rms, lows, mids, highs, centroid), one value per frame; NaN where the file has no frame.</summary>
        public float[][] Streams;
        public XasPeakEvent[] Peaks;

        public int FrameCount => Streams == null ? 0 : Streams[0].Length;

        public static XasFileContents Read(string path)
        {
            using var reader = new XasReader(path);
            var contents = new XasFileContents
            {
                FormatVersion = reader.Version,
                TicksPerSecond = reader.TicksPerSecond,
                FramePeriod = reader.TicksPerSecond == 0 ? 0 : (double)reader.PeriodTicks / reader.TicksPerSecond,
                Duration = reader.DurationSeconds,
                ContinuousChunkCount = reader.ContinuousChunkCount,
                EventChunkCount = reader.EventChunkCount,
                Descriptor = reader.Descriptor
            };

            int frames = contents.FramePeriod > 0 && reader.ContinuousChunkCount > 0
                ? (int)Math.Floor(contents.Duration / contents.FramePeriod + 1e-6) + 1
                : 0;
            contents.Streams = new float[XasAnalysisSummary.StreamCount][];
            for (int stream = 0; stream < contents.Streams.Length; stream++)
                contents.Streams[stream] = new float[frames];
            for (int index = 0; index < frames; index++)
            {
                double time = index * contents.FramePeriod;
                if (reader.TryEvaluateContinuous(time, out XasContinuousFrame frame))
                {
                    contents.Streams[0][index] = frame.Rms;
                    contents.Streams[1][index] = frame.Lows;
                    contents.Streams[2][index] = frame.Mids;
                    contents.Streams[3][index] = frame.Highs;
                    contents.Streams[4][index] = frame.Centroid;
                }
                else
                {
                    for (int stream = 0; stream < contents.Streams.Length; stream++)
                        contents.Streams[stream][index] = float.NaN;
                }
            }

            double end = contents.Duration + 1.0;
            int peakCount = reader.GetEventCountOverlapping(0, end);
            contents.Peaks = new XasPeakEvent[peakCount];
            if (peakCount > 0)
                peakCount = reader.GetEventsOverlapping(0, end, contents.Peaks);
            if (peakCount != contents.Peaks.Length)
                Array.Resize(ref contents.Peaks, peakCount);
            Array.Sort(contents.Peaks, (a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
            return contents;
        }
    }

    /// <summary>Computes and stores <see cref="XasAnalysisSummary"/> on analysis assets.</summary>
    public static class XasAnalysisScanner
    {
        /// <summary>True when the summary is missing or was computed from a different file version.</summary>
        public static bool IsStale(XasAnalysisAsset asset)
        {
            if (asset == null || !asset.IsValid())
                return false;
            string path = asset.ResolvePath();
            if (!File.Exists(path))
                return false;
            XasAnalysisSummary summary = asset.Summary;
            if (summary == null || !summary.valid)
                return true;
            var info = new FileInfo(path);
            return info.Length != summary.fileSize || info.LastWriteTimeUtc.Ticks != summary.fileWriteTimeUtcTicks;
        }

        /// <summary>Scans the asset's file, stores the summary and the file's duration, and marks the asset dirty.</summary>
        public static XasAnalysisSummary Scan(XasAnalysisAsset asset)
        {
            XasAnalysisSummary summary = Compute(asset);
            Undo.RecordObject(asset, "Scan XAS Analysis");
            asset.SetSummary(summary);
            EditorUtility.SetDirty(asset);
            XasPreviewCache.Invalidate(asset);
            return summary;
        }

        /// <summary>Scans the asset's file without changing the asset.</summary>
        public static XasAnalysisSummary Compute(XasAnalysisAsset asset)
        {
            var summary = new XasAnalysisSummary();
            if (asset == null || !asset.IsValid())
            {
                summary.error = "Invalid StreamingAssets relative path.";
                return summary;
            }
            string path = asset.ResolvePath();
            if (!File.Exists(path))
            {
                summary.error = $"Missing file: {path}";
                return summary;
            }
            try
            {
                var info = new FileInfo(path);
                XasFileContents contents = XasFileContents.Read(path);
                Fill(summary, contents);
                summary.fileSize = info.Length;
                summary.fileWriteTimeUtcTicks = info.LastWriteTimeUtc.Ticks;
                summary.valid = true;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException
                                                  or InvalidOperationException or NotSupportedException)
            {
                summary.error = exception.Message;
            }
            return summary;
        }

        internal static void Fill(XasAnalysisSummary summary, XasFileContents contents)
        {
            summary.formatVersion = contents.FormatVersion;
            summary.ticksPerSecond = contents.TicksPerSecond;
            summary.framePeriodSeconds = contents.FramePeriod;
            summary.durationSeconds = contents.Duration;
            summary.continuousChunkCount = contents.ContinuousChunkCount;
            summary.eventChunkCount = contents.EventChunkCount;
            if (contents.Descriptor != null)
            {
                summary.sampleRate = contents.Descriptor.sampleRate;
                summary.analysisHop = contents.Descriptor.analysisHop;
                summary.timelineOriginSeconds = contents.Descriptor.timelineOriginSeconds;
            }

            int frames = 0;
            summary.streams = new XasStreamStatistics[XasAnalysisSummary.StreamCount];
            for (int stream = 0; stream < summary.streams.Length; stream++)
            {
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                double sum = 0;
                int count = 0;
                foreach (float value in contents.Streams[stream])
                {
                    if (float.IsNaN(value))
                        continue;
                    min = Math.Min(min, value);
                    max = Math.Max(max, value);
                    sum += value;
                    count++;
                }
                frames = Math.Max(frames, count);
                summary.streams[stream] = count == 0
                    ? default
                    : new XasStreamStatistics { present = true, min = min, max = max, mean = (float)(sum / count) };
            }
            summary.frameCount = frames;

            summary.peaks = new XasPeakStatistics[XasAnalysisSummary.ChannelCount];
            var strengthSums = new double[XasAnalysisSummary.ChannelCount];
            for (int channel = 0; channel < summary.peaks.Length; channel++)
            {
                summary.peaks[channel].strengthMin = float.PositiveInfinity;
                summary.peaks[channel].strengthMax = float.NegativeInfinity;
                summary.peaks[channel].magnitudeMax = float.NegativeInfinity;
                summary.peaks[channel].first = double.PositiveInfinity;
                summary.peaks[channel].last = double.NegativeInfinity;
            }
            foreach (XasPeakEvent peak in contents.Peaks)
            {
                int channel = (int)peak.Channel;
                if ((uint)channel >= (uint)summary.peaks.Length)
                    continue;
                ref XasPeakStatistics stats = ref summary.peaks[channel];
                stats.count++;
                stats.strengthMin = Math.Min(stats.strengthMin, peak.Strength);
                stats.strengthMax = Math.Max(stats.strengthMax, peak.Strength);
                stats.magnitudeMax = Math.Max(stats.magnitudeMax, peak.Magnitude);
                stats.first = Math.Min(stats.first, peak.StartSeconds);
                stats.last = Math.Max(stats.last, peak.StartSeconds);
                stats.longestDuration = Math.Max(stats.longestDuration, peak.DurationSeconds);
                strengthSums[channel] += peak.Strength;
            }
            for (int channel = 0; channel < summary.peaks.Length; channel++)
            {
                ref XasPeakStatistics stats = ref summary.peaks[channel];
                if (stats.count == 0)
                {
                    stats = default;
                    continue;
                }
                stats.strengthMean = (float)(strengthSums[channel] / stats.count);
                stats.perSecond = contents.Duration > 0 ? (float)(stats.count / contents.Duration) : 0f;
            }
        }

        /// <summary>
        /// Creates an analysis asset in Assets/ for a .xas file under StreamingAssets
        /// (Unity assets do not belong in StreamingAssets), scans it and selects it.
        /// </summary>
        [MenuItem("Assets/Create/Sonosthesia/XAS Analysis Asset From File", false, 0)]
        private static void CreateFromSelectedFile()
        {
            string filePath = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!TryGetRelativePath(filePath, out string relative))
                return;
            var asset = ScriptableObject.CreateInstance<XasAnalysisAsset>();
            asset.Configure(relative, Path.GetFileNameWithoutExtension(filePath), 0);
            string folder = "Assets";
            string target = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Path.GetFileNameWithoutExtension(filePath)} Analysis.asset");
            AssetDatabase.CreateAsset(asset, target);
            Scan(asset);
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
        }

        [MenuItem("Assets/Create/Sonosthesia/XAS Analysis Asset From File", true)]
        private static bool CanCreateFromSelectedFile() =>
            TryGetRelativePath(AssetDatabase.GetAssetPath(Selection.activeObject), out _);

        /// <summary>The StreamingAssets-relative path of a project .xas file, if it is under StreamingAssets.</summary>
        public static bool TryGetRelativePath(string assetPath, out string relative)
        {
            const string root = "Assets/StreamingAssets/";
            relative = null;
            if (string.IsNullOrEmpty(assetPath)
                || !assetPath.StartsWith(root, StringComparison.Ordinal)
                || !assetPath.EndsWith(".xas", StringComparison.OrdinalIgnoreCase))
                return false;
            relative = assetPath.Substring(root.Length);
            return true;
        }
    }
}
