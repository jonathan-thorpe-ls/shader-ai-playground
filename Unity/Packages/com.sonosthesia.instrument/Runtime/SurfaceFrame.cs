using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// Where on an object a contact is (Design §6, <c>position</c>): a point brought into the
    /// collider's own frame and scaled to −1..1 along the object's two longest axes, the longest
    /// first. Made at a stream's begin from the collider of the object hit; reading a point
    /// allocates nothing.
    /// </summary>
    public struct SurfaceFrame
    {
        private Transform _transform;
        private Vector3 _center;
        private Vector3 _half;
        private int _first, _second;

        public bool IsValid => _transform != null;

        /// <summary>The frame of a collider: a box, a sphere, a capsule, or any other by its bounds.</summary>
        public static SurfaceFrame Of(Collider collider)
        {
            SurfaceFrame frame = default;
            if (collider == null) return frame;
            Vector3 center, size;
            switch (collider)
            {
                case BoxCollider box:
                    center = box.center;
                    size = box.size;
                    break;
                case SphereCollider sphere:
                    center = sphere.center;
                    size = Vector3.one * (2f * sphere.radius);
                    break;
                case CapsuleCollider capsule:
                    center = capsule.center;
                    size = Vector3.one * (2f * capsule.radius);
                    size[capsule.direction] = Mathf.Max(capsule.height, 2f * capsule.radius);
                    break;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    center = mesh.sharedMesh.bounds.center;
                    size = mesh.sharedMesh.bounds.size;
                    break;
                default:
                    Transform t = collider.transform;
                    Bounds world = collider.bounds;
                    center = t.InverseTransformPoint(world.center);
                    size = Vector3.Scale(world.size, Inverse(t.lossyScale));
                    break;
            }
            Transform owner = collider.transform;
            Vector3 scale = owner.lossyScale;
            Vector3 extent = new(Mathf.Abs(size.x * scale.x), Mathf.Abs(size.y * scale.y), Mathf.Abs(size.z * scale.z));
            int first = 0;
            for (int a = 1; a < 3; a++) if (extent[a] > extent[first]) first = a;
            int second = first == 0 ? 1 : 0;
            for (int a = 0; a < 3; a++) if (a != first && extent[a] > extent[second]) second = a;
            frame._transform = owner;
            frame._center = center;
            frame._half = new Vector3(Mathf.Max(1e-6f, 0.5f * Mathf.Abs(size.x)), Mathf.Max(1e-6f, 0.5f * Mathf.Abs(size.y)),
                Mathf.Max(1e-6f, 0.5f * Mathf.Abs(size.z)));
            frame._first = first;
            frame._second = second;
            return frame;
        }

        private static Vector3 Inverse(Vector3 v) => new(Safe(v.x), Safe(v.y), Safe(v.z));
        private static float Safe(float x) => Mathf.Abs(x) < 1e-6f ? 0f : 1f / x;

        /// <summary>A point in the world, on the two longest axes, −1..1.</summary>
        public Vector2 FromWorld(Vector3 world) => IsValid ? FromLocal(_transform.InverseTransformPoint(world)) : default;

        /// <summary>
        /// A point in the object's frame in metres without its scale (how a touch volume writes
        /// <c>position</c>), on the two longest axes, −1..1.
        /// </summary>
        public Vector2 FromUnscaled(Vector3 metres) => IsValid ? FromLocal(Vector3.Scale(metres, Inverse(_transform.lossyScale))) : default;

        private Vector2 FromLocal(Vector3 local)
        {
            Vector3 d = local - _center;
            return new Vector2(Mathf.Clamp(d[_first] / _half[_first], -1f, 1f), Mathf.Clamp(d[_second] / _half[_second], -1f, 1f));
        }
    }
}
