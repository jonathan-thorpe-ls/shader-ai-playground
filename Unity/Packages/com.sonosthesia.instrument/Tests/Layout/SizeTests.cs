using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// The size and shape of the objects (Phase 3 M4, its plan §5.3): what a face dragged writes
    /// for each arrangement, that the object then has that length, the shapes contact can follow;
    /// and the handles of M3 and M4 dragged with a mouse in the Scene view.
    /// </summary>
    public sealed class SizeTests
    {
        private static List<LayoutSlot> Solve(LayoutDefinition d, List<string> problems = null)
        {
            List<LayoutSlot> slots = new();
            LayoutSolver.Solve(d, ArrangementTests.Library, slots, problems);
            return slots;
        }

        private static LayoutSlot Slot(LayoutDefinition d, int id) => Solve(d).First(s => s.Id == id);

        /// <summary>Drags a face outwards by a distance, in steps from the slot of the press, as the Editor does; the slot after it.</summary>
        private static LayoutSlot Pull(LayoutDefinition d, int id, int axis, float by, bool thisOnly, out string limit)
        {
            LayoutSlot pressed = Slot(d, id);
            List<SizePoint> faces = new();
            ElementSizes.Points(d, pressed, thisOnly, faces);
            SizePoint face = faces.First(f => f.Axis == axis);
            limit = null;
            for (int i = 1; i <= 5; i++)
                ElementSizes.Apply(d, pressed, face.Axis, face.Side, face.Position + face.Direction * (by * i / 5f), thisOnly, out limit);
            return Slot(d, id);
        }

        [Test]
        public void AFaceDraggedGivesTheObjectThatLength([Values] ArrangementKind kind, [Values(0, 1, 2)] int axis, [Values] bool thisOnly)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "", 0, 13);
            if (kind == ArrangementKind.Free)
                for (int i = 0; i < 5; i++) d.free.slots.Add(new FreeSlot { id = i, name = "s" + i, position = Vector3.right * i, pitch = new TypedPitch("D4", 62f) });
            List<LayoutSlot> before = Solve(d);
            LayoutSlot pressed = before[before.Count / 2];
            if (ElementSizes.IsByCurves(d, axis))
            {
                List<SizePoint> faces = new();
                ElementSizes.Points(d, pressed, thisOnly, faces);
                Assert.That(faces.Select(f => f.Axis).Distinct(), Is.EquivalentTo(new[] { 0, 1 }), "the curves decide the length");
                return;
            }
            LayoutSlot after = Pull(d, pressed.Id, axis, 0.004f, thisOnly, out string limit);
            Assert.That(limit, Is.Null);
            bool farEnd = kind == ArrangementKind.Keyboard && pressed.Class == 1 && axis == 2 && !thisOnly;
            Vector3 expected = pressed.Size;
            expected[axis] += farEnd ? 0.004f : 0.008f;
            Assert.That((after.Size - expected).magnitude, Is.LessThan(1e-5f), $"{after.Size} for {expected}");
            int changed = Solve(d).Zip(before, (a, b) => (a.Size - b.Size).magnitude > 1e-6f).Count(x => x);
            Assert.That(changed, thisOnly ? Is.EqualTo(1) : Is.GreaterThan(1), "this one, or its template's");
            // Dragged back, it is as it was.
            LayoutSlot back = Pull(d, pressed.Id, axis, farEnd ? -0.004f : -0.004f, thisOnly, out _);
            Assert.That((back.Size - pressed.Size).magnitude, Is.LessThan(1e-5f));
        }

        [Test]
        public void EachKeyOfAKeyboardWritesWhatDecidesIt()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Keyboard, "", 0, 13);
            LayoutSlot lower = Solve(d).First(s => s.Class == 0 && s.Id > 0), upper = Solve(d).First(s => s.Class == 1);
            Vector3 key = d.keyboard.keySize, template = d.templates[0].size;
            Pull(d, lower.Id, 0, 0.001f, false, out _);
            Assert.That(d.keyboard.keySize.x, Is.EqualTo(key.x + 0.002f).Within(1e-6f));
            float width = Slot(d, upper.Id).Size.x;
            Pull(d, upper.Id, 0, -0.001f, false, out _);
            Assert.That(Slot(d, upper.Id).Size.x, Is.EqualTo(width - 0.002f).Within(1e-6f));
            Assert.That(d.keyboard.keySize.x, Is.EqualTo(key.x + 0.002f).Within(1e-6f), "the lower keys keep their width");
            LayoutSlot from = Slot(d, upper.Id);
            LayoutSlot longer = Pull(d, upper.Id, 2, 0.01f, false, out _);
            Assert.That(longer.Size.z, Is.EqualTo(from.Size.z + 0.01f).Within(1e-5f));
            Assert.That(longer.Position.z + longer.Size.z * 0.5f, Is.EqualTo(from.Position.z + from.Size.z * 0.5f).Within(1e-5f), "its far end stays");
            Pull(d, upper.Id, 1, 0.002f, false, out _);
            Assert.That(d.keyboard.keySize.y, Is.EqualTo(key.y + 0.004f).Within(1e-6f), "one height for both rows");
            Assert.That(d.templates[0].size, Is.EqualTo(template), "a keyboard's sizes are its own");
        }

        [Test]
        public void AlongTheAxisOfSizeByPitchTheOthersKeepTheirLaw([Values(SizeMode.String, SizeMode.Bar, SizeMode.Curve)] SizeMode mode)
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "", 0, 13);
            d.sizeByPitch.mode = mode;
            d.sizeByPitch.axis = LayoutAxis.Z;
            d.sizeByPitch.curve = AnimationCurve.Linear(0f, 1f, 1f, 0.5f);
            d.sizeByPitch.least = 0.01f;
            d.sizeByPitch.greatest = 0.5f;
            d.sizeByPitch.lengthAtLowest = 0.3f;
            List<LayoutSlot> before = Solve(d);
            LayoutSlot after = Pull(d, 6, 2, 0.02f, false, out string limit);
            Assert.That(limit, Is.Null);
            Assert.That(after.Size.z, Is.EqualTo(before[6].Size.z + 0.04f).Within(1e-5f));
            float ratio = after.Size.z / before[6].Size.z;
            foreach ((LayoutSlot a, LayoutSlot b) in Solve(d).Zip(before, (a, b) => (a, b)))
                Assert.That(a.Size.z, Is.EqualTo(Mathf.Min(0.5f, b.Size.z * ratio)).Within(1e-5f));
            Assert.That(Pull(d, 6, 2, 1f, false, out limit).Size.z, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(limit, Is.EqualTo("at its greatest"));
            Assert.That(Pull(d, 6, 2, -1f, false, out limit).Size.z, Is.EqualTo(0.01f).Within(1e-5f));
            Assert.That(limit, Is.EqualTo("at its least"));
            Pull(d, 6, 2, 0.02f, false, out limit);
            Assert.That(limit, Is.Null, "and it comes back");
        }

        [Test]
        public void ASphereHasOneSizeAndACapsuleTwo()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, count: 5);
            LayoutSlot slot = Slot(d, 2);
            Assert.That(ElementSizes.SetShape(d, slot, TemplateShape.Sphere, false), Is.True);
            List<string> problems = new();
            Assert.That(Solve(d, problems).All(s => s.Size == Vector3.one * s.Size.x), Is.True);
            Assert.That(problems, Is.Empty);
            slot = Pull(d, 2, 1, 0.01f, false, out _);
            Assert.That(slot.Size, Is.EqualTo(d.templates[0].size));
            Assert.That(slot.Size.x, Is.EqualTo(slot.Size.y).And.EqualTo(slot.Size.z));
            Assert.That(ElementSizes.Describe(d, slot, 1), Does.StartWith("diameter"));

            ElementSizes.SetShape(d, slot, TemplateShape.Capsule, false);
            slot = Pull(d, 2, 1, 0.05f, false, out _);
            float length = slot.Size.y;
            slot = Pull(d, 2, 0, 0.005f, false, out _);
            Assert.That(slot.Size.x, Is.EqualTo(slot.Size.z));
            Assert.That(slot.Size.y, Is.EqualTo(length).Within(1e-6f));
            slot = Pull(d, 2, 0, 1f, false, out string limit);
            Assert.That(slot.Size.x, Is.EqualTo(slot.Size.y).Within(1e-6f), "no wider than it is long");
            Assert.That(limit, Does.Contain("capsule"));

            d.templates[0].size = new Vector3(0.05f, 0.02f, 0.03f);
            problems.Clear();
            Solve(d, problems);
            Assert.That(problems.Single(), Does.Contain("capsule"), "typed in the Inspector: said once");
        }

        [Test]
        public void ThisOneOnlyGivesAShapeToOneSlot()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Keyboard, "", 0, 13);
            LayoutSlot slot = Slot(d, 3);
            ElementSizes.SetShape(d, slot, TemplateShape.Sphere, true);
            Assert.That(d.templates.Count, Is.EqualTo(2));
            Assert.That(d.templates[0].shape, Is.EqualTo(TemplateShape.Cube));
            List<string> problems = new();
            Assert.That(Solve(d, problems).Count(s => s.Template == d.templates[1].name), Is.EqualTo(1));
            Assert.That(problems, Is.Empty, "its size is one a sphere can have");
            ElementSizes.SetShape(d, Slot(d, 3), TemplateShape.Cylinder, true);
            Assert.That(d.templates.Count, Is.EqualTo(2), "its own template changes shape");
            ElementSizes.SetShape(d, Slot(d, 4), TemplateShape.Cylinder, true);
            Assert.That(d.templates.Count, Is.EqualTo(3));
            // A slot with a template of its own is sized by itself, since its size is not that template's.
            Vector3 key = d.keyboard.keySize;
            LayoutSlot before = Slot(d, 4);
            Assert.That(Pull(d, 4, 0, 0.003f, false, out _).Size.x, Is.EqualTo(before.Size.x + 0.006f).Within(1e-5f));
            Assert.That(d.keyboard.keySize, Is.EqualTo(key));
        }

        // ------------------------------------------------------------------ with a mouse, in the Scene view

        private PitchedLayout _layout;
        private SceneView _view;
        private bool _panels;

        private IEnumerator Open(LayoutDefinition d, float height = 0.5f)
        {
            _view = SceneView.lastActiveSceneView;
            if (_view == null) Assert.Ignore("No Scene view is open.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new("Layout");
            // Off the origin and turned, so that a handle in the wrong frame shows.
            root.transform.SetPositionAndRotation(new Vector3(1f, 0.3f, -0.4f), Quaternion.Euler(0f, 25f, 0f));
            _layout = root.AddComponent<PitchedLayout>();
            _layout.Configure(d, ArrangementTests.Library);
            _layout.Rebuild(LayoutEditorHooks.Factory);
            Selection.activeGameObject = root;
            Tools.current = Tool.Move;
            _view.in2DMode = false;
            // The panels over the view would take the presses on what is under them.
            _panels = _view.overlayCanvas.overlaysEnabled;
            _view.overlayCanvas.overlaysEnabled = false;
            _view.LookAt(root.transform.position, Quaternion.Euler(50f, 25f, 0f), height, false, true);
            PitchedLayoutHandles.Shown = true;
            PitchedLayoutHandles.ThisOneOnly = false;
            for (int i = 0; i < 12; i++) { _view.Repaint(); yield return null; }
        }

        [TearDown]
        public void Close()
        {
            Selection.activeObject = null;
            if (_layout != null) _view.overlayCanvas.overlaysEnabled = _panels;
            if (_layout != null) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _layout = null;
            PitchedLayoutHandles.ThisOneOnly = false;
        }

        /// <summary>Where a place of the layout's frame is in the view's GUI, in points.</summary>
        private Vector2 At(Vector3 local)
        {
            Vector3 p = _view.camera.WorldToScreenPoint(_layout.transform.TransformPoint(local));
            float scale = EditorGUIUtility.pixelsPerPoint;
            return new Vector2(p.x / scale, (_view.camera.pixelHeight - p.y) / scale);
        }

        private string State() => EditorJsonUtility.ToJson(_layout) + string.Join(";", _layout.Slots.Select(s => _layout.ElementOf(s.Id)).Select(e => $"{e.transform.localPosition:F5}{e.transform.localScale:F5}"));

        [UnityTest]
        public IEnumerator EveryPointOfAnArrangementIsDraggedInOneUndoStep([Values] ArrangementKind kind)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "ionian", 0, 8);
            d.line.bend = 40f;
            if (kind == ArrangementKind.Free)
                for (int i = 0; i < 3; i++) d.free.slots.Add(new FreeSlot { id = i, name = "s" + i, position = new Vector3(0.2f * i - 0.3f, 0f, 0.15f), pitch = new TypedPitch("D4", 62f) });
            List<ControlPoint> points = new();
            Arrangements.ControlPoints(d, points);
            float extent = points.Max(p => p.Position.magnitude), by = extent * 0.12f;
            yield return Open(d, extent * 1.5f);
            foreach (ControlPoint point in points)
            {
                string before = State();
                Vector3 root = _layout.transform.position;
                float size = HandleSize(point.Position);
                // On the middle of Unity's gizmo (the layout's origin, or with *Center* that of its objects) the point is drawn beside it.
                Vector3 drawn = _layout.transform.TransformPoint(point.Position);
                if ((drawn - Tools.handlePosition).magnitude < size * 0.25f) drawn += Tools.handleRotation * new Vector3(-1f, 0f, -1f).normalized * size * 0.45f;
                Vector3 local = _layout.transform.InverseTransformPoint(drawn);
                Vector3 along = point.Axis != Vector3.zero ? point.Axis : new Vector3(1f, 0f, 0.4f).normalized;
                Vector2 from = At(local), to = At(local + along * by);
                SceneViewMouse.Drag(_view, from, to - from);
                Assert.That(_layout.transform.position, Is.EqualTo(root), $"{point.Id}: the layout stays");
                Assert.That(State() != before, Is.True, $"{point.Id}: the drag changed the layout, from {from} to {to} in a view of {_view.camera.pixelRect} at {EditorGUIUtility.pixelsPerPoint}");
                List<ControlPoint> after = new();
                Arrangements.ControlPoints(_layout.Definition, after);
                ControlPoint moved = after.First(p => p.Id == point.Id);
                if (point.Kind is ControlKind.Move or ControlKind.Radius)
                    Assert.That((moved.Position - (point.Position + along * by)).magnitude, Is.LessThan(by * 0.3f), $"{point.Id}: it follows the mouse, from {point.Position:F3} to {moved.Position:F3}");
                yield return null;
                Undo.PerformUndo();
                LayoutEditorHooks.Flush();
                _layout.Solve();
                Assert.That(State(), Is.EqualTo(before), $"{point.Id}: one undo");
                for (int i = 0; i < 3; i++) { _view.Repaint(); yield return null; }
            }
        }

        /// <summary>Unity's own Move gizmo on an object of an arc, dragged by its arms: the whole arc goes with it.</summary>
        [UnityTest]
        public IEnumerator UnitysMoveToolOnAnElementMovesTheArc([Values(0, 3, 4, 8)] int id, [Values] bool thisOnly)
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "ionian", 0, 9);
            d.line.bend = 70f;
            yield return Open(d, 0.8f);
            PitchedLayoutHandles.ThisOneOnly = thisOnly;
            GameObject chosen = _layout.ElementOf(id).gameObject;
            Selection.activeGameObject = chosen;
            Tools.pivotRotation = PivotRotation.Global;
            for (int i = 0; i < 6; i++) { _view.Repaint(); yield return null; }
            Vector3[] places = _layout.Slots.Select(s => _layout.ElementOf(s.Id).transform.localPosition).ToArray();
            string before = State();
            // The arm along the world's z, pulled towards the viewer.
            Vector3 at = chosen.transform.position;
            Vector2 arm = At(_layout.transform.InverseTransformPoint(at + Vector3.forward * HandleSize(chosen.transform.localPosition) * 0.8f));
            Vector2 pulled = At(_layout.transform.InverseTransformPoint(at + Vector3.back * 0.06f)) - At(_layout.transform.InverseTransformPoint(at));
            SceneViewMouse.Drag(_view, arm, pulled);
            for (int i = 0; i < 2; i++) { _view.Repaint(); yield return null; }
            int moved = _layout.Slots.Where((s, i) => (_layout.ElementOf(s.Id).transform.localPosition - places[i]).magnitude > 1e-3f).Count();
            Assert.That(moved, thisOnly ? Is.EqualTo(1) : Is.GreaterThanOrEqualTo(6), "the others go with it");
            Assert.That(_layout.Definition.overrides.Count, Is.EqualTo(thisOnly ? 1 : 0));
            Assert.That(_layout.CountBehind(), Is.Zero, "every object is where the layout has it");
            Assert.That(chosen.transform.position.z, Is.LessThan(at.z - 0.02f), "it went where it was pulled");
            if (id == 0) Assert.That((chosen.transform.localPosition - _layout.Definition.line.start).magnitude, thisOnly ? Is.GreaterThan(0.02f) : Is.LessThan(1e-5f));
            Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            _layout.Solve();
            Assert.That(State() == before, Is.True, "one undo");
        }

        /// <summary>The same on curves: an end takes its end of the curve along, or of both, and one between them bends it, or both.</summary>
        [UnityTest]
        public IEnumerator UnitysMoveToolOnAnElementBendsTheCurves([Values(ArrangementKind.Curve, ArrangementKind.TwoCurves)] ArrangementKind kind, [Values(0, 5)] int id)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "ionian", 0, 9);
            d.templates[0].size = new Vector3(0.03f, 0.03f, 0.1f);
            yield return Open(d, 0.8f);
            GameObject chosen = _layout.ElementOf(id).gameObject;
            Selection.activeGameObject = chosen;
            Tools.pivotRotation = PivotRotation.Global;
            for (int i = 0; i < 6; i++) { _view.Repaint(); yield return null; }
            Vector3[] places = _layout.Slots.Select(s => _layout.ElementOf(s.Id).transform.localPosition).ToArray();
            string before = State();
            List<CurveShape> were = new(), are = new();
            Arrangements.Curves(_layout.Definition.Clone(), were);
            Vector3 at = chosen.transform.position;
            Vector2 arm = At(_layout.transform.InverseTransformPoint(at + Vector3.forward * HandleSize(chosen.transform.localPosition) * 0.8f));
            Vector2 pulled = At(_layout.transform.InverseTransformPoint(at + Vector3.back * 0.06f)) - At(_layout.transform.InverseTransformPoint(at));
            SceneViewMouse.Drag(_view, arm, pulled);
            for (int i = 0; i < 2; i++) { _view.Repaint(); yield return null; }
            int moved = _layout.Slots.Where((s, i) => (_layout.ElementOf(s.Id).transform.localPosition - places[i]).magnitude > 1e-3f).Count();
            Assert.That(moved, Is.GreaterThanOrEqualTo(6), "the others go with it");
            Assert.That(_layout.Definition.overrides, Is.Empty);
            Assert.That(_layout.CountBehind(), Is.Zero, "every object is where the layout has it");
            Assert.That(chosen.transform.position.z, Is.LessThan(at.z - 0.02f), "it went where it was pulled");
            Arrangements.Curves(_layout.Definition, are);
            for (int i = 0; i < are.Count; i++)
            {
                Assert.That(are[i].start != were[i].start, Is.EqualTo(id == 0), $"curve {i}: its start");
                Assert.That(are[i].startHandle != were[i].startHandle, Is.EqualTo(id != 0), $"curve {i}: its bend");
                Assert.That(are[i].end, Is.EqualTo(were[i].end), $"curve {i}: its end");
            }
            Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            _layout.Solve();
            Assert.That(State() == before, Is.True, "one undo");
        }

        /// <summary>A dot clicked shows its three axes; an arm of them moves the point, and the arc with it.</summary>
        [UnityTest]
        public IEnumerator TheAxesOfAClickedPointMoveTheArc()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "ionian", 0, 9);
            d.line.bend = 70f;
            yield return Open(d, 0.8f);
            SceneViewMouse.Drag(_view, At(d.line.end), Vector2.zero, 1);
            for (int i = 0; i < 4; i++) { _view.Repaint(); yield return null; }
            string before = State();
            Vector3 end = _layout.Definition.line.end, start = _layout.Definition.line.start;
            // The axes are the layout's own: its y, off the plane that the dot is dragged in.
            float size = HandleSize(end);
            SceneViewMouse.Drag(_view, At(end + Vector3.up * size * 0.8f), At(end + Vector3.up * 0.08f) - At(end));
            Vector3 now = _layout.Definition.line.end;
            Assert.That(now.y, Is.EqualTo(end.y + 0.08f).Within(0.02f), "up, by the axis");
            Assert.That(new Vector2(now.x - end.x, now.z - end.z).magnitude, Is.LessThan(1e-3f));
            Assert.That(_layout.Definition.line.start, Is.EqualTo(start));
            Assert.That(_layout.ElementOf(4).transform.localPosition.y, Is.EqualTo((now.y + start.y) * 0.5f).Within(1e-4f), "the middle goes with it");
            yield return null;
            Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            _layout.Solve();
            Assert.That(State() == before, Is.True, "one undo");
        }

        [Test]
        public void AnObjectMovedTakesItsArrangementAlong([Values] ArrangementKind kind)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "ionian", 0, 9);
            d.line.bend = 70f;
            if (kind == ArrangementKind.Free)
                for (int i = 0; i < 3; i++) d.free.slots.Add(new FreeSlot { id = i, name = "s" + i, position = new Vector3(0.2f * i, 0f, 0.1f), pitch = new TypedPitch("D4", 62f) });
            string made = JsonUtility.ToJson(d);
            List<LayoutSlot> slots = Solve(d);
            foreach (LayoutSlot slot in slots)
            {
                LayoutDefinition m = JsonUtility.FromJson<LayoutDefinition>(made);
                // Where it is: nothing changes. Further out, which each of them can reach: it goes there.
                Vector3 outwards = kind == ArrangementKind.Dome ? slot.Position * 0.1f : new Vector3(slot.Position.x, 0f, slot.Position.z) * 0.1f;
                bool moves = Arrangements.MoveSlot(m, slot, slot.Position);
                if (kind == ArrangementKind.Keyboard || kind == ArrangementKind.Ring && slot.Position == Vector3.zero)
                {
                    Assert.That(moves, Is.False);
                    continue;
                }
                List<LayoutSlot> still = Solve(m);
                for (int i = 0; i < slots.Count; i++)
                    Assert.That((still[i].Position - slots[i].Position).magnitude, Is.LessThan(2e-4f), $"{slot.Id}: at rest");
                Arrangements.MoveSlot(m, slot, slot.Position + outwards);
                Vector3 now = Solve(m).First(s => s.Id == slot.Id).Position;
                float left = (now - slot.Position - outwards).magnitude;
                if (kind is ArrangementKind.Curve or ArrangementKind.TwoCurves && slot.Id is not (0 or 8))
                {
                    // Along the curve the spacing holds it; across it, it goes where it is taken, both curves with it.
                    Assert.That(left, Is.LessThan(outwards.magnitude + 1e-4f), $"{slot.Id}: nearer");
                    m = JsonUtility.FromJson<LayoutDefinition>(made);
                    foreach (Vector3 across in new[] { slot.Rotation * Vector3.forward * 0.06f, slot.Rotation * Vector3.up * -0.05f })
                    {
                        LayoutSlot from = Solve(m).First(s => s.Id == slot.Id);
                        Arrangements.MoveSlot(m, from, from.Position + across);
                        LayoutSlot moved = Solve(m).First(s => s.Id == slot.Id);
                        Assert.That(Vector3.ProjectOnPlane(moved.Position - from.Position - across, moved.Rotation * Vector3.right).magnitude, Is.LessThan(kind == ArrangementKind.Curve ? 2e-3f : 1e-2f), $"{slot.Id}: across, by {across:F3}");
                    }
                    CurveShape c = kind == ArrangementKind.Curve ? m.curve : m.twoCurves.b, was = kind == ArrangementKind.Curve ? d.curve : d.twoCurves.b;
                    Assert.That((c.start, c.end), Is.EqualTo((was.start, was.end)), "the ends stay");
                    continue;
                }
                if (kind == ArrangementKind.Line) Assert.That(left, Is.LessThan(outwards.magnitude + 1e-4f), $"{slot.Id}: nearer, by the bend alone");
                else Assert.That(left, Is.LessThan(1e-4f), $"{slot.Id}: at {now:F3}");
            }
        }

        private float HandleSize(Vector3 local)
        {
            Vector3 at = _layout.transform.TransformPoint(local);
            Camera camera = _view.camera;
            // HandleUtility.GetHandleSize, which needs the view's GUI: 80 points at that depth.
            float depth = Vector3.Dot(at - camera.transform.position, camera.transform.forward);
            Vector3 centre = camera.transform.position + camera.transform.forward * depth;
            float pixels = (camera.WorldToScreenPoint(centre) - camera.WorldToScreenPoint(centre + camera.transform.right)).magnitude;
            return 80f / Mathf.Max(pixels, 0.0001f) * EditorGUIUtility.pixelsPerPoint;
        }

        [UnityTest]
        public IEnumerator AFaceIsDraggedInOneUndoStepAndTheObjectFollows([Values(ArrangementKind.Line, ArrangementKind.Keyboard)] ArrangementKind kind, [Values] bool thisOnly)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "", 0, 13);
            d.templates[0].size = new Vector3(0.03f, 0.04f, 0.2f);
            yield return Open(d, 0.25f);
            PitchedLayoutHandles.ThisOneOnly = thisOnly;
            LayoutSlot slot = _layout.Slots[3];
            Selection.activeGameObject = _layout.ElementOf(slot.Id).gameObject;
            for (int i = 0; i < 5; i++) { _view.Repaint(); yield return null; }
            Assert.That(PitchedLayoutHandles.TryShown(_layout, out LayoutSlot shown) && shown.Id == slot.Id, Is.True, "the element selected");
            // Its layout selected after it: still that one.
            Selection.activeGameObject = _layout.gameObject;
            for (int i = 0; i < 5; i++) { _view.Repaint(); yield return null; }
            Assert.That(PitchedLayoutHandles.TryShown(_layout, out shown) && shown.Id == slot.Id, Is.True, "the element selected last");
            string before = State();
            Vector3 face = slot.Position + slot.Rotation * Vector3.back * slot.Size.z * 0.5f, to = face + slot.Rotation * Vector3.back * 0.03f;
            SceneViewMouse.Drag(_view, At(face), At(to) - At(face));
            LayoutSlot after = _layout.Slots.First(s => s.Id == slot.Id);
            Assert.That(after.Size.z, Is.EqualTo(slot.Size.z + (slot.Class == 1 && !thisOnly ? 0.03f : 0.06f)).Within(0.006f), "the length follows the mouse");
            Vector3 scale = _layout.ElementOf(slot.Id).transform.localScale;
            Assert.That(scale.z, Is.EqualTo(after.Size.z).Within(0.002f), "and the object");
            Assert.That(_layout.Definition.overrides.Count, Is.EqualTo(thisOnly ? 1 : 0));
            yield return null;
            Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            _layout.Solve();
            Assert.That(State(), Is.EqualTo(before), "one undo");
        }

        [UnityTest]
        public IEnumerator AShapeChosenIsOneUndoStep([Values] bool thisOnly)
        {
            yield return Open(ArrangementTests.Definition(ArrangementKind.Line, count: 5));
            PitchedLayoutHandles.ThisOneOnly = thisOnly;
            string before = State();
            PitchedLayoutHandles.TryShown(_layout, out LayoutSlot shown);
            Assert.That(shown.Id, Is.EqualTo(3), "the middle of the range is under the bend: the next");
            foreach (TemplateShape shape in new[] { TemplateShape.Sphere, TemplateShape.Capsule, TemplateShape.Cylinder })
            {
                PitchedLayoutHandles.SetShape(_layout, shape);
                foreach (LayoutSlot slot in _layout.Slots)
                {
                    string mesh = _layout.ElementOf(slot.Id).GetComponent<MeshFilter>().sharedMesh.name;
                    Assert.That(mesh, Is.EqualTo(!thisOnly || slot.Id == 3 ? shape.ToString() : "Cube"));
                }
                Assert.That(_layout.transform.childCount, Is.EqualTo(5));
            }
            for (int i = 0; i < 3; i++) Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            _layout.Solve();
            Assert.That(State(), Is.EqualTo(before));
        }
    }
}
