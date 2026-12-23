using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    public enum ControlFieldShape
    {
        /// <summary>Away from the centre; a negative strength attracts.</summary>
        Radial = 0,
        /// <summary>Along the transform's forward, or field.direction.</summary>
        Directional = 1,
        /// <summary>Around the transform's up axis.</summary>
        Vortex = 2
    }

    public enum ControlFieldFalloff
    {
        None = 0,
        /// <summary>1 at the centre to 0 at the radius.</summary>
        Linear = 1,
        /// <summary>1 / (1 + d²), d in metres from the centre.</summary>
        InverseSquare = 2
    }

    /// <summary>
    /// A force on every rigid body with a collider inside a sphere around
    /// this transform. <c>field.strength</c> pushes each physics step while
    /// it is written; <c>field.pulse</c> gives every body in range one
    /// impulse. Play Mode only.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Signals/Control Force Field")]
    [NoAutoStaticsCleanup]
    public sealed class ControlForceField :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Vector3>,
        IControlEventSlotWriter<float>
    {
        public const string StrengthSlot = "field.strength";
        public const string RadiusSlot = "field.radius";
        public const string DirectionSlot = "field.direction";
        public const string PulseSlot = "field.pulse";

        private const int StrengthHandle = 0, RadiusHandle = 1, DirectionHandle = 2, PulseHandle = 3;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(StrengthSlot, ControlSlotInfo.Continuous<float>()),
            new(RadiusSlot, ControlSlotInfo.Continuous<float>()),
            new(DirectionSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(PulseSlot, ControlSlotInfo.Event<float>())
        };

        [SerializeField, Tooltip("Radial: away from the centre (negative attracts). Directional: along forward or field.direction. Vortex: around the up axis.")]
        private ControlFieldShape shape = ControlFieldShape.Radial;

        [SerializeField, Min(0), Tooltip("Bodies inside this sphere are acted on. field.radius multiplies it.")]
        private float radius = 5f;

        [SerializeField, Tooltip("How the force weakens with distance: None, Linear (0 at the radius) or Inverse Square (1 / (1 + d²)).")]
        private ControlFieldFalloff falloff = ControlFieldFalloff.Linear;

        [SerializeField, Tooltip("How field.strength is applied. Acceleration moves bodies of different mass alike.")]
        private ForceMode forceMode = ForceMode.Acceleration;

        [SerializeField, Tooltip("Only colliders on these layers.")]
        private LayerMask layers = ~0;

        [SerializeField, Min(1), Tooltip("The most bodies acted on per step. More is reported once.")]
        private int maximumBodies = 64;

        [SerializeField, Tooltip("A pulse's payload is multiplied by this: a change of velocity in m/s at the centre.")]
        private float pulseScale = 1f;

        [SerializeField, Tooltip("Radial pulses: lifts the point the push comes from, so bodies are thrown up as well as out.")]
        private float upwards;

        private float _strength;
        private float _radiusScale = 1f;
        private Vector3 _direction;
        private ControlFreshness _strengthFresh, _radiusFresh, _directionFresh;
        private float _pendingPulse;
        private Collider[] _colliders;
        private Rigidbody[] _bodies;
        private bool _warned;

        public ControlFieldShape Shape { get => shape; set => shape = value; }
        public float Radius { get => radius; set => radius = Mathf.Max(0, value); }
        public ControlFieldFalloff Falloff { get => falloff; set => falloff = value; }
        public ForceMode ForceMode { get => forceMode; set => forceMode = value; }
        public float PulseScale { get => pulseScale; set => pulseScale = value; }
        public float Upwards { get => upwards; set => upwards = value; }
        public LayerMask Layers { get => layers; set => layers = value; }

        public int MaximumBodies
        {
            get => maximumBodies;
            set
            {
                maximumBodies = Mathf.Max(1, value);
                _colliders = null;
            }
        }

        /// <summary>Bodies acted on at the last step.</summary>
        public int LastBodyCount { get; private set; }

        /// <summary>True once more bodies than the maximum were in range.</summary>
        public bool Overflowed => _warned;

        public float EffectiveRadius => radius * (_radiusFresh.IsFresh ? Mathf.Max(0, _radiusScale) : 1f);

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (!float.IsFinite(value) || !ControlPhysics.Active)
                return;
            if (handle == StrengthHandle)
            {
                _strength = value;
                _strengthFresh.Mark();
            }
            else if (handle == RadiusHandle)
            {
                _radiusScale = value;
                _radiusFresh.Mark();
            }
        }

        public void Write(int handle, in Vector3 value)
        {
            if (handle != DirectionHandle || !ControlPhysics.Active || !ControlFinite.Is(value) || value.sqrMagnitude < 1e-12f)
                return;
            _direction = value.normalized;
            _directionFresh.Mark();
        }

        public void WriteEvent(int handle, float timeOffset, in float payload)
        {
            if (handle == PulseHandle && float.IsFinite(payload) && ControlPhysics.Active)
                _pendingPulse += payload;
        }

        private void FixedUpdate()
        {
            if (ControlPhysics.Active)
                Step();
        }

        /// <summary>One physics step: the continuous force if fresh, and the pulses waiting. Called by FixedUpdate; for tests.</summary>
        public void Step()
        {
            bool push = _strengthFresh.IsFresh && _strength != 0f;
            float pulse = _pendingPulse;
            _pendingPulse = 0f;
            if (!push && pulse == 0f)
                return;
            float range = EffectiveRadius;
            int count = Gather(range);
            Vector3 centre = transform.position;
            for (int index = 0; index < count; index++)
            {
                Rigidbody body = _bodies[index];
                Vector3 offset = body.worldCenterOfMass - centre;
                float factor = Weight(offset.magnitude, range);
                Vector3 along = DirectionAt(offset);
                if (push && factor > 0f)
                    body.AddForce(along * (_strength * factor), forceMode);
                if (pulse != 0f)
                {
                    if (shape == ControlFieldShape.Radial)
                        body.AddExplosionForce(pulse * pulseScale, centre, range, upwards, ForceMode.VelocityChange);
                    else if (factor > 0f)
                        body.AddForce(along * (pulse * pulseScale * factor), ForceMode.VelocityChange);
                }
            }
        }

        private float Weight(float distance, float range)
        {
            switch (falloff)
            {
                case ControlFieldFalloff.Linear:
                    return range > 0 ? Mathf.Clamp01(1f - distance / range) : 0f;
                case ControlFieldFalloff.InverseSquare:
                    return 1f / (1f + distance * distance);
                default:
                    return 1f;
            }
        }

        private Vector3 DirectionAt(Vector3 offset)
        {
            switch (shape)
            {
                case ControlFieldShape.Directional:
                    return _directionFresh.IsFresh ? _direction : transform.forward;
                case ControlFieldShape.Vortex:
                {
                    Vector3 tangent = Vector3.Cross(transform.up, offset);
                    return tangent.sqrMagnitude > 1e-12f ? tangent.normalized : Vector3.zero;
                }
                default:
                    return offset.sqrMagnitude > 1e-12f ? offset.normalized : transform.up;
            }
        }

        // The bodies in range, each once however many colliders it has. No allocation after the first call.
        private int Gather(float range)
        {
            if (_colliders == null || _bodies.Length != maximumBodies)
            {
                _colliders = new Collider[maximumBodies * 4];
                _bodies = new Rigidbody[maximumBodies];
            }
            int hits = Physics.OverlapSphereNonAlloc(transform.position, range, _colliders, layers, QueryTriggerInteraction.Ignore);
            int count = 0;
            bool overflow = hits == _colliders.Length;
            for (int index = 0; index < hits; index++)
            {
                Rigidbody body = _colliders[index].attachedRigidbody;
                if (body == null || body.isKinematic)
                    continue;
                bool seen = false;
                for (int known = 0; known < count && !seen; known++)
                    seen = ReferenceEquals(_bodies[known], body);
                if (seen)
                    continue;
                if (count == maximumBodies)
                {
                    overflow = true;
                    break;
                }
                _bodies[count] = body;
                count++;
            }
            for (int index = count; index < _bodies.Length && _bodies[index] != null; index++)
                _bodies[index] = null;
            if (overflow && !_warned)
            {
                _warned = true;
                Debug.LogWarning($"{name}: more than {maximumBodies} bodies are in range of the force field; the rest are left alone. Raise Maximum Bodies.", this);
            }
            LastBodyCount = count;
            return count;
        }

        private void OnDisable()
        {
            _strengthFresh.Clear();
            _radiusFresh.Clear();
            _directionFresh.Clear();
            _pendingPulse = 0f;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, EffectiveRadius);
            if (shape == ControlFieldShape.Directional)
                Gizmos.DrawRay(transform.position, transform.forward * Mathf.Max(1f, radius * 0.5f));
        }
    }
}
