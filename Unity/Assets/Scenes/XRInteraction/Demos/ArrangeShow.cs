using System.Collections;
using Sonosthesia.XR;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using UnityEngine;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// Scene 1 by itself: a cube moved near, a pillar that stays upright, a slider on its rail, a
    /// large box taken at the end of the ray and one turned with two hands; then all of it undone.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR Interaction/Demos/Arrange Show")]
    public sealed class ArrangeShow : XRShow
    {
        [SerializeField] private Movable cube, pillar, slider, farBox, wideBox;

        public void Configure(Movable aCube, Movable aPillar, Movable aSlider, Movable aFarBox, Movable aWideBox)
        {
            cube = aCube;
            pillar = aPillar;
            slider = aSlider;
            farBox = aFarBox;
            wideBox = aWideBox;
        }

        public override IEnumerator Run(ScriptedDevices devices, XRWorkspace workspace)
        {
            Now = "The upper button: Edit";
            yield return Mode(devices, workspace, XRMode.Edit);
            int steps = workspace.History.Count;

            Now = "Grip near a thing: it follows the hand";
            yield return Take(devices, XRSide.Right, cube, 0.08f);
            devices.MoveTo(XRSide.Right, Moved(devices, XRSide.Right, new Vector3(-0.12f, 0.22f, 0.02f), new Vector3(15f, 50f, 20f)), 1.4f);
            yield return Arrive(devices);
            yield return Drop(devices, XRSide.Right);

            Now = "This one stays upright, however the hand turns";
            yield return Take(devices, XRSide.Right, pillar, 0.08f);
            devices.MoveTo(XRSide.Right, Moved(devices, XRSide.Right, new Vector3(0f, 0.12f, 0.05f), new Vector3(35f, 40f, 30f)), 1.4f);
            yield return Arrive(devices);
            yield return Drop(devices, XRSide.Right);

            Now = "This one stays on its rail";
            yield return Take(devices, XRSide.Left, slider, 0.07f);
            devices.MoveTo(XRSide.Left, Moved(devices, XRSide.Left, new Vector3(0.2f, 0.1f, 0f), new Vector3(0f, 20f, 0f)), 1.4f);
            yield return Arrive(devices);
            yield return Drop(devices, XRSide.Left);

            Now = "Far away, at the end of the ray";
            // From beside the table's things, so that none of them is in the ray's way.
            devices.MoveTo(XRSide.Right, new Pose(devices.Head.position + new Vector3(0.5f, -0.22f, 0.3f), devices.PoseOf(XRSide.Right).rotation), 0.8f);
            yield return Arrive(devices, 0f);
            devices.PointAt(XRSide.Right, farBox.transform.position, 0.6f);
            yield return Arrive(devices, 0.4f);
            devices.Grip(XRSide.Right, true);
            yield return new WaitForSeconds(0.3f);
            devices.MoveTo(XRSide.Right, Moved(devices, XRSide.Right, Vector3.zero, new Vector3(-7f, 2f, 0f)), 1.2f);
            yield return Arrive(devices);
            yield return Drop(devices, XRSide.Right);

            Now = "Two hands: it turns with the line between them";
            Vector3 centre = wideBox.transform.position;
            float half = wideBox.transform.lossyScale.x * 0.5f + 0.02f;
            Pose Side(float angle, float lift) => new(centre + Vector3.up * lift + Quaternion.Euler(0f, angle, 0f) * new Vector3(half, 0f, 0f)
                - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity);
            devices.MoveTo(XRSide.Left, Side(180f, 0f), 1f);
            devices.MoveTo(XRSide.Right, Side(0f, 0f), 1f);
            yield return Arrive(devices);
            devices.Grip(XRSide.Left, true);
            devices.Grip(XRSide.Right, true);
            yield return new WaitForSeconds(0.3f);
            devices.MoveTo(XRSide.Left, Side(145f, 0.15f), 1.4f);
            devices.MoveTo(XRSide.Right, Side(-35f, 0.15f), 1.4f);
            yield return Arrive(devices);
            devices.ReleaseAll();
            yield return new WaitForSeconds(0.4f);

            Now = "Undo, one hold at a time";
            Rest(devices, 1f);
            yield return Arrive(devices);
            yield return UndoTo(workspace, steps);
            Now = "The upper button again: Perform";
            yield return Mode(devices, workspace, XRMode.Perform);
            yield return new WaitForSeconds(2f);
        }

        private static IEnumerator Take(ScriptedDevices devices, XRSide side, Movable thing, float before)
        {
            // From the front, the tip just before the middle of the thing.
            devices.MoveTo(side, TipAt(thing.transform.position - Vector3.forward * before), 1f);
            yield return Arrive(devices);
            devices.Grip(side, true);
            yield return new WaitForSeconds(0.3f);
        }

        private static IEnumerator Drop(ScriptedDevices devices, XRSide side)
        {
            devices.Grip(side, false);
            yield return new WaitForSeconds(0.3f);
        }

        private static Pose Moved(ScriptedDevices devices, XRSide side, Vector3 by, Vector3 turn)
        {
            Pose now = devices.PoseOf(side);
            return new Pose(now.position + by, now.rotation * Quaternion.Euler(turn));
        }
    }
}
