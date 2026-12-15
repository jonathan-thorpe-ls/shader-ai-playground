// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The knob element raises one change event per change (M3).</summary>
    public class KnobElementTests
    {
        [Test]
        public void ValueSetterRaisesOneEventPerChange()
        {
            using var panel = new TestPanel();
            var knob = new Knob();
            panel.Root.Add(knob);
            var changes = new List<(float, float)>();
            knob.RegisterValueChangedCallback(e => changes.Add((e.previousValue, e.newValue)));
            knob.value = 0.4f;
            knob.value = 0.4f;
            knob.SetValueWithoutNotify(0.7f);
            knob.value = 2f;
            Assert.That(changes, Is.EqualTo(new[] { (0f, 0.4f), (0.7f, 1f) }));
        }

        [Test]
        public void DragThroughPointerEventsRaisesOneEventPerChange()
        {
            using var panel = new TestPanel();
            var knob = new Knob { steps = 10 };
            panel.Root.Add(knob);
            var values = new List<float>();
            knob.RegisterValueChangedCallback(e => values.Add(e.newValue));

            var at = new Vector2(40f, 300f);
            TestPanel.SendTouch<PointerDownEvent>(knob, 0, at, TouchPhase.Began);
            Assert.That(knob.Model.DragPointerId, Is.EqualTo(PointerId.touchPointerIdBase), "the drag follows the first touch");
            foreach (float y in new[] { 299f, 290f, 280f, 280f, 260f })
                TestPanel.SendTouch<PointerMoveEvent>(knob, 0, new Vector2(at.x, y), TouchPhase.Moved);
            TestPanel.SendTouch<PointerUpEvent>(knob, 0, new Vector2(at.x, 260f), TouchPhase.Ended);

            Assert.That(values, Is.EqualTo(new[] { 0.1f, 0.2f }).Within(1e-6f),
                "steps of 0.1: 10 px of travel is half a step (rounds to 0), 20 px one step, 40 px two");
            Assert.That(knob.Model.IsDragging, Is.False);
        }
    }
}
