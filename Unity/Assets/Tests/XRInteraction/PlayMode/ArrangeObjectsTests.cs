using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.XR;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XRInteraction.Demos;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR;

namespace Sonosthesia.XRInteraction.SceneTests
{
    /// <summary>
    /// <c>1 Arrange Objects</c> plays by itself, as when nobody is there: the script moves simulated
    /// controllers through every kind of hold. It stands for the scene and its rig, not for a headset.
    /// </summary>
    public sealed class ArrangeObjectsTests : SceneFixture
    {
        protected override string ScenePath => "Assets/Scenes/XRInteraction/Phase1/1 Arrange Objects.unity";

        [UnityTest, Timeout(300000)]
        public IEnumerator TheSceneShowsEveryKindOfHoldAndUndoesThemAll()
        {
            yield return Load();
            yield return null;
            SimulationDirector director = Object.FindAnyObjectByType<SimulationDirector>();
            XRWorkspace workspace = Object.FindAnyObjectByType<XRWorkspace>();
            Assert.AreEqual(XRMode.Perform, workspace.Mode, "D6: a scene starts in Perform.");
            Assert.IsFalse(XRSettings.isDeviceActive, "XR never starts by itself.");

            Movable[] movables = Object.FindObjectsByType<Movable>();
            Pose[] before = new Pose[movables.Length];
            for (int i = 0; i < movables.Length; i++) before[i] = new Pose(movables[i].transform.position, movables[i].transform.rotation);

            director.HeedsPeople = false;
            director.Begin();
            Assert.IsTrue(director.IsShowing);
            string last = "";
            int most = 0, frames = 0;
            bool edited = false, two = false;
            string[] moved = null;
            while (frames++ < 72 * 60)
            {
                yield return null;
                Assert.IsTrue(director.IsShowing, "The show was interrupted.");
                if (workspace.History.Count > most) most = workspace.History.Count;
                if (moved == null && most == 5 && workspace.Selected != null && AllReleased(movables)) moved = Moved(movables, before);
                foreach (Movable movable in movables) two |= movable.interactorsSelecting.Count == 2;
                if (director.Show.Now != last)
                {
                    if (last != "") Capture(last);
                    last = director.Show.Now;
                }
                if (workspace.IsEditing) edited = true;
                else if (edited) break;
            }
            Assert.IsTrue(edited, "It never went to Edit.");
            Assert.AreEqual(5, most, "Five holds are five steps.");
            CollectionAssert.AreEquivalent(new[] { "Cube", "Pillar", "Slider", "Crate", "Board" }, moved, "Each step moved the thing it says.");
            Assert.IsTrue(two, "Nothing was held with two hands.");
            Assert.IsNull(workspace.History.NextUndo, "Everything was undone.");
            for (int i = 0; i < movables.Length; i++)
            {
                Assert.LessOrEqual(Vector3.Distance(before[i].position, movables[i].transform.position), 1e-4f, movables[i].name);
                Assert.LessOrEqual(Quaternion.Angle(before[i].rotation, movables[i].transform.rotation), 0.05f, movables[i].name);
            }
        }

        /// <summary>
        /// The keys the sign names, pressed one after the other as a person would, through the
        /// Toolkit's own simulator: a controller chosen, moved to the cube, the mode, a hold, an undo.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TheKeysOfTheSignDoWhatItSays()
        {
            yield return Load();
            Scene scene = SceneManager.GetActiveScene();
            Object.FindAnyObjectByType<SimulationDirector>().IdleSeconds = 1000f;
            XRWorkspace workspace = XRWorkspace.Of(scene);
            Movable cube = null;
            foreach (Movable movable in Object.FindObjectsByType<Movable>()) if (movable.name == "Cube") cube = movable;
            XRRigHand right = null;
            foreach (XRRigHand hand in Object.FindObjectsByType<XRRigHand>()) if (hand.Side == XRSide.Right) right = hand;
            XRRigHand left = null;
            Movable board = null;
            foreach (XRRigHand hand in Object.FindObjectsByType<XRRigHand>()) if (hand.Side == XRSide.Left) left = hand;
            foreach (Movable movable in Object.FindObjectsByType<Movable>()) if (movable.name == "Board") board = movable;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("A User's Keyboard");
            try
            {
                keyboard.MakeCurrent();
                IEnumerator Hold(int frames, params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    for (int i = 0; i < frames; i++) yield return null;
                }
                IEnumerator Press(params Key[] keys)
                {
                    yield return Hold(4, keys);
                    yield return Hold(4);
                }
                // The simulator spends its first second on nothing.
                yield return Hold(90);
                Vector3 seen = right.GetComponentInParent<XROrigin>().Camera.WorldToViewportPoint(cube.transform.position);
                Assert.IsTrue(seen.z > 0f && seen.y > 0.1f && seen.x is > 0f and < 1f, $"The table is not in view at the start: {seen}.");
                CaptureSimulator("Start");
                yield return Press(Key.RightBracket);
                Assert.IsTrue(right.IsPresent, "The rig does not see the simulator's right controller.");
                Vector3 goal = cube.transform.position - Vector3.forward * 0.1f;
                XRRigHand moving = right;
                IEnumerator GoTo(Vector3 place, params Key[] with)
                {
                    for (int i = 0; i < 1500; i++)
                    {
                        Vector3 way = place - moving.transform.position;
                        if (way.magnitude < 0.02f) break;
                        List<Key> keys = new(with);
                        if (Mathf.Abs(way.x) > 0.01f) keys.Add(way.x > 0f ? Key.D : Key.A);
                        if (Mathf.Abs(way.y) > 0.01f) keys.Add(way.y > 0f ? Key.E : Key.Q);
                        if (Mathf.Abs(way.z) > 0.01f) keys.Add(way.z > 0f ? Key.W : Key.S);
                        yield return Hold(1, keys.ToArray());
                    }
                    yield return Hold(3, with);
                    Assert.Less(Vector3.Distance(place, moving.transform.position), 0.03f, "The keys did not bring the controller there.");
                }
                yield return GoTo(goal);
                yield return Press(Key.Digit2);
                Assert.IsTrue(workspace.IsEditing, "2: Edit.");
                Vector3 start = cube.transform.position;
                yield return Hold(5, Key.G);
                Assert.IsTrue(cube.IsHeld, "G: held.");
                yield return GoTo(goal + new Vector3(-0.1f, 0.2f, 0f), Key.G);
                CaptureSimulator("Held");
                yield return Hold(5);
                Assert.IsFalse(cube.IsHeld);
                Assert.AreSame(cube.GetComponent<Selectable>(), workspace.Selected);
                Assert.Greater(Vector3.Distance(start, cube.transform.position), 0.15f, "It followed the keys.");
                yield return Press(Key.U);
                Assert.Less(Vector3.Distance(start, cube.transform.position), 1e-4f, "U: undone.");
                yield return Press(Key.LeftShift, Key.U);
                Assert.Greater(Vector3.Distance(start, cube.transform.position), 0.15f, "Shift U: done again.");

                // Two hands: the right one keeps its grip when the other is chosen.
                Vector3 side = Vector3.right * 0.15f, before = Vector3.forward * 0.05f;
                yield return GoTo(board.transform.position + side - before);
                yield return Hold(5, Key.G);
                Assert.IsTrue(board.IsHeld, "G: the board is held.");
                yield return Hold(4, Key.G, Key.LeftBracket);
                Assert.IsTrue(board.IsHeld, "With the bracket down.");
                yield return Hold(4, Key.G);
                Assert.IsTrue(board.IsHeld, "With the bracket up again.");
                yield return Hold(4);
                Assert.IsTrue(board.IsHeld, "The right hand still holds it.");
                moving = left;
                yield return GoTo(board.transform.position - side - before);
                yield return Hold(5, Key.LeftShift, Key.G);
                Assert.AreEqual(2, board.interactorsSelecting.Count, "Held with two hands.");
                Quaternion turn = board.transform.rotation;
                yield return GoTo(left.transform.position + new Vector3(0f, 0.15f, 0f), Key.LeftShift, Key.G);
                Assert.Greater(Quaternion.Angle(turn, board.transform.rotation), 10f, "It turns with the line between the hands.");
                CaptureSimulator("Two Hands");
                yield return Hold(5);
                Assert.AreEqual(1, board.interactorsSelecting.Count, "The right hand goes on holding.");
                yield return Press(Key.RightBracket);
                Assert.IsFalse(board.IsHeld, "]: chosen again, it lets go.");
                yield return Press(Key.Digit2);
                Assert.IsFalse(workspace.IsEditing, "2: Perform.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator NothingAllocatesInAFrameAtRest([Values(XRMode.Perform, XRMode.Edit)] XRMode mode)
        {
            yield return AtRest(mode);
        }

        private static bool AllReleased(Movable[] movables)
        {
            foreach (Movable movable in movables) if (movable.IsHeld) return false;
            return true;
        }

        private static string[] Moved(Movable[] movables, Pose[] before)
        {
            List<string> moved = new();
            for (int i = 0; i < movables.Length; i++)
                if (Vector3.Distance(before[i].position, movables[i].transform.position) > 0.02f) moved.Add(movables[i].name);
            return moved.ToArray();
        }
    }
}
