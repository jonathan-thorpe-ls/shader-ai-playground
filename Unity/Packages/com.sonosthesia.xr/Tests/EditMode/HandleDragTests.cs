using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.XR.Tests
{
    /// <summary>The mathematics of a pulled handle. No rig and no toolkit.</summary>
    public sealed class HandleDragTests
    {
        private static readonly Vector3 Hand = new(0.1f, 1.2f, 0.3f), Handle = new(0.12f, 1.19f, 0.33f);

        private static void Near(Vector3 actual, Vector3 expected, string why = "") =>
            Assert.That((actual - expected).magnitude, Is.LessThan(1e-5f), $"{actual:F5} is not {expected:F5} {why}");

        [TestCase(HandleConstraint.Free)]
        [TestCase(HandleConstraint.Plane)]
        [TestCase(HandleConstraint.Axis)]
        public void NothingJumpsAtThePress(HandleConstraint constraint)
        {
            HandleDrag drag = HandleDrag.Press(Hand, Handle, constraint, new Vector3(1f, 2f, 0.5f));
            Near(drag.At(Hand), Handle);
            Near(drag.At(Hand, lift: true), Handle);
        }

        [Test]
        public void AFreeHandleKeepsItsDistanceFromTheHand()
        {
            HandleDrag drag = HandleDrag.Press(Hand, Handle, HandleConstraint.Free, Vector3.zero);
            Vector3 moved = new(0.2f, -0.1f, 0.05f);
            Near(drag.At(Hand + moved), Handle + moved);
        }

        [Test]
        public void AHandleOnAnAxisTakesTheNearestPlaceOnIt()
        {
            Vector3 axis = new Vector3(1f, 0f, 1f).normalized;
            HandleDrag drag = HandleDrag.Press(Hand, Handle, HandleConstraint.Axis, axis * 3f);
            Vector3 across = Vector3.Cross(axis, Vector3.up);
            Near(drag.At(Hand + axis * 0.2f + across * 0.1f + Vector3.up * 0.3f), Handle + axis * 0.2f);
            Near(drag.At(Hand + axis * 0.2f + Vector3.up * 0.3f, lift: true), Handle + axis * 0.2f, "a lift frees a plane, not a line");
        }

        [Test]
        public void AHandleInAPlaneStaysInItUntilItIsLifted()
        {
            HandleDrag drag = HandleDrag.Press(Hand, Handle, HandleConstraint.Plane, Vector3.zero);
            Vector3 moved = new(0.2f, 0.15f, -0.1f);
            Near(drag.At(Hand + moved), Handle + new Vector3(0.2f, 0f, -0.1f), "no axis given is a flat plane");
            Near(drag.At(Hand + moved, lift: true), Handle + moved);
            Near(drag.At(Hand + moved), Handle + new Vector3(0.2f, 0f, -0.1f), "and back in it");
        }

        [Test]
        public void ALongPullThatComesBackDoesNotDrift()
        {
            HandleDrag drag = HandleDrag.Press(Hand, Handle, HandleConstraint.Plane, new Vector3(0.1f, 1f, 0.2f));
            for (int i = 0; i < 5000; i++) drag.At(Hand + new Vector3(Mathf.Sin(i), Mathf.Cos(i * 0.7f), Mathf.Sin(i * 1.3f)));
            Near(drag.At(Hand), Handle);
        }

        [Test]
        public void TheGateLetsThroughWhatMovedEnoughAndNotTooOften()
        {
            PullGate gate = default;
            const float distance = 0.0005f, interval = 1f / 30f;
            Assert.That(gate.Passes(Vector3.zero, 0, distance, interval), Is.True, "the first");
            Assert.That(gate.Passes(Vector3.one, 0.01, distance, interval), Is.False, "too soon");
            Assert.That(gate.Passes(Vector3.right * 0.0004f, 1, distance, interval), Is.False, "too near");
            Assert.That(gate.Passes(Vector3.right * 0.0006f, 1, distance, interval), Is.True);
            int passed = 0;
            for (int i = 1; i <= 90; i++)
                if (gate.Passes(Vector3.right * i * 0.01f, 1 + i / 90.0, distance, interval)) passed++;
            Assert.That(passed, Is.EqualTo(30), "a second of a headset at 90 frames");
            gate.Reset();
            Assert.That(gate.Passes(Vector3.zero, 0, distance, interval), Is.True, "after a reset");
        }
    }
}
