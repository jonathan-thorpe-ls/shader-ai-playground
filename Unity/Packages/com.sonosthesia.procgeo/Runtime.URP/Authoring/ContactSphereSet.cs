using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A swarm of free spheres for a <see cref="ContactSurface"/> (Phase 8, plan §5.3): how many, their
    /// properties drawn from ranges by a seed, and how they move. Its transform is the centre of the
    /// shell they start on and the point they are drawn to when the surface is out of their range
    /// (or always, with <see cref="AttractToPoint"/>). Sizes are in the host's object units.
    /// </summary>
    [ExecuteAlways]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Contact Sphere Set")]
    public sealed class ContactSphereSet : HostBoundComponent
    {
        [Header("Spheres")]
        [SerializeField, Range(1, ContactStage.MaximumCapacity)] private int count = 24;
        [SerializeField] private uint seed = 1;
        [SerializeField, Tooltip("Radius, from the first value to the second.")] private Vector2 radius = new(0.04f, 0.07f);
        [SerializeField, Tooltip("Mass: a heavier sphere strikes harder.")] private Vector2 mass = new(0.5f, 1.5f);
        [SerializeField, Tooltip("0 hard to 1 soft: a softer sphere makes a wider pulse.")] private Vector2 softness = new(0f, 1f);
        [SerializeField, Tooltip("Times the surface's restitution: how much of its speed a sphere bounces with.")] private Vector2 bounciness = new(0.6f, 0.9f);
        [SerializeField, Tooltip("Each sphere's colour is drawn between these two.")] private Color colourA = new(1f, 0.45f, 0.1f);
        [SerializeField] private Color colourB = new(0.2f, 0.6f, 1f);
        [SerializeField, Tooltip("How brightly a strike glows, before the surface's glow gain.")] private Vector2 glow = new(1f, 1f);
        [SerializeField, Min(0f), Tooltip("Radius of the shell the spheres start on, around this transform.")] private float shellRadius = 1.6f;
        [SerializeField, Min(0.001f), Tooltip("How far a sphere looks for the surface. Beyond it, it is drawn to this transform.")] private float range = 0.6f;

        [Header("Motion")]
        [SerializeField, Min(0f), Tooltip("Acceleration towards the closest point of the surface (or this transform).")] private float attraction = 3f;
        [SerializeField, Tooltip("Drawn to this transform always, never to the surface.")] private bool attractToPoint;
        [SerializeField, Tooltip("Acceleration in world space; zero by default.")] private Vector3 gravity = Vector3.zero;
        [SerializeField, Min(0f), Tooltip("Per second.")] private float drag = 0.5f;
        [SerializeField, Min(0f), Tooltip("Strength of a seeded noise, so the swarm does not fall into a pattern.")] private float turbulence = 1f;
        [SerializeField, Min(0f)] private float turbulenceFrequency = 1.5f;
        [SerializeField, Min(0f), Tooltip("The least speed a sphere leaves the surface with: keeps a swarm lively.")] private float launch;

        [Header("Drawing")]
        [SerializeField, Tooltip("Draws this set's spheres. Vertex colour carries the sphere's colour, alpha the seconds since it struck.")]
        private Material material;

        private const int AttractionSlot = 0;
        private const int TurbulenceSlot = 1;
        private const int DragSlot = 2;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("contactSpheres", "attraction"),
            FloatParameter("contactSpheres", "turbulence"),
            FloatParameter("contactSpheres", "drag"),
        };

        private ContactSurface _surface;

        protected override GeometryParameter[] ParameterTable => ParameterList;

        public int Count { get => count; set { count = Mathf.Clamp(value, 1, ContactStage.MaximumCapacity); MarkLayoutDirty(); } }
        public uint Seed { get => seed; set { seed = value; MarkLayoutDirty(); } }
        public Vector2 Radius { get => radius; set { radius = value; MarkLayoutDirty(); } }
        public Vector2 Mass { get => mass; set { mass = value; MarkLayoutDirty(); } }
        public Vector2 Softness { get => softness; set { softness = value; MarkLayoutDirty(); } }
        public Vector2 Bounciness { get => bounciness; set { bounciness = value; MarkLayoutDirty(); } }
        public Color ColourA { get => colourA; set { colourA = value; MarkLayoutDirty(); } }
        public Color ColourB { get => colourB; set { colourB = value; MarkLayoutDirty(); } }
        public Vector2 Glow { get => glow; set { glow = value; MarkLayoutDirty(); } }
        public float ShellRadius { get => shellRadius; set { shellRadius = Mathf.Max(0f, value); MarkLayoutDirty(); } }
        public float Range { get => range; set { range = Mathf.Max(0.001f, value); MarkLayoutDirty(); } }
        public float Attraction { get => attraction; set => attraction = Mathf.Max(0f, value); }
        public bool AttractToPoint { get => attractToPoint; set => attractToPoint = value; }
        public Vector3 Gravity { get => gravity; set => gravity = value; }
        public float Drag { get => drag; set => drag = Mathf.Max(0f, value); }
        public float Turbulence { get => turbulence; set => turbulence = Mathf.Max(0f, value); }
        public float TurbulenceFrequency { get => turbulenceFrequency; set => turbulenceFrequency = Mathf.Max(0f, value); }
        public float Launch { get => launch; set => launch = Mathf.Max(0f, value); }
        public Material Material { get => material; set { material = value; MarkLayoutDirty(); } }

        /// <summary>The surface this set is registered with, or null.</summary>
        public ContactSurface Surface => _surface;

        /// <summary>
        /// Writes up to <paramref name="maximum"/> spheres into <paramref name="into"/> from
        /// <paramref name="first"/>, drawn from the ranges by the seed, starting on the shell in
        /// <paramref name="host"/>'s object space. Returns how many it wrote.
        /// </summary>
        public int Generate(Transform host, uint setIndex, ContactStage.SphereProperties[] into, int first, int maximum)
        {
            int written = Mathf.Min(count, maximum);
            ContactRandom random = new(seed);
            Vector3 centre = host.InverseTransformPoint(transform.position);
            for (int i = 0; i < written; i++)
            {
                Color colour = Color.Lerp(colourA, colourB, random.Value());
                into[first + i] = new ContactStage.SphereProperties
                {
                    Start = centre + random.Direction() * shellRadius,
                    Radius = Mathf.Max(1e-4f, random.Range(radius)),
                    Mass = Mathf.Max(0f, random.Range(mass)),
                    Softness = Mathf.Clamp01(random.Range(softness)),
                    Bounciness = Mathf.Clamp01(random.Range(bounciness)),
                    Colour = new Vector3(colour.r, colour.g, colour.b),
                    Glow = Mathf.Max(0f, random.Range(glow)),
                    Kind = ContactSphereKind.Free,
                    Set = setIndex,
                    Range = range,
                    Seed = random.Next()
                };
            }
            return written;
        }

        /// <summary>This set's motion in <paramref name="host"/>'s object space, with the parameters set from outside.</summary>
        public ContactStage.SphereSet SetData(Transform host) => new()
        {
            Attractor = host.InverseTransformPoint(transform.position),
            Attraction = Mathf.Max(0f, Controlled(AttractionSlot, attraction)),
            Gravity = host.InverseTransformVector(gravity),
            Drag = Mathf.Max(0f, Controlled(DragSlot, drag)),
            Turbulence = Mathf.Max(0f, Controlled(TurbulenceSlot, turbulence)),
            TurbulenceFrequency = turbulenceFrequency,
            AttractToPoint = attractToPoint ? 1u : 0u,
            Launch = launch
        };

        /// <summary>The largest distance from this transform a sphere of the set is expected to reach.</summary>
        public float Reach => shellRadius + range + radius.y;

        private void MarkLayoutDirty() => _surface?.MarkLayoutDirty();

        protected override void OnValidate()
        {
            base.OnValidate();
            count = Mathf.Clamp(count, 1, ContactStage.MaximumCapacity);
            MarkLayoutDirty();
        }

        protected override void RegisterWith(IGeometryHost host)
        {
            _surface = ContactSurface.Find(host);
            _surface?.RegisterSet(this);
        }

        protected override void UnregisterWith(IGeometryHost host)
        {
            _surface?.UnregisterSet(this);
            _surface = null;
        }

        internal void Bind(ContactSurface surface) => _surface = surface;
    }
}
