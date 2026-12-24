using System.Collections;
using Sonosthesia.XR;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using UnityEngine;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// What a scene does by itself: a script that moves the simulated devices through what a person
    /// would do. It ends as it began, so that it can go round.
    /// </summary>
    public abstract class XRShow : MonoBehaviour
    {
        /// <summary>What is being shown now, for the scene's sign.</summary>
        public string Now { get; protected set; } = "";

        public abstract IEnumerator Run(ScriptedDevices devices, XRWorkspace workspace);

        protected static IEnumerator Arrive(ScriptedDevices devices, float pause = 0.25f)
        {
            while (devices.IsMoving) yield return null;
            yield return new WaitForSeconds(pause);
        }

        protected static IEnumerator Press(System.Action<bool> button, float seconds = 0.15f)
        {
            button(true);
            yield return new WaitForSeconds(seconds);
            button(false);
            yield return new WaitForSeconds(seconds);
        }

        /// <summary>Where a controller is when its tip is at a place, turned so.</summary>
        protected static Pose TipAt(Vector3 place, Quaternion turn) => new(place - turn * Vector3.forward * XRRigFactory.TipAhead, turn);

        protected static Pose TipAt(Vector3 place) => TipAt(place, Quaternion.identity);

        protected static void Rest(ScriptedDevices devices, float seconds)
        {
            Vector3 head = devices.Head.position;
            devices.MoveTo(XRSide.Left, new Pose(head + new Vector3(-0.2f, -0.4f, 0.2f), Quaternion.identity), seconds);
            devices.MoveTo(XRSide.Right, new Pose(head + new Vector3(0.2f, -0.4f, 0.2f), Quaternion.identity), seconds);
        }

        /// <summary>Takes back every step made since there were <paramref name="steps"/>, one at a time.</summary>
        protected static IEnumerator UndoTo(XRWorkspace workspace, int steps)
        {
            for (int i = workspace.History.Count; i > steps && workspace.History.NextUndo != null; i--)
            {
                workspace.Undo();
                yield return new WaitForSeconds(0.6f);
            }
        }

        protected static IEnumerator Mode(ScriptedDevices devices, XRWorkspace workspace, XRMode mode)
        {
            while (workspace.Mode != mode) yield return Press(b => devices.UpperButton(XRSide.Right, b));
        }
    }
}
