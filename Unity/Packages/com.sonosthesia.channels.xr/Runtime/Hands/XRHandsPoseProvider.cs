using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// Hands from XR Hands (<see cref="XRHandSubsystem"/>), in an assembly compiled only when
    /// <c>com.unity.xr.hands</c> is present (plan §5.5, D6). It reads the first running hand
    /// subsystem and starts nothing: with XR not running, both hands are not tracked. Joint poses
    /// are in the XR origin's space; give the origin's transform to have them in world space.
    /// <para>
    /// The shape is worked out from the joints: <c>pinch</c> from the distance between the thumb
    /// and index tips (1 at 1.5 cm or less, 0 at 7 cm or more); each finger's <c>curl</c> from how
    /// much shorter the straight line from its proximal joint to its tip is than the finger
    /// itself (0 straight, 1 at 35 % of its length); <c>grip</c> the mean curl of the middle, ring
    /// and little fingers. The thresholds are first guesses, for the owner to tune with a headset
    /// (plan §7, M9).
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Channels/XR/XR Hands Pose Provider")]
    public sealed class XRHandsPoseProvider : MonoBehaviour, IHandPoseProvider
    {
        [Tooltip("The XR origin: joint poses are relative to it. None: they are taken as world poses.")]
        [SerializeField] private Transform origin;

        [Tooltip("Thumb and index tips this close (m) read as a full pinch.")]
        [SerializeField] private float pinchClosed = 0.015f;

        [Tooltip("Thumb and index tips this far apart (m) read as no pinch.")]
        [SerializeField] private float pinchOpen = 0.07f;

        private static readonly List<XRHandSubsystem> s_subsystems = new();

        private static readonly XRHandJointID[][] Fingers =
        {
            new[] { XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal, XRHandJointID.ThumbTip },
            new[] { XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexDistal, XRHandJointID.IndexTip },
            new[] { XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleDistal, XRHandJointID.MiddleTip },
            new[] { XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingDistal, XRHandJointID.RingTip },
            new[] { XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleDistal, XRHandJointID.LittleTip },
        };

        private static readonly XRHandJointID[] Joints =
        {
            XRHandJointID.Wrist, XRHandJointID.Palm, XRHandJointID.ThumbTip, XRHandJointID.IndexTip,
            XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip,
        };

        public void ReadHand(HandSide side, HandState state)
        {
            state.Tracked = false;
            XRHandSubsystem subsystem = Running();
            if (subsystem == null) return;
            XRHand hand = side == HandSide.Left ? subsystem.leftHand : subsystem.rightHand;
            if (!hand.isTracked) return;

            for (int i = 0; i < Joints.Length; i++)
            {
                if (!hand.GetJoint(Joints[i]).TryGetPose(out Pose pose)) return;
                state.Joints[i] = World(pose);
            }
            for (int f = 0; f < Fingers.Length; f++)
                state.Curl[f] = Curl(hand, Fingers[f]);
            float span = Vector3.Distance(state[HandJoint.ThumbTip].position, state[HandJoint.IndexTip].position);
            state.Pinch = 1f - Mathf.Clamp01((span - pinchClosed) / Mathf.Max(1e-4f, pinchOpen - pinchClosed));
            state.Grip = (state.Curl[2] + state.Curl[3] + state.Curl[4]) / 3f;
            state.Tracked = true;
        }

        private Pose World(Pose pose) =>
            origin == null ? pose : new Pose(origin.TransformPoint(pose.position), origin.rotation * pose.rotation);

        private static float Curl(XRHand hand, XRHandJointID[] finger)
        {
            float length = 0f;
            Vector3 first = default, previous = default;
            for (int i = 0; i < finger.Length; i++)
            {
                if (!hand.GetJoint(finger[i]).TryGetPose(out Pose pose)) return 0f;
                if (i == 0) first = pose.position;
                else length += Vector3.Distance(previous, pose.position);
                previous = pose.position;
            }
            if (length < 1e-4f) return 0f;
            float ratio = Vector3.Distance(first, previous) / length;
            return Mathf.Clamp01((1f - ratio) / 0.65f);
        }

        private static XRHandSubsystem Running()
        {
            SubsystemManager.GetSubsystems(s_subsystems);
            for (int i = 0; i < s_subsystems.Count; i++)
                if (s_subsystems[i].running)
                    return s_subsystems[i];
            return null;
        }
    }
}
