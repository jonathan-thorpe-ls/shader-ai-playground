using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels.XR;
using Sonosthesia.XR;
using Sonosthesia.XR.Tests;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.Hands;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>
    /// Phase 1, S3: the simulator's hands. Which poses they give for each of its expressions, and
    /// whether Control Channels' hand provider reads them. It writes what it sees and asserts only
    /// that a hand is there.
    /// </summary>
    [Explicit, Category("Spike")]
    public sealed class HandSpike : RigFixture
    {
        [UnityTest, Timeout(120000)]
        public IEnumerator TheSimulatorsHands()
        {
            Devices.gameObject.SetActive(false);
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/XR Interaction Simulator.prefab");
            GameObject made = Made(Object.Instantiate(prefab));
            XRInteractionSimulator simulator = made.GetComponent<XRInteractionSimulator>();
            yield return Frames(80);
            simulator.targetedDeviceInput = TargetedDevices.RightDevice;
            // The right bracket: once to hold the right device, again to go from controllers to hands.
            simulator.toggleManipulateRightInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
            for (int i = 0; i < 3 && simulator.deviceLifecycleManager.deviceMode != SimulatedDeviceLifecycleManager.DeviceMode.Hand; i++)
            {
                simulator.toggleManipulateRightInput.QueueManualState(true, 1f);
                yield return Frames(2);
                simulator.toggleManipulateRightInput.QueueManualState(false, 0f);
                yield return Frames(3);
            }
            yield return Frames(10);
            SpikeReport.Write("S3 mode: " + simulator.deviceLifecycleManager.deviceMode);
            List<XRHandSubsystem> subsystems = new();
            SubsystemManager.GetSubsystems(subsystems);
            string found = "";
            foreach (XRHandSubsystem s in subsystems) found += $"{s.subsystemDescriptor.id} running={s.running} right={s.rightHand.isTracked}; ";
            XRHandsPoseProvider provider = Made(new GameObject("Hands")).AddComponent<XRHandsPoseProvider>();
            HandState state = new();
            void Say(string when)
            {
                provider.ReadHand(HandSide.Right, state);
                string row = $"S3 {when}: tracked={state.Tracked} pinch={state.Pinch:F2} grip={state.Grip:F2} index={state[HandJoint.IndexTip].position:F3} thumb={state[HandJoint.ThumbTip].position:F3}";
                SpikeReport.Write(row);
            }
            SpikeReport.Write("S3 subsystems: " + found);
            Say("at rest");
            foreach (SimulatedHandExpression expression in simulator.handPlaybackManager.simulatedHandExpressions)
            {
                expression.toggleInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
                // The first press loads the recording, the second plays it to its closed end.
                float pinch = 0f, grip = 0f;
                for (int press = 0; press < 2; press++)
                {
                    expression.toggleInput.QueueManualState(true, 1f);
                    yield return Frames(2);
                    expression.toggleInput.QueueManualState(false, 0f);
                    for (int i = 0; i < 100; i++)
                    {
                        yield return null;
                        provider.ReadHand(HandSide.Right, state);
                        pinch = Mathf.Max(pinch, state.Pinch);
                        grip = Mathf.Max(grip, state.Grip);
                    }
                }
                SpikeReport.Write($"S3 {expression.name}: most pinch {pinch:F2}, most grip {grip:F2}");
                Say(expression.name);
            }
            Assert.IsNotEmpty(subsystems, "No hand subsystem.");
        }
    }
}
