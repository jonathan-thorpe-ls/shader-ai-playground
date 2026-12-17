using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>A controller provider for tests and scenes without a headset: each controller set by code or following a transform.</summary>
    [AddComponentMenu("Sonosthesia/Channels/XR/Scripted Controller Provider")]
    public sealed class ScriptedControllerProvider : MonoBehaviour, IControllerPoseProvider
    {
        [System.Serializable]
        private sealed class Controller
        {
            public Transform follow;
            public bool tracked = true;
            [Range(0f, 1f)] public float trigger;
            [Range(0f, 1f)] public float grip;
            [System.NonSerialized] public Pose pose = Pose.identity;
        }

        [SerializeField] private Controller left = new();
        [SerializeField] private Controller right = new();

        private Controller Of(HandSide side) => side == HandSide.Left ? left : right;

        public void SetController(HandSide side, bool tracked, Pose pose, float trigger = 0f, float grip = 0f)
        {
            Controller controller = Of(side);
            controller.follow = null;
            controller.tracked = tracked;
            controller.pose = pose;
            controller.trigger = Mathf.Clamp01(trigger);
            controller.grip = Mathf.Clamp01(grip);
        }

        public void Follow(HandSide side, Transform target)
        {
            Of(side).follow = target;
            Of(side).tracked = true;
        }

        public ControllerState ReadController(HandSide side)
        {
            Controller controller = Of(side);
            Pose pose = controller.follow != null ? new Pose(controller.follow.position, controller.follow.rotation) : controller.pose;
            return new ControllerState
            {
                Tracked = controller.tracked && (controller.follow == null || controller.follow.gameObject.activeInHierarchy),
                Pose = pose,
                Trigger = controller.trigger,
                Grip = controller.grip,
            };
        }
    }
}
