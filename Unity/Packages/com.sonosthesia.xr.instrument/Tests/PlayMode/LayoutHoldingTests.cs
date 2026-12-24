using System.Collections;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.Tests;
using Sonosthesia.XR.Toolkit;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.XR.Instrument.Tests
{
    /// <summary>
    /// An instrument in the hands of devices a script moves: its points, its objects and its grip,
    /// near and far. They stand for the rig and its interactors, not for a headset.
    /// </summary>
    public sealed class LayoutHoldingTests : RigFixture
    {
        private static readonly Vector3 At = new(0f, 1.1f, 0.6f);

        private LayoutEditing Instrument(string preset, Vector3? at = null)
        {
            GameObject made = Made(new GameObject(LayoutPresets.Title(preset)));
            made.transform.position = at ?? At;
            PitchedLayout layout = made.AddComponent<PitchedLayout>();
            layout.Configure(LayoutPresets.MakeOrThrow(preset), AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath));
            layout.Rebuild();
            return made.AddComponent<LayoutEditing>();
        }

        private void Edit(LayoutEditing instrument)
        {
            Workspace.SetMode(XRMode.Edit);
            Workspace.Select(instrument.GetComponent<Selectable>());
        }

        private static HandleHold Handle(LayoutEditing instrument, string id)
        {
            HandleHold handle = instrument.GetComponent<HandleSet>().Handle(id);
            Assert.IsNotNull(handle, id);
            return handle;
        }

        /// <summary>Takes the tip of the right controller to a place, looking ahead.</summary>
        private IEnumerator Tip(Vector3 place, XRSide side = XRSide.Right, float seconds = 0.3f)
        {
            Devices.MoveTo(side, new Pose(place - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity), seconds);
            yield return Arrive();
        }

        [UnityTest]
        public IEnumerator HandlesShowOnTheSelectedInstrumentInEditOnly()
        {
            LayoutEditing a = Instrument(LayoutPresets.Handpan), b = Instrument(LayoutPresets.Marimba, new Vector3(0f, 1.1f, 2.5f));
            HandleSet handlesA = a.GetComponent<HandleSet>(), handlesB = b.GetComponent<HandleSet>();
            Assert.IsFalse(handlesA.IsShown);
            Workspace.SetMode(XRMode.Edit);
            Assert.IsFalse(handlesA.IsShown, "Not selected.");
            // Selected as a person does: pointed at, and the trigger.
            Devices.MoveTo(XRSide.Right, new Pose(new Vector3(0.1f, 1.3f, 0.1f), Quaternion.identity), 0.1f);
            yield return Arrive();
            Devices.PointAt(XRSide.Right, a.Layout.Slots[1].Position + a.transform.position, 0.1f);
            yield return Arrive(20);
            Devices.Trigger(XRSide.Right, true);
            yield return Frames(3);
            Devices.Trigger(XRSide.Right, false);
            yield return Frames(3);
            Assert.AreEqual(LayoutPresets.Title(LayoutPresets.Handpan), Workspace.Selected != null ? Workspace.Selected.Title : "nothing");
            Assert.IsTrue(handlesA.IsShown);
            Assert.AreEqual(1, handlesA.Count);
            Assert.IsTrue(a.GetComponent<LayoutGrip>().Grip.isActiveAndEnabled);

            Workspace.Select(b.GetComponent<Selectable>());
            Assert.IsFalse(handlesA.IsShown);
            Assert.AreEqual(3, handlesB.Count);
            Workspace.SetMode(XRMode.Perform);
            Assert.IsFalse(handlesB.IsShown);
            Assert.IsFalse(b.GetComponent<LayoutGrip>().Grip.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator APointIsPulledNearAndItsBallStaysInTheHand()
        {
            LayoutEditing harp = Instrument(LayoutPresets.Marimba);
            Edit(harp);
            yield return null;
            HandleHold end = Handle(harp, "line.end");
            Assert.AreEqual("end", end.Label);
            Vector3 ball = end.transform.position, was = harp.Layout.Definition.line.end;
            int made = harp.Layout.Version;
            yield return Tip(ball);
            // The bar under the ball is nearer to the hand than most of the ball's reach: the point wins.
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(end.IsHeld, "The point, and not the bar it stands at.");
            Assert.IsFalse(harp.GetComponent<LayoutHold>().IsHeld);
            Assert.LessOrEqual(Vector3.Distance(ball, end.transform.position), 1e-4f, "No jump.");
            Assert.AreEqual(made, harp.Layout.Version, "A hold that does not move makes nothing.");

            Vector3 by = new(-0.15f, 0.08f, 0.1f);
            Devices.MoveTo(XRSide.Right, new Pose(ball + by - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity), 0.5f);
            while (Devices.IsMoving) yield return null;
            yield return Frames(4);
            Vector3 flat = new(by.x, 0f, by.z);
            Assert.LessOrEqual(Vector3.Distance(ball + flat, end.transform.position), 0.001f, "It follows the hand, in its plane.");
            Assert.LessOrEqual((harp.Layout.Definition.line.end - was - flat).magnitude, 0.001f);
            Assert.That(harp.Layout.Version - made, Is.InRange(8, 18), "half a second at 30 a second at the most");
            StringAssert.StartsWith("end ", end.Label);
            Assert.AreEqual("", Handle(harp, "line.start").Label, "Names give way to the value.");
            yield return Grip(XRSide.Right, false);
            Assert.IsFalse(harp.IsPulled);
            Assert.AreEqual(1, Workspace.History.Count);
            Assert.AreEqual("end", end.Label);
            Assert.AreEqual("start", Handle(harp, "line.start").Label);
            Assert.IsTrue(Workspace.Undo());
            Assert.LessOrEqual((harp.Layout.Definition.line.end - was).magnitude, 1e-6f);
            Assert.LessOrEqual(Vector3.Distance(ball, end.transform.position), 1e-4f, "The ball is back too.");
        }

        [UnityTest]
        public IEnumerator WithTheTriggerAPointLeavesItsPlaneAndStaysThere()
        {
            LayoutEditing bars = Instrument(LayoutPresets.Marimba);
            Edit(bars);
            yield return null;
            HandleHold end = Handle(bars, "line.end");
            Vector3 ball = end.transform.position;
            yield return Tip(ball);
            yield return Grip(XRSide.Right, true);
            Devices.Trigger(XRSide.Right, true);
            yield return Frames(3);
            yield return Tip(ball + Vector3.up * 0.12f);
            Assert.AreEqual(0.12f, bars.Layout.Definition.line.end.y, 0.001f);
            Devices.Trigger(XRSide.Right, false);
            yield return Frames(4);
            yield return Tip(ball + new Vector3(0f, 0.2f, 0f), seconds: 0.1f);
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(0.12f, bars.Layout.Definition.line.end.y, 0.001f, "In the plane it was brought to.");
            Assert.AreEqual(1, Workspace.History.Count);
        }

        [UnityTest]
        public IEnumerator APointIsPulledAtTheEndOfTheRay()
        {
            LayoutEditing bells = Instrument(LayoutPresets.Handpan, new Vector3(0f, 1f, 2.5f));
            Edit(bells);
            yield return null;
            HandleHold radius = Handle(bells, "ring.radius");
            float was = bells.Layout.Definition.ring.radius;
            Devices.MoveTo(XRSide.Right, new Pose(new Vector3(0.2f, 1.4f, 0.2f), Quaternion.identity), 0.1f);
            yield return Arrive();
            Devices.PointAt(XRSide.Right, radius.transform.position, 0.2f);
            yield return Arrive(20);
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(radius.IsHeld);
            Assert.AreEqual(was, bells.Layout.Definition.ring.radius, 1e-6f);
            Devices.PointAt(XRSide.Right, radius.transform.position + Vector3.right * 0.15f, 0.5f);
            yield return Arrive(20);
            Assert.AreEqual(was + 0.15f, bells.Layout.Definition.ring.radius, 0.02f, "At the end of a ray of 2.3 m it goes where the ray points, nearly.");
            StringAssert.StartsWith("radius ", radius.Label);
            yield return Grip(XRSide.Right, false);
            Workspace.Undo();
            Assert.AreEqual(was, bells.Layout.Definition.ring.radius, 1e-6f);
        }

        [UnityTest]
        public IEnumerator AnObjectPullsTheWholeRing()
        {
            LayoutEditing bells = Instrument(LayoutPresets.Handpan);
            Workspace.SetMode(XRMode.Edit);
            LayoutHold hold = bells.GetComponent<LayoutHold>();
            LayoutSlot left = default;
            foreach (LayoutSlot slot in bells.Layout.Slots)
                if (slot.Position.x < left.Position.x) left = slot;
            Vector3 pad = bells.transform.TransformPoint(left.Position), out1 = new Vector3(left.Position.x, 0f, left.Position.z).normalized;
            yield return Tip(pad, XRSide.Left);
            yield return Grip(XRSide.Left, true);
            Assert.IsTrue(hold.IsHeld);
            Assert.AreEqual(bells.GetComponent<Selectable>(), Workspace.Selected, "Held is selected.");
            yield return Tip(pad + out1 * 0.1f, XRSide.Left);
            Assert.AreEqual(0.3f, bells.Layout.Definition.ring.radius, 0.001f);
            Assert.AreEqual("radius 300 mm", hold.Said);
            yield return Grip(XRSide.Left, false);
            Assert.AreEqual("", hold.Said);
            Assert.AreEqual("Handpan: radius 300 mm", Workspace.History.NextUndo.Name);
        }

        [UnityTest]
        public IEnumerator AKeyIsNotPulledAndSaysWhy()
        {
            LayoutEditing keys = Instrument(LayoutPresets.Keyboard);
            Workspace.SetMode(XRMode.Edit);
            string before = keys.Layout.Definition.ToJson();
            Vector3 key = keys.transform.TransformPoint(keys.Layout.Slots[3].Position);
            yield return Tip(key);
            yield return Grip(XRSide.Right, true);
            LayoutHold hold = keys.GetComponent<LayoutHold>();
            Assert.IsTrue(hold.IsHeld);
            Assert.AreEqual("a key keeps its place", hold.Said);
            yield return Tip(key + Vector3.right * 0.1f);
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(before, keys.Layout.Definition.ToJson());
            Assert.AreEqual(0, Workspace.History.Count);
        }

        [UnityTest]
        public IEnumerator TheGripMovesTheWholeUprightAndMakesNothingAgain()
        {
            LayoutEditing bars = Instrument(LayoutPresets.Marimba);
            Edit(bars);
            yield return null;
            Movable grip = bars.GetComponent<LayoutGrip>().Grip;
            int made = bars.Layout.Version;
            Pose start = PoseOf(bars), taken = new(grip.transform.position - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity);
            Devices.MoveTo(XRSide.Right, taken, 0.3f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(grip.IsHeld);
            Same(start, PoseOf(bars), what: "no jump:");
            Devices.MoveTo(XRSide.Right, new Pose(taken.position + new Vector3(0.1f, 0.15f, 0.05f), Quaternion.Euler(30f, 40f, 25f)), 0.5f);
            yield return Arrive();
            Assert.Greater(Vector3.Distance(start.position, bars.transform.position), 0.1f);
            Assert.LessOrEqual(Vector3.Angle(Vector3.up, bars.transform.up), 0.01f, "It stays upright.");
            Assert.Greater(Quaternion.Angle(start.rotation, bars.transform.rotation), 20f);
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(made, bars.Layout.Version);
            Assert.AreEqual("Move Marimba", Workspace.History.NextUndo.Name);
            Workspace.Undo();
            Same(start, PoseOf(bars), 1e-5f, 0.01f, "undone:");
        }

        [UnityTest]
        public IEnumerator NothingOfItIsHeldInPerform()
        {
            LayoutEditing bells = Instrument(LayoutPresets.Handpan);
            string before = bells.Layout.Definition.ToJson();
            Pose start = PoseOf(bells);
            Vector3 pad = bells.transform.TransformPoint(bells.Layout.Slots[2].Position);
            yield return Tip(pad);
            yield return Grip(XRSide.Right, true);
            yield return Tip(pad + new Vector3(0.1f, 0.1f, 0.1f));
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(before, bells.Layout.Definition.ToJson());
            Same(start, PoseOf(bells), 1e-6f, 1e-3f);
            Assert.AreEqual(0, Workspace.History.Count);
            Assert.IsFalse(bells.GetComponent<HoldMarks>().IsShown, "No brackets while it is played.");
        }

        [UnityTest]
        public IEnumerator ObjectsMadeByAPullAnswerToo()
        {
            LayoutEditing pads = Instrument(LayoutPresets.GridInFourths);
            Edit(pads);
            yield return null;
            HandleHold columns = Handle(pads, "grid.columns");
            int before = pads.Layout.Slots.Count;
            Vector3 ball = columns.transform.position;
            yield return Tip(ball);
            yield return Grip(XRSide.Right, true);
            yield return Tip(ball + Vector3.right * 0.07f);
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(10, pads.Layout.Definition.grid.columns, "Half a cell to each side for each column.");
            Assert.Greater(pads.Layout.Slots.Count, before);
            yield return Frames(3);
            LayoutHold hold = pads.GetComponent<LayoutHold>();
            Assert.AreEqual(pads.Layout.Slots.Count, hold.colliders.Count, "One collider an object.");
            foreach (Collider part in hold.colliders) Assert.IsTrue(part != null);
            Vector2 cell = pads.Layout.Definition.grid.cell;
            LayoutSlot last = pads.Layout.Slots[0];
            foreach (LayoutSlot slot in pads.Layout.Slots)
                if (slot.Position.x - slot.Position.z > last.Position.x - last.Position.z) last = slot;
            Vector3 pad = pads.transform.TransformPoint(last.Position);
            yield return Tip(pad);
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(hold.IsHeld);
            yield return Tip(pad + Vector3.right * 0.05f);
            yield return Grip(XRSide.Right, false);
            Assert.Greater(pads.Layout.Definition.grid.cell.x, cell.x + 0.005f);
        }

        [UnityTest]
        public IEnumerator TwoHandsOnePullAndTheGripWithIt()
        {
            LayoutEditing bars = Instrument(LayoutPresets.Marimba);
            Edit(bars);
            yield return null;
            HandleHold end = Handle(bars, "line.end"), start = Handle(bars, "line.start");
            Vector3 right = end.transform.position;
            Devices.MoveTo(XRSide.Left, new Pose(start.transform.position - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity), 0.3f);
            yield return Tip(right);
            yield return Grip(XRSide.Right, true);
            yield return Grip(XRSide.Left, true);
            Assert.IsTrue(end.IsHeld);
            Assert.IsFalse(start.IsHeld, "One pull at a time.");
            Assert.IsFalse(bars.GetComponent<LayoutHold>().IsHeld);
            yield return Grip(XRSide.Left, false);
            Movable grip = bars.GetComponent<LayoutGrip>().Grip;
            yield return Tip(grip.transform.position, XRSide.Left);
            yield return Grip(XRSide.Left, true);
            Assert.IsTrue(grip.IsHeld);
            float length = (bars.Layout.Definition.line.end - bars.Layout.Definition.line.start).magnitude;
            Vector3 at = bars.transform.position;
            // Both hands go up and away together: the instrument with the one, and the point stays where it was in it.
            Devices.MoveTo(XRSide.Left, new Pose(Devices.PoseOf(XRSide.Left).position + new Vector3(0f, 0.1f, 0.05f), Quaternion.identity), 0.4f);
            Devices.MoveTo(XRSide.Right, new Pose(Devices.PoseOf(XRSide.Right).position + new Vector3(0f, 0.1f, 0.05f), Quaternion.identity), 0.4f);
            yield return Arrive();
            Assert.LessOrEqual(Vector3.Distance(at + new Vector3(0f, 0.1f, 0.05f), bars.transform.position), 0.001f);
            Assert.AreEqual(length, (bars.Layout.Definition.line.end - bars.Layout.Definition.line.start).magnitude, 0.002f);
            Devices.ReleaseAll();
            yield return Frames(4);
            Assert.IsFalse(Workspace.IsHolding);
            Assert.IsFalse(bars.IsPulled);
        }

        [UnityTest]
        public IEnumerator AHandLostEndsThePullWhereItWas()
        {
            LayoutEditing bars = Instrument(LayoutPresets.Marimba);
            Edit(bars);
            yield return null;
            HandleHold end = Handle(bars, "line.end");
            Vector3 ball = end.transform.position;
            yield return Tip(ball);
            yield return Grip(XRSide.Right, true);
            yield return Tip(ball + Vector3.right * 0.1f);
            Vector3 pulled = bars.Layout.Definition.line.end;
            Devices.Track(XRSide.Right, false);
            yield return Frames(30);
            Assert.IsFalse(bars.IsPulled);
            Assert.LessOrEqual((pulled - bars.Layout.Definition.line.end).magnitude, 1e-5f);
            Assert.AreEqual(1, Workspace.History.Count);
        }
    }
}
