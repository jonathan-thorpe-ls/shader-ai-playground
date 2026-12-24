using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.XR.Instrument.Tests
{
    /// <summary>
    /// Every point of every arrangement, and its objects, pulled and undone by three calls. No rig,
    /// no toolkit and no hand: what a hand adds is in the Play Mode tests.
    /// </summary>
    public sealed class LayoutPullTests
    {
        /// <summary>A definition for each of the nine arrangements: the presets that ship, and what they leave out.</summary>
        private static readonly string[] Presets =
        {
            LayoutPresets.Marimba, LayoutPresets.Harp, LayoutPresets.Keyboard, LayoutPresets.GridInFourths, LayoutPresets.Handpan,
            LayoutPresets.Spiral, LayoutPresets.Dome, LayoutPresets.DrumKit, LayoutPresets.CurvedBars, LayoutPresets.CurvedHarp,
        };

        private readonly List<GameObject> _made = new();
        private readonly List<HandlePoint> _points = new();
        private XRHistory _history;

        private LayoutEditing Make(string preset)
        {
            GameObject made = new("Instrument");
            _made.Add(made);
            PitchedLayout layout = made.AddComponent<PitchedLayout>();
            layout.Configure(LayoutPresets.MakeOrThrow(preset), AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath));
            layout.Rebuild(RuntimeElementFactory.Instance);
            LayoutEditing editing = made.AddComponent<LayoutEditing>();
            editing.History = _history = new XRHistory();
            return editing;
        }

        [TearDown]
        public void Clean()
        {
            foreach (GameObject made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private static List<Vector3> Places(LayoutEditing editing)
        {
            List<Vector3> places = new();
            foreach (LayoutSlot slot in editing.Layout.Slots) places.Add(slot.Position);
            return places;
        }

        private static float Farthest(List<Vector3> a, List<Vector3> b)
        {
            if (a.Count != b.Count) return float.MaxValue;
            float most = 0f;
            for (int i = 0; i < a.Count; i++) most = Mathf.Max(most, (a[i] - b[i]).magnitude);
            return most;
        }

        [Test]
        public void TheNineArrangementsAreAllHere()
        {
            HashSet<ArrangementKind> kinds = new();
            foreach (string preset in Presets) kinds.Add(LayoutPresets.MakeOrThrow(preset).arrangement);
            Assert.AreEqual(System.Enum.GetValues(typeof(ArrangementKind)).Length, kinds.Count);
        }

        [Test]
        public void EveryPointIsPulledAndOneUndoBringsItBack([ValueSource(nameof(Presets))] string preset)
        {
            LayoutEditing editing = Make(preset);
            editing.CollectHandles(_points);
            Assert.IsNotEmpty(_points);
            foreach (HandlePoint point in new List<HandlePoint>(_points))
            {
                string what = $"{preset}, {point.Id}";
                string before = editing.Layout.Definition.ToJson();
                List<Vector3> placed = Places(editing);
                _history.Clear();
                Assert.IsTrue(editing.PressHandle(point.Id), what);
                Assert.IsTrue(editing.IsPulled);
                Assert.IsFalse(editing.PressHandle(point.Id), "One pull at a time.");
                // A bend at 0 or a rise at 0 can go one way only.
                Vector3 along = point.Constraint == HandleConstraint.Axis ? point.Axis.normalized * 0.09f : new Vector3(0.06f, 0f, 0.05f);
                for (int i = 1; i <= 20; i++) editing.PullHandle(point.Position + along * (i / 20f), i / 72.0);
                editing.ReleaseHandle();
                Assert.IsFalse(editing.IsPulled);
                Assert.AreNotEqual(before, editing.Layout.Definition.ToJson(), what + ": nothing changed");
                Assert.Greater(Farthest(placed, Places(editing)), 0.0005f, what + ": no object moved");
                Assert.AreEqual(1, _history.Count, what + ": one pull is one step");
                Assert.IsNotEmpty(_history.NextUndo.Name);
                string after = editing.Layout.Definition.ToJson();

                Assert.IsTrue(_history.Undo());
                Assert.AreEqual(before, editing.Layout.Definition.ToJson(), what + ": undone");
                Assert.LessOrEqual(Farthest(placed, Places(editing)), 1e-6f, what);
                Assert.IsTrue(_history.Redo());
                Assert.AreEqual(after, editing.Layout.Definition.ToJson(), what + ": done again");
                _history.Undo();
            }
        }

        [Test]
        public void APointGoesWhereItIsPulled([ValueSource(nameof(Presets))] string preset)
        {
            LayoutEditing editing = Make(preset);
            editing.CollectHandles(_points);
            foreach (HandlePoint point in new List<HandlePoint>(_points))
            {
                // Whole numbers and angles go as near as they can.
                if (point.Id is "grid.columns" or "grid.rows" or "dome.cap") continue;
                Vector3 to = point.Position + (point.Constraint == HandleConstraint.Axis ? point.Axis.normalized * 0.04f : new Vector3(0.03f, 0f, 0.02f));
                editing.PressHandle(point.Id);
                editing.PullHandle(to, 1.0);
                editing.ReleaseHandle();
                editing.CollectHandles(_points);
                HandlePoint now = _points.Find(p => p.Id == point.Id);
                Assert.LessOrEqual((now.Position - to).magnitude, 0.0005f, $"{preset}, {point.Id}: {now.Position:F4}, pulled to {to:F4}");
                _history.Undo();
            }
        }

        [Test]
        public void AnObjectReshapesTheWholeAsInTheEditor([ValueSource(nameof(Presets))] string preset)
        {
            LayoutEditing editing = Make(preset);
            int pulled = 0;
            foreach (LayoutSlot slot in new List<LayoutSlot>(editing.Layout.Slots))
            {
                string refused = editing.Refusal(slot.Id);
                Assert.AreEqual(refused == null, editing.TryObject(slot.Id, out HandlePoint point));
                if (refused != null)
                {
                    Assert.IsFalse(editing.PressHandle(LayoutEditing.ObjectHandle(slot.Id)), refused);
                    continue;
                }
                pulled++;
                Vector3 to = slot.Position + new Vector3(0.01f, 0f, 0.03f);
                LayoutDefinition expected = editing.Layout.Definition.Clone();
                Arrangements.MoveSlot(expected, slot, to);
                string before = editing.Layout.Definition.ToJson();
                Assert.IsTrue(editing.PressHandle(point.Id));
                // Out and about first: what counts is where it ends.
                for (int i = 1; i < 10; i++) editing.PullHandle(slot.Position + new Vector3(0.01f * i, 0f, -0.01f * i), i);
                editing.PullHandle(to, 11.0);
                editing.ReleaseHandle();
                Assert.AreEqual(expected.ToJson(), editing.Layout.Definition.ToJson(), $"{preset}, {slot.Label}: a pull all over the place ends as one straight there");
                _history.Undo();
                Assert.AreEqual(before, editing.Layout.Definition.ToJson());
            }
            if (preset == LayoutPresets.Keyboard) Assert.AreEqual(0, pulled, "A key has nothing to reshape.");
            else Assert.GreaterOrEqual(pulled, editing.Layout.Slots.Count - 1);
        }

        [Test]
        public void ALongPullThatComesBackChangesNothing([ValueSource(nameof(Presets))] string preset)
        {
            LayoutEditing editing = Make(preset);
            editing.CollectHandles(_points);
            HandlePoint point = _points[0];
            string before = editing.Layout.Definition.ToJson();
            editing.PressHandle(point.Id);
            for (int i = 0; i < 60; i++) editing.PullHandle(point.Position + new Vector3(Mathf.Sin(i), Mathf.Cos(i * 0.7f), Mathf.Sin(i * 1.3f)) * 0.1f, i * 0.05);
            editing.PullHandle(point.Position, 10.0);
            editing.ReleaseHandle();
            List<Vector3> placed = Places(editing);
            JsonUtility.FromJsonOverwrite(before, editing.Layout.Definition);
            editing.Layout.Rebuild(RuntimeElementFactory.Instance);
            Assert.LessOrEqual(Farthest(placed, Places(editing)), 1e-5f);
        }

        [Test]
        public void TheLayoutIsMadeAtMostThirtyTimesASecondAndOnceAtTheEnd()
        {
            LayoutEditing editing = Make(LayoutPresets.Marimba);
            int start = editing.Layout.Version;
            editing.PressHandle("line.end");
            Vector3 end = editing.Layout.Definition.line.end;
            editing.PullHandle(end, 0.0);
            Assert.AreEqual(start, editing.Layout.Version, "A hold that does not move makes nothing.");
            const int frames = 90;
            for (int i = 1; i <= frames; i++) editing.PullHandle(end + Vector3.right * (0.002f * i), i / 90.0);
            int made = editing.Layout.Version - start;
            Assert.That(made, Is.InRange(28, 31), "a second at 90 frames");
            editing.PullHandle(end + Vector3.right * 0.5f, 1.0001);
            Assert.AreEqual(made, editing.Layout.Version - start, "too soon");
            editing.ReleaseHandle();
            Assert.AreEqual(end.x + 0.5f, editing.Layout.Definition.line.end.x, 1e-6f, "The last place counts.");
            Assert.AreEqual(made + 1, editing.Layout.Version - start);
        }

        [Test]
        public void AHoldThatMovesNothingIsNoStep()
        {
            LayoutEditing editing = Make(LayoutPresets.Handpan);
            int made = editing.Layout.Version;
            Assert.IsTrue(editing.PressHandle("ring.radius"));
            editing.ReleaseHandle();
            Assert.AreEqual(0, _history.Count);
            Assert.AreEqual(made, editing.Layout.Version);
        }

        [Test]
        public void UndoingAPullLeavesTheScaleAlone()
        {
            LayoutEditing editing = Make(LayoutPresets.Harp);
            editing.PressHandle("line.bend");
            editing.PullHandle(new Vector3(0f, 0f, 0.3f), 1.0);
            editing.ReleaseHandle();
            editing.Layout.Change(d => d.pitches.scale = "dorian");
            _history.Undo();
            Assert.AreEqual("dorian", editing.Layout.Definition.pitches.scale);
            Assert.AreEqual(70f, editing.Layout.Definition.line.bend, 1e-4f);
        }

        [Test]
        public void AnotherArrangementChosenDuringAPullIsKept()
        {
            LayoutEditing editing = Make(LayoutPresets.Harp);
            editing.PressHandle("line.bend");
            editing.PullHandle(new Vector3(0f, 0f, 0.3f), 1.0);
            editing.Layout.Change(d => d.arrangement = ArrangementKind.Ring);
            float radius = editing.Layout.Definition.ring.radius;
            editing.PullHandle(new Vector3(0f, 0f, 0.4f), 2.0);
            editing.ReleaseHandle();
            Assert.AreEqual(ArrangementKind.Ring, editing.Layout.Definition.arrangement);
            Assert.AreEqual(radius, editing.Layout.Definition.ring.radius);
            Assert.IsFalse(editing.IsPulled);
        }

        [Test]
        public void AnObjectPlacedByHandIsLeftThere()
        {
            LayoutEditing editing = Make(LayoutPresets.Marimba);
            PitchedElement element = editing.Layout.ElementOf(editing.Layout.Slots[4].Id);
            editing.Layout.PinWhereItIs(element);
            editing.Layout.Rebuild(RuntimeElementFactory.Instance);
            Assert.IsNotNull(editing.Refusal(element.Id));
            Assert.IsFalse(editing.PressHandle(LayoutEditing.ObjectHandle(element.Id)));
            Assert.IsNull(editing.Refusal(editing.Layout.Slots[5].Id));
        }

        /// <summary>A ball inside a bar can be neither seen nor taken.</summary>
        [Test]
        public void NoHandleStandsInAnObject([ValueSource(nameof(Presets))] string preset)
        {
            LayoutEditing editing = Make(preset);
            editing.CollectHandles(_points);
            foreach (HandlePoint point in _points)
                foreach (LayoutSlot slot in editing.Layout.Slots)
                {
                    Vector3 local = Quaternion.Inverse(slot.Rotation) * (point.Stand - slot.Position), half = slot.Size * 0.5f;
                    Assert.IsFalse(Mathf.Abs(local.x) < half.x + 0.005f && Mathf.Abs(local.y) < half.y + 0.005f && Mathf.Abs(local.z) < half.z + 0.005f,
                        $"{preset}: {point.Id} at {point.Stand:F3} is in {slot.Label}");
                }
            Vector3 edge = editing.GetComponent<LayoutGrip>().FrontEdge();
            foreach (LayoutSlot slot in editing.Layout.Slots) Assert.GreaterOrEqual(slot.Position.y, edge.y, "The grip hangs below all of it.");
        }
    }
}
