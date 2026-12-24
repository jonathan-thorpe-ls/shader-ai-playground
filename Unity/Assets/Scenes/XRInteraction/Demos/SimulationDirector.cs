using System;
using System.Collections;
using Sonosthesia.XR;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// Who moves the simulated devices: a person, through the Toolkit's simulator, or the scene's
    /// own script when nobody touched mouse or keyboard for a while. Never both at once, and
    /// neither while a headset runs.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR Interaction/Demos/Simulation Director")]
    public sealed class SimulationDirector : MonoBehaviour
    {
        [SerializeField] private GameObject simulator;
        [SerializeField] private ScriptedDevices devices;
        [SerializeField] private XRShow show;
        [Tooltip("Where the head is while the scene plays by itself.")]
        [SerializeField] private Transform view;
        [Tooltip("The rig, and how far it is moved while it is simulated: the simulator's head looks straight ahead, and would not see a table a person stands at.")]
        [SerializeField] private Transform rig;
        [SerializeField] private Vector3 simulatedStep;
        [Tooltip("Seconds without a key or a mouse movement before the scene plays by itself.")]
        [Min(0f)] [SerializeField] private float idleSeconds = 10f;

        [NonSerialized] private float _idle;
        [NonSerialized] private Coroutine _running;

        /// <summary>Whether the script moves the devices now.</summary>
        public bool IsShowing => _running != null;

        public XRShow Show => show;
        public ScriptedDevices Devices => devices;
        public GameObject Simulator => simulator;

        public float IdleSeconds
        {
            get => idleSeconds;
            set => idleSeconds = value;
        }

        /// <summary>Whether a key or the mouse stops the script. A test turns it off: a person may use the machine while it runs.</summary>
        public bool HeedsPeople { get; set; } = true;

        public void Configure(GameObject theSimulator, ScriptedDevices scripted, XRShow theShow, Transform showView)
        {
            simulator = theSimulator;
            devices = scripted;
            show = theShow;
            view = showView;
        }

        public void Stand(Transform theRig, Vector3 step)
        {
            rig = theRig;
            simulatedStep = step;
        }

        private void OnEnable()
        {
            _idle = 0f;
            if (rig != null) rig.position += simulatedStep;
        }

        /// <summary>The scene ends, or a headset starts: the person is then where they really stand.</summary>
        private void OnDisable()
        {
            End();
            if (rig != null) rig.position -= simulatedStep;
        }

        private void Update()
        {
            if (HeedsPeople && SomebodyIsThere())
            {
                _idle = 0f;
                if (IsShowing) End();
            }
            else _idle += Time.unscaledDeltaTime;
            if (!IsShowing && _idle >= idleSeconds) Begin();
        }

        private static bool SomebodyIsThere()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.isPressed) return true;
            Mouse mouse = Mouse.current;
            return mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.scroll.ReadValue() != Vector2.zero
                || mouse.delta.ReadValue().sqrMagnitude > 4f);
        }

        /// <summary>Starts the script now, as if nobody had been there for long enough.</summary>
        public void Begin()
        {
            if (IsShowing || devices == null || show == null) return;
            if (simulator != null) simulator.SetActive(false);
            if (view != null)
            {
                devices.PlaceAtRest();
                devices.MoveHead(new Pose(view.position, view.rotation));
            }
            devices.gameObject.SetActive(true);
            _running = StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return null;
            XRWorkspace workspace = XRWorkspace.Of(gameObject.scene);
            while (workspace != null) yield return show.Run(devices, workspace);
            _running = null;
        }

        /// <summary>Gives the devices back to the simulator.</summary>
        public void End()
        {
            if (!IsShowing) return;
            StopCoroutine(_running);
            _running = null;
            devices.ReleaseAll();
            devices.gameObject.SetActive(false);
            if (simulator != null) simulator.SetActive(true);
        }
    }
}
