using System.IO;
using NUnit.Framework;
using Sonosthesia.Xas;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Tests
{
    public sealed class PulseEnvelopeXasFixtureTests
    {
        private static string FixturePath => Path.Combine(
            Application.streamingAssetsPath,
            "ControlSignalsPhase4/PulseEnvelopes.xas");

        [Test]
        public void GeneratedFixture_ContainsExpectedPulseSequence()
        {
            using var reader = new XasReader(FixturePath);
            var events = new XasPeakEvent[16];

            int count = reader.GetEventsOverlapping(0, 8, events);

            Assert.That(reader.DurationSeconds, Is.EqualTo(8).Within(0.0001));
            Assert.That(reader.ContinuousChunkCount, Is.EqualTo(1));
            Assert.That(reader.EventChunkCount, Is.EqualTo(1));
            Assert.That(count, Is.EqualTo(12));
            Assert.That(events[0].StartSeconds, Is.EqualTo(0).Within(0.0001));
            Assert.That(events[1].StartSeconds, Is.EqualTo(0.5).Within(0.0001));
            Assert.That(events[1].Strength, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(events[3].Magnitude, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(events[3].DurationSeconds, Is.EqualTo(0.4).Within(0.0001));
            Assert.That(events[4].StartSeconds, Is.EqualTo(2.7).Within(0.0001));
            Assert.That(
                events[4].StartSeconds,
                Is.LessThan(events[3].StartSeconds + events[3].DurationSeconds));
            Assert.That(events[6].StartSeconds, Is.EqualTo(3.45).Within(0.0001));
            Assert.That(events[11].StartSeconds, Is.EqualTo(7.25).Within(0.0001));
        }

        [Test]
        public void GeneratedFixture_RmsLaneCrossesThreshold()
        {
            using var reader = new XasReader(FixturePath);

            Assert.That(reader.TryEvaluateContinuous(1.0, out XasContinuousFrame high), Is.True);
            Assert.That(reader.TryEvaluateContinuous(3.0, out XasContinuousFrame low), Is.True);

            Assert.That(high.Rms, Is.EqualTo(-20f).Within(0.1f));
            Assert.That(low.Rms, Is.EqualTo(-45f).Within(0.1f));
        }
    }
}
