using System;
using System.Collections;
using System.Collections.Generic;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XR.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// Scene 3 by itself: a harp played, given another raga from the panel, reshaped and played
    /// again; a keyboard given another tuning and root; and all of it undone from the panel. While
    /// Unity has no focus the panel takes no press: the show says so and goes on without.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR Interaction/Demos/Tune Show")]
    public sealed class TuneShow : XRShow
    {
        /// <summary>The raga that is chosen, and the tuning.</summary>
        public const string Raga = "raga-todi-22", OtherTuning = "just-12";

        private const string NoFocus = "Click the Game view: without the focus Unity gives the panel no press";

        [SerializeField] private LayoutEditing harp, keyboard;
        [SerializeField] private XRPanel panel;
        [SerializeField] private InstrumentPage page;

        public void Configure(LayoutEditing theHarp, LayoutEditing theKeyboard, XRPanel thePanel, InstrumentPage thePage)
        {
            harp = theHarp;
            keyboard = theKeyboard;
            panel = thePanel;
            page = thePage;
        }

        public override IEnumerator Run(ScriptedDevices devices, XRWorkspace workspace)
        {
            yield return Mode(devices, workspace, XRMode.Perform);
            workspace.Select(null);
            int steps = workspace.History.Count;

            Now = "A fingertip plays: raga Yaman, on the 22 shruti";
            yield return Strum(devices);

            Now = "The trigger selects it: the panel shows its pitches";
            yield return Choose(devices, XRSide.Left, harp);
            yield return PressOn(devices, "Its scale: those the library has for this tuning", () => page.Scale);
            yield return PressOn(devices, "Another raga: Todi", () => page.List?.LineOf(Raga));
            yield return PressOn(devices, "Back to the page", () => page.List?.Back);

            yield return PressOn(devices, "Edit, from the panel", () => panel.View.Edit);
            // Without the focus the panel changed nothing: the controller's own button does.
            yield return Mode(devices, workspace, XRMode.Edit);
            Now = "A ball is a point of the shape: the bend of the row";
            HandleHold bend = harp.GetComponent<HandleSet>().Handle("line.bend");
            if (bend != null)
            {
                Vector3 ball = bend.transform.position;
                devices.MoveTo(XRSide.Left, TipAt(ball), 1f);
                yield return Arrive(devices);
                devices.Grip(XRSide.Left, true);
                yield return new WaitForSeconds(0.3f);
                devices.MoveTo(XRSide.Left, TipAt(ball + harp.transform.forward * 0.06f), 1.2f);
                yield return Arrive(devices);
                devices.Grip(XRSide.Left, false);
                yield return new WaitForSeconds(0.3f);
            }
            Rest(devices, 0.6f);
            yield return Arrive(devices);
            yield return PressOn(devices, "Perform", () => panel.View.Perform);
            yield return Mode(devices, workspace, XRMode.Perform);
            Now = "Raga Todi, in its new shape";
            yield return Strum(devices);

            Now = "The other instrument";
            yield return Choose(devices, XRSide.Right, keyboard);
            yield return PressOn(devices, "Its tuning", () => page.Tuning);
            yield return PressOn(devices, "Just intonation", () => page.List?.LineOf(OtherTuning), true);
            yield return PressOn(devices, "Back to the page", () => page.List?.Back);
            yield return PressOn(devices, "The root, a semitone up", () => page.Root.Up);
            yield return PressOn(devices, "And another", () => page.Root.Up);
            Now = "Five keys, in D";
            yield return Keys(devices);

            // A press each; what is left without the focus is undone by the workspace itself.
            for (int i = workspace.History.Count; i > steps; i--)
                yield return PressOn(devices, "Undo, one press or one hold at a time", () => panel.View.Undo);
            yield return UndoTo(workspace, steps);
            Now = "As it was";
            Rest(devices, 0.6f);
            yield return Arrive(devices, 2f);
        }

        /// <summary>Points at an element of the panel with the right hand's ray and presses; nothing when it is not there.</summary>
        private IEnumerator PressOn(ScriptedDevices devices, string what, Func<VisualElement> element, bool far = false)
        {
            // Further down a list than is in sight: turned to it as a person would.
            for (int i = 0; far && i < 12 && page.List != null && element() == null; i++)
                yield return PressOn(devices, "Down the list", () => page.List.Down);
            Now = Application.isFocused ? what : NoFocus;
            if (panel.View == null || element() is not { panel: not null } found) yield break;
            // Laid out, if it has just come.
            yield return new WaitForSeconds(0.15f);
            Vector3 hand = devices.Head.position + new Vector3(0.18f, -0.42f, 0.32f);
            devices.MoveTo(XRSide.Right, new Pose(hand, Quaternion.LookRotation(panel.PlaceOf(found) - hand)), 0.6f);
            yield return Arrive(devices, 0.3f);
            yield return Press(b => devices.Trigger(XRSide.Right, b));
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>One way along the harp's strings with the left hand.</summary>
        private IEnumerator Strum(ScriptedDevices devices)
        {
            IReadOnlyList<LayoutSlot> strings = harp.Layout.Slots;
            Quaternion turn = harp.transform.rotation * Quaternion.Euler(20f, 0f, 0f);
            Vector3 At(int i, float beside = 0f) => harp.transform.TransformPoint(strings[i].Position + new Vector3(beside, 0f, 0f));
            devices.MoveTo(XRSide.Left, TipAt(At(0, -0.06f) - harp.transform.forward * 0.05f, turn), 0.9f);
            yield return Arrive(devices, 0f);
            devices.MoveTo(XRSide.Left, TipAt(At(0, -0.04f), turn), 0.15f);
            yield return Arrive(devices, 0f);
            for (int i = 0; i < strings.Count; i++)
            {
                devices.MoveTo(XRSide.Left, TipAt(At(i), turn), 0.18f);
                yield return Arrive(devices, 0f);
            }
            devices.MoveTo(XRSide.Left, TipAt(At(strings.Count - 1, 0.05f) - harp.transform.forward * 0.05f, turn), 0.2f);
            yield return Arrive(devices, 0.8f);
        }

        private IEnumerator Keys(ScriptedDevices devices)
        {
            IReadOnlyList<LayoutSlot> keys = keyboard.Layout.Slots;
            Quaternion down = keyboard.transform.rotation * Quaternion.Euler(40f, 0f, 0f);
            bool first = true;
            foreach (int key in new[] { 0, 2, 4, 7, 9 })
            {
                LayoutSlot slot = keys[Mathf.Min(key, keys.Count - 1)];
                Vector3 top = keyboard.transform.TransformPoint(slot.Position + new Vector3(0f, slot.Size.y * 0.5f, -slot.Size.z * 0.25f));
                devices.MoveTo(XRSide.Right, TipAt(top + Vector3.up * 0.05f, down), first ? 0.8f : 0.25f);
                yield return Arrive(devices, 0f);
                devices.MoveTo(XRSide.Right, TipAt(top, down), 0.09f);
                yield return Arrive(devices, 0.25f);
                devices.MoveTo(XRSide.Right, TipAt(top + Vector3.up * 0.05f, down), 0.1f);
                yield return Arrive(devices, 0f);
                first = false;
            }
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>Points at the middle one of its objects from where a hand would rest, and presses the trigger.</summary>
        private static IEnumerator Choose(ScriptedDevices devices, XRSide side, LayoutEditing instrument)
        {
            Rest(devices, 0.6f);
            yield return Arrive(devices, 0f);
            LayoutSlot slot = instrument.Layout.Slots[instrument.Layout.Slots.Count / 2];
            devices.PointAt(side, instrument.transform.TransformPoint(slot.Position), 0.6f);
            yield return Arrive(devices, 0.4f);
            yield return Press(b => devices.Trigger(side, b));
            Rest(devices, 0.5f);
            yield return Arrive(devices, 0f);
        }
    }
}
