using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// The geometry of a <see cref="PointerChannelSource"/>'s pad: where a point of the screen is
    /// on it, for a collider seen by a camera or a rectangle of the screen. Holds no state: a
    /// source makes one each frame.
    /// </summary>
    public readonly struct PointerPad
    {
        private readonly Collider _collider;
        private readonly Camera _camera;
        private readonly Rect _rectangle;
        private readonly float _depth;

        private PointerPad(Collider collider, Camera camera, Rect rectangle, float depth)
        {
            _collider = collider;
            _camera = camera;
            _rectangle = rectangle;
            _depth = depth;
        }

        /// <summary>A collider, whose two longest local axes are the pad's x and y; both must exist.</summary>
        public static PointerPad OfCollider(Collider collider, Camera camera) => new(collider, camera, default, 0f);

        /// <summary>A rectangle, 0 to 1 of the camera's pixels, or of the screen without one; world points are at a depth from the camera.</summary>
        public static PointerPad OfScreen(Rect rectangle, Camera camera, float depth) => new(null, camera, rectangle, depth);

        /// <summary>
        /// Where a screen point is on the pad. Returns whether it is on the pad; when it is not and
        /// <paramref name="keep"/> is set, still gives a position (outside 0 to 1) on the plane of
        /// the pointer's last hit, which <paramref name="plane"/> holds from call to call.
        /// </summary>
        public bool TryLocate(Vector2 screen, ref Plane plane, bool keep, out Vector2 position, out Vector3 world)
        {
            if (_collider == null)
            {
                Rect pixels = PadPixels();
                position = new Vector2(
                    pixels.width > 0 ? (screen.x - pixels.xMin) / pixels.width : 0f,
                    pixels.height > 0 ? (screen.y - pixels.yMin) / pixels.height : 0f);
                world = _camera != null
                    ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, _depth))
                    : new Vector3(position.x, position.y, 0f);
                return position.x >= 0f && position.x <= 1f && position.y >= 0f && position.y <= 1f;
            }

            Ray ray = _camera.ScreenPointToRay(screen);
            if (_collider.Raycast(ray, out RaycastHit hit, _camera.farClipPlane))
            {
                world = hit.point;
                position = PadPosition(world);
                plane = new Plane(hit.normal, hit.point);
                return true;
            }
            if (keep && plane.normal != Vector3.zero && plane.Raycast(ray, out float distance))
            {
                world = ray.GetPoint(distance);
                position = PadPosition(world);
                return false;
            }
            world = default;
            position = default;
            return false;
        }

        private Rect PadPixels()
        {
            Rect area = _camera != null ? _camera.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
            return new Rect(area.x + _rectangle.x * area.width, area.y + _rectangle.y * area.height,
                _rectangle.width * area.width, _rectangle.height * area.height);
        }

        /// <summary>The pad's height over its width, so that speed is in pad widths per second.</summary>
        public float Aspect
        {
            get
            {
                if (_collider == null)
                {
                    Rect pixels = PadPixels();
                    return pixels.width > 0 ? pixels.height / pixels.width : 1f;
                }
                PadAxes(out _, out int xAxis, out int yAxis, out Vector3 size);
                return size[xAxis] > 0 ? size[yAxis] / size[xAxis] : 1f;
            }
        }

        /// <summary>A world point as 0 to 1 across the collider's two longest local axes.</summary>
        private Vector2 PadPosition(Vector3 world)
        {
            PadAxes(out Bounds bounds, out int xAxis, out int yAxis, out Vector3 size);
            Vector3 local = _collider.transform.InverseTransformPoint(world);
            Vector3 min = bounds.min;
            Vector3 extent = bounds.size;
            return new Vector2(
                extent[xAxis] > 0 ? (local[xAxis] - min[xAxis]) / extent[xAxis] : 0f,
                extent[yAxis] > 0 ? (local[yAxis] - min[yAxis]) / extent[yAxis] : 0f);
        }

        /// <summary>
        /// The pad's local bounds and its axes: x is the longest of the local axes in world size,
        /// y the next (the shortest is the pad's thickness); ties keep the order x, y, z, so a flat
        /// box on the ground gives x and z, a quad x and y.
        /// </summary>
        private void PadAxes(out Bounds bounds, out int xAxis, out int yAxis, out Vector3 size)
        {
            bounds = LocalBounds(_collider);
            Vector3 scale = _collider.transform.lossyScale;
            size = Vector3.Scale(bounds.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            // The thinnest axis is the thickness; ties go to z, then y, so a quad (no z) gives x and y.
            int thin = 2;
            if (size.y < size[thin]) thin = 1;
            if (size.x < size[thin]) thin = 0;
            xAxis = thin == 0 ? 1 : 0;
            yAxis = thin == 2 ? 1 : 2;
        }

        private static Bounds LocalBounds(Collider collider)
        {
            switch (collider)
            {
                case BoxCollider box:
                    return new Bounds(box.center, box.size);
                case MeshCollider mesh when mesh.sharedMesh != null:
                    return mesh.sharedMesh.bounds;
                case SphereCollider sphere:
                    return new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                default:
                {
                    Bounds world = collider.bounds;
                    Transform t = collider.transform;
                    Vector3 scale = t.lossyScale;
                    Vector3 size = new(
                        scale.x != 0 ? world.size.x / Mathf.Abs(scale.x) : 0f,
                        scale.y != 0 ? world.size.y / Mathf.Abs(scale.y) : 0f,
                        scale.z != 0 ? world.size.z / Mathf.Abs(scale.z) : 0f);
                    return new Bounds(t.InverseTransformPoint(world.center), size);
                }
            }
        }
    }
}
