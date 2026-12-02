using System.IO;
using NUnit.Framework;
using Sonosthesia.Xas;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Tests
{
    public sealed class PulseEnvelopeXasFixtureTests
    {
        [Test]
        public void GeneratedFixture_ContainsExpectedPulseSequence()
        {
            string path = Path.Combine(
                Application.streamingAssetsPath,
                "ControlSignalsPhase4/PulseEnvelopes.xas");
            using var reader = new XasReader(path);
            var events = new XasPeakEvent[16];

            int count = reader.GetEventsOverlapping(0, 8, events);

            Assert.That(reader.DurationSeconds, Is.EqualTo(8).Within(0.0001));
            Assert.That(reader.ContinuousChunkCount, Is.EqualTo(1));
            Assert.That(reader.EventChunkCount, Is.EqualTo(1));
            Assert.That(count, Is.EqualTo(11));
            Assert.That(events[0].StartSeconds, Is.EqualTo(0.5).Within(0.0001));
            Assert.That(events[0].Strength, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(events[2].Magnitude, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(events[5].StartSeconds, Is.EqualTo(3.45).Within(0.0001));
            Assert.That(events[10].StartSeconds, Is.EqualTo(7.25).Within(0.0001));
        }

        [Test]
        public void GeneratedFixture_ZeroDurationPulseRetainsTriggerStrength()
        {
            string relativePath =
                "ControlSignalsPhase4/PulseEnvelopes.xas";
            var asset = ScriptableObject.CreateInstance<XasAnalysisAsset>();
            asset.Configure(relativePath, "Pulse Fixture", 8);
            using var provider = new XasControlSignalProvider(asset);
            var continuous = new float[XasControlSignalProfile.ContinuousCount];
            var available = new byte[XasControlSignalProfile.ContinuousCount];
            var strengths = new float[XasControlSignalProfile.PulseCount];
            var magnitudes = new float[XasControlSignalProfile.PulseCount];
            var started = new byte[XasControlSignalProfile.PulseCount];

            bool sampled = provider.TrySample(
                0.52,
                0.49,
                true,
                continuous,
                available,
                strengths,
                magnitudes,
                started);

            Assert.That(sampled, Is.True);
            Assert.That(started[0], Is.EqualTo(1));
            Assert.That(strengths[0], Is.EqualTo(1f).Within(0.0001f));
            Assert.That(magnitudes[0], Is.EqualTo(1f).Within(0.0001f));
        }
    }
}
