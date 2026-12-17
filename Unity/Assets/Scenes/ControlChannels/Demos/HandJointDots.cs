using Sonosthesia.Channels.XR;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Draws a hand (Control Channels Phase 3, scene 6): one dot per joint of
    /// <see cref="HandTouchActors.State"/>, the wrist, the palm and the five fingertips, hidden
    /// while the hand is not tracked. The actors themselves are invisible triggers; the dots
    /// show where they are. Placed after the actors have read the hand.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class HandJointDots : MonoBehaviour
    {
        [SerializeField] private HandTouchActors hand;
        [Tooltip("One per joint, in the order of HandJoint: wrist, palm, thumb, index, middle, ring, little.")]
        [SerializeField] private Transform[] dots = new Transform[HandState.JointCount];

        public void Configure(HandTouchActors actors, Transform[] jointDots)
        {
            hand = actors;
            dots = jointDots;
        }

        private void Update() => Place();

        /// <summary>Moves the dots to the joints of the hand as last read.</summary>
        public void Place()
        {
            if (hand == null || hand.State == null) return;
            HandState state = hand.State;
            for (int i = 0; i < dots.Length && i < HandState.JointCount; i++)
            {
                if (dots[i] == null) continue;
                if (dots[i].gameObject.activeSelf != state.Tracked)
                    dots[i].gameObject.SetActive(state.Tracked);
                if (state.Tracked)
                    dots[i].SetPositionAndRotation(state.Joints[i].position, state.Joints[i].rotation);
            }
        }
    }
}
