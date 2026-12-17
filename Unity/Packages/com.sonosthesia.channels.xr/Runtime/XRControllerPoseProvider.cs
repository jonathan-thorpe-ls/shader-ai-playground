using UnityEngine;
using UnityEngine.XR;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// Controllers from Unity's XR input devices (<see cref="InputDevices"/>, the left and right
    /// hand nodes): pose, trigger and grip. Device poses are in the XR origin's space; give the
    /// origin's transform to have them in world space. It starts nothing: with XR not running it
    /// reports both controllers as not tracked.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/XR/XR Controller Pose Provider")]
    public sealed class XRControllerPoseProvider : MonoBehaviour, IControllerPoseProvider
    {
        [Tooltip("The XR origin: device poses are relative to it. None: they are taken as world poses.")]
        [SerializeField] private Transform origin;

        public ControllerState ReadController(HandSide side)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(side == HandSide.Left ? XRNode.LeftHand : XRNode.RightHand);
            ControllerState state = default;
            if (!device.isValid) return state;
            device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked);
            if (!tracked) return state;
            device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position);
            device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation);
            device.TryGetFeatureValue(CommonUsages.trigger, out float trigger);
            device.TryGetFeatureValue(CommonUsages.grip, out float grip);
            if (origin != null)
            {
                position = origin.TransformPoint(position);
                rotation = origin.rotation * rotation;
            }
            state.Tracked = true;
            state.Pose = new Pose(position, rotation);
            state.Trigger = Mathf.Clamp01(trigger);
            state.Grip = Mathf.Clamp01(grip);
            return state;
        }
    }
}
