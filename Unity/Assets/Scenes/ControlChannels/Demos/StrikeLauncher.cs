using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Throws its striker, a ball with gravity off, at a point of a plate once a period
    /// (Control Channels Phase 6, scene <c>1 Strike Detail</c>), sweeping in turn the angle of
    /// the throw, then its speed, then the striker's mass, eight strikes each. A strike is a
    /// function of its number only (<see cref="Plan"/>), so a test knows every answer: the
    /// striker meets the plate <see cref="Travel"/> seconds after it is thrown, at the elevation,
    /// speed and mass of the plan. The striker's size follows its mass.
    /// </summary>
    public sealed class StrikeLauncher : MonoBehaviour
    {
        public const int PerSweep = 8;

        /// <summary>What a strike is: its number, the sweep it belongs to, its elevation above the plate (degrees), speed (m/s) and mass (kg).</summary>
        public readonly struct Strike
        {
            public readonly int Number;
            public readonly string Sweep;
            public readonly float Elevation;
            public readonly float Speed;
            public readonly float Mass;
            public readonly double Time;

            public Strike(int number, string sweep, float elevation, float speed, float mass, double time)
            {
                Number = number;
                Sweep = sweep;
                Elevation = elevation;
                Speed = speed;
                Mass = mass;
                Time = time;
            }

            public override string ToString() => $"strike {Number} ({Sweep}): {Elevation:0}°, {Speed:0.0} m/s, {Mass:0.00} kg";
        }

        [SerializeField] private Rigidbody striker;
        [Tooltip("The point of the plate's surface the striker meets.")]
        [SerializeField] private Vector3 target;
        [Tooltip("Seconds between throws.")]
        [SerializeField] private float period = 1f;
        [Tooltip("Seconds from a throw to the contact.")]
        [SerializeField] private float travel = 0.2f;
        [Tooltip("The striker's radius at 1 kg; it grows as the cube root of the mass.")]
        [SerializeField] private float radius = 0.06f;
        [SerializeField] private float baseElevation = 45f;
        [SerializeField] private float baseSpeed = 2f;
        [SerializeField] private float baseMass = 1f;
        [Tooltip("Shows the current strike.")]
        [SerializeField] private TextMesh caption;

        private readonly List<Strike> _thrown = new();
        private double _start = double.NaN;
        private int _next;

        public float Period => period;
        public float Travel => travel;
        public Vector3 Target => target;
        public Rigidbody Striker => striker;
        /// <summary>The strikes thrown since the start, most recent last (at most 64).</summary>
        public IReadOnlyList<Strike> Thrown => _thrown;

        public void Configure(Rigidbody ball, Vector3 point, float every, float flight, float unitRadius, TextMesh text)
        {
            striker = ball;
            target = point;
            period = every;
            travel = flight;
            radius = unitRadius;
            caption = text;
        }

        /// <summary>The strike of a number: eight angles, then eight speeds, then eight masses, again and again.</summary>
        public Strike Plan(int number)
        {
            int sweep = (number / PerSweep) % 3;
            float t = (number % PerSweep) / (float)(PerSweep - 1);
            float elevation = sweep == 0 ? Mathf.Lerp(10f, 90f, t) : baseElevation;
            float speed = sweep == 1 ? Mathf.Lerp(0.5f, 4f, t) : baseSpeed;
            float mass = sweep == 2 ? 0.2f * Mathf.Pow(25f, t) : baseMass;
            return new Strike(number, sweep == 0 ? "angle" : sweep == 1 ? "speed" : "mass", elevation, speed, mass, number * (double)period);
        }

        /// <summary>The striker's radius at a mass.</summary>
        public float RadiusOf(float mass) => radius * Mathf.Pow(mass, 1f / 3f);

        /// <summary>The direction of a strike's flight.</summary>
        public static Vector3 Direction(in Strike strike) => new(
            Mathf.Cos(strike.Elevation * Mathf.Deg2Rad), -Mathf.Sin(strike.Elevation * Mathf.Deg2Rad), 0f);

        /// <summary>Throws a strike now: the striker is placed so that it meets the target after <see cref="Travel"/> seconds.</summary>
        public void Throw(in Strike strike)
        {
            if (striker == null) return;
            float r = RadiusOf(strike.Mass);
            Vector3 direction = Direction(strike);
            Vector3 start = target + new Vector3(0f, r, 0f) - direction * (strike.Speed * travel);
            striker.transform.localScale = Vector3.one * (2f * r);
            striker.mass = strike.Mass;
            striker.position = start;
            striker.transform.position = start;
            striker.rotation = Quaternion.identity;
            striker.linearVelocity = direction * strike.Speed;
            striker.angularVelocity = Vector3.zero;
            striker.WakeUp();
            if (_thrown.Count == 64) _thrown.RemoveAt(0);
            _thrown.Add(strike);
            if (caption != null) caption.text = strike.ToString();
        }

        private void FixedUpdate()
        {
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_start)) _start = now;
            if (now - _start < _next * (double)period) return;
            Throw(Plan(_next++));
        }

        private void OnEnable()
        {
            _start = double.NaN;
            _next = 0;
            _thrown.Clear();
        }
    }
}
