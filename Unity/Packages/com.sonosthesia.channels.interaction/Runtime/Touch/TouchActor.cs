using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// A collider that enters touch volumes (Design §10.4, plan §5.3): a physics object, a
    /// scripted hand, a tracked fingertip. It needs no rigidbody: touch sources find it by an
    /// overlap test of its collider at its transform's pose, at each physics step. Its velocity
    /// is worked out from its positions at the times the sources sample it. A hand (or anything
    /// else) may give it the values <see cref="Pinch"/>, <see cref="Curl"/> and
    /// <see cref="Grip"/>, which reach the fields of the <c>touch</c> schema; they are 0 for an
    /// actor that is not a hand (plan D4).
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InteractionEndpoint))]
    [AddComponentMenu("Sonosthesia/Channels/Touch Actor")]
    [ExecuteAlways]
    public sealed class TouchActor : MonoBehaviour
    {
        private static readonly List<TouchActor> s_enabled = new();

        [Tooltip("The collider that enters volumes; the first one on this object if none.")]
        [SerializeField] private Collider body;

        [System.NonSerialized] private InteractionEndpoint _endpoint;
        [System.NonSerialized] private bool _sampled;
        [System.NonSerialized] private double _sampleTime;
        [System.NonSerialized] private Vector3 _samplePosition;
        [System.NonSerialized] private Vector3 _velocity;

        /// <summary>The actors enabled now. Read only; touch sources walk it at each step.</summary>
        public static IReadOnlyList<TouchActor> Enabled => s_enabled;

        public Collider Body => body != null ? body : body = GetComponent<Collider>();
        public InteractionEndpoint Endpoint => _endpoint != null ? _endpoint : _endpoint = GetComponent<InteractionEndpoint>();

        /// <summary>How closed the thumb and index are, 0 to 1; 0 for an actor that is not a hand.</summary>
        public float Pinch { get; private set; }
        /// <summary>How curled the finger (or the hand, for a palm) is, 0 to 1.</summary>
        public float Curl { get; private set; }
        /// <summary>How closed the hand is, 0 to 1.</summary>
        public float Grip { get; private set; }

        /// <summary>The world velocity at the last sample (m/s); 0 at the first.</summary>
        public Vector3 Velocity => _velocity;

        public void Configure(Collider collider) => body = collider;

        /// <summary>Sets the hand values; a hand feeder calls it before the physics step.</summary>
        public void SetHandValues(float pinch, float curl, float grip)
        {
            Pinch = Mathf.Clamp01(pinch);
            Curl = Mathf.Clamp01(curl);
            Grip = Mathf.Clamp01(grip);
        }

        /// <summary>
        /// Takes the actor's position at a time, once per time: the first source to sample it in
        /// a physics step updates its velocity, the others read the same. A jump of the clock
        /// backwards, or a first sample, gives a velocity of 0.
        /// </summary>
        public void Sample(double time)
        {
            if (_sampled && time == _sampleTime) return;
            Vector3 position = transform.position;
            _velocity = _sampled && time > _sampleTime ? (position - _samplePosition) / (float)(time - _sampleTime) : Vector3.zero;
            _samplePosition = position;
            _sampleTime = time;
            _sampled = true;
        }

        /// <summary>Forgets the samples, so that the next gives a velocity of 0 (a teleport).</summary>
        public void ResetSamples() => _sampled = false;

        private void OnEnable()
        {
            _sampled = false;
            _velocity = Vector3.zero;
            if (!s_enabled.Contains(this)) s_enabled.Add(this);
        }

        private void OnDisable() => s_enabled.Remove(this);
    }
}
