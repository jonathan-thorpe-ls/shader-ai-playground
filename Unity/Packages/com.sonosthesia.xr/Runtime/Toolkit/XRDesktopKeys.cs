using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Undo and redo on the keyboard, for whoever sits at the desk: U, and U with Shift. In a
    /// headset the panel has them.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR/XR Desktop Keys")]
    public sealed class XRDesktopKeys : MonoBehaviour
    {
        [SerializeField] private Key undo = Key.U;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[undo].wasPressedThisFrame) return;
            XRWorkspace workspace = XRWorkspace.Of(gameObject.scene);
            if (workspace == null) return;
            if (keyboard.shiftKey.isPressed) workspace.Redo();
            else workspace.Undo();
        }
    }
}
