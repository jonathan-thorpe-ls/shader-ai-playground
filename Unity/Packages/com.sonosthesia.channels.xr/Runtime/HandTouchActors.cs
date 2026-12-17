using System.Collections.Generic;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// A hand as touch actors (Design §10.4, plan §5.5): a <see cref="TouchActor"/> on each chosen
    /// joint (the fingertips and the palm by default), moved to the joint's pose and given the
    /// hand's values at each physics step, before the touch sources read them. From there a hand
    /// is a touch actor like any other: <c>pinch</c> and <c>grip</c> are the hand's, <c>curl</c> the
    /// joint's finger's (the mean of the four fingers for the palm and wrist). When the hand is
    /// not tracked the actors are disabled, so their streams end with
    /// <see cref="StreamEndReason.SourceLost"/>.
    /// <para>
    /// The actors are child objects made at the first step (in Play Mode, or when a test calls
    /// <see cref="Tick"/>), not saved with the scene. Each has a sphere collider and an
    /// endpoint with this component's domain and layers.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Channels/XR/Hand Touch Actors")]
    public sealed class HandTouchActors : MonoBehaviour
    {
        [Tooltip("A component that gives hands (IHandPoseProvider): a Scripted Hand Provider, or the XR Hands provider.")]
        [SerializeField] private MonoBehaviour provider;

        [SerializeField] private HandSide side = HandSide.Right;

        [Tooltip("The joints that touch.")]
        [SerializeField] private List<HandJoint> joints = new()
        {
            HandJoint.ThumbTip, HandJoint.IndexTip, HandJoint.MiddleTip, HandJoint.RingTip, HandJoint.LittleTip, HandJoint.Palm,
        };

        [Tooltip("Radius of a fingertip's sphere (m).")]
        [Min(0.001f)] [SerializeField] private float fingertipRadius = 0.01f;

        [Tooltip("Radius of the palm's and the wrist's sphere (m).")]
        [Min(0.001f)] [SerializeField] private float palmRadius = 0.03f;

        [Tooltip("The domain of the actors' endpoints.")]
        [SerializeField] private string domain = "";

        [Tooltip("The layers of the actors' endpoints.")]
        [SerializeField] private InteractionLayers layers = InteractionLayers.Everything;

        private readonly HandState _state = new();
        private readonly List<TouchActor> _actors = new();
        private readonly List<HandJoint> _built = new();
        private IHandPoseProvider _provider;

        public HandSide Side => side;
        public IReadOnlyList<HandJoint> Joints => joints;
        /// <summary>The hand as last read.</summary>
        public HandState State => _state;
        public bool Tracked => _state.Tracked;

        /// <summary>For builders and tests.</summary>
        public void Configure(IHandPoseProvider handProvider, HandSide handSide, IEnumerable<HandJoint> touching = null,
            string endpointDomain = "", InteractionLayers? endpointLayers = null)
        {
            Clear();
            provider = handProvider as MonoBehaviour;
            _provider = handProvider;
            side = handSide;
            if (touching != null)
            {
                joints.Clear();
                joints.AddRange(touching);
            }
            domain = endpointDomain ?? "";
            layers = endpointLayers ?? InteractionLayers.Everything;
        }

        /// <summary>The actor on a joint, once made; null if the joint is not chosen.</summary>
        public TouchActor ActorOf(HandJoint joint)
        {
            int index = _built.IndexOf(joint);
            return index >= 0 ? _actors[index] : null;
        }

        /// <summary>One step: reads the hand and moves the actors. Called from <c>FixedUpdate</c>; a test calls it before the sources' <c>Tick</c>.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled) return;
            IHandPoseProvider source = _provider ?? provider as IHandPoseProvider;
            if (source == null)
            {
                _state.Tracked = false;
                SetActive(false);
                return;
            }
            if (_built.Count != joints.Count)
                Build();
            source.ReadHand(side, _state);
            if (!_state.Tracked)
            {
                SetActive(false);
                return;
            }
            for (int i = 0; i < _actors.Count; i++)
            {
                TouchActor actor = _actors[i];
                if (actor == null) continue;
                HandJoint joint = _built[i];
                Pose pose = _state[joint];
                actor.transform.SetPositionAndRotation(pose.position, pose.rotation);
                actor.SetHandValues(_state.Pinch, _state.CurlOf(joint), _state.Grip);
                if (!actor.enabled)
                {
                    actor.ResetSamples();
                    actor.enabled = true;
                }
            }
        }

        private void SetActive(bool active)
        {
            foreach (TouchActor actor in _actors)
                if (actor != null && actor.enabled != active)
                    actor.enabled = active;
        }

        private void Build()
        {
            Clear();
            foreach (HandJoint joint in joints)
            {
                GameObject go = new($"{side} {joint}") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                SphereCollider sphere = go.AddComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.radius = joint is HandJoint.Palm or HandJoint.Wrist ? palmRadius : fingertipRadius;
                TouchActor actor = go.AddComponent<TouchActor>();
                actor.Configure(sphere);
                actor.Endpoint.Configure(domain, layers);
                actor.enabled = false;
                _actors.Add(actor);
                _built.Add(joint);
            }
        }

        private void Clear()
        {
            foreach (TouchActor actor in _actors)
                if (actor != null)
                {
                    if (Application.isPlaying) Destroy(actor.gameObject);
                    else DestroyImmediate(actor.gameObject);
                }
            _actors.Clear();
            _built.Clear();
        }

        private void FixedUpdate()
        {
            if (Application.isPlaying) Tick();
        }

        private void OnDisable() => SetActive(false);

        private void OnDestroy() => Clear();
    }
}
