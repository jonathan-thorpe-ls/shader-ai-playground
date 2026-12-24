using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using InputDevice = UnityEngine.XR.InputDevice;

namespace Sonosthesia.XR.Toolkit
{
    public enum XRSessionState
    {
        /// <summary>No headset: the simulated devices are on. The state of a scene when it starts.</summary>
        Simulated,
        /// <summary>The runtime is being started.</summary>
        Starting,
        /// <summary>A headset is running, and the simulated devices are off.</summary>
        Headset,
    }

    /// <summary>
    /// Says whether a scene is simulated or in a headset, and starts and stops the headset
    /// (Phase 1, D16). <b>It never starts one on its own</b>: only a key, or
    /// <see cref="StartHeadset"/>, does. It stops what it started when the scene ends, and never what
    /// something else started.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/XR Session")]
    public sealed class XRSession : MonoBehaviour
    {
        [Tooltip("The key that starts the headset, and stops it.")]
        [SerializeField] private Key key = Key.F8;

        [Tooltip("Simulated devices, switched off while a headset runs.")]
        [SerializeField] private List<GameObject> simulated = new();

        [NonSerialized] private XRManagerSettings _manager;
        [NonSerialized] private XRManagerSettings _started;
        [NonSerialized] private XROrigin.TrackingOriginMode? _wanted;

        public XRSessionState State { get; private set; } = XRSessionState.Simulated;

        /// <summary>Why the last start did not succeed; empty when it did, or none was tried.</summary>
        public string Problem { get; private set; } = "";

        /// <summary>What answered at the last start: the headset, its controllers, its floor and the height of the eyes. Empty until it is known.</summary>
        public string Headset { get; private set; } = "";

        public Key Key => key;

        /// <summary>
        /// What starts and stops a headset: the project's own unless another is given, as a test does
        /// with a stand-in.
        /// </summary>
        public XRManagerSettings Manager
        {
            get => _manager != null ? _manager
                : XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            set => _manager = value;
        }

        public event Action<XRSessionState> StateChanged;

        public void Configure(params GameObject[] simulatedDevices)
        {
            simulated.Clear();
            simulated.AddRange(simulatedDevices);
        }

        public void StartHeadset()
        {
            if (State == XRSessionState.Simulated && isActiveAndEnabled) StartCoroutine(Begin());
        }

        public void StopHeadset()
        {
            if (State == XRSessionState.Headset) End();
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current[key].wasPressedThisFrame) return;
            if (State == XRSessionState.Headset) StopHeadset();
            else StartHeadset();
        }

        private IEnumerator Begin()
        {
            Problem = "";
            XRManagerSettings manager = Manager;
            if (manager == null || manager.activeLoaders.Count == 0)
            {
                Fail("No XR loader is set for this platform (Project Settings > XR Plug-in Management).");
                yield break;
            }
            if (manager.activeLoader != null)
            {
                Fail("XR was started by something else, and is left to it.");
                yield break;
            }
            // Before the runtime is asked: a scene that ends while it starts still has to stop it.
            _started = manager;
            Go(XRSessionState.Starting);
            yield return manager.InitializeLoader();
            if (manager.activeLoader == null)
            {
                _started = null;
                Fail("No headset answered. Is it connected, and is its software running?");
                yield break;
            }
            foreach (GameObject o in simulated)
                if (o != null) o.SetActive(false);
            manager.StartSubsystems();
            XROrigin origin = FindAnyObjectByType<XROrigin>();
            AskForTheFloor(origin);
            Go(XRSessionState.Headset);
            yield return Describe(origin);
        }

        /// <summary>
        /// The origin asks a runtime for its floor when the scene starts, finds none then, and does not
        /// ask again: the head would stay at the height of the simulated one, above its own. It also
        /// gives up what it wanted when a runtime has no floor, so that is kept here.
        /// </summary>
        private void AskForTheFloor(XROrigin origin)
        {
            if (origin == null) return;
            _wanted ??= origin.RequestedTrackingOriginMode;
            origin.RequestedTrackingOriginMode = _wanted.Value;
        }

        /// <summary>Says in the Console what was started, once it is seen: a check on a headset names it.</summary>
        private IEnumerator Describe(XROrigin origin)
        {
            Headset = "";
            // A headset on a table is not tracked yet, and its controllers may sleep.
            float until = Time.realtimeSinceStartup + 10f;
            InputDevice head = default, left = default, right = default;
            while (State == XRSessionState.Headset && Time.realtimeSinceStartup < until && !(head.isValid && left.isValid && right.isValid))
            {
                yield return null;
                head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            }
            // The floor and the height come some frames after the devices.
            for (int i = 0; i < 30 && State == XRSessionState.Headset; i++) yield return null;
            if (State != XRSessionState.Headset) yield break;
            string height = origin == null ? "no rig"
                : $"origin {origin.CurrentTrackingOriginMode}, offset {origin.CameraFloorOffsetObject.transform.localPosition.y:F2} m, eyes {origin.CameraInOriginSpaceHeight:F2} m above the rig's floor";
            Headset = $"{Name(head)}; left {Name(left)}; right {Name(right)}; {height}";
            Debug.Log("XR Session: " + Headset, this);
        }

        private static string Name(InputDevice device) => device.isValid ? device.name : "not seen";

        private void Fail(string problem)
        {
            Problem = problem;
            Debug.LogWarning("XR Session: " + problem, this);
            Go(XRSessionState.Simulated);
        }

        private void End()
        {
            if (_started != null)
            {
                if (_started.activeLoader != null)
                {
                    _started.StopSubsystems();
                    _started.DeinitializeLoader();
                }
                _started = null;
            }
            // The headset had the rig's offset on its floor: the simulated head needs its height again.
            XROrigin origin = FindAnyObjectByType<XROrigin>();
            if (origin != null && origin.CameraFloorOffsetObject != null)
                origin.CameraFloorOffsetObject.transform.localPosition = new Vector3(0f, origin.CameraYOffset, 0f);
            foreach (GameObject o in simulated)
                if (o != null) o.SetActive(true);
            Go(XRSessionState.Simulated);
        }

        private void Go(XRSessionState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private void OnDisable()
        {
            if (_started != null) End();
            else State = XRSessionState.Simulated;
        }
    }
}
