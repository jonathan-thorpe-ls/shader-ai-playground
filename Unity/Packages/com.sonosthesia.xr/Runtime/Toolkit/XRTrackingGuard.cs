using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Starts again the actions that say where the head and the hands are and whether they are seen,
    /// when the Input System has reset them. In the Editor it resets every action when a click or a
    /// key comes right before the focus is lost. A grip is pressed again sooner or later; but that a
    /// hand is seen is said the same for hours, and a simulated hand may stand still as long. An
    /// action that waits for a change then stays reset: the hand is taken for lost, or jumps to the
    /// middle of the rig.
    /// </summary>
    [DefaultExecutionOrder(-310)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/XR Tracking Guard")]
    public sealed class XRTrackingGuard : MonoBehaviour
    {
        [Tooltip("Position, Rotation, Tracking State and Is Tracked of the head and of each hand.")]
        [SerializeField] private InputActionReference[] actions = Array.Empty<InputActionReference>();

        /// <summary>How often it had to start one again.</summary>
        public int Restarts { get; private set; }

        public void Configure(params InputActionReference[] tracking) => actions = tracking;

        private void Update()
        {
            foreach (InputActionReference reference in actions)
            {
                InputAction action = reference != null ? reference.action : null;
                if (action is not { enabled: true, phase: InputActionPhase.Waiting } || !SaysSomething(action)) continue;
                // An action looks at its devices when it is enabled, and otherwise when they change.
                action.Disable();
                action.Enable();
                Restarts++;
            }
        }

        private static bool SaysSomething(InputAction action)
        {
            foreach (InputControl control in action.controls)
                if (control.device.enabled && control.IsActuated()) return true;
            return false;
        }
    }
}
