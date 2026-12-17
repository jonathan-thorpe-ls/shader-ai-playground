using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>Which hand.</summary>
    public enum HandSide
    {
        Left,
        Right,
    }

    /// <summary>The joints a hand gives to touch (plan §5.5): the wrist, the palm and the five fingertips.</summary>
    public enum HandJoint
    {
        Wrist,
        Palm,
        ThumbTip,
        IndexTip,
        MiddleTip,
        RingTip,
        LittleTip,
    }

    /// <summary>The five fingers, for <see cref="HandState.Curl"/>.</summary>
    public enum HandFinger
    {
        Thumb,
        Index,
        Middle,
        Ring,
        Little,
    }

    /// <summary>
    /// One hand at one moment, filled by an <see cref="IHandPoseProvider"/>: whether it is
    /// tracked, the world poses of its joints, and its shape as numbers from 0 to 1. Made once
    /// and filled again each step, so reading a hand allocates nothing.
    /// </summary>
    public sealed class HandState
    {
        public const int JointCount = 7;
        public const int FingerCount = 5;

        /// <summary>False when the hand is not seen; then the other values mean nothing.</summary>
        public bool Tracked;

        /// <summary>World poses, indexed by <see cref="HandJoint"/>.</summary>
        public readonly Pose[] Joints = new Pose[JointCount];

        /// <summary>How closed the thumb and index are: 0 apart, 1 touching.</summary>
        public float Pinch;

        /// <summary>How curled each finger is, indexed by <see cref="HandFinger"/>: 0 straight, 1 closed.</summary>
        public readonly float[] Curl = new float[FingerCount];

        /// <summary>How closed the hand is: 0 open, 1 a fist.</summary>
        public float Grip;

        public Pose this[HandJoint joint]
        {
            get => Joints[(int)joint];
            set => Joints[(int)joint] = value;
        }

        /// <summary>The curl of the finger a joint belongs to; for the wrist and palm, the mean of the four fingers.</summary>
        public float CurlOf(HandJoint joint) => joint switch
        {
            HandJoint.ThumbTip => Curl[(int)HandFinger.Thumb],
            HandJoint.IndexTip => Curl[(int)HandFinger.Index],
            HandJoint.MiddleTip => Curl[(int)HandFinger.Middle],
            HandJoint.RingTip => Curl[(int)HandFinger.Ring],
            HandJoint.LittleTip => Curl[(int)HandFinger.Little],
            _ => 0.25f * (Curl[1] + Curl[2] + Curl[3] + Curl[4]),
        };

        public void CopyFrom(HandState other)
        {
            Tracked = other.Tracked;
            System.Array.Copy(other.Joints, Joints, JointCount);
            System.Array.Copy(other.Curl, Curl, FingerCount);
            Pinch = other.Pinch;
            Grip = other.Grip;
        }
    }

    /// <summary>
    /// Gives the hands (plan §5.5). <see cref="ScriptedHandProvider"/> plays poses given by code
    /// or follows transforms; <c>XRHandsPoseProvider</c> (assembly
    /// <c>Sonosthesia.Channels.XR.Hands</c>, compiled only with XR Hands) reads a tracked hand.
    /// </summary>
    public interface IHandPoseProvider
    {
        /// <summary>Fills <paramref name="state"/> with the hand now. Sets <see cref="HandState.Tracked"/> false when it is not seen.</summary>
        void ReadHand(HandSide side, HandState state);
    }

    /// <summary>A controller at one moment: its world pose and its two analogue inputs, 0 to 1.</summary>
    public struct ControllerState
    {
        public bool Tracked;
        public Pose Pose;
        public float Trigger;
        public float Grip;
    }

    /// <summary>
    /// Gives the controllers (plan §5.5). <see cref="ScriptedControllerProvider"/> for tests and
    /// scenes; <see cref="XRControllerPoseProvider"/> reads Unity's XR input devices.
    /// </summary>
    public interface IControllerPoseProvider
    {
        ControllerState ReadController(HandSide side);
    }
}
