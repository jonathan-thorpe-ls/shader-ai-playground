using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// What a gate is asked about (plan §5.4): the two endpoints and the actor's state in the
    /// source's frame of reference (its transform's position and rotation; scale is left out, so
    /// lengths stay in metres). Built by the touch source at each check; plain data and
    /// references to the endpoints, never stored.
    /// </summary>
    public readonly struct InteractionCandidate
    {
        public readonly InteractionEndpoint Source;
        public readonly InteractionEndpoint Actor;
        /// <summary>The actor's body.</summary>
        public readonly TouchActor Body;
        /// <summary>The actor in the source's frame now.</summary>
        public readonly Vector3 Position;
        /// <summary>The actor's velocity, in the axes of the source's frame.</summary>
        public readonly Vector3 Velocity;
        /// <summary>Where the actor was, in the source's frame, at the step it was first found inside.</summary>
        public readonly Vector3 EntryPosition;
        /// <summary>The actor's velocity at that step, in the axes of the source's frame.</summary>
        public readonly Vector3 EntryVelocity;
        /// <summary>The <c>distance</c> field: from the frame's centre, or along its up axis, as the source says.</summary>
        public readonly float Distance;
        /// <summary>The actor's hand values (0 for an actor that is not a hand).</summary>
        public readonly float Pinch, Curl, Grip;
        /// <summary>True for the check at the begin; false for the check of a continuous gate on a live stream.</summary>
        public readonly bool AtBegin;

        public InteractionCandidate(InteractionEndpoint source, InteractionEndpoint actor, TouchActor body,
            Vector3 position, Vector3 velocity, Vector3 entryPosition, Vector3 entryVelocity, float distance,
            bool atBegin)
        {
            Source = source;
            Actor = actor;
            Body = body;
            Position = position;
            Velocity = velocity;
            EntryPosition = entryPosition;
            EntryVelocity = entryVelocity;
            Distance = distance;
            Pinch = body != null ? body.Pinch : 0f;
            Curl = body != null ? body.Curl : 0f;
            Grip = body != null ? body.Grip : 0f;
            AtBegin = atBegin;
        }
    }

    /// <summary>
    /// A rule about whether a stream may begin (Design §10.3, plan §5.4), on an endpoint: the
    /// source's or the actor's. Every gate of both endpoints is asked once at the begin. A gate
    /// marked <see cref="Continuous"/> is asked again at every physics step while the stream
    /// lives, and when it closes the stream ends with <see cref="StreamEndReason.Gated"/> (1.x
    /// defect 12: an affordance gate ran once). The layer and domain rule of the endpoints is not
    /// a gate: it always applies.
    /// </summary>
    [RequireComponent(typeof(InteractionEndpoint))]
    [ExecuteAlways]
    public abstract class InteractionGate : MonoBehaviour
    {
        [Tooltip("Asked again at every physics step while the stream lives; when it closes, the stream ends (Gated). Otherwise asked at the begin only.")]
        [SerializeField] private bool continuous;

        [System.NonSerialized] private InteractionEndpoint _endpoint;

        protected InteractionGate(bool continuousByDefault = false) => continuous = continuousByDefault;

        public bool Continuous
        {
            get => continuous;
            set => continuous = value;
        }

        /// <summary>The endpoint whose gate this is.</summary>
        public InteractionEndpoint Endpoint => _endpoint != null ? _endpoint : _endpoint = GetComponent<InteractionEndpoint>();

        /// <summary>True when the stream of this candidate may begin, or go on.</summary>
        public abstract bool Allows(in InteractionCandidate candidate);

        protected virtual void OnEnable() => Endpoint?.AddGate(this);

        protected virtual void OnDisable()
        {
            if (_endpoint != null) _endpoint.RemoveGate(this);
        }
    }
}
