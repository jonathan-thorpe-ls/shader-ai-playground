using System.IO;
using NUnit.Framework;
using Sonosthesia.Signals.Xas.Editor;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>Phase 6: analysis summary against the Phase 4 fixture, and the preview data and column mapping.</summary>
    public sealed class XasSummaryAndPreviewTests
    {
        private const string FixtureRelativePath = "ControlSignalsPhase4/PulseEnvelopes.xas";
        private XasAnalysisAsset _asset;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<XasAnalysisAsset>();
            _asset.Configure(FixtureRelativePath, "Fixture", 0);
            if (!File.Exists(_asset.ResolvePath()))
                Assert.Ignore("Phase 4 fixture missing; run the Phase 4 demo builder.");
        }

        [TearDown]
        public void TearDown()
        {
            XasPreviewCache.Clear();
            Object.DestroyImmediate(_asset);
        }

        [Test]
        public void Summary_MatchesTheFixture()
        {
            XasAnalysisSummary summary = XasAnalysisScanner.Scan(_asset);

            Assert.That(summary.valid, Is.True, summary.error);
            Assert.That(_asset.DurationSeconds, Is.EqualTo(8).Within(1e-4), "duration read from the file");
            Assert.That(summary.sampleRate, Is.EqualTo(48000));
            Assert.That(summary.analysisHop, Is.EqualTo(512));
            Assert.That(summary.frameCount, Is.EqualTo(751), "8 s / (512 / 48000) + 1");
            Assert.That(summary.continuousChunkCount, Is.EqualTo(1));
            Assert.That(summary.eventChunkCount, Is.EqualTo(1));

            XasStreamStatistics rms = summary.Stream(0);
            Assert.That(rms.present, Is.True);
            Assert.That(rms.min, Is.EqualTo(-45f).Within(0.05f));
            Assert.That(rms.max, Is.EqualTo(-20f).Within(0.05f));
            Assert.That(rms.mean, Is.EqualTo(-32.5f).Within(0.1f));
            Assert.That(summary.Stream(2).min, Is.EqualTo(-45f), "mids are constant");
            Assert.That(summary.Stream(2).max, Is.EqualTo(-45f));
            Assert.That(summary.Stream(4).mean, Is.EqualTo(1500f), "centroid");

            XasPeakStatistics main = summary.Peaks(0);
            Assert.That(main.count, Is.EqualTo(12));
            Assert.That(main.perSecond, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(main.strengthMin, Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That(main.strengthMax, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(main.magnitudeMax, Is.EqualTo(1.8f).Within(1e-4f));
            Assert.That(main.first, Is.EqualTo(0).Within(1e-4));
            Assert.That(main.last, Is.EqualTo(7.25).Within(1e-4));
            Assert.That(main.longestDuration, Is.EqualTo(0.4).Within(1e-4));
            Assert.That(summary.Peaks(1).count, Is.Zero);
            Assert.That(summary.TotalPeakCount, Is.EqualTo(12));
        }

        [Test]
        public void Staleness_FollowsTheFileStamp()
        {
            Assert.That(XasAnalysisScanner.IsStale(_asset), Is.True, "never scanned");
            XasAnalysisScanner.Scan(_asset);
            Assert.That(XasAnalysisScanner.IsStale(_asset), Is.False);
            _asset.Summary.fileWriteTimeUtcTicks--;
            Assert.That(XasAnalysisScanner.IsStale(_asset), Is.True, "file changed since the scan");
        }

        [Test]
        public void Pyramid_RangeMatchesBruteForce()
        {
            var values = new float[1000];
            for (int index = 0; index < values.Length; index++)
                values[index] = Mathf.Sin(index * 0.37f) * index;
            var pyramid = new XasMinMaxPyramid(values);

            foreach ((int from, int to) in new[] { (0, 1), (3, 4), (10, 90), (0, 1000), (511, 513), (999, 1000) })
            {
                float expectedMin = float.MaxValue, expectedMax = float.MinValue;
                for (int index = from; index < to; index++)
                {
                    expectedMin = Mathf.Min(expectedMin, values[index]);
                    expectedMax = Mathf.Max(expectedMax, values[index]);
                }
                Assert.That(pyramid.Range(from, to, out float min, out float max), Is.True);
                // Coarser levels may widen the range by up to one level's block; never narrow it.
                Assert.That(min, Is.LessThanOrEqualTo(expectedMin), $"[{from},{to})");
                Assert.That(max, Is.GreaterThanOrEqualTo(expectedMax), $"[{from},{to})");
            }
            Assert.That(pyramid.Range(0, 1, out float first, out _), Is.True);
            Assert.That(first, Is.EqualTo(values[0]));
            Assert.That(pyramid.Min, Is.EqualTo(Mathf.Min(values)));
            Assert.That(pyramid.Max, Is.EqualTo(Mathf.Max(values)));
        }

        [Test]
        public void Envelope_MapsSourceTimeWithTrimAndSpeed()
        {
            XasPreviewData data = XasPreviewCache.Get(_asset, out string error);
            Assert.That(data, Is.Not.Null, error);
            const int columns = 100;
            var low = new float[columns];
            var high = new float[columns];

            // RMS = -32.5 + 12.5 sin(2πt/4): maximum at t = 1, minimum at t = 3.
            XasPreviewRenderer.ComputeEnvelope(data.Streams[XasPreviewData.Rms], data.FramePeriod, 0.5, 1.5, columns, low, high);
            Assert.That(high[columns / 2], Is.EqualTo(1f).Within(0.01f), "peak of the sine in the middle of [0.5, 1.5]");
            XasPreviewRenderer.ComputeEnvelope(data.Streams[XasPreviewData.Rms], data.FramePeriod, 2.5, 3.5, columns, low, high);
            Assert.That(low[columns / 2], Is.EqualTo(0f).Within(0.01f), "trough at t = 3");

            // Beyond the file: no data.
            XasPreviewRenderer.ComputeEnvelope(data.Streams[XasPreviewData.Rms], data.FramePeriod, 9, 10, columns, low, high);
            Assert.That(float.IsNaN(low[0]), Is.True);
        }

        [Test]
        public void Peaks_OnePerColumnKeepsTheStrongest()
        {
            XasPreviewData data = XasPreviewCache.Get(_asset, out _);
            var height = new float[8];
            var channel = new byte[8];

            // Whole file in 8 columns of 1 s: peaks at 3.30 (0.65), 3.45 (0.70), 3.60 (0.90) share column 3.
            int drawn = XasPreviewRenderer.ComputePeaks(data, XasPeakChannelMask.Main, 0f, 0, 8, 8, height, channel);
            Assert.That(height[3], Is.EqualTo(0.9f).Within(1e-4f));
            Assert.That(height[4], Is.Zero, "no peak in [4, 5)");
            Assert.That(drawn, Is.EqualTo(7), "columns 0, 1, 2, 3, 5, 6, 7");

            drawn = XasPreviewRenderer.ComputePeaks(data, XasPeakChannelMask.Main, 0.8f, 0, 8, 8, height, channel);
            Assert.That(drawn, Is.EqualTo(4), "1.0 (0.5 s), 0.8 (2.5 s), 0.9 (3.6 s) and 1.0 (5 s) reach 0.8");

            drawn = XasPreviewRenderer.ComputePeaks(data, XasPeakChannelMask.Lows, 0f, 0, 8, 8, height, channel);
            Assert.That(drawn, Is.Zero, "the fixture has main-channel peaks only");
        }

        [Test]
        public void PreviewOff_BuildsNoData()
        {
            _asset.ConfigurePreview(XasPreviewMode.Off, XasPeakChannelMask.Main);
            XasPreviewCache.Clear();
            XasAnalysisScanner.Scan(_asset);
            Assert.That(XasPreviewCache.Count, Is.Zero, "scanning does not fill the preview cache");
        }
    }
}
