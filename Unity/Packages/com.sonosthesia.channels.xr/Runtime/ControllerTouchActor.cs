using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// A controller as a touch actor (Design §10.4, plan §5.5): this object, with its collider and
    /// <see cref="TouchActor"/>, is moved to the controller's pose at each physics step, before
    /// the touch sources read it. Its <c>pinch</c> is the trigger and its <c>grip</c> the grip
    /// (<c>curl</c> is 0). When the controller is not tracked the actor is disabled, so its streams
    /// end with <see cref="StreamEndReason.SourceLost"/>.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [ExecuteAlways]
    [RequireComponent(typeof(TouchActor))]
    [AddComponentMenu("Sonosthesia/Channels/XR/Controller Touch Actor")]
    public sealed class ControllerTouchActor : MonoBehaviour
    {
        [Tooltip("A component that gives controllers (IControllerPoseProvider): a Scripted Controller Provider, or the XR Controller Pose Provider.")]
        [SerializeField] private MonoBehaviour provider;

        [SerializeField] private HandSide side = HandSide.Right;

        private IControllerPoseProvider _provider;
        [System.NonSerialized] private TouchActor _actor;

        public TouchActor Actor => _actor != null ? _actor : _actor = GetComponent<TouchActor>();
        public ControllerState State { get; private set; }

        public void Configure(IControllerPoseProvider controllerProvider, HandSide controllerSide)
        {
            provider = controllerProvider as MonoBehaviour;
            _provider = controllerProvider;
            side = controllerSide;
        }

        /// <summary>One step. Called from <c>FixedUpdate</c>; a test calls it before the sources' <c>Tick</c>.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled) return;
            IControllerPoseProvider source = _provider ?? provider as IControllerPoseProvider;
            ControllerState state = source != null ? source.ReadController(side) : default;
            State = state;
            TouchActor actor = Actor;
            if (!state.Tracked)
            {
                if (actor.enabled) actor.enabled = false;
                return;
            }
            transform.SetPositionAndRotation(state.Pose.position, state.Pose.rotation);
            actor.SetHandValues(state.Trigger, 0f, state.Grip);
            if (!actor.enabled)
            {
                actor.ResetSamples();
                actor.enabled = true;
            }
        }

        private void FixedUpdate()
        {
            if (Application.isPlaying) Tick();
        }
    }
}
