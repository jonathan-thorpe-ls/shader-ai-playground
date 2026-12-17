using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// The contact test of the touch layer (plan §5.3, M4): two colliders overlap at their
    /// transforms' poses now. A bounding sphere rejects pairs that are far apart, then
    /// <see cref="Physics.ComputePenetration(Collider, Vector3, Quaternion, Collider, Vector3, Quaternion, out Vector3, out float)"/>
    /// decides, with the poses given explicitly: no trigger callback, no rigidbody, no
    /// simulation step and no transform sync are needed, so a test drives it frame by frame in
    /// Edit Mode. Shapes are those that function accepts: boxes, spheres, capsules and convex
    /// meshes (a concave mesh only against a convex shape).
    /// </summary>
    public static class TouchGeometry
    {
        /// <summary>True when the two enabled colliders overlap.</summary>
        public static bool Overlaps(Collider volume, Collider body)
        {
            if (volume == null || body == null || ReferenceEquals(volume, body)) return false;
            if (!volume.enabled || !body.enabled) return false;
            Transform a = volume.transform;
            Transform b = body.transform;
            if (TryBoundingSphere(volume, out Vector3 centreA, out float radiusA) &&
                TryBoundingSphere(body, out Vector3 centreB, out float radiusB))
            {
                float reach = radiusA + radiusB;
                if ((centreA - centreB).sqrMagnitude > reach * reach) return false;
            }
            return Physics.ComputePenetration(volume, a.position, a.rotation, body, b.position, b.rotation, out _, out _);
        }

        /// <summary>A sphere that holds a box, sphere or capsule collider; false for other shapes.</summary>
        public static bool TryBoundingSphere(Collider collider, out Vector3 centre, out float radius)
        {
            Transform t = collider.transform;
            Vector3 scale = t.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float largest = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            switch (collider)
            {
                case BoxCollider box:
                    centre = t.TransformPoint(box.center);
                    radius = 0.5f * Vector3.Scale(box.size, scale).magnitude;
                    return true;
                case SphereCollider sphere:
                    centre = t.TransformPoint(sphere.center);
                    radius = sphere.radius * largest;
                    return true;
                case CapsuleCollider capsule:
                    centre = t.TransformPoint(capsule.center);
                    radius = Mathf.Max(capsule.height * 0.5f, capsule.radius) * largest;
                    return true;
                default:
                    centre = default;
                    radius = 0f;
                    return false;
            }
        }
    }
}
