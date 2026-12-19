using System;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>The quantity a run of strikes sweeps (plan §5.5, scene 1).</summary>
    public enum StrikeSweep
    {
        /// <summary>From grazing (15°) to perpendicular.</summary>
        Incidence,
        /// <summary>From a palm (blunt and soft) to a nail (sharp and hard).</summary>
        Sharpness,
        /// <summary>From a light striker to a heavy one at one speed.</summary>
        Momentum,
    }

    /// <summary>One strike of the bench: everything about it follows from its index.</summary>
    public readonly struct StrikePlan
    {
        public readonly int Index;
        /// <summary>Which of the bench's responses plays it.</summary>
        public readonly int Response;
        public readonly StrikeSweep Sweep;
        public readonly int Step;
        /// <summary>Where along the sweep, 0..1.</summary>
        public readonly float Amount;
        /// <summary>Degrees between the striker's path and the bar's surface: 90 is perpendicular.</summary>
        public readonly float AngleDegrees;
        public readonly float Sharpness, Hardness;
        public readonly float Mass, Speed;

        public StrikePlan(int index, int response, StrikeSweep sweep, int step, float amount, float angle, float sharpness, float hardness, float mass, float speed)
        {
            Index = index;
            Response = response;
            Sweep = sweep;
            Step = step;
            Amount = amount;
            AngleDegrees = angle;
            Sharpness = sharpness;
            Hardness = hardness;
            Mass = mass;
            Speed = speed;
        }

        public float Momentum => Mass * Speed;
    }

    /// <summary>
    /// Scene 1, <c>1 Strike Bench</c> (plan §5.5): one scripted striker hits one bar again and
    /// again while a single quantity sweeps, in seven steps: the incidence from grazing to
    /// perpendicular, then the striker from a palm to a nail, then its mass at one speed. The
    /// others stay at their middle. After the three sweeps the bench plays them again through the
    /// next response (the struck bar, then the plucked string). The striker moves with no gravity,
    /// straight at the bar's top, so every strike is the same each time: a function of the fixed
    /// time since the scene started, after a lead-in of a second for the audio engine to start. It
    /// bounces off and is put away before the next.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Strike Bench")]
    public sealed class StrikeBench : MonoBehaviour, IDemoStatus
    {
        public const int StepsPerSweep = 7;
        public static readonly int SweepCount = Enum.GetValues(typeof(StrikeSweep)).Length;
        public static int StrikesPerResponse => StepsPerSweep * SweepCount;

        public const float NeutralAngle = 90f, GrazingAngle = 15f;
        public const float NeutralSharpness = 0.5f, NeutralHardness = 0.5f;
        public const float PalmHardness = 0.1f;
        public const float NeutralMass = 0.1f, LightMass = 0.02f, HeavyMass = 1f;
        public const float Speed = 1.5f;
        /// <summary>How far before the bar the striker starts along its path, metres.</summary>
        public const float Approach = 0.1f;

        [SerializeField] private Rigidbody striker;
        [SerializeField] private ContactProfile strikerProfile;
        [SerializeField] private Collider bar;
        [SerializeField] private GestureVoices voices;
        [SerializeField] private GestureResponse[] responses = Array.Empty<GestureResponse>();
        [Tooltip("Seconds between two strikes.")]
        [Min(0.2f)] [SerializeField] private float period = 0.7f;
        [Tooltip("Seconds before the first strike, for the audio engine to start.")]
        [Min(0f)] [SerializeField] private float leadIn = 1f;
        [Tooltip("Seconds after a launch at which the striker is put away.")]
        [Min(0.1f)] [SerializeField] private float parkAfter = 0.3f;

        private double _start = double.NaN;
        private int _index = -1;
        private int _response = -1;
        private bool _parked = true;

        public float Period => period;
        public float LeadIn => leadIn;
        public int ResponseCount => responses.Length;
        public GestureResponse ResponseAt(int i) => responses[i];
        public StrikePlan Current => PlanOf(Math.Max(0, _index), responses.Length);
        public int Strikes => _index + 1;
        public GestureVoices Voices => voices;

        public void Configure(Rigidbody body, ContactProfile profile, Collider target, GestureVoices consumer, GestureResponse[] played, float seconds = 0.7f)
        {
            striker = body;
            strikerProfile = profile;
            bar = target;
            voices = consumer;
            responses = played ?? Array.Empty<GestureResponse>();
            period = seconds;
        }

        /// <summary>The strike of index <paramref name="index"/>.</summary>
        public static StrikePlan PlanOf(int index, int responseCount)
        {
            int within = index % StrikesPerResponse;
            int response = responseCount > 0 ? index / StrikesPerResponse % responseCount : 0;
            StrikeSweep sweep = (StrikeSweep)(within / StepsPerSweep);
            int step = within % StepsPerSweep;
            float amount = step / (float)(StepsPerSweep - 1);
            float angle = NeutralAngle, sharpness = NeutralSharpness, hardness = NeutralHardness, mass = NeutralMass;
            switch (sweep)
            {
                case StrikeSweep.Incidence:
                    angle = Mathf.Lerp(GrazingAngle, NeutralAngle, amount);
                    break;
                case StrikeSweep.Sharpness:
                    sharpness = amount;
                    hardness = Mathf.Lerp(PalmHardness, 1f, amount);
                    break;
                case StrikeSweep.Momentum:
                    mass = LightMass * Mathf.Pow(HeavyMass / LightMass, amount);
                    break;
            }
            return new StrikePlan(index, response, sweep, step, amount, angle, sharpness, hardness, mass, Speed);
        }

        /// <summary>The striker's path for a plan: its start and its velocity, in the world.</summary>
        public void PathOf(in StrikePlan plan, out Vector3 start, out Vector3 velocity)
        {
            Transform b = bar.transform;
            Bounds bounds = bar.bounds;
            float radius = striker.TryGetComponent(out SphereCollider sphere) ? sphere.radius * MaxScale(striker.transform) : 0.025f;
            Vector3 up = b.up;
            Vector3 along = b.right;
            Vector3 top = new(bounds.center.x, bounds.max.y, bounds.center.z);
            Vector3 contact = top + up * radius;
            float a = plan.AngleDegrees * Mathf.Deg2Rad;
            Vector3 direction = (along * Mathf.Cos(a) - up * Mathf.Sin(a)).normalized;
            start = contact - direction * Approach;
            velocity = direction * plan.Speed;
        }

        private static float MaxScale(Transform t)
        {
            Vector3 s = t.lossyScale;
            return Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
        }

        public string Status
        {
            get
            {
                if (Strikes <= 0) return "Starting";
                StrikePlan p = Current;
                GestureResponse r = p.Response < responses.Length ? responses[p.Response] : null;
                string what = p.Sweep switch
                {
                    StrikeSweep.Incidence => $"angle {p.AngleDegrees:0}°",
                    StrikeSweep.Sharpness => $"sharpness {p.Sharpness:0.00}, hardness {p.Hardness:0.00}",
                    _ => $"mass {p.Mass:0.000} kg, momentum {p.Momentum:0.000}",
                };
                return $"Patch: {(r != null ? r.name : "-")}   strike {p.Index + 1}\nSweep: {p.Sweep}, step {p.Step + 1}/{StepsPerSweep}: {what}";
            }
        }

        private void OnEnable()
        {
            _start = double.NaN;
            _index = -1;
            _response = -1;
            Park();
        }

        private void FixedUpdate()
        {
            if (striker == null || bar == null) return;
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_start)) _start = now;
            double t = now - _start - leadIn;
            if (t < 0) return;
            int index = (int)Math.Floor(t / period + 1e-9);
            if (index != _index)
            {
                _index = index;
                Launch(PlanOf(index, responses.Length));
            }
            if (!_parked && t - index * period >= parkAfter) Park();
        }

        private void Launch(in StrikePlan plan)
        {
            if (plan.Response != _response && plan.Response < responses.Length && voices != null)
            {
                _response = plan.Response;
                voices.SetResponse(responses[plan.Response], applyPatch: true);
            }
            if (strikerProfile != null) strikerProfile.Configure(plan.Sharpness, plan.Hardness);
            PathOf(plan, out Vector3 start, out Vector3 velocity);
            striker.isKinematic = false;
            striker.useGravity = false;
            striker.mass = plan.Mass;
            striker.position = start;
            striker.transform.position = start;
            striker.linearVelocity = velocity;
            striker.angularVelocity = Vector3.zero;
            _parked = false;
        }

        private void Park()
        {
            if (striker == null) return;
            if (!striker.isKinematic)
            {
                striker.linearVelocity = Vector3.zero;
                striker.angularVelocity = Vector3.zero;
            }
            striker.isKinematic = true;
            // Out of sight, under the floor.
            Vector3 away = (bar != null ? bar.bounds.center : transform.position) + new Vector3(0f, -1f, 0f);
            striker.position = away;
            striker.transform.position = away;
            _parked = true;
        }
    }
}
