using System.Collections;
using NUnit.Framework;
using Sonosthesia.XR;
using Sonosthesia.XR.Tests;
using Sonosthesia.XR.Toolkit;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>
    /// Phase 1, S2: a cube taken near and far by a script, twenty times, and once through the
    /// Toolkit's own simulator with its inputs set by code. Says how far off the worst run was.
    /// </summary>
    [Explicit, Category("Spike")]
    public sealed class ControllerSpike : RigFixture
    {
        [TearDown]
        public void GiveTheFocusBack() => TellFocus(Application.isFocused);

        private static Pose Hand(float x, float y, float z, float pitch = 0f, float yaw = 0f, float roll = 0f) =>
            new(new Vector3(x, y, z), Quaternion.Euler(pitch, yaw, roll));

        [UnityTest, Timeout(300000)]
        public IEnumerator TwentyRunsNearAndFar([Values] bool focus)
        {
            TellFocus(focus);
            Workspace.SetMode(XRMode.Edit);
            float worstNear = 0f, worstFar = 0f, worstNearTurn = 0f, worstFarTurn = 0f;
            int held = 0;
            for (int run = 0; run < 20; run++)
            {
                float yaw = 7f * run - 60f;
                for (int far = 0; far < 2; far++)
                {
                    Movable cube = Cube(new Vector3(0.2f, 1.2f, far == 0 ? 0.5f : 1.5f + 0.15f * run), 0.15f, Quaternion.Euler(0f, yaw, 0f));
                    Pose start = PoseOf(cube);
                    Pose taken = far == 0 ? Hand(0.2f, 1.2f, 0.4f) : Hand(0.2f, 1.2f, 0.2f);
                    Pose put = far == 0 ? Hand(-0.2f, 1.4f, 0.3f, 10f, yaw * 0.5f, 20f) : Hand(0.2f, 1.2f, 0.2f, -6f, -15f + run);
                    Devices.MoveTo(XRSide.Right, taken, 0.2f);
                    yield return Arrive(far == 0 ? 4 : 40);
                    yield return Grip(XRSide.Right, true);
                    if (cube.IsHeld) held++;
                    Devices.MoveTo(XRSide.Right, put, 0.4f);
                    yield return Arrive(far == 0 ? 4 : 60);
                    Pose expected = Carried(start, taken, put), now = PoseOf(cube);
                    float off = Vector3.Distance(expected.position, now.position), turn = Quaternion.Angle(expected.rotation, now.rotation);
                    if (far == 0) { worstNear = Mathf.Max(worstNear, off); worstNearTurn = Mathf.Max(worstNearTurn, turn); }
                    else { worstFar = Mathf.Max(worstFar, off); worstFarTurn = Mathf.Max(worstFarTurn, turn); }
                    yield return Grip(XRSide.Right, false);
                    Object.Destroy(cube.gameObject);
                    yield return null;
                }
            }
            string result = $"S2 {(focus ? "with" : "without")} the focus: held {held}/40; near worst {worstNear * 1000f:F3} mm {worstNearTurn:F3} deg; far worst {worstFar * 1000f:F3} mm {worstFarTurn:F3} deg";
            SpikeReport.Write(result);
            Assert.AreEqual(40, held, result);
            Assert.LessOrEqual(Mathf.Max(worstNear, worstFar), 0.001f, result);
            Assert.LessOrEqual(Mathf.Max(worstNearTurn, worstFarTurn), 0.5f, result);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator TheToolkitsSimulatorWithItsInputsSetByCode([Values] bool focus)
        {
            TellFocus(focus);
            Devices.gameObject.SetActive(false);
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/XR Interaction Simulator.prefab");
            GameObject made = Made(Object.Instantiate(prefab));
            XRInteractionSimulator simulator = made.GetComponent<XRInteractionSimulator>();
            Workspace.SetMode(XRMode.Edit);
            // Its first second is spent on nothing, so that a mouse does not turn the head at the start.
            yield return Frames(80);
            simulator.targetedDeviceInput = TargetedDevices.RightDevice;
            yield return Frames(3);
            XRRigHand right = null;
            foreach (XRRigHand hand in Rig.GetComponentsInChildren<XRRigHand>()) if (hand.Side == XRSide.Right) right = hand;
            Assert.IsTrue(right.IsPresent, "The simulator's controller is not seen by the rig.");
            Pose taken = right.Pose;
            Movable cube = Cube(taken.position + taken.rotation * new Vector3(0f, 0f, 0.1f), 0.1f);
            Pose start = PoseOf(cube);
            yield return Frames(3);
            simulator.gripInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            simulator.gripInput.QueueManualState(true, 1f);
            yield return Frames(4);
            Assert.IsTrue(cube.IsHeld, "The simulator's grip did not take the cube.");
            simulator.translateXInput.inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue;
            simulator.translateXInput.manualValue = 1f;
            yield return Frames(30);
            simulator.translateXInput.manualValue = 0f;
            yield return Frames(4);
            Pose put = right.Pose;
            float went = Vector3.Distance(taken.position, put.position);
            Same(Carried(start, taken, put), PoseOf(cube), what: "carried by the simulator:");
            simulator.gripInput.QueueManualState(false, 0f);
            yield return Frames(4);
            Assert.IsFalse(cube.IsHeld);
            string result = $"S2 simulator, {(focus ? "with" : "without")} the focus: carried {went:F3} m";
            SpikeReport.Write(result);
            Assert.Greater(went, 0.02f);
        }
    }
}
