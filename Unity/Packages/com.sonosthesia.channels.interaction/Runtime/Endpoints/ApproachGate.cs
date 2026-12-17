using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// Allows a stream only when the actor came from within a cone about an axis of the source's
    /// frame (plan §5.4): a pad that answers only from above. The direction it came from is the
    /// reverse of its velocity when it entered, or, when it entered slower than
    /// <see cref="MinimumSpeed"/>, the direction from the frame's centre to where it entered. It
    /// reads the entry only, so as a continuous gate it never closes.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Approach Gate")]
    [ExecuteAlways]
    public sealed class ApproachGate : InteractionGate
    {
        [Tooltip("The axis of the source's frame the actor must come from, in the frame's local space.")]
        [SerializeField] private Vector3 axis = Vector3.up;

        [Tooltip("The half angle of the cone about the axis, in degrees.")]
        [Range(0f, 180f)] [SerializeField] private float coneAngle = 60f;

        [Tooltip("Below this entry speed (m/s), the entry position gives the direction instead of the velocity.")]
        [Min(0f)] [SerializeField] private float minimumSpeed = 0.05f;

        public Vector3 Axis => axis;
        public float ConeAngle => coneAngle;
        public float MinimumSpeed => minimumSpeed;

        public void Configure(Vector3 localAxis, float halfAngle, float slowest = 0.05f)
        {
            axis = localAxis;
            coneAngle = Mathf.Clamp(halfAngle, 0f, 180f);
            minimumSpeed = Mathf.Max(0f, slowest);
        }

        public override bool Allows(in InteractionCandidate candidate)
        {
            float speed = candidate.EntryVelocity.magnitude;
            Vector3 from = speed > 0f && speed >= minimumSpeed ? -candidate.EntryVelocity : candidate.EntryPosition;
            if (from.sqrMagnitude < 1e-12f || axis.sqrMagnitude < 1e-12f) return false;
            return Vector3.Angle(from, axis) <= coneAngle;
        }
    }
}
