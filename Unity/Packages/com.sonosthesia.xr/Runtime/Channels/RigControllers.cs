using System;
using Sonosthesia.Channels.XR;
using Sonosthesia.XR.Toolkit;
using UnityEngine;

namespace Sonosthesia.XR.Channels
{
    /// <summary>
    /// Gives the rig's two controllers to the touch actors of Control Channels (Design §8): the
    /// pose at the tip, the trigger and the grip, as the rig's own actions read them. So a simulated
    /// controller touches as a real one does.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR/Rig Controllers")]
    public sealed class RigControllers : MonoBehaviour, IControllerPoseProvider
    {
        [SerializeField] private XRRigHand left;
        [SerializeField] private XRRigHand right;

        public void Configure(XRRigHand leftHand, XRRigHand rightHand)
        {
            left = leftHand;
            right = rightHand;
        }

        public ControllerState ReadController(HandSide side)
        {
            XRRigHand hand = side == HandSide.Left ? left : right;
            if (hand == null || !hand.IsPresent) return default;
            Pose pose = hand.Pose;
            return new ControllerState
            {
                Tracked = true,
                Pose = new Pose(pose.position + pose.rotation * new Vector3(0f, 0f, XRRigFactory.TipAhead), pose.rotation),
                Trigger = hand.Trigger,
                Grip = hand.Grip,
            };
        }
    }
}
