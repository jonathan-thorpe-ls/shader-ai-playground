using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// Allows a stream while the touch's <c>distance</c> (from the source's centre, or along its
    /// up axis, as the source says) is within a range (plan §5.4). Continuous by default: a stream
    /// that goes out of the range ends with <see cref="StreamEndReason.Gated"/>.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Distance Gate")]
    [ExecuteAlways]
    public sealed class DistanceGate : InteractionGate
    {
        [Tooltip("The smallest distance allowed (m).")]
        [SerializeField] private float minimum;

        [Tooltip("The largest distance allowed (m).")]
        [SerializeField] private float maximum = 0.5f;

        public DistanceGate() : base(true) { }

        public float Minimum => minimum;
        public float Maximum => maximum;

        public void Configure(float smallest, float largest, bool isContinuous = true)
        {
            minimum = smallest;
            maximum = largest;
            Continuous = isContinuous;
        }

        public override bool Allows(in InteractionCandidate candidate) =>
            candidate.Distance >= minimum && candidate.Distance <= maximum;
    }
}
