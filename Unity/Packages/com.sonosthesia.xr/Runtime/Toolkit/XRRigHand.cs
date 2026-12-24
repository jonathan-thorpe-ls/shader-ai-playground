using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// One hand of the rig: whether it is there, and its two buttons that are not the grip or the
    /// trigger. A hand not seen for <see cref="Grace"/> is switched off with what it points with, so
    /// what it held is let go where it last was; a shorter gap changes nothing. The upper button
    /// changes the mode, the lower raises <see cref="LowerPressed"/>.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/XR Rig Hand")]
    public sealed class XRRigHand : MonoBehaviour
    {
        /// <summary>How long a hand may be out of sight before it lets go, in seconds.</summary>
        public const float Grace = 0.25f;

        [SerializeField] private XRSide side = XRSide.Right;
        [Tooltip("What is there only while the hand is: its interactors and what is drawn at it.")]
        [SerializeField] private GameObject present;
        [SerializeField] private InputActionReference isTracked;
        [SerializeField] private InputActionReference grip;
        [SerializeField] private InputActionReference trigger;
        [SerializeField] private InputAction upper = new("Upper Button", InputActionType.Button);
        [SerializeField] private InputAction lower = new("Lower Button", InputActionType.Button);

        [NonSerialized] private float _unseen = Grace;

        public XRSide Side => side;

        /// <summary>Whether the hand is there now, a short gap included.</summary>
        public bool IsPresent => _unseen < Grace;

        /// <summary>Whether the headset sees the hand in this frame.</summary>
        public bool IsTracked { get; private set; }

        public float Grip => Read(grip);
        public float Trigger => Read(trigger);
        public Pose Pose => new(transform.position, transform.rotation);

        /// <summary>The lower button was pressed: whoever has a panel brings it.</summary>
        public event Action<XRRigHand> LowerPressed;

        public void Configure(XRSide handSide, GameObject whilePresent, InputActionReference tracked, InputActionReference gripValue, InputActionReference triggerValue)
        {
            side = handSide;
            present = whilePresent;
            isTracked = tracked;
            grip = gripValue;
            trigger = triggerValue;
            string hand = side == XRSide.Left ? "{LeftHand}" : "{RightHand}";
            upper = new InputAction("Upper Button", InputActionType.Button, $"<XRController>{hand}/{{SecondaryButton}}");
            lower = new InputAction("Lower Button", InputActionType.Button, $"<XRController>{hand}/{{PrimaryButton}}");
        }

        private void OnEnable()
        {
            upper.performed += OnUpper;
            lower.performed += OnLower;
            upper.Enable();
            lower.Enable();
            _unseen = Grace;
            IsTracked = false;
            Show(false);
        }

        private void OnDisable()
        {
            upper.performed -= OnUpper;
            lower.performed -= OnLower;
            upper.Disable();
            lower.Disable();
            IsTracked = false;
            _unseen = Grace;
            Show(false);
        }

        private void Update()
        {
            IsTracked = Read(isTracked) > 0.5f;
            _unseen = IsTracked ? 0f : _unseen + Time.deltaTime;
            Show(IsPresent);
        }

        private void Show(bool shown)
        {
            if (present != null && present.activeSelf != shown) present.SetActive(shown);
        }

        private void OnUpper(InputAction.CallbackContext context)
        {
            XRWorkspace workspace = XRWorkspace.Of(gameObject.scene);
            if (workspace != null) workspace.ToggleMode();
        }

        private void OnLower(InputAction.CallbackContext context) => LowerPressed?.Invoke(this);

        private static float Read(InputActionReference reference) =>
            reference != null && reference.action is { enabled: true } action ? action.ReadValue<float>() : 0f;
    }
}
