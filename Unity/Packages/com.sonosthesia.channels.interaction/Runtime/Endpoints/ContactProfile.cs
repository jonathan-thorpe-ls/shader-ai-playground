using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// What a body says about itself when it touches (Control Channels Phase 6, D5): how sharp
    /// and how hard it is, from 0 to 1, authored on the object rather than measured, and a mass
    /// for a body that physics does not move. The collision and touch sources write both bodies'
    /// values in the <c>sourceSharpness</c>, <c>sourceHardness</c>, <c>actorSharpness</c> and
    /// <c>actorHardness</c> fields, and use the mass for <c>mass</c> and <c>momentum</c>. A
    /// profile is found as an endpoint is: the nearest enabled one on the collider's object or
    /// above it. Sharpness and hardness mean nothing here; a consumer decides what they do.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Channels/Contact Profile")]
    [ExecuteAlways]
    public sealed class ContactProfile : MonoBehaviour
    {
        /// <summary>What a body with no profile reads for sharpness and hardness.</summary>
        public const float Neutral = 0.5f;

        [Tooltip("How sharp the body is where it touches: 0 blunt, 1 sharp.")]
        [Range(0f, 1f)] [SerializeField] private float sharpness = Neutral;

        [Tooltip("How hard the body is: 0 soft, 1 hard.")]
        [Range(0f, 1f)] [SerializeField] private float hardness = Neutral;

        [Tooltip("The mass in kg of a body physics does not move (no rigidbody, or a kinematic one): a touch actor, a " +
                 "scripted striker. 0 leaves it unknown: such a body is then infinitely heavy in a collision, and of " +
                 "no known mass in a touch. A body with a non-kinematic rigidbody uses the rigidbody's mass.")]
        [Min(0f)] [SerializeField] private float mass;

        public float Sharpness => sharpness;
        public float Hardness => hardness;
        public float Mass => mass;

        /// <summary>For builders and tests.</summary>
        public void Configure(float bodySharpness, float bodyHardness, float bodyMass = 0f)
        {
            sharpness = Mathf.Clamp01(bodySharpness);
            hardness = Mathf.Clamp01(bodyHardness);
            mass = Mathf.Max(0f, bodyMass);
        }

        private void OnValidate()
        {
            sharpness = Mathf.Clamp01(sharpness);
            hardness = Mathf.Clamp01(hardness);
            mass = Mathf.Max(0f, mass);
        }

        /// <summary>The nearest enabled profile on a component's object or above it, or null. A disabled one is passed over.</summary>
        public static ContactProfile Of(Component component)
        {
            if (component == null) return null;
            for (Transform t = component.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out ContactProfile profile) && profile.isActiveAndEnabled)
                    return profile;
            return null;
        }

        /// <summary>The sharpness and hardness of a body, <see cref="Neutral"/> where it has no profile.</summary>
        public static void Read(Component component, out float sharpness, out float hardness)
        {
            ContactProfile profile = Of(component);
            sharpness = profile != null ? profile.sharpness : Neutral;
            hardness = profile != null ? profile.hardness : Neutral;
        }

        /// <summary>
        /// The mass of the body a collider belongs to (D4, D5): its rigidbody's when physics moves
        /// it; otherwise its profile's; otherwise <see cref="float.PositiveInfinity"/>: a static or
        /// kinematic body that says nothing is infinitely heavy.
        /// </summary>
        public static float MassOf(Collider collider)
        {
            if (collider == null) return float.PositiveInfinity;
            Rigidbody body = collider.attachedRigidbody;
            if (body != null && !body.isKinematic) return body.mass;
            ContactProfile profile = Of(collider);
            return profile != null && profile.mass > 0f ? profile.mass : float.PositiveInfinity;
        }

        /// <summary>
        /// The effective mass of a pair, m1·m2 / (m1 + m2) (D4): the other body's when one is
        /// infinitely heavy, and 0 (not known) when both are.
        /// </summary>
        public static float PairMass(float a, float b)
        {
            bool infiniteA = float.IsPositiveInfinity(a), infiniteB = float.IsPositiveInfinity(b);
            if (infiniteA && infiniteB) return 0f;
            if (infiniteA) return b;
            if (infiniteB) return a;
            float sum = a + b;
            return sum > 0f ? a * b / sum : 0f;
        }
    }
}
