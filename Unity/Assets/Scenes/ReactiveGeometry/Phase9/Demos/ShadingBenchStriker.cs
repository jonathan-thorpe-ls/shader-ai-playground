using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The strike of the scene <c>01_ShadingBench</c> (Reactive Geometry Phase 9, plan §5.9): every
    /// <see cref="Interval"/> seconds, the same strike from code on every wave of its list at once,
    /// each at its own vertex, so that the surfaces drawn as Phase 8 drew them and the surfaces with
    /// the remedies are struck alike. The strikes go round the bench's three spheres (plan §5.1):
    /// each is what contact would write for a sphere of that radius, softness and mass meeting the
    /// surface at <see cref="Approach"/> (<c>WriteStrike</c> in <c>Contact.compute</c>), put at one
    /// vertex. Uses no physics and reads nothing back.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    public sealed class ShadingBenchStriker : MonoBehaviour
    {
        /// <summary>One kind of strike: a sphere as contact sees it.</summary>
        [Serializable]
        public struct Kind
        {
            [Min(0.001f)] public float radius;
            [Range(0f, 1f)] public float softness;
            [Min(0f)] public float mass;
            public Color colour;

            public Kind(float radius, float softness, float mass, Color colour)
            {
                this.radius = radius;
                this.softness = softness;
                this.mass = mass;
                this.colour = colour;
            }

            /// <summary>The radius over which contact spreads the strike (Design §6.4).</summary>
            public float Footprint => radius * (0.5f + 1.5f * Mathf.Clamp01(softness));
        }

        /// <summary>The bench's three spheres: Phase 8 <c>02_TouchProperties</c>' small, middle and large.</summary>
        public static readonly Kind[] BenchKinds =
        {
            new(0.045f, 0f, 1f, new Color(0.3f, 0.85f, 1f)),
            new(0.075f, 0.5f, 1f, new Color(1f, 0.35f, 0.85f)),
            new(0.11f, 1f, 1f, new Color(1f, 0.55f, 0.15f))
        };

        [SerializeField, Tooltip("The waves struck together, each at the vertex of the same index in Vertices.")]
        private SurfaceWave[] waves = Array.Empty<SurfaceWave>();
        [SerializeField, Tooltip("The vertex each wave is struck at.")]
        private int[] vertices = Array.Empty<int>();
        [SerializeField, Min(0.1f), Tooltip("Seconds between strikes.")]
        private float interval = 1.5f;
        [SerializeField, Min(0f), Tooltip("Seconds before the first strike.")]
        private float delay = 0.5f;
        [SerializeField, Tooltip("The strikes, in turn.")]
        private Kind[] kinds = (Kind[])BenchKinds.Clone();
        [SerializeField, Min(0f), Tooltip("The speed at which the sphere meets the surface, in metres a second.")]
        private float approach = 2f;
        [SerializeField, Tooltip("The surface's side of the strike, as a contact surface would give it.")]
        private ContactSurfaceSettings surface = ContactSurfaceSettings.Default;

        private float _next;
        private int _turn;
        private int _strikes;

        public SurfaceWave[] Waves
        {
            get => waves;
            set => waves = value ?? Array.Empty<SurfaceWave>();
        }

        public int[] Vertices
        {
            get => vertices;
            set => vertices = value ?? Array.Empty<int>();
        }

        public float Interval
        {
            get => interval;
            set => interval = Mathf.Max(0.1f, value);
        }

        public float Approach
        {
            get => approach;
            set => approach = Mathf.Max(0f, value);
        }

        /// <summary>The surface's side of the strike: its gains, limit, tint and contact scale.</summary>
        public ContactSurfaceSettings Surface
        {
            get => surface;
            set => surface = ContactSurfaceSettings.Validate(value);
        }

        /// <summary>Strikes the waves took since the scene started (one per wave per turn).</summary>
        public int Strikes => _strikes;

        private void OnEnable()
        {
            _next = Time.time + delay;
            _turn = 0;
        }

        private void Update()
        {
            if (Time.time < _next || kinds.Length == 0) return;
            _next += interval;
            if (_next < Time.time) _next = Time.time + interval;
            Kind kind = kinds[_turn % kinds.Length];
            _turn++;
            int count = Mathf.Min(waves.Length, vertices.Length);
            for (int i = 0; i < count; i++)
            {
                SurfaceWave wave = waves[i];
                if (wave == null) continue;
                Totals(kind, wave.CurrentSettings.deformation.speed, out float impulse, out Color glow, out float contactTime);
                if (wave.Strike(vertices[i], impulse, glow, contactTime))
                    _strikes++;
            }
        }

        /// <summary>
        /// What contact writes for <paramref name="kind"/>: the impulse (inward), the glow per unit of
        /// impulse as <see cref="SurfaceWave.Strike(int, float, Color, float)"/> takes it, and the contact time.
        /// </summary>
        public void Totals(Kind kind, float waveSpeed, out float impulse, out Color glow, out float contactTime)
        {
            float magnitude = kind.mass * approach * surface.strikeGain;
            impulse = -magnitude;
            float brightness = Mathf.Min(surface.glowGain * magnitude, surface.glowLimit);
            float footprint = kind.Footprint;
            float total = brightness * Mathf.PI * footprint * footprint;
            float perImpulse = magnitude > 0f ? total / magnitude : 0f;
            Color tint = kind.colour * surface.tint;
            glow = new Color(tint.r * perImpulse, tint.g * perImpulse, tint.b * perImpulse);
            contactTime = surface.contactScale * footprint / Mathf.Max(waveSpeed, 1e-4f);
        }
    }
}
