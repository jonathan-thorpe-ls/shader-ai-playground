// SPDX-License-Identifier: MIT

using NUnit.Framework;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>Knob behaviour without a panel (phase 2 plan §7.3, M3).</summary>
    public class KnobModelTests
    {
        const float Eps = 1e-6f;

        [Test]
        public void TwoHundredPixelsUpCoverTheFullRange()
        {
            var m = new KnobModel();
            Assert.That(m.BeginDrag(1, 300f));
            Assert.That(m.Drag(1, 250f, false));
            Assert.That(m.Value, Is.EqualTo(0.25f).Within(Eps));
            Assert.That(m.Drag(1, 100f, false));
            Assert.That(m.Value, Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void DownwardDragLowersAndClampsAndReversesAtOnce()
        {
            var m = new KnobModel();
            m.SetValue(0.5f);
            m.BeginDrag(1, 0f);
            m.Drag(1, 40f, false);
            Assert.That(m.Value, Is.EqualTo(0.3f).Within(Eps));
            m.Drag(1, 500f, false);
            Assert.That(m.Value, Is.EqualTo(0f));
            Assert.That(m.Drag(1, 600f, false), Is.False, "below the range: no change");
            m.Drag(1, 580f, false);
            Assert.That(m.Value, Is.EqualTo(0.1f).Within(Eps), "travel past the end is not stored");
        }

        [Test]
        public void FineDragDividesTheTravelByTen()
        {
            var m = new KnobModel();
            m.BeginDrag(1, 200f);
            m.Drag(1, 0f, true);
            Assert.That(m.Value, Is.EqualTo(0.1f).Within(Eps));
            m.Drag(1, -100f, false);
            Assert.That(m.Value, Is.EqualTo(0.6f).Within(Eps), "fine and coarse travel mix in one drag");
        }

        [Test]
        public void DoubleClickReturnsToTheDefault()
        {
            var m = new KnobModel { DefaultValue = 0.3f };
            m.SetValue(0.8f);
            Assert.That(m.ResetToDefault(), Is.True);
            Assert.That(m.Value, Is.EqualTo(0.3f));
            Assert.That(m.ResetToDefault(), Is.False, "already at the default");
        }

        [Test]
        public void SteppedKnobTakesWholeStepsAndSlowDragsStillReachThem()
        {
            var m = new KnobModel { Steps = 4 };
            m.SetValue(0.3f);
            Assert.That(m.Value, Is.EqualTo(0.25f));
            m.SetValue(0f);
            m.BeginDrag(1, 0f);
            Assert.That(m.Drag(1, -20f, false), Is.False, "0.1 rounds to 0");
            int changes = 0;
            float y = -20f;
            for (int i = 0; i < 10; i++)
            {
                y -= 1f;
                if (m.Drag(1, y, false)) changes++;
            }
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(m.Value, Is.EqualTo(0.25f), "0.15 of travel rounds to the first step");
            Assert.That(m.Increment(false), Is.EqualTo(0.25f));
            Assert.That(m.Increment(true), Is.EqualTo(0.25f), "fine mode does not split a step");
        }

        [Test]
        public void ValuesAreClamped()
        {
            var m = new KnobModel();
            m.SetValue(2f);
            Assert.That(m.Value, Is.EqualTo(1f));
            m.SetValue(-1f);
            Assert.That(m.Value, Is.EqualTo(0f));
            m.SetValue(float.NaN);
            Assert.That(m.Value, Is.EqualTo(0f));
            m.DefaultValue = 3f;
            Assert.That(m.DefaultValue, Is.EqualTo(1f));
        }

        [Test]
        public void WheelUpRaisesByOneIncrementPerEvent()
        {
            var m = new KnobModel();
            m.SetValue(0.5f);
            Assert.That(m.Wheel(-3f, false));
            Assert.That(m.Value, Is.EqualTo(0.51f).Within(Eps));
            m.Wheel(1f, false);
            m.Wheel(1f, true);
            Assert.That(m.Value, Is.EqualTo(0.499f).Within(Eps));
            Assert.That(m.Wheel(0f, false), Is.False);
            var stepped = new KnobModel { Steps = 3 };
            stepped.Wheel(-1f, false);
            Assert.That(stepped.Value, Is.EqualTo(1f / 3f).Within(Eps));
        }

        [Test]
        public void ArrowKeysStepAndStopAtTheEnds()
        {
            var m = new KnobModel();
            Assert.That(m.Step(-1, false), Is.False);
            Assert.That(m.Step(1, false));
            Assert.That(m.Value, Is.EqualTo(0.01f).Within(Eps));
            m.Step(1, true);
            Assert.That(m.Value, Is.EqualTo(0.011f).Within(Eps));
            m.SetValue(1f);
            Assert.That(m.Step(1, false), Is.False);
        }

        [Test]
        public void OnlyThePointerThatStartedTheDragMovesIt()
        {
            var m = new KnobModel();
            m.BeginDrag(3, 100f);
            Assert.That(m.BeginDrag(4, 100f), Is.False);
            Assert.That(m.Drag(4, 0f, false), Is.False);
            Assert.That(m.Value, Is.EqualTo(0f));
            m.EndDrag(4);
            Assert.That(m.IsDragging, Is.True);
            m.EndDrag(3);
            Assert.That(m.IsDragging, Is.False);
            Assert.That(m.Drag(3, 0f, false), Is.False, "no drag after the end");
        }

        [Test]
        public void SettingTheValueDuringADragContinuesFromIt()
        {
            var m = new KnobModel();
            m.BeginDrag(1, 100f);
            m.SetValue(0.5f);
            m.Drag(1, 80f, false);
            Assert.That(m.Value, Is.EqualTo(0.6f).Within(Eps));
        }
    }
}
