using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// A hand provider for tests and for scenes without a headset (plan rule 5). Each hand is
    /// either set by code (<see cref="SetHand"/>, joints computed from a wrist pose and the
    /// hand's shape), or follows a wrist transform with the shape set in the Inspector, or is
    /// given in full (<see cref="SetJoints"/>). The joints of a computed hand come from a simple
    /// model, sized like an adult hand: the palm 8 cm along the wrist's forward axis, fingers
    /// 9 cm beyond it that shorten and drop as they curl, the thumb and index tips meeting as the
    /// pinch closes. It is an approximation for scenes and tests, not a hand model.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/XR/Scripted Hand Provider")]
    public sealed class ScriptedHandProvider : MonoBehaviour, IHandPoseProvider
    {
        [System.Serializable]
        private sealed class Hand
        {
            [Tooltip("Followed while set: the wrist's pose. Unset: the pose given by code.")]
            public Transform wrist;
            public bool tracked = true;
            [Range(0f, 1f)] public float pinch;
            [Range(0f, 1f)] public float curl;
            [Range(0f, 1f)] public float grip;
            [System.NonSerialized] public Pose pose = Pose.identity;
            [System.NonSerialized] public HandState given;
        }

        [SerializeField] private Hand left = new();
        [SerializeField] private Hand right = new();

        private Hand Of(HandSide side) => side == HandSide.Left ? left : right;

        /// <summary>Sets a hand from a wrist pose and its shape; its joints are computed.</summary>
        public void SetHand(HandSide side, bool tracked, Pose wrist, float pinch = 0f, float curl = 0f, float grip = 0f)
        {
            Hand hand = Of(side);
            hand.wrist = null;
            hand.given = null;
            hand.tracked = tracked;
            hand.pose = wrist;
            hand.pinch = Mathf.Clamp01(pinch);
            hand.curl = Mathf.Clamp01(curl);
            hand.grip = Mathf.Clamp01(grip);
        }

        /// <summary>Makes a hand follow a wrist transform, with the given shape.</summary>
        public void Follow(HandSide side, Transform wrist, float pinch = 0f, float curl = 0f, float grip = 0f)
        {
            SetHand(side, true, Pose.identity, pinch, curl, grip);
            Of(side).wrist = wrist;
        }

        /// <summary>Gives a hand in full, joints and values as they are; read back as given.</summary>
        public void SetJoints(HandSide side, HandState state)
        {
            Hand hand = Of(side);
            hand.given ??= new HandState();
            hand.given.CopyFrom(state);
            hand.wrist = null;
            hand.tracked = state.Tracked;
        }

        public void SetTracked(HandSide side, bool tracked) => Of(side).tracked = tracked;

        public void SetShape(HandSide side, float pinch, float curl, float grip)
        {
            Hand hand = Of(side);
            hand.pinch = Mathf.Clamp01(pinch);
            hand.curl = Mathf.Clamp01(curl);
            hand.grip = Mathf.Clamp01(grip);
        }

        public void ReadHand(HandSide side, HandState state)
        {
            Hand hand = Of(side);
            if (hand.given != null)
            {
                state.CopyFrom(hand.given);
                state.Tracked = hand.tracked;
                return;
            }
            state.Tracked = hand.tracked && (hand.wrist == null || hand.wrist.gameObject.activeInHierarchy);
            Pose wrist = hand.wrist != null ? new Pose(hand.wrist.position, hand.wrist.rotation) : hand.pose;
            Compute(side, wrist, hand.pinch, hand.curl, hand.grip, state);
        }

        /// <summary>The joints of the simple hand model for a wrist pose and a shape.</summary>
        public static void Compute(HandSide side, Pose wrist, float pinch, float curl, float grip, HandState state)
        {
            Vector3 forward = wrist.rotation * Vector3.forward;
            Vector3 up = wrist.rotation * Vector3.up;
            Vector3 across = wrist.rotation * Vector3.right * (side == HandSide.Left ? -1f : 1f);
            Vector3 palm = wrist.position + forward * 0.08f;

            state.Pinch = pinch;
            state.Grip = grip;
            float fingerCurl = Mathf.Max(curl, grip);
            for (int f = 0; f < HandState.FingerCount; f++)
                state.Curl[f] = fingerCurl;

            state[HandJoint.Wrist] = wrist;
            state[HandJoint.Palm] = new Pose(palm, wrist.rotation);
            // Index, middle, ring and little: side by side, 2 cm apart, index towards the thumb.
            for (int f = 1; f < HandState.FingerCount; f++)
            {
                float reach = 0.09f * (1f - 0.6f * fingerCurl);
                Vector3 tip = palm + forward * reach - up * (0.05f * fingerCurl) + across * (0.03f - 0.02f * (f - 1));
                state.Joints[(int)HandJoint.IndexTip + f - 1] = new Pose(tip, wrist.rotation);
            }
            Vector3 thumbOpen = palm + across * 0.07f + forward * 0.02f;
            Vector3 index = state[HandJoint.IndexTip].position;
            Vector3 thumb = Vector3.Lerp(thumbOpen, index, pinch * 0.9f);
            state[HandJoint.ThumbTip] = new Pose(thumb, wrist.rotation);
            if (pinch > 0f)
            {
                // The index bends towards the thumb as they meet.
                Vector3 meet = Vector3.Lerp(index, thumb, 0.5f);
                state[HandJoint.IndexTip] = new Pose(Vector3.Lerp(index, meet, pinch * 0.5f), wrist.rotation);
            }
        }
    }
}
