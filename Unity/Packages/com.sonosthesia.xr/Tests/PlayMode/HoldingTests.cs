using System.Collections;
using NUnit.Framework;
using Sonosthesia.XR.Toolkit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// What a hand does to a movable object, by devices a script moves: near, far, with two hands,
    /// and when a hand is lost. They stand for the rig and the interactors, not for a headset.
    /// </summary>
    public sealed class HoldingTests : RigFixture
    {
        private static Pose Hand(float x, float y, float z, float pitch = 0f, float yaw = 0f, float roll = 0f) =>
            new(new Vector3(x, y, z), Quaternion.Euler(pitch, yaw, roll));

        [UnityTest]
        public IEnumerator NothingIsHeldInPerform()
        {
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
            Pose before = PoseOf(cube);
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Assert.IsFalse(cube.IsHeld);
            Devices.MoveTo(XRSide.Right, Hand(0.5f, 1.4f, 0.3f), 0.2f);
            yield return Arrive();
            Same(before, PoseOf(cube), 1e-6f, 1e-3f);
            Assert.IsNull(Workspace.History.NextUndo);
        }

        [UnityTest]
        public IEnumerator NearGrabCarriesTheObjectAndIsOneStep()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f), rotation: Quaternion.Euler(0f, 30f, 0f));
            Pose start = PoseOf(cube);
            Pose taken = Hand(0.2f, 1.2f, 0.42f);
            Devices.MoveTo(XRSide.Right, taken, 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(cube.IsHeld);
            Same(start, PoseOf(cube), what: "at the grab, no jump:");
            Assert.AreEqual("Cube", Workspace.Selected.Title);
            Assert.IsFalse(Workspace.SetMode(XRMode.Perform), "The mode changed during a hold.");

            Pose put = Hand(-0.1f, 1.45f, 0.35f, 20f, -40f, 15f);
            Devices.MoveTo(XRSide.Right, put, 0.5f);
            yield return Arrive();
            Pose expected = Carried(start, taken, put);
            Same(expected, PoseOf(cube), what: "carried:");
            yield return Grip(XRSide.Right, false);
            Assert.IsFalse(cube.IsHeld);
            Assert.IsFalse(Workspace.IsHolding);
            Devices.MoveTo(XRSide.Right, taken, 0.1f);
            yield return Arrive();
            Same(expected, PoseOf(cube), what: "left there:");

            Assert.AreEqual("Move Cube", Workspace.History.NextUndo.Name);
            Assert.AreEqual(1, Workspace.History.Count);
            Assert.IsTrue(Workspace.Undo());
            Same(start, PoseOf(cube), 1e-5f, 0.01f, "undone:");
            Assert.IsTrue(Workspace.Redo());
            Same(expected, PoseOf(cube), what: "done again:");
        }

        [UnityTest]
        public IEnumerator FarGrabCarriesTheObjectAtTheEndOfTheRay()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 3f), 0.2f);
            Pose start = PoseOf(cube);
            Pose taken = Hand(0.2f, 1.2f, 0.25f);
            Devices.MoveTo(XRSide.Right, taken, 0.2f);
            yield return Arrive(30);
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(cube.IsHeld);
            Same(start, PoseOf(cube), what: "at the grab, no jump:");
            Pose put = Hand(0.2f, 1.2f, 0.25f, -5f, -20f);
            Devices.MoveTo(XRSide.Right, put, 0.5f);
            yield return Arrive(60);
            Same(Carried(start, taken, put), PoseOf(cube), what: "carried:");
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(1, Workspace.History.Count);
        }

        [UnityTest]
        public IEnumerator AFarObjectIsFetchedByPullingTheHand()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 3f), 0.2f);
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.6f), 0.2f);
            yield return Arrive(30);
            yield return Grip(XRSide.Right, true);
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.2f), 0.4f);
            // The Toolkit takes the hand's speed over the last frames, so it needs a few to stop.
            yield return Arrive(30);
            Assert.Less(cube.transform.position.z, 2f, "A pull of 40 cm brought it no nearer than a metre.");
            float left = cube.transform.position.z;
            yield return Frames(40);
            Assert.AreEqual(left, cube.transform.position.z, 0.01f, "It went on after the hand stopped.");
        }

        [UnityTest]
        public IEnumerator TwoHandsTurnTheObjectWithTheLineBetweenThem()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0f, 1.2f, 0.5f), 0.2f);
            Pose start = PoseOf(cube);
            Devices.MoveTo(XRSide.Left, Hand(-0.13f, 1.2f, 0.45f), 0.2f);
            Devices.MoveTo(XRSide.Right, Hand(0.13f, 1.2f, 0.45f), 0.2f);
            yield return Arrive();
            Devices.Grip(XRSide.Left, true);
            yield return Grip(XRSide.Right, true);
            Assert.AreEqual(2, cube.interactorsSelecting.Count);
            Same(start, PoseOf(cube), what: "at the grab, no jump:");
            // The attach points are at the tips, 5 cm before the hands: the line between them turns
            // 90 degrees about its middle.
            Vector3 middle = new(0f, 1.2f, 0.5f);
            Devices.MoveTo(XRSide.Left, new Pose(middle + new Vector3(0f, 0f, 0.13f) - Vector3.forward * 0.05f, Quaternion.identity), 0.5f);
            Devices.MoveTo(XRSide.Right, new Pose(middle + new Vector3(0f, 0f, -0.13f) - Vector3.forward * 0.05f, Quaternion.identity), 0.5f);
            yield return Arrive();
            Assert.LessOrEqual(Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), cube.transform.rotation), 0.5f, cube.transform.rotation.eulerAngles.ToString("F2"));
            Assert.LessOrEqual(Vector3.Distance(middle, cube.transform.position), 0.001f);
            Assert.AreEqual(0.2f, cube.transform.localScale.x, 1e-6f);

            Pose two = PoseOf(cube);
            yield return Grip(XRSide.Left, false);
            Assert.IsTrue(cube.IsHeld);
            Same(two, PoseOf(cube), what: "one hand left, no jump:");
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(1, Workspace.History.Count, "From the first hand to the last is one step.");
        }

        [UnityTest]
        public IEnumerator AHandLostLeavesTheObjectWhereItWas()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Devices.MoveTo(XRSide.Right, Hand(0.3f, 1.3f, 0.42f), 0.2f);
            yield return Arrive();
            Pose there = PoseOf(cube);

            // A gap shorter than the grace changes nothing.
            Devices.Track(XRSide.Right, false);
            yield return Frames(6);
            Assert.IsTrue(cube.IsHeld);
            Devices.Track(XRSide.Right, true);
            yield return Frames(3);
            Assert.IsTrue(cube.IsHeld);

            Devices.Track(XRSide.Right, false);
            Devices.MoveTo(XRSide.Right, Hand(1f, 1f, 1f));
            yield return Frames(Mathf.CeilToInt(XRRigHand.Grace / Frame) + 3);
            Assert.IsFalse(cube.IsHeld);
            Same(there, PoseOf(cube), what: "left where it was:");
            Assert.AreEqual(1, Workspace.History.Count);
            Workspace.Undo();
            Assert.LessOrEqual(Vector3.Distance(new Vector3(0.2f, 1.2f, 0.5f), cube.transform.position), 1e-4f);

            // Seen again with the grip still pressed: it takes nothing until it is pressed anew.
            Devices.Track(XRSide.Right, true);
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f));
            yield return Frames(6);
            Assert.IsFalse(cube.IsHeld);
        }

        [UnityTest]
        public IEnumerator PointingAndPressingSelectsInBothModes()
        {
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 2f), 0.3f);
            foreach (XRMode mode in new[] { XRMode.Perform, XRMode.Edit })
            {
                Workspace.SetMode(mode);
                Workspace.Select(null);
                Devices.PointAt(XRSide.Right, cube.transform.position, 0.1f);
                yield return Arrive(20);
                Devices.Trigger(XRSide.Right, true);
                yield return Frames(3);
                Devices.Trigger(XRSide.Right, false);
                yield return Frames(3);
                Assert.IsNotNull(Workspace.Selected, mode.ToString());
                Assert.IsFalse(cube.IsHeld);
            }
        }

        /// <summary>
        /// With another window in front, or the screen locked, Unity tells the Input System that the
        /// focus is gone, and devices that do not run in the background stop (Phase 1, S2). The same
        /// message is sent here, as no test should move the user's windows.
        /// </summary>
        [UnityTest]
        public IEnumerator AThingIsHeldAndMovedWithoutTheFocus()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
            try
            {
                TellFocus(false);
                yield return Frames(3);
                foreach (InputDevice device in InputSystem.devices)
                    if (device is XRSimulatedController or XRSimulatedHMD) Assert.IsTrue(device.enabled, device.name);
                    else Assert.IsFalse(device.enabled, $"{device.name}: the message was not understood, so this test shows nothing.");
                Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
                yield return Arrive();
                yield return Grip(XRSide.Right, true);
                Assert.IsTrue(cube.IsHeld);
                Devices.MoveTo(XRSide.Right, Hand(0.3f, 1.3f, 0.42f), 0.2f);
                yield return Arrive();
                yield return Grip(XRSide.Right, false);
                Assert.LessOrEqual(Vector3.Distance(new Vector3(0.3f, 1.3f, 0.5f), cube.transform.position), 0.001f);
            }
            finally
            {
                TellFocus(Application.isFocused);
            }
        }

        /// <summary>The focus goes at each moment of a hold, as when the user clicks another window; the next holds work.</summary>
        [UnityTest]
        public IEnumerator TheFocusLostDuringAHoldStopsNoLaterOne([Values("before the grip", "while held", "after", "after a click")] string when)
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>("A User's Mouse");
            Workspace.SetMode(XRMode.Edit);
            try
            {
                for (int run = 0; run < 3; run++)
                {
                    Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
                    Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
                    yield return Arrive();
                    if (run == 1 && when == "before the grip") TellFocus(false);
                    yield return Grip(XRSide.Right, true);
                    Assert.IsTrue(cube.IsHeld, $"Hold {run}.");
                    Devices.MoveTo(XRSide.Right, Hand(0.3f, 1.3f, 0.42f), 0.2f);
                    yield return Frames(5);
                    if (run == 1 && when == "while held") TellFocus(false);
                    yield return Arrive();
                    if (run != 1) Assert.LessOrEqual(Vector3.Distance(new Vector3(0.3f, 1.3f, 0.5f), cube.transform.position), 0.001f, $"Hold {run}.");
                    yield return Grip(XRSide.Right, false);
                    if (run == 1 && when.StartsWith("after"))
                    {
                        // An event right before the message makes the Input System reset every action.
                        if (when == "after a click") InputSystem.QueueStateEvent(mouse, new MouseState { delta = Vector2.one }.WithButton(MouseButton.Left));
                        TellFocus(false);
                        // Longer than a hand may be out of sight.
                        yield return Frames(30);
                    }
                    Object.Destroy(cube.gameObject);
                    yield return null;
                }
                Pose head = new(new Vector3(0.3f, 1.4f, -0.2f), Quaternion.Euler(10f, 20f, 0f));
                Devices.MoveHead(head);
                yield return Frames(3);
                Assert.LessOrEqual(Vector3.Distance(head.position, Rig.Camera.transform.position), 0.001f, "The head stopped.");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                TellFocus(Application.isFocused);
            }
        }

        /// <summary>
        /// The same click, and then a hand that only turns, as when it points: nothing says where it is
        /// again, and its ray must not start from the middle of the rig. Nor may a still head turn back.
        /// </summary>
        [UnityTest]
        public IEnumerator AClickElsewhereMovesNoStillHand()
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>("A User's Mouse");
            try
            {
                XRRigHand right = null;
                foreach (XRRigHand hand in Rig.GetComponentsInChildren<XRRigHand>(true)) if (hand.Side == XRSide.Right) right = hand;
                Devices.MoveHead(new Pose(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(15f, 30f, 0f)));
                yield return Frames(5);
                Pose hands = PoseOf(right), head = PoseOf(Rig.Camera);
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = Vector2.one }.WithButton(MouseButton.Left));
                TellFocus(false);
                yield return Frames(10);
                Same(hands, PoseOf(right), what: "The hand");
                Same(head, PoseOf(Rig.Camera), what: "The head");
                XRTrackingGuard guard = Rig.GetComponent<XRTrackingGuard>();
                int restarts = guard.Restarts;
                Assert.Greater(restarts, 0, "Nothing was reset, so this test shows nothing.");
                yield return Frames(30);
                Assert.AreEqual(restarts, guard.Restarts, "Each is started again once, and not in every frame.");
                Vector3 target = new(0.5f, 1.4f, 2f);
                Devices.PointAt(XRSide.Right, target, 0.1f);
                yield return Arrive();
                Same(new Pose(hands.position, Quaternion.LookRotation(target - hands.position)), PoseOf(right), what: "The hand that turned");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                TellFocus(Application.isFocused);
            }
        }

        [UnityTest]
        public IEnumerator TheUpperButtonChangesTheMode()
        {
            Devices.UpperButton(XRSide.Left, true);
            yield return Frames(3);
            Assert.AreEqual(XRMode.Edit, Workspace.Mode);
            Devices.UpperButton(XRSide.Left, false);
            yield return Frames(3);
            Devices.UpperButton(XRSide.Right, true);
            yield return Frames(3);
            Assert.AreEqual(XRMode.Perform, Workspace.Mode);
        }

        [UnityTest]
        public IEnumerator ABodyIsHeldStillAndGivenBackToPhysics()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
            Rigidbody body = cube.gameObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(body.isKinematic);
            Devices.MoveTo(XRSide.Right, Hand(0.3f, 1.3f, 0.42f), 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, false);
            Assert.IsFalse(body.isKinematic);
            yield return Frames(20);
            Assert.LessOrEqual(Vector3.Distance(new Vector3(0.3f, 1.3f, 0.5f), cube.transform.position), 0.001f, "It went on with a speed of its own.");
        }

        [UnityTest]
        public IEnumerator AnObjectOnARailStaysOnIt()
        {
            Workspace.SetMode(XRMode.Edit);
            Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
            cube.Configure(new MoveRules { path = MovePath.Line, axis = Vector3.right, turn = MoveTurn.None });
            Devices.MoveTo(XRSide.Right, Hand(0.2f, 1.2f, 0.42f), 0.2f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Devices.MoveTo(XRSide.Right, Hand(-0.2f, 1.5f, 0.3f, 30f, 30f, 30f), 0.4f);
            yield return Arrive();
            Vector3 at = cube.transform.position;
            Assert.AreEqual(1.2f, at.y, 1e-4f);
            Assert.AreEqual(0.5f, at.z, 1e-4f);
            Assert.Less(at.x, 0f);
            Assert.AreEqual(Quaternion.identity, cube.transform.rotation);
        }
    }
}
