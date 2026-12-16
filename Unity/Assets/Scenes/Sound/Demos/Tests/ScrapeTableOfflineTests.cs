// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M15).

using NUnit.Framework;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>The ScrapeTable scene's mapping and the arithmetic of its strike times (phase 4, M15), offline.</summary>
    public class ScrapeTableOfflineTests
    {
        [Test, Category("P4M15")]
        public void PointerMappingGivesPositionSpeedAndPressure()
        {
            ScrapeTableMapping m = ScrapeTableMapping.Default;
            ScrapeContact c = m.Pointer(0.25f, 0f, 0f);
            Assert.That(c.position, Is.EqualTo(0.25f));
            Assert.That(c.speed, Is.EqualTo(0f));
            Assert.That(c.pressure, Is.EqualTo(1f), "on the centre line: full pressure");
            Assert.That(m.Pointer(0.25f, 1f, 0f).pressure, Is.EqualTo(0.3f).Within(1e-6f), "at the edge");
            Assert.That(m.Pointer(0.25f, -0.5f, 0f).pressure, Is.EqualTo(0.65f).Within(1e-6f), "half way, either side");
            Assert.That(m.Pointer(0.25f, 0f, 0.4f).speed, Is.EqualTo(0.5f).Within(1e-6f), "0.4 m/s is half of 0.8");
            Assert.That(m.Pointer(0.25f, 0f, 3f).speed, Is.EqualTo(1f));
            Assert.That(m.Pointer(-0.1f, 0f, 0f).position, Is.EqualTo(0f), "clamped to the bar");
            Assert.That(m.Pointer(1.2f, 0f, 0f).position, Is.EqualTo(1f));
        }

        [Test, Category("P4M15")]
        public void StrikeStrengthFollowsTheImpulseAboveAThreshold()
        {
            ScrapeTableMapping m = ScrapeTableMapping.Default;
            Assert.That(m.StrikeStrength(0.001f), Is.EqualTo(0f), "a marble settling makes no strike");
            Assert.That(m.StrikeStrength(0.02f), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(m.StrikeStrength(0.04f), Is.EqualTo(1f));
            Assert.That(m.StrikeStrength(1f), Is.EqualTo(1f));
        }

        [Test, Category("P4M15")]
        public void SlideMappingGivesSpeedFromTheTangentAndPressureFromTheLoad()
        {
            ScrapeTableMapping m = ScrapeTableMapping.Default;
            float weight = 0.01f * 9.81f;
            ScrapeContact resting = m.Slide(0.6f, 0f, weight, weight);
            Assert.That(resting.speed, Is.EqualTo(0f), "a marble at rest is silent");
            Assert.That(resting.pressure, Is.EqualTo(1f), "its weight is full pressure");
            Assert.That(m.Slide(0.6f, 0.075f, weight * 0.5f, weight).speed, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(m.Slide(0.6f, 0.25f, weight * 0.5f, weight).pressure, Is.EqualTo(0.65f).Within(1e-6f));
            Assert.That(m.Slide(0.6f, 0.25f, 0f, weight).pressure, Is.EqualTo(0.3f).Within(1e-6f), "unloaded");
        }

        /// <summary>
        /// Two physics steps of one rendered frame, sent as offsets from the previous frame's time,
        /// land the steps' spacing apart in samples, within one sample; offsets from the end of the
        /// frame would be clamped by <c>FrameAfter</c> at half the lead, and lose it.
        /// </summary>
        [Test, Category("P4M15")]
        public void StepOffsetsFromTheFramesStartKeepTheirSpacing()
        {
            const int rate = 48000, lead = 1056;
            const long stream = 1_000_000;
            double previous = 10.0, now = 10.0 + 1.0 / 30.0;
            double step1 = 10.008, step2 = 10.028;
            long f1 = SynthGeneratorBase.FrameAfter(stream, step1 - previous, rate, lead);
            long f2 = SynthGeneratorBase.FrameAfter(stream, step2 - previous, rate, lead);
            Assert.That(f2 - f1, Is.EqualTo((step2 - step1) * rate).Within(1.0), "from the frame's start");
            Assert.That(f1, Is.GreaterThan(stream), "in the future of the stream frame");
            long e1 = SynthGeneratorBase.FrameAfter(stream, step1 - now, rate, lead);
            long e2 = SynthGeneratorBase.FrameAfter(stream, step2 - now, rate, lead);
            Assert.That(e2 - e1, Is.Not.EqualTo((long)((step2 - step1) * rate)), "from the frame's end: clamped, the spacing lost");
        }
    }
}
