using System.Collections;
using NUnit.Framework;
using Sonosthesia.XR;
using Sonosthesia.XR.Tests;
using Sonosthesia.XR.Toolkit;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>
    /// Phase 1, S2 again: the focus really lost and found while a script holds things. First between the
    /// Editor's own windows (which brings the Editor to the front), then to the application named in
    /// <see cref="Other"/>, in the middle of a run.
    /// </summary>
    [Explicit, Category("Spike")]
    public sealed class FocusSpike : RigFixture
    {
        private const string Other = "Visual Studio Code";

        [UnityTest, Timeout(120000)]
        public IEnumerator AnotherApplicationComesToTheFront()
        {
            Workspace.SetMode(XRMode.Edit);
            EditorWindow.FocusWindowIfItsOpen(System.Type.GetType("UnityEditor.GameView,UnityEditor"));
            yield return Frames(30);
            int held = 0;
            for (int run = 0; run < 12; run++)
            {
                if (run == 4) System.Diagnostics.Process.Start("/usr/bin/open", $"-a \"{Other}\"");
                Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
                Pose hand = new(new Vector3(0.2f, 1.2f, 0.42f), Quaternion.identity);
                Devices.MoveTo(XRSide.Right, hand, 0.2f);
                yield return Arrive();
                yield return Grip(XRSide.Right, true);
                if (cube.IsHeld) held++;
                Say(run.ToString(), cube, hand);
                Devices.MoveTo(XRSide.Right, new Pose(new Vector3(0f, 1.3f, 0.3f), Quaternion.identity), 0.4f);
                yield return Arrive();
                yield return Grip(XRSide.Right, false);
                Object.Destroy(cube.gameObject);
                yield return null;
            }
            Assert.AreEqual(12, held);
        }

        /// <summary>The user's own mouse and keys, in the middle of a run, with the focus lost by message.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TheUsersHandsAreOnTheMouse([Values("key, focus", "focus, key", "click, focus", "focus, click", "mouse at each frame", "focus back and forth, mouse at each frame")] string what)
        {
            Workspace.SetMode(XRMode.Edit);
            int held = 0;
            bool moving = false;
            void Key(bool down) => InputSystem.QueueStateEvent(Keyboard.current, down ? new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftCommand, UnityEngine.InputSystem.Key.Tab) : new UnityEngine.InputSystem.LowLevel.KeyboardState());
            void Click(bool down, int i = 0) => InputSystem.QueueStateEvent(Mouse.current, new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(100 + i % 50, 100), delta = new Vector2(1, 0) }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
            IEnumerator Wait(int frames)
            {
                for (int i = 0; i < frames || Devices.IsMoving; i++)
                {
                    if (moving) Click(false, i);
                    yield return null;
                }
            }
            TellFocus(true);
            yield return Frames(3);
            for (int run = 0; run < 6; run++)
            {
                Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
                Pose hand = new(new Vector3(0.2f, 1.2f, 0.42f), Quaternion.identity);
                Devices.MoveTo(XRSide.Right, hand, 0.1f);
                if (run == 2)
                    switch (what)
                    {
                        case "key, focus": Key(true); TellFocus(false); break;
                        case "focus, key": TellFocus(false); Key(true); break;
                        case "click, focus": Click(true); TellFocus(false); break;
                        case "focus, click": TellFocus(false); Click(true); break;
                        default: moving = true; TellFocus(false); break;
                    }
                if (run > 2 && what.StartsWith("focus back")) TellFocus(run % 2 == 1);
                yield return Wait(4);
                Devices.Grip(XRSide.Right, true);
                yield return Wait(3);
                if (cube.IsHeld) held++;
                Say(what + " " + run, cube, hand);
                Devices.MoveTo(XRSide.Right, new Pose(new Vector3(0f, 1.3f, 0.3f), Quaternion.identity), 0.1f);
                yield return Wait(4);
                Devices.Grip(XRSide.Right, false);
                yield return Wait(3);
                if (what == "key, focus") Say(what + " let go " + run, cube, hand);
                Object.Destroy(cube.gameObject);
                yield return null;
            }
            Key(false);
            Click(false);
            TellFocus(Application.isFocused);
            Assert.AreEqual(6, held);
        }

        private void Say(string what, Movable cube, Pose hand)
        {
            string way = "";
            foreach (XRRigHand h in Rig.GetComponentsInChildren<XRRigHand>()) if (h.Side == XRSide.Right) way = Vector3.Distance(h.transform.position, hand.position).ToString("F3");
            string devices = "";
            foreach (InputDevice d in InputSystem.devices)
                if (d is XRSimulatedController c) devices += $" {d.name}:{(d.enabled ? "on" : "off")}{(d.canRunInBackground ? "" : ", not in background")} grip {c.grip.ReadValue():F1} at {c.devicePosition.ReadValue():F2}";
            foreach (UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor i in Rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>())
            {
                if (i.handedness != UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right) continue;
                InputAction a = i.selectInput.inputActionReferencePerformed.action;
                devices += $" | {a.name} {a.phase} pressed {a.IsPressed()} value {a.ReadValueAsObject()} control {a.activeControl}; reader {i.selectInput.ReadIsPerformed()} logical {i.logicalSelectState.active}";
            }
            SpikeReport.Write($"S2 {what}: held {cube.IsHeld}; hovered {cube.isHovered}; the hand is {way} m from its place;{devices}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator TheFocusComesAndGoes()
        {
            Workspace.SetMode(XRMode.Edit);
            int held = 0, runs = 0;
            foreach (bool focus in new[] { true, true, false, false, true, false, false })
            {
                if (focus) EditorWindow.FocusWindowIfItsOpen(System.Type.GetType("UnityEditor.GameView,UnityEditor"));
                else EditorWindow.FocusWindowIfItsOpen<SceneView>();
                yield return Frames(10);
                Movable cube = Cube(new Vector3(0.2f, 1.2f, 0.5f));
                Pose hand = new(new Vector3(0.2f, 1.2f, 0.42f), Quaternion.identity);
                Devices.MoveTo(XRSide.Right, hand, 0.2f);
                yield return Arrive();
                yield return Grip(XRSide.Right, true);
                runs++;
                if (cube.IsHeld) held++;
                Say("focus " + focus, cube, hand);
                yield return Grip(XRSide.Right, false);
                Object.Destroy(cube.gameObject);
                yield return null;
            }
            Assert.AreEqual(runs, held);
        }
    }
}
