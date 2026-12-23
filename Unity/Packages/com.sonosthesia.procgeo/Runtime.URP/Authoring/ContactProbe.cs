using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// One sphere that follows this transform (Phase 8, D11, plan §5.3): over each frame that steps
    /// it moves along the line from where the transform was to where it is, and strikes the
    /// <see cref="Surface"/> when it touches it. It is not pushed out and does not bounce. What an
    /// XR fingertip will be. Sizes are in the surface host's object units.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Contact Probe")]
    public sealed class ContactProbe : MonoBehaviour
    {
        [SerializeField, Tooltip("The surface this probe touches.")] private ContactSurface surface;
        [SerializeField, Min(0.001f)] private float radius = 0.05f;
        [SerializeField, Min(0f), Tooltip("A heavier probe strikes harder.")] private float mass = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("0 hard to 1 soft: a softer probe makes a wider pulse.")] private float softness = 0.3f;
        [SerializeField] private Color colour = Color.white;
        [SerializeField, Min(0f)] private float glow = 1f;
        [SerializeField, Min(0.001f), Tooltip("How far the probe looks for the surface.")] private float range = 0.5f;
        [SerializeField, Tooltip("Draws the probe's sphere; none draws nothing.")] private Material material;

        private ContactSurface _registered;

        public ContactSurface Surface
        {
            get => surface;
            set
            {
                Unregister();
                surface = value;
                if (isActiveAndEnabled) Register();
            }
        }

        public float Radius { get => radius; set { radius = Mathf.Max(0.001f, value); _registered?.MarkLayoutDirty(); } }
        public float Mass { get => mass; set { mass = Mathf.Max(0f, value); _registered?.MarkLayoutDirty(); } }
        public float Softness { get => softness; set { softness = Mathf.Clamp01(value); _registered?.MarkLayoutDirty(); } }
        public Color Colour { get => colour; set { colour = value; _registered?.MarkLayoutDirty(); } }
        public float Glow { get => glow; set { glow = Mathf.Max(0f, value); _registered?.MarkLayoutDirty(); } }
        public float Range { get => range; set { range = Mathf.Max(0.001f, value); _registered?.MarkLayoutDirty(); } }
        public Material Material { get => material; set { material = value; _registered?.MarkLayoutDirty(); } }

        /// <summary>The probe as a sphere, in <paramref name="host"/>'s object space.</summary>
        public ContactStage.SphereProperties Properties(Transform host) => new()
        {
            Start = host.InverseTransformPoint(transform.position),
            Radius = radius,
            Mass = mass,
            Softness = softness,
            Bounciness = 0f,
            Colour = new Vector3(colour.r, colour.g, colour.b),
            Glow = glow,
            Kind = ContactSphereKind.Driven,
            Range = range
        };

        private void OnEnable() => Register();
        private void OnDisable() => Unregister();

        private void OnValidate()
        {
            if (_registered != null && _registered != surface)
            {
                Unregister();
                if (isActiveAndEnabled) Register();
            }
            _registered?.MarkLayoutDirty();
        }

        private void Register()
        {
            if (surface == null || _registered == surface) return;
            surface.RegisterProbe(this);
            _registered = surface;
        }

        private void Unregister()
        {
            if (_registered != null)
                _registered.UnregisterProbe(this);
            _registered = null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = colour;
            float scale = surface != null ? surface.transform.lossyScale.x : 1f;
            Gizmos.DrawWireSphere(transform.position, radius * scale);
        }
    }
}
