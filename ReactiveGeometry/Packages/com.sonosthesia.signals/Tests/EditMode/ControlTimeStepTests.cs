using NUnit.Framework;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlTimeStepTests
    {
        [TestCase(ControlPlaybackDirection.Forward, 0.1, ControlDiscontinuity.None, 0.1f, false)]
        [TestCase(ControlPlaybackDirection.Reverse, -0.1, ControlDiscontinuity.None, 0f, false)]
        [TestCase(ControlPlaybackDirection.Stationary, 0.0, ControlDiscontinuity.None, 0f, false)]
        [TestCase(ControlPlaybackDirection.Forward, 0.1, ControlDiscontinuity.Seek, 0f, true)]
        [TestCase(ControlPlaybackDirection.Forward, 0.1, ControlDiscontinuity.Initial, 0f, true)]
        [TestCase(ControlPlaybackDirection.Forward, 0.1, ControlDiscontinuity.ClockChange, 0f, true)]
        public void From_FollowsTable(
            ControlPlaybackDirection direction,
            double delta,
            ControlDiscontinuity discontinuity,
            float integrate,
            bool reset)
        {
            var header = new ControlFrameHeader(1.0, delta, direction, discontinuity);

            ControlTimeStep step = ControlTimeStep.From(header);

            Assert.That(step.Integrate, Is.EqualTo(integrate).Within(1e-6f));
            Assert.That(step.Reset, Is.EqualTo(reset));
            Assert.That(step.Reason, Is.EqualTo(discontinuity));
        }

        [Test]
        public void Tracker_ReportsInitialSeekAndDirectionChange()
        {
            var tracker = new ControlPlaybackTracker();
            const double dt = 1.0 / 60.0;

            Assert.That(tracker.Advance(0, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.Initial));
            Assert.That(tracker.Advance(dt, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.None));
            Assert.That(tracker.Advance(2 * dt, dt).Direction, Is.EqualTo(ControlPlaybackDirection.Forward));
            Assert.That(tracker.Advance(5, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.Seek));
            Assert.That(tracker.Advance(5 + dt, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.None));
            Assert.That(tracker.Advance(5, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.DirectionChange));
            Assert.That(tracker.Advance(5, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.None), "pausing is not a discontinuity");

            tracker.Invalidate(ControlDiscontinuity.GraphChange);
            Assert.That(tracker.Advance(5, dt).Discontinuity, Is.EqualTo(ControlDiscontinuity.GraphChange));
        }
    }
}
