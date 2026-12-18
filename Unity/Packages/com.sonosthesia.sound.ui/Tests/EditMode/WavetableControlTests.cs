// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M12): the three controls of the wavetable
// instrument, their models and their pointer handling.

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>
    /// Mouse pointer events at a panel position. A touch event's position is a screen position,
    /// flipped in y by the panel; a mouse event made from an IMGUI event is not.
    /// </summary>
    static class Mouse
    {
        public static void Send<T>(VisualElement target, EventType type, Vector2 panelPosition, int clicks = 1)
            where T : PointerEventBase<T>, new()
        {
            var imgui = new Event { type = type, mousePosition = panelPosition, button = 0, clickCount = clicks };
            using T e = PointerEventBase<T>.GetPooled(imgui);
            e.target = target;
            target.SendEvent(e);
        }

        /// <summary>
        /// Lays the panel out now: without it, layout runs during the first event and the element
        /// moves between that event and the next. The window's repaint is not public (Unity 6000.7).
        /// </summary>
        public static void Layout(TestPanel panel)
        {
            System.Reflection.MethodInfo repaint = typeof(UnityEditor.EditorWindow).GetMethod("RepaintImmediately",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assert.That(repaint, Is.Not.Null, "EditorWindow.RepaintImmediately is gone: find another way to lay the panel out");
            repaint.Invoke(panel.window, null);
        }
    }

    [Category("P5M12")]
    public class WavetableViewTests
    {
        // Three frames of eight samples: a ramp, silence and its negative.
        static float[] Table()
        {
            var s = new float[24];
            for (int i = 0; i < 8; i++)
            {
                s[i] = i / 8f;
                s[16 + i] = -i / 8f;
            }
            return s;
        }

        static WavetableViewModel Model()
        {
            var m = new WavetableViewModel { Width = 240f, Height = 160f };
            m.SetFrames(Table(), 3, 8);
            return m;
        }

        [Test]
        public void ThePositionReadsTheTwoFramesEitherSide()
        {
            WavetableViewModel m = Model();
            float phase = 4f / 8f;
            Assert.That(m.Sample(0f, phase), Is.EqualTo(0.5f).Within(1e-6f), "first frame");
            Assert.That(m.Sample(0.5f, phase), Is.EqualTo(0f).Within(1e-6f), "middle frame");
            Assert.That(m.Sample(1f, phase), Is.EqualTo(-0.5f).Within(1e-6f), "last frame");
            Assert.That(m.Sample(0.25f, phase), Is.EqualTo(0.25f).Within(1e-6f), "half way between the first two");
            Assert.That(m.FrameSample(0, 1f / 16f), Is.EqualTo(1f / 16f).Within(1e-6f), "linear between samples");
        }

        [Test]
        public void AtMostSixteenFramesAreDrawnFirstAndLastAmongThem()
        {
            var m = new WavetableViewModel();
            m.SetFrames(new float[64 * 4], 64, 4);
            int[] drawn = m.DrawnFrames.ToArray();
            Assert.That(drawn.Length, Is.EqualTo(WavetableViewModel.MaxDrawnFrames));
            Assert.That(drawn[0], Is.EqualTo(0));
            Assert.That(drawn[drawn.Length - 1], Is.EqualTo(63));
            Assert.That(drawn, Is.Ordered.Ascending);
            Assert.That(Model().DrawnFrames.ToArray(), Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void ADragAlongTheStackMovesThePositionWithoutAJump()
        {
            WavetableViewModel m = Model();
            m.SetPosition(0.5f);
            Vector2 start = new Vector2(30f, 30f);
            Assert.That(m.BeginDrag(1, start), Is.True);
            Assert.That(m.Position, Is.EqualTo(0.5f), "a press does not move it");
            Vector2 along = m.Diagonal.normalized;
            m.Drag(1, start + along * 12f);
            Assert.That(m.Position, Is.EqualTo(0.6f).Within(1e-4f), "12 px of a 120 px drag length: +0.1");
            m.Drag(1, start + along * 12f + new Vector2(-along.y, along.x) * 40f);
            Assert.That(m.Position, Is.EqualTo(0.6f).Within(1e-4f), "a move across the diagonal does nothing");
            m.Drag(1, start - along * 500f);
            Assert.That(m.Position, Is.EqualTo(0f), "clamped");
            Assert.That(m.Drag(2, start), Is.False, "another pointer");
            Assert.That(m.EndDrag(1), Is.True);
            Assert.That(m.IsDragging, Is.False);
        }

        [Test]
        public void TheCurrentCycleIsDrawnAtThePositionsDepthScaledToThePeak()
        {
            WavetableViewModel m = Model();
            m.SetPosition(0f);
            Rect front = m.CycleBox(0f), back = m.CycleBox(1f);
            Assert.That(back.x, Is.GreaterThan(front.x));
            Assert.That(back.y, Is.LessThan(front.y));
            // The ramp's largest sample is the table's peak (7/8), drawn at the box's top.
            Vector2 top = m.CyclePoint(front, 0, 7f / 8f);
            Assert.That(top.y, Is.EqualTo(front.yMin).Within(1e-4f));
            Assert.That(m.CurrentPoint(0).x, Is.EqualTo(front.xMin).Within(1e-4f));
            m.SetPosition(1f);
            Assert.That(m.CurrentPoint(0).x, Is.EqualTo(back.xMin).Within(1e-4f));
            Assert.That(m.Marker, Is.EqualTo(new Vector2(front.xMin, front.yMax) + m.Diagonal));
        }

        [Test]
        public void AnEmptyOrShortTableIsSafe()
        {
            var m = new WavetableViewModel();
            m.SetFrames(new float[3], 1, 4);
            Assert.That(m.IsEmpty, Is.True);
            Assert.That(m.Sample(0.5f, 0.5f), Is.EqualTo(0f));
            Assert.That(m.BeginDrag(1, Vector2.zero), Is.False, "nothing to drag");
            m.SetFrames(new float[] { 1f, -1f }, 1, 2);
            Assert.That(m.Sample(0.7f, 0.5f), Is.EqualTo(-1f), "one frame at every position");
        }

        [Test]
        public void ADragThroughThePanelRaisesChanged()
        {
            using var panel = new TestPanel();
            var view = new WavetableView();
            view.style.width = 240f;
            view.style.height = 160f;
            panel.Root.Add(view);
            Mouse.Layout(panel); // lay it out before any event, so positions do not move under them
            view.SetFrames(Table(), 3, 8);
            var seen = new List<float>();
            view.changed += seen.Add;
            view.position = 0.2f;
            Vector2 start = new Vector2(100f, 80f), along = view.Model.Diagonal.normalized;
            Mouse.Send<PointerDownEvent>(view, EventType.MouseDown, view.LocalToWorld(start));
            Mouse.Send<PointerMoveEvent>(view, EventType.MouseDrag, view.LocalToWorld(start + along * 24f));
            Mouse.Send<PointerUpEvent>(view, EventType.MouseUp, view.LocalToWorld(start + along * 24f));
            Assert.That(seen.Count, Is.EqualTo(1), "setting the position raised nothing; the drag raised once");
            Assert.That(seen[0], Is.EqualTo(0.4f).Within(1e-3f));
            Assert.That(view.Model.IsDragging, Is.False);
        }
    }

    [Category("P5M12")]
    public class BreakpointEditorTests
    {
        static BreakpointEditorModel Model()
        {
            // 0 -> 1 in 0.1 s -> 0.5 in 0.3 s (sustain) -> 0 in 0.6 s: 1 s long, span 1.15 s.
            var m = new BreakpointEditorModel { Width = 480f, Height = 236f };
            m.SetCount(4);
            m.SetPoint(BreakpointField.Level, 0, 0f);
            m.SetPoint(BreakpointField.Time, 1, 0.1f);
            m.SetPoint(BreakpointField.Level, 1, 1f);
            m.SetPoint(BreakpointField.Time, 2, 0.3f);
            m.SetPoint(BreakpointField.Level, 2, 0.5f);
            m.SetPoint(BreakpointField.Time, 3, 0.6f);
            m.SetPoint(BreakpointField.Level, 3, 0f);
            m.SetSustain(2);
            return m;
        }

        static float X(BreakpointEditorModel m, float seconds) => m.Area.x + m.Area.width * seconds / m.Span;
        static float Y(BreakpointEditorModel m, float level) => m.Area.yMax - m.Area.height * level;

        [Test]
        public void TheGeometryFollowsTheTimesAndLevels()
        {
            BreakpointEditorModel m = Model();
            Assert.That(m.Span, Is.EqualTo(1.15f).Within(1e-5f), "the envelope and 15 % after it");
            Assert.That(m.StartTime(3), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(m.PointPosition(2), Is.EqualTo(new Vector2(X(m, 0.4f), Y(m, 0.5f))));
            Assert.That(m.Area.yMin, Is.EqualTo(m.LoopLane.yMax + BreakpointEditorModel.LaneGap), "the curve between the lanes");
            Assert.That(m.Area.yMax, Is.EqualTo(m.SustainLane.yMin - BreakpointEditorModel.LaneGap));
        }

        [Test]
        public void TheShapeIsTheEnginesAndTheCurveHandleInvertsIt()
        {
            Assert.That(BreakpointEditorModel.Shape(0.5f, 0f), Is.EqualTo(0.5f));
            Assert.That(BreakpointEditorModel.Shape(0.5f, 1f), Is.EqualTo((Mathf.Exp(3f) - 1f) / (Mathf.Exp(6f) - 1f)).Within(1e-6f));
            Assert.That(BreakpointEditorModel.Shape(0.5f, 1f), Is.LessThan(0.5f), "above 0: slow first");
            foreach (float c in new[] { -0.8f, -0.3f, 0f, 0.4f, 0.9f })
                Assert.That(BreakpointEditorModel.CurveForMiddle(BreakpointEditorModel.Shape(0.5f, c)), Is.EqualTo(c).Within(1e-4f));
        }

        [Test]
        public void APointDragsInTimeAndLevelAndTheLaterPointsMoveWithIt()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            Vector2 at = m.PointPosition(2);
            Assert.That(m.BeginDrag(1, at + new Vector2(3f, 2f), changed), Is.True);
            Assert.That(m.Grab, Is.EqualTo(BreakpointGrab.Point));
            Assert.That(m.GrabbedPoint, Is.EqualTo(2));
            float spanBefore = m.Span;
            // To 0.6 s from the start and level 0.75, keeping the grab offset.
            m.Drag(1, new Vector2(X(m, 0.6f), Y(m, 0.75f)) + new Vector2(3f, 2f), changed);
            Assert.That(m.TimeOf(2), Is.EqualTo(0.5f).Within(1e-4f), "0.6 s from the start, 0.1 s after point 1");
            Assert.That(m.LevelOf(2), Is.EqualTo(0.75f).Within(1e-4f));
            Assert.That(m.TimeOf(3), Is.EqualTo(0.6f), "the next point keeps its own time");
            Assert.That(m.Span, Is.EqualTo(spanBefore), "the span is kept while dragging");
            Assert.That(changed, Is.EquivalentTo(new[] { new BreakpointChange(BreakpointField.Level, 2), new BreakpointChange(BreakpointField.Time, 2) }));
            m.EndDrag(1, changed);
            Assert.That(m.Span, Is.EqualTo(1.2f * 1.15f).Within(1e-4f), "rescaled after the drag");
        }

        [Test]
        public void PointZeroMovesInLevelOnly()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            Assert.That(m.BeginDrag(1, m.PointPosition(0), changed), Is.True);
            m.Drag(1, new Vector2(X(m, 0.3f), Y(m, 0.2f)), changed);
            Assert.That(m.LevelOf(0), Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(m.StartTime(1), Is.EqualTo(0.1f).Within(1e-6f), "nothing moved in time");
            Assert.That(changed, Is.EqualTo(new[] { new BreakpointChange(BreakpointField.Level, 0) }));
        }

        [Test]
        public void ASegmentsMiddleBendsIt()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            Vector2 handle = m.CurveHandle(3); // 0.5 -> 0 over 0.6 s, straight: its middle at 0.25
            Assert.That(handle.y, Is.EqualTo(Y(m, 0.25f)).Within(1e-3f));
            Assert.That(m.BeginDrag(1, handle, changed), Is.True);
            Assert.That(m.Grab, Is.EqualTo(BreakpointGrab.Curve));
            Assert.That(m.GrabbedPoint, Is.EqualTo(3));
            // Pulled down to level 0.1: the segment has fallen 80 % of the way half way through.
            m.Drag(1, new Vector2(handle.x, Y(m, 0.1f)), changed);
            Assert.That(BreakpointEditorModel.Shape(0.5f, m.CurveOf(3)), Is.EqualTo(0.8f).Within(1e-3f));
            Assert.That(m.CurveOf(3), Is.LessThan(0f), "fast first");
            Assert.That(m.CurveHandle(3).y, Is.EqualTo(Y(m, 0.1f)).Within(0.5f), "the handle follows the pointer");
            Assert.That(changed, Is.EqualTo(new[] { new BreakpointChange(BreakpointField.Curve, 3) }));
        }

        [Test]
        public void ADoubleTapAddsAPointWithoutMovingTheOthers()
        {
            BreakpointEditorModel m = Model();
            m.SetLoop(1, 2);
            var changed = new List<BreakpointChange>();
            float[] before = { m.StartTime(1), m.StartTime(2), m.StartTime(3) };
            Assert.That(m.DoubleTap(new Vector2(X(m, 0.7f), Y(m, 0.4f)), changed), Is.True);
            Assert.That(m.Count, Is.EqualTo(5));
            Assert.That(m.StartTime(3), Is.EqualTo(0.7f).Within(1e-4f), "the new point is the fourth");
            Assert.That(m.LevelOf(3), Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(m.StartTime(1), Is.EqualTo(before[0]).Within(1e-5f));
            Assert.That(m.StartTime(2), Is.EqualTo(before[1]).Within(1e-5f));
            Assert.That(m.StartTime(4), Is.EqualTo(before[2]).Within(1e-5f), "the old last point keeps its place");
            Assert.That(m.Sustain, Is.EqualTo(2), "markers before it stay");
            Assert.That(m.LoopStart, Is.EqualTo(1));
            Assert.That(changed, Has.Member(new BreakpointChange(BreakpointField.Count)));
            Assert.That(changed, Has.Member(new BreakpointChange(BreakpointField.Time, 4)));
        }

        [Test]
        public void ADoubleTapOnAPointRemovesIt()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            Assert.That(m.DoubleTap(m.PointPosition(1), changed), Is.True);
            Assert.That(m.Count, Is.EqualTo(3));
            Assert.That(m.StartTime(1), Is.EqualTo(0.4f).Within(1e-5f), "the next point keeps its place");
            Assert.That(m.LevelOf(1), Is.EqualTo(0.5f));
            Assert.That(m.Sustain, Is.EqualTo(1), "the sustain stays on its point");
            Assert.That(changed, Has.Member(new BreakpointChange(BreakpointField.Sustain)));
            Assert.That(m.DoubleTap(m.PointPosition(1), changed), Is.True);
            Assert.That(m.Sustain, Is.EqualTo(-1), "removing the sustain point clears it");
            Assert.That(m.DoubleTap(m.PointPosition(1), changed), Is.False, "two points at least");
            Assert.That(m.DoubleTap(m.PointPosition(0), changed), Is.False, "point 0 stays");
        }

        [Test]
        public void EightPointsAtMost()
        {
            BreakpointEditorModel m = Model();
            m.SetCount(8);
            Assert.That(m.DoubleTap(new Vector2(m.Area.center.x, m.Area.center.y), null), Is.False);
        }

        [Test]
        public void TheSustainLaneSetsAndClearsTheSustain()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            float lane = m.SustainLane.center.y;
            m.BeginDrag(1, new Vector2(m.PointPosition(3).x - 4f, lane), changed);
            m.EndDrag(1, changed);
            Assert.That(m.Sustain, Is.EqualTo(3));
            m.BeginDrag(1, new Vector2(m.PointPosition(3).x, lane), changed);
            m.EndDrag(1, changed);
            Assert.That(m.Sustain, Is.EqualTo(-1), "a tap on the sustain point clears it");
            Assert.That(changed, Is.EqualTo(new[] { new BreakpointChange(BreakpointField.Sustain), new BreakpointChange(BreakpointField.Sustain) }));
        }

        [Test]
        public void TheLoopLaneSetsTheLoopAndKeepsItBeforeTheSustain()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            float lane = m.LoopLane.center.y;
            m.BeginDrag(1, new Vector2(m.PointPosition(1).x, lane), changed);
            m.Drag(1, new Vector2(m.PointPosition(2).x + 5f, lane), changed);
            Assert.That(m.PendingLoopStart, Is.EqualTo(1));
            Assert.That(m.PendingLoopEnd, Is.EqualTo(2));
            Assert.That(m.LoopStart, Is.EqualTo(-1), "set on release");
            m.EndDrag(1, changed);
            Assert.That((m.LoopStart, m.LoopEnd), Is.EqualTo((1, 2)));

            // Dragged right to left past the sustain: the sustain moves to the loop's end.
            changed.Clear();
            m.BeginDrag(1, new Vector2(m.PointPosition(3).x, lane), changed);
            m.Drag(1, new Vector2(m.PointPosition(0).x, lane), changed);
            m.EndDrag(1, changed);
            Assert.That((m.LoopStart, m.LoopEnd, m.Sustain), Is.EqualTo((0, 3, 3)));
            Assert.That(changed, Is.EquivalentTo(new[] { new BreakpointChange(BreakpointField.LoopStart), new BreakpointChange(BreakpointField.LoopEnd), new BreakpointChange(BreakpointField.Sustain) }));

            // A sustain set before the loop's end clears the loop; a tap on the lane clears it too.
            m.TapSustain(2, changed);
            Assert.That((m.LoopStart, m.LoopEnd, m.Sustain), Is.EqualTo((-1, -1, 2)));
            m.SetLoop(0, 1);
            m.BeginDrag(1, new Vector2(m.PointPosition(1).x, lane), changed);
            m.EndDrag(1, changed);
            Assert.That(m.LoopStart, Is.EqualTo(-1));
        }

        [Test]
        public void AGestureThroughThePanelRaisesEachChange()
        {
            using var panel = new TestPanel();
            var editor = new BreakpointEditor();
            editor.style.width = 480f;
            editor.style.height = 236f;
            panel.Root.Add(editor);
            Mouse.Layout(panel); // lay it out before any event, so positions do not move under them
            editor.pointValues = "0 0 0; 0.1 1 0; 0.3 0.5 0; 0.6 0 0";
            editor.sustain = 2;
            var seen = new List<string>();
            editor.changed += (c, v) => seen.Add(FormattableString(c, v));
            Assert.That(editor.Model.Count, Is.EqualTo(4), "the UXML text sets the points");

            BreakpointEditorModel m = editor.Model;
            Vector2 from = m.PointPosition(1), to = new Vector2(from.x, Y(m, 0.5f));
            Mouse.Send<PointerDownEvent>(editor, EventType.MouseDown, editor.LocalToWorld(from));
            Mouse.Send<PointerMoveEvent>(editor, EventType.MouseDrag, editor.LocalToWorld(to));
            Mouse.Send<PointerUpEvent>(editor, EventType.MouseUp, editor.LocalToWorld(to));
            Assert.That(seen, Is.EqualTo(new[] { "Level 1 0.50" }));

            // A double click (click count 2) on point 3 removes it.
            seen.Clear();
            Mouse.Send<PointerDownEvent>(editor, EventType.MouseDown, editor.LocalToWorld(m.PointPosition(3)), 2);
            Mouse.Send<PointerUpEvent>(editor, EventType.MouseUp, editor.LocalToWorld(m.PointPosition(2)));
            Assert.That(m.Count, Is.EqualTo(3));
            Assert.That(seen, Has.Member("Count 3.00"));
            Assert.That(m.IsDragging, Is.False);
        }

        static string FormattableString(BreakpointChange c, float v) =>
            System.FormattableString.Invariant($"{c} {v:F2}");
    }

    [Category("P5M12")]
    public class StepEditorTests
    {
        static StepEditorModel Model()
        {
            var m = new StepEditorModel { Width = 172f, Height = 112f };
            m.SetCount(8); // area 160 × 100: slots of 20 px, zero at y 56
            return m;
        }

        [Test]
        public void APressSetsTheBarUnderIt()
        {
            StepEditorModel m = Model();
            var changed = new List<int>();
            Assert.That(m.ZeroY, Is.EqualTo(56f));
            Assert.That(m.BeginDrag(1, new Vector2(6f + 20f * 2 + 10f, 56f - 25f), changed), Is.True);
            Assert.That(m.ValueOf(2), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(changed, Is.EqualTo(new[] { 2 }));
            Assert.That(m.Bar(2).yMin, Is.EqualTo(31f).Within(1e-4f));
            Assert.That(m.Bar(2).yMax, Is.EqualTo(56f).Within(1e-4f));
            Assert.That(m.BeginDrag(2, new Vector2(30f, 30f), changed), Is.False, "one pointer at a time");
            Assert.That(m.BeginDrag(1, new Vector2(-5f, 30f), changed), Is.False, "outside");
        }

        [Test]
        public void AFastStrokePaintsEveryBarItCrosses()
        {
            StepEditorModel m = Model();
            var changed = new List<int>();
            // From the middle of step 0 at +1 to the middle of step 6 at -1 in one move, every bar at 0.9 first.
            for (int s = 0; s < 8; s++) m.Set(s, 0.9f);
            m.BeginDrag(1, new Vector2(16f, 6f), changed);
            m.Drag(1, new Vector2(6f + 20f * 6 + 10f, 106f), changed);
            Assert.That(changed, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6 }));
            for (int s = 0; s <= 6; s++)
                Assert.That(m.ValueOf(s), Is.EqualTo(1f - s / 3f).Within(1e-4f), "step " + s + " on the line");
            Assert.That(m.ValueOf(7), Is.EqualTo(0.9f), "not reached");
            // Back left, below the area: clamped at -1.
            changed.Clear();
            m.Drag(1, new Vector2(6f + 20f * 4 + 10f, 500f), changed);
            Assert.That(changed, Is.EqualTo(new[] { 5, 4 }));
            Assert.That(m.ValueOf(4), Is.EqualTo(-1f));
            m.EndDrag(1);
            Assert.That(m.IsDragging, Is.False);
        }

        [Test]
        public void TheCountIsOneToSixteen()
        {
            StepEditorModel m = Model();
            Assert.That(m.SetCount(40), Is.True);
            Assert.That(m.Count, Is.EqualTo(16));
            m.SetCount(0);
            Assert.That(m.Count, Is.EqualTo(1));
            Assert.That(m.Set(16, 1f), Is.False);
            Assert.That(m.Set(3, 7f), Is.True);
            Assert.That(m.ValueOf(3), Is.EqualTo(1f));
        }

        [Test]
        public void ADragThroughThePanelRaisesEachStep()
        {
            using var panel = new TestPanel();
            var editor = new StepEditor();
            editor.style.width = 172f;
            editor.style.height = 112f;
            panel.Root.Add(editor);
            Mouse.Layout(panel); // lay it out before any event, so positions do not move under them
            editor.values = "0.5 -0.5 0 0 0 0 0 0";
            editor.playingStep = 3;
            var seen = new List<int>();
            editor.changed += (s, v) => seen.Add(s);
            Assert.That(editor.Model.ValueOf(1), Is.EqualTo(-0.5f), "the UXML text sets the values");
            Mouse.Send<PointerDownEvent>(editor, EventType.MouseDown, editor.LocalToWorld(new Vector2(16f, 6f)));
            Mouse.Send<PointerMoveEvent>(editor, EventType.MouseDrag, editor.LocalToWorld(new Vector2(76f, 6f)));
            Mouse.Send<PointerUpEvent>(editor, EventType.MouseUp, editor.LocalToWorld(new Vector2(76f, 6f)));
            Assert.That(seen, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(editor.Model.PlayingStep, Is.EqualTo(3), "the marker is set from outside only");
        }
    }
}
