using System.Collections;
using System.Collections.Generic;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using UnityEngine;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// Scene 2 by itself: three instruments played, each reshaped or moved in another way, played
    /// again as they are then, and all of it undone.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR Interaction/Demos/Shape Show")]
    public sealed class ShapeShow : XRShow
    {
        private static readonly Quaternion Down = Quaternion.Euler(40f, 0f, 0f);

        [SerializeField] private LayoutEditing bars, bells, pads;

        public void Configure(LayoutEditing theBars, LayoutEditing theBells, LayoutEditing thePads)
        {
            bars = theBars;
            bells = theBells;
            pads = thePads;
        }

        public override IEnumerator Run(ScriptedDevices devices, XRWorkspace workspace)
        {
            yield return Mode(devices, workspace, XRMode.Perform);
            Now = "Perform: a fingertip plays";
            yield return PlayAll(devices);

            Now = "The upper button: Edit";
            Rest(devices, 0.6f);
            yield return Arrive(devices);
            yield return Mode(devices, workspace, XRMode.Edit);
            int steps = workspace.History.Count;

            Now = "Take a bar: all of them bend with it";
            LayoutSlot middle = bars.Layout.Slots[bars.Layout.Slots.Count / 2];
            Vector3 bar = Top(bars, middle);
            yield return Take(devices, XRSide.Right, bar);
            yield return Bring(devices, XRSide.Right, bar + bars.transform.forward * 0.1f);
            yield return Drop(devices, XRSide.Right);

            Now = "A ball is a point of the shape: this end of the row";
            Vector3 end = Ball(bars, "line.end");
            yield return Take(devices, XRSide.Right, end);
            yield return Bring(devices, XRSide.Right, end + new Vector3(0f, 0f, -0.1f));
            yield return Drop(devices, XRSide.Right);

            Now = "The trigger selects, near or far";
            yield return Choose(devices, XRSide.Left, bells);
            Now = "The radius of the ring";
            Vector3 radius = Ball(bells, "ring.radius");
            yield return Take(devices, XRSide.Left, radius);
            yield return Bring(devices, XRSide.Left, radius + bells.transform.right * 0.07f);
            yield return Drop(devices, XRSide.Left);

            Now = "The bar below it moves the whole, upright";
            Vector3 grip = bells.GetComponent<LayoutGrip>().Grip.transform.position;
            yield return Take(devices, XRSide.Left, grip);
            devices.MoveTo(XRSide.Left, TipAt(grip + new Vector3(-0.04f, 0.16f, 0.04f), Quaternion.Euler(20f, 25f, 15f)), 1.2f);
            yield return Arrive(devices);
            yield return Drop(devices, XRSide.Left);

            Now = "Columns: pads are made as it is pulled";
            yield return Choose(devices, XRSide.Right, pads);
            Vector3 columns = Ball(pads, "grid.columns");
            yield return Take(devices, XRSide.Right, columns);
            yield return Bring(devices, XRSide.Right, columns + pads.transform.right * 0.07f);
            yield return Drop(devices, XRSide.Right);

            Now = "Perform: played as they are now";
            Rest(devices, 0.6f);
            yield return Arrive(devices);
            yield return Mode(devices, workspace, XRMode.Perform);
            yield return PlayAll(devices);

            Now = "Undo, one hold at a time";
            Rest(devices, 0.8f);
            yield return Arrive(devices);
            yield return Mode(devices, workspace, XRMode.Edit);
            yield return UndoTo(workspace, steps);
            Now = "The upper button again: Perform";
            yield return Mode(devices, workspace, XRMode.Perform);
            yield return new WaitForSeconds(2f);
        }

        private IEnumerator PlayAll(ScriptedDevices devices)
        {
            yield return Play(devices, XRSide.Right, bars, 0, 2, 4, 6, 8);
            yield return Play(devices, XRSide.Left, bells, 0, 1, 3, 5, 7);
            yield return Play(devices, XRSide.Right, pads, 0, 7, 14, 21);
        }

        /// <summary>Touches some of an instrument's objects from above, one after the other.</summary>
        private static IEnumerator Play(ScriptedDevices devices, XRSide side, LayoutEditing instrument, params int[] slots)
        {
            IReadOnlyList<LayoutSlot> all = instrument.Layout.Slots;
            bool first = true;
            foreach (int slot in slots)
            {
                Vector3 top = Top(instrument, all[Mathf.Min(slot, all.Count - 1)]);
                devices.MoveTo(side, TipAt(top + Vector3.up * 0.06f, Down), first ? 0.8f : 0.22f);
                yield return Arrive(devices, 0f);
                devices.MoveTo(side, TipAt(top + Vector3.up * 0.002f, Down), 0.09f);
                yield return Arrive(devices, 0.12f);
                devices.MoveTo(side, TipAt(top + Vector3.up * 0.06f, Down), 0.1f);
                yield return Arrive(devices, 0f);
                first = false;
            }
            yield return new WaitForSeconds(0.4f);
        }

        private static Vector3 Top(LayoutEditing instrument, LayoutSlot slot) =>
            instrument.transform.TransformPoint(slot.Position + slot.Rotation * Vector3.up * (slot.Size.y * 0.5f));

        /// <summary>Where a handle's ball is, or the instrument's place when it has no such handle.</summary>
        private static Vector3 Ball(LayoutEditing instrument, string id)
        {
            HandleHold handle = instrument.GetComponent<HandleSet>().Handle(id);
            return handle != null ? handle.transform.position : instrument.transform.position;
        }

        /// <summary>Points at one of its objects from where a hand would rest, and presses the trigger.</summary>
        private static IEnumerator Choose(ScriptedDevices devices, XRSide side, LayoutEditing instrument)
        {
            Rest(devices, 0.6f);
            yield return Arrive(devices, 0f);
            IReadOnlyList<LayoutSlot> all = instrument.Layout.Slots;
            devices.PointAt(side, Top(instrument, all[all.Count / 2]), 0.6f);
            yield return Arrive(devices, 0.4f);
            yield return Press(b => devices.Trigger(side, b));
        }

        private static IEnumerator Take(ScriptedDevices devices, XRSide side, Vector3 place)
        {
            devices.MoveTo(side, TipAt(place), 1f);
            yield return Arrive(devices);
            devices.Grip(side, true);
            yield return new WaitForSeconds(0.3f);
        }

        private static IEnumerator Bring(ScriptedDevices devices, XRSide side, Vector3 place)
        {
            devices.MoveTo(side, TipAt(place), 1.2f);
            yield return Arrive(devices);
        }

        private static IEnumerator Drop(ScriptedDevices devices, XRSide side)
        {
            devices.Grip(side, false);
            yield return new WaitForSeconds(0.3f);
        }
    }
}
