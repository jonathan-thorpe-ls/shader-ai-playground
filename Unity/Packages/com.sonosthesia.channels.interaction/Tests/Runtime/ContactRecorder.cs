using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// Records what physics gives a script at each collision callback (Control Channels Phase 6,
    /// spike S1): the relative velocity, the contact points with their impulses, and both bodies'
    /// velocities as the callback sees them. For tests that call <see cref="Physics.Simulate"/>.
    /// </summary>
    public sealed class ContactRecorder : MonoBehaviour
    {
        public enum Kind { Enter, Stay, Exit }

        public struct Entry
        {
            public Kind Kind;
            public int Step;
            public Collider Other;
            public Vector3 RelativeVelocity;
            public Vector3 Impulse;
            public int ContactCount;
            public Vector3 Point;
            public Vector3 Normal;
            public Collider ThisCollider;
            public float Separation;
            public Vector3 ThisVelocity;
            public Vector3 OtherVelocity;
            public Vector3 OtherPosition;
        }

        public readonly List<Entry> Entries = new();
        /// <summary>Set by the test before each step.</summary>
        public int Step;

        private void Record(Kind kind, Collision collision)
        {
            Entry entry = new()
            {
                Kind = kind,
                Step = Step,
                Other = collision.collider,
                RelativeVelocity = collision.relativeVelocity,
                Impulse = collision.impulse,
                ContactCount = collision.contactCount,
            };
            if (collision.contactCount > 0)
            {
                ContactPoint first = collision.GetContact(0);
                entry.Point = first.point;
                entry.Normal = first.normal;
                entry.ThisCollider = first.thisCollider;
                entry.Separation = first.separation;
            }
            Rigidbody self = GetComponent<Rigidbody>();
            entry.ThisVelocity = self != null ? self.linearVelocity : Vector3.zero;
            Rigidbody other = collision.rigidbody;
            entry.OtherVelocity = other != null ? other.linearVelocity : Vector3.zero;
            entry.OtherPosition = other != null ? other.position : collision.transform.position;
            Entries.Add(entry);
        }

        private void OnCollisionEnter(Collision collision) => Record(Kind.Enter, collision);
        private void OnCollisionStay(Collision collision) => Record(Kind.Stay, collision);
        private void OnCollisionExit(Collision collision) => Record(Kind.Exit, collision);
    }
}
