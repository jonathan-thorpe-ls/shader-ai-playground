// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M9: the pad control's checks).

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The touch pad's model, and the element driven by touches through a panel (phase 4, M9).</summary>
    public class TouchPadTests
    {
        static TouchPadModel Model() => new TouchPadModel { Width = 400f, Height = 200f };

        [Test, Category("P4M9")]
        public void PositionsAreZeroToOneAtTheCornersAndTheCentreWithYUpwards()
        {
            TouchPadModel m = Model();
            Assert.That(m.Press(1, new Vector2(0f, 200f), 0).position, Is.EqualTo(new Vector2(0f, 0f)), "bottom left");
            Assert.That(m.Press(2, new Vector2(400f, 0f), 0).position, Is.EqualTo(new Vector2(1f, 1f)), "top right");
            Assert.That(m.Press(3, new Vector2(0f, 0f), 0).position, Is.EqualTo(new Vector2(0f, 1f)), "top left");
            Assert.That(m.Press(4, new Vector2(400f, 200f), 0).position, Is.EqualTo(new Vector2(1f, 0f)), "bottom right");
            Assert.That(m.Press(5, new Vector2(200f, 100f), 0).position, Is.EqualTo(new Vector2(0.5f, 0.5f)), "centre");
            Assert.That(m.Local(new Vector2(0.25f, 0.75f)), Is.EqualTo(new Vector2(100f, 50f)), "back to local");
        }

        [Test, Category("P4M9")]
        public void SpeedIsInPadWidthsPerSecondSmoothedOverFiftyMilliseconds()
        {
            TouchPadModel m = Model();
            m.Press(1, new Vector2(0f, 100f), 0);
            // 0.5 pad widths per second to the right, a move every 10 ms for one second.
            for (int i = 1; i <= 100; i++) m.Move(1, new Vector2(2f * i, 100f), i * 0.01);
            Assert.That(m.Find(1).speed, Is.EqualTo(0.5f).Within(0.005f), "steady horizontal speed");

            // Upwards: y is in pad widths too (the pad is half as high as it is wide).
            m.Press(2, new Vector2(200f, 200f), 0);
            for (int i = 1; i <= 100; i++) m.Move(2, new Vector2(200f, 200f - 2f * i), i * 0.01);
            Assert.That(m.Find(2).speed, Is.EqualTo(0.5f).Within(0.005f), "steady vertical speed, in widths");

            // One step after rest: the smoothing keeps 1 - exp(-10 / 50) of it.
            m.Press(3, new Vector2(100f, 100f), 0);
            m.Move(3, new Vector2(104f, 100f), 0.01);
            float expected = 1f * (1f - Mathf.Exp(-0.2f));
            Assert.That(m.Find(3).speed, Is.EqualTo(expected).Within(1e-4f), "first step smoothed");

            // Held still, the speed falls: after 0.25 s of flushes it is under 1 % of what it was.
            for (int f = 1; f <= 15; f++) m.Flush(1.0 + f / 60.0);
            Assert.That(m.Find(1).speed, Is.LessThan(0.005f), "still touch slows down");
        }

        [Test, Category("P4M9")]
        public void TenTouchesAreTrackedAndAnEleventhIgnored()
        {
            TouchPadModel m = Model();
            var started = new List<int>();
            m.started += t => started.Add(t.pointerId);
            for (int i = 0; i < 10; i++) Assert.That(m.Press(i, new Vector2(30f * i, 50f), 0), Is.Not.Null, $"touch {i}");
            Assert.That(m.Press(10, new Vector2(10f, 10f), 0), Is.Null, "the eleventh");
            Assert.That(m.Press(3, new Vector2(10f, 10f), 0), Is.Null, "a pointer that already has a touch");
            Assert.That(m.Touches.Count, Is.EqualTo(TouchPadModel.MaxTouches));
            Assert.That(started, Is.EqualTo(Enumerable.Range(0, 10)));
            Assert.That(m.Move(10, new Vector2(20f, 20f), 0.1), Is.Null, "the ignored pointer has no touch");
            m.Release(4, 0.2);
            Assert.That(m.Press(10, new Vector2(10f, 10f), 0.3), Is.Not.Null, "room again after a release");
        }

        [Test, Category("P4M9")]
        public void ATouchThatLeavesThePadLastsUntilItLiftsHeldAtTheEdge()
        {
            TouchPadModel m = Model();
            var ended = new List<int>();
            m.ended += t => ended.Add(t.pointerId);
            m.Press(7, new Vector2(390f, 100f), 0);
            PadTouch t = m.Move(7, new Vector2(900f, -300f), 0.1);
            Assert.That(t, Is.Not.Null);
            Assert.That(t.position, Is.EqualTo(new Vector2(1f, 1f)), "held at the corner");
            Assert.That(m.Touches.Count, Is.EqualTo(1));
            Assert.That(ended, Is.Empty);
            m.Move(7, new Vector2(200f, 100f), 0.2);
            Assert.That(m.Find(7).position, Is.EqualTo(new Vector2(0.5f, 0.5f)), "followed by its identifier when it comes back");
            m.Release(7, 0.3);
            Assert.That(ended, Is.EqualTo(new[] { 7 }));
            Assert.That(m.Touches, Is.Empty);
        }

        [Test, Category("P4M9")]
        public void ATapIsShortAndNearlyStill()
        {
            TouchPadModel m = Model();
            m.Press(1, new Vector2(100f, 100f), 0);
            m.Move(1, new Vector2(102f, 101f), 0.05);
            Assert.That(m.Release(1, 0.12).isTap, Is.True, "short and still: a tap");

            m.Press(2, new Vector2(100f, 100f), 0);
            m.Move(2, new Vector2(130f, 100f), 0.05);
            Assert.That(m.Find(2).isTap, Is.False, "moved 7.5 % of the width");
            m.Move(2, new Vector2(100f, 100f), 0.1);
            Assert.That(m.Release(2, 0.12).isTap, Is.False, "once a drag, always a drag");

            m.Press(3, new Vector2(100f, 100f), 0);
            m.Flush(0.2);
            Assert.That(m.Find(3).isTap, Is.True, "still a tap at 0.2 s");
            m.Flush(0.3);
            Assert.That(m.Find(3).isTap, Is.False, "held too long");
        }

        [Test, Category("P4M9")]
        public void MovesAreRaisedOncePerFlushForTouchesThatMoved()
        {
            TouchPadModel m = Model();
            var moved = new List<int>();
            m.moved += t => moved.Add(t.pointerId);
            m.Press(1, new Vector2(10f, 10f), 0);
            m.Press(2, new Vector2(50f, 50f), 0);
            m.Move(1, new Vector2(20f, 10f), 0.005);
            m.Move(1, new Vector2(30f, 10f), 0.010);
            m.Move(2, new Vector2(50f, 50f), 0.010);
            Assert.That(moved, Is.Empty, "nothing before the flush");
            m.Flush(0.016);
            Assert.That(moved, Is.EqualTo(new[] { 1 }), "one move for the touch that moved, none for the one that stayed");
            m.Flush(0.032);
            Assert.That(moved, Is.EqualTo(new[] { 1 }), "nothing new");
            Assert.That(m.Find(1).trail.Last(), Is.EqualTo(m.Find(1).position));
            Assert.That(m.Find(1).trail.Count, Is.EqualTo(3));
        }

        [Test, Category("P4M9")]
        public void PressureIsKeptAndTheTrailIsBounded()
        {
            TouchPadModel m = Model();
            m.TrailLength = 5;
            m.Press(1, new Vector2(10f, 10f), 0, 0.4f);
            Assert.That(m.Find(1).pressure, Is.EqualTo(0.4f));
            for (int i = 1; i <= 20; i++) m.Move(1, new Vector2(10f + i, 10f), i * 0.01, 0.7f);
            Assert.That(m.Find(1).pressure, Is.EqualTo(0.7f));
            Assert.That(m.Find(1).trail.Count, Is.EqualTo(5));
            Assert.That(m.Find(1).trail[0], Is.EqualTo(m.Normalise(new Vector2(26f, 10f))));
        }

        [Test, Category("P4M9")]
        public void MarksAndTheGridAreSetFromOutside()
        {
            var pad = new TouchPad();
            pad.Model.Width = 400f;
            pad.Model.Height = 200f;
            pad.Press(3, new Vector2(100f, 100f));
            Assert.That(pad.Model.Find(3).markSize, Is.EqualTo(1f));
            Assert.That(pad.Model.Find(3).markColor, Is.Null);
            Assert.That(pad.SetMark(3, 1.8f, Color.red), Is.True);
            Assert.That(pad.Model.Find(3).markSize, Is.EqualTo(1.8f));
            Assert.That(pad.Model.Find(3).markColor, Is.EqualTo(Color.red));
            Assert.That(pad.SetMark(4, 1f, null), Is.False, "no touch for that pointer");
            pad.SetGrid(new[] { 0f, 0.5f, 1f }, new[] { 0.25f });
            Assert.That(pad.VerticalLines, Is.EqualTo(new[] { 0f, 0.5f, 1f }));
            Assert.That(pad.HorizontalLines, Is.EqualTo(new[] { 0.25f }));
        }

        [Test, Category("P4M9")]
        public void PadIsInTheControlAssembly()
        {
            Assert.That(typeof(TouchPad).Assembly, Is.SameAs(typeof(Knob).Assembly),
                "the pad is checked by ControlAssemblyReferencesNeitherEngineNorHost");
        }

        /// <summary>Three fingers through a real panel: three touches; one leaves the pad and keeps its touch; lifting and cancelling end them.</summary>
        [Test, Category("P4M9")]
        public void TouchesThroughThePanelStartMoveAndEnd()
        {
            using var panel = new TestPanel();
            var pad = new TouchPad();
            pad.style.width = 400f;
            pad.style.height = 200f;
            panel.Root.Add(pad);
            // Lay it out now: the test does not wait for a frame.
            pad.Model.Width = 400f;
            pad.Model.Height = 200f;
            double now = 0;
            pad.clock = () => now;
            var log = new List<string>();
            pad.Model.started += t => log.Add($"start {t.pointerId}");
            pad.Model.moved += t => log.Add($"move {t.pointerId}");
            pad.Model.ended += t => log.Add($"end {t.pointerId}");

            // Events are placed through the pad's world transform, as the panel would hit-test them.
            Vector2 Panel(Vector2 local) => pad.LocalToWorld(local);
            void Send<T>(int finger, Vector2 local, TouchPhase phase) where T : PointerEventBase<T>, new()
            {
                using T e = TestPanel.Touch<T>(finger, Panel(local), phase, pad);
                pad.SendEvent(e);
            }

            Send<PointerDownEvent>(0, new Vector2(50f, 150f), TouchPhase.Began);
            Send<PointerDownEvent>(1, new Vector2(200f, 100f), TouchPhase.Began);
            Send<PointerDownEvent>(2, new Vector2(350f, 50f), TouchPhase.Began);
            int held = pad.Model.Touches.Count;
            now = 0.016;
            Send<PointerMoveEvent>(0, new Vector2(-300f, 150f), TouchPhase.Moved);
            pad.Flush();
            Vector2 left = pad.Model.Find(PointerId.touchPointerIdBase).position;
            int stillHeld = pad.Model.Touches.Count;
            now = 0.032;
            Send<PointerUpEvent>(1, new Vector2(200f, 100f), TouchPhase.Ended);
            Send<PointerCancelEvent>(2, new Vector2(350f, 50f), TouchPhase.Canceled);
            Send<PointerUpEvent>(0, new Vector2(-300f, 150f), TouchPhase.Ended);

            Assert.That(held, Is.EqualTo(3));
            Assert.That(stillHeld, Is.EqualTo(3), "a touch dragged off the pad keeps going");
            Assert.That(left.x, Is.EqualTo(0f), "held at the left edge");
            Assert.That(pad.Model.Touches, Is.Empty);
            int a = PointerId.touchPointerIdBase, b = a + 1, c = a + 2;
            Assert.That(log, Is.EqualTo(new[] { $"start {a}", $"start {b}", $"start {c}", $"move {a}", $"end {b}", $"end {c}", $"end {a}" }));
        }
    }
}
