using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using CommonUsages = UnityEngine.InputSystem.CommonUsages;

namespace Sonosthesia.XR.Simulation
{
    /// <summary>
    /// A headset and two controllers moved by a script (Design §9): devices of the Input System of
    /// the kind the Toolkit's simulator makes, with no XR runtime, no window in front and nobody at
    /// the keyboard. What reads a tracked controller reads these. <b>It is never a check on a
    /// headset.</b>
    /// <para>
    /// Poses are given in the world, and written in the space of the rig, as a headset would. A
    /// movement takes scaled time, so a run in which <c>Time.captureDeltaTime</c> is set is the
    /// same each time.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_DeviceSimulator)]
    [AddComponentMenu("Sonosthesia/XR/Scripted Devices")]
    public sealed class ScriptedDevices : MonoBehaviour
    {
        private const InputTrackingState PoseTracked = InputTrackingState.Position | InputTrackingState.Rotation;

        private sealed class Motion
        {
            public Pose Now, From, To;
            public float Elapsed, Duration;
            public bool Tracked = true;
            public bool Moving => Elapsed < Duration;

            public void Go(Pose to, float seconds)
            {
                From = Now;
                To = to;
                Elapsed = 0f;
                Duration = seconds;
                if (seconds <= 0f) Now = to;
            }

            public void Advance(float dt)
            {
                if (!Moving) return;
                Elapsed += dt;
                // Eased at both ends, as a hand moves; exact at the end.
                float t = Elapsed >= Duration - 1e-5f ? 1f : Mathf.SmoothStep(0f, 1f, Elapsed / Duration);
                if (t >= 1f) Elapsed = Duration;
                Now = new Pose(Vector3.LerpUnclamped(From.position, To.position, t), t >= 1f ? To.rotation : Quaternion.SlerpUnclamped(From.rotation, To.rotation, t));
            }
        }

        private sealed class Hand
        {
            public readonly Motion Motion = new();
            public XRSimulatedController Device;
            public float Grip, Trigger;
            public bool Upper, Lower;
        }

        [Tooltip("The rig whose space the poses are written in; the first in the scene if empty.")]
        [SerializeField] private XROrigin origin;

        private readonly Motion _head = new();
        private readonly Hand _left = new(), _right = new();
        [NonSerialized] private XRSimulatedHMD _headset;
        [NonSerialized] private bool _placed;

        public XROrigin Origin
        {
            get
            {
                if (origin == null) origin = FindAnyObjectByType<XROrigin>();
                return origin;
            }
            set => origin = value;
        }

        /// <summary>Whether the head or a hand is still on its way.</summary>
        public bool IsMoving => _head.Moving || _left.Motion.Moving || _right.Motion.Moving;

        public Pose Head => _head.Now;

        public Pose PoseOf(XRSide side) => HandOf(side).Motion.Now;

        public void MoveHead(Pose world, float seconds = 0f) => _head.Go(world, seconds);

        /// <summary>Takes a controller to a pose in the world over a time.</summary>
        public void MoveTo(XRSide side, Pose world, float seconds = 0f) => HandOf(side).Motion.Go(world, seconds);

        public void MoveTo(XRSide side, Vector3 position, float seconds = 0f) => MoveTo(side, new Pose(position, PoseOf(side).rotation), seconds);

        /// <summary>Turns a controller where it is, so that its ray passes through a point.</summary>
        public void PointAt(XRSide side, Vector3 target, float seconds = 0f)
        {
            Vector3 at = PoseOf(side).position;
            Vector3 way = target - at;
            if (way.sqrMagnitude < 1e-8f) return;
            MoveTo(side, new Pose(at, Quaternion.LookRotation(way, Mathf.Abs(way.normalized.y) > 0.99f ? Vector3.forward : Vector3.up)), seconds);
        }

        public void Grip(XRSide side, bool pressed) => HandOf(side).Grip = pressed ? 1f : 0f;

        public void Trigger(XRSide side, bool pressed) => HandOf(side).Trigger = pressed ? 1f : 0f;

        /// <summary>The upper of the two buttons: B, or Y on the left.</summary>
        public void UpperButton(XRSide side, bool pressed) => HandOf(side).Upper = pressed;

        /// <summary>The lower of the two buttons: A, or X on the left.</summary>
        public void LowerButton(XRSide side, bool pressed) => HandOf(side).Lower = pressed;

        /// <summary>Whether a controller is seen. One that is not keeps its buttons, as a headset reports it.</summary>
        public void Track(XRSide side, bool tracked) => HandOf(side).Motion.Tracked = tracked;

        /// <summary>Lets go of every button.</summary>
        public void ReleaseAll()
        {
            foreach (Hand hand in new[] { _left, _right })
            {
                hand.Grip = hand.Trigger = 0f;
                hand.Upper = hand.Lower = false;
            }
        }

        private Hand HandOf(XRSide side) => side == XRSide.Left ? _left : _right;

        private void OnEnable()
        {
            if (!_placed) PlaceAtRest();
            _headset = Add<XRSimulatedHMD>(nameof(XRSimulatedHMD), InputDeviceCharacteristics.HeadMounted | InputDeviceCharacteristics.TrackedDevice);
            _left.Device = AddController(CommonUsages.LeftHand, InputDeviceCharacteristics.Left);
            _right.Device = AddController(CommonUsages.RightHand, InputDeviceCharacteristics.Right);
            Write();
        }

        private void OnDisable()
        {
            Remove(_headset);
            Remove(_left.Device);
            Remove(_right.Device);
            _headset = null;
            _left.Device = _right.Device = null;
        }

        /// <summary>The head at eye height over the rig, the hands before it.</summary>
        public void PlaceAtRest()
        {
            _placed = true;
            Transform rig = Origin != null ? Origin.transform : transform;
            Pose At(Vector3 local) => new(rig.TransformPoint(local), rig.rotation);
            _head.Go(At(new Vector3(0f, 1.6f, 0f)), 0f);
            _left.Motion.Go(At(new Vector3(-0.2f, 1.2f, 0.25f)), 0f);
            _right.Motion.Go(At(new Vector3(0.2f, 1.2f, 0.25f)), 0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _head.Advance(dt);
            _left.Motion.Advance(dt);
            _right.Motion.Advance(dt);
            Write();
        }

        /// <summary>
        /// Said, and not left out: without the focus the Input System would take the Editor's own
        /// state for the one to change, which nothing in the scene reads.
        /// </summary>
        private static InputUpdateType PlayersUpdate =>
            InputSystem.settings.updateMode == InputSettings.UpdateMode.ProcessEventsInFixedUpdate ? InputUpdateType.Fixed : InputUpdateType.Dynamic;

        private void Write()
        {
            Transform space = Origin == null ? null : Origin.CameraFloorOffsetObject != null ? Origin.CameraFloorOffsetObject.transform : Origin.transform;
            if (_headset is { added: true })
            {
                Pose pose = InSpace(space, _head.Now);
                XRSimulatedHMDState state = default;
                state.isTracked = true;
                state.trackingState = (int)PoseTracked;
                state.devicePosition = state.centerEyePosition = state.leftEyePosition = state.rightEyePosition = pose.position;
                state.deviceRotation = state.centerEyeRotation = state.leftEyeRotation = state.rightEyeRotation = pose.rotation;
                InputState.Change(_headset, state, PlayersUpdate);
            }
            WriteHand(_left, space);
            WriteHand(_right, space);
        }

        private static void WriteHand(Hand hand, Transform space)
        {
            if (hand.Device is not { added: true }) return;
            Pose pose = InSpace(space, hand.Motion.Now);
            XRSimulatedControllerState state = default;
            state.isTracked = hand.Motion.Tracked;
            state.trackingState = (int)(hand.Motion.Tracked ? PoseTracked : InputTrackingState.None);
            state.devicePosition = pose.position;
            state.deviceRotation = pose.rotation;
            state.grip = hand.Grip;
            state.trigger = hand.Trigger;
            state = state.WithButton(ControllerButton.GripButton, hand.Grip > 0.5f)
                .WithButton(ControllerButton.TriggerButton, hand.Trigger > 0.5f)
                .WithButton(ControllerButton.SecondaryButton, hand.Upper)
                .WithButton(ControllerButton.PrimaryButton, hand.Lower);
            InputState.Change(hand.Device, state, PlayersUpdate);
        }

        private static Pose InSpace(Transform space, Pose world) =>
            space == null ? world : new Pose(space.InverseTransformPoint(world.position), Quaternion.Inverse(space.rotation) * world.rotation);

        private static XRSimulatedController AddController(UnityEngine.InputSystem.Utilities.InternedString usage, InputDeviceCharacteristics side)
        {
            XRSimulatedController made = Add<XRSimulatedController>(nameof(XRSimulatedController),
                InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.TrackedDevice | InputDeviceCharacteristics.Controller | side);
            if (made != null) InputSystem.SetDeviceUsage(made, usage);
            return made;
        }

        /// <summary>
        /// A headset's own devices go on when the window loses the focus; the Toolkit's simulated
        /// ones do not say so, and the Input System stops them. Said once: saying it again would
        /// make the devices that are there anew.
        /// </summary>
        private static void RunInBackground(string layout)
        {
            if (InputSystem.LoadLayout(layout)?.canRunInBackground == true) return;
            InputSystem.RegisterLayoutOverride($"{{ \"name\": \"{layout}InBackground\", \"extend\": \"{layout}\", \"runInBackground\": \"enabled\" }}");
        }

        private static T Add<T>(string product, InputDeviceCharacteristics characteristics) where T : UnityEngine.InputSystem.InputDevice
        {
            RunInBackground(product);
            InputDeviceDescription description = new()
            {
                product = product,
                capabilities = new UnityEngine.InputSystem.XR.XRDeviceDescriptor { deviceName = "Scripted " + product, characteristics = characteristics }.ToJson(),
            };
            return InputSystem.AddDevice(description) as T;
        }

        private static void Remove(UnityEngine.InputSystem.InputDevice device)
        {
            if (device is { added: true }) InputSystem.RemoveDevice(device);
        }
    }
}
