using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    public enum ControlSpace
    {
        World = 0,
        /// <summary>In the body's own frame: a direction turns with the body.</summary>
        Local = 1
    }

    /// <summary>
    /// Forces and impulses on a rigid body. Continuous slots push each
    /// physics step while they are written (and stop when they are not);
    /// event slots apply once, at the next physics step. Play Mode only.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Signals/Rigidbody Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class RigidbodyControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Vector3>,
        IControlEventSlotWriter<float>,
        IControlEventSlotWriter<Vector3>
    {
        public const string ForceSlot = "rigidbody.force";
        public const string TorqueSlot = "rigidbody.torque";
        public const string ThrustSlot = "rigidbody.thrust";
        public const string ImpulseSlot = "rigidbody.impulse";
        public const string KickSlot = "rigidbody.kick";
        public const string SpinSlot = "rigidbody.spin";

        private const int Force = 0, Torque = 1, Thrust = 2, Impulse = 3, Kick = 4, Spin = 5;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(ForceSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(TorqueSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(ThrustSlot, ControlSlotInfo.Continuous<float>()),
            new(ImpulseSlot, ControlSlotInfo.Event<Vector3>()),
            new(KickSlot, ControlSlotInfo.Event<float>()),
            new(SpinSlot, ControlSlotInfo.Event<float>())
        };

        [SerializeField, Tooltip("The body. Default: the one on this GameObject.")]
        private Rigidbody body;

        [SerializeField, Tooltip("World: vectors are in world space. Local: in the body's frame, so they turn with it.")]
        private ControlSpace space = ControlSpace.World;

        [SerializeField, Tooltip("The direction of rigidbody.thrust and rigidbody.kick.")]
        private Vector3 direction = Vector3.up;

        [SerializeField, Tooltip("The axis of rigidbody.spin.")]
        private Vector3 axis = Vector3.up;

        [SerializeField, Tooltip("The size of a kick or spin impulse.")]
        private float impulseScale = 1f;

        [SerializeField, Tooltip("Multiply a kick or spin by the event's payload (a velocity, a strength). Off: every event gives the same impulse.")]
        private bool scaleByPayload = true;

        private Vector3 _force, _torque;
        private float _thrust;
        private ControlFreshness _forceFresh, _torqueFresh, _thrustFresh;
        private Vector3 _pendingImpulse, _pendingTorque;

        public Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();

        public void Configure(Rigidbody value, Vector3 kickDirection, float scale = 1f, bool byPayload = true,
            ControlSpace frame = ControlSpace.World)
        {
            body = value;
            direction = kickDirection;
            impulseScale = scale;
            scaleByPayload = byPayload;
            space = frame;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (handle != Thrust || !float.IsFinite(value) || !ControlPhysics.Active)
                return;
            _thrust = value;
            _thrustFresh.Mark();
        }

        public void Write(int handle, in Vector3 value)
        {
            if (!Finite(value) || !ControlPhysics.Active)
                return;
            if (handle == Force)
            {
                _force = value;
                _forceFresh.Mark();
            }
            else if (handle == Torque)
            {
                _torque = value;
                _torqueFresh.Mark();
            }
        }

        public void WriteEvent(int handle, float timeOffset, in float payload)
        {
            if (!float.IsFinite(payload) || !ControlPhysics.Active)
                return;
            float size = impulseScale * (scaleByPayload ? payload : 1f);
            if (handle == Kick)
                _pendingImpulse += direction.normalized * size;
            else if (handle == Spin)
                _pendingTorque += axis.normalized * size;
        }

        public void WriteEvent(int handle, float timeOffset, in Vector3 payload)
        {
            if (handle == Impulse && Finite(payload) && ControlPhysics.Active)
                _pendingImpulse += payload;
        }

        private void FixedUpdate()
        {
            if (ControlPhysics.Active)
                Step();
        }

        /// <summary>Applies one physics step's worth: what is fresh, and the impulses waiting. Called by FixedUpdate; for tests.</summary>
        public void Step()
        {
            Rigidbody rigidbody = Body;
            if (rigidbody == null)
                return;
            if (_forceFresh.IsFresh)
                rigidbody.AddForce(InSpace(rigidbody, _force), ForceMode.Force);
            if (_torqueFresh.IsFresh)
                rigidbody.AddTorque(InSpace(rigidbody, _torque), ForceMode.Force);
            if (_thrustFresh.IsFresh)
                rigidbody.AddForce(InSpace(rigidbody, direction.normalized * _thrust), ForceMode.Force);
            if (_pendingImpulse != Vector3.zero)
                rigidbody.AddForce(InSpace(rigidbody, _pendingImpulse), ForceMode.Impulse);
            if (_pendingTorque != Vector3.zero)
                rigidbody.AddTorque(InSpace(rigidbody, _pendingTorque), ForceMode.Impulse);
            _pendingImpulse = Vector3.zero;
            _pendingTorque = Vector3.zero;
        }

        private Vector3 InSpace(Rigidbody rigidbody, Vector3 value) =>
            space == ControlSpace.Local ? rigidbody.rotation * value : value;

        private static bool Finite(Vector3 value) =>
            ControlFinite.Is(value);

        private void OnDisable()
        {
            _forceFresh.Clear();
            _torqueFresh.Clear();
            _thrustFresh.Clear();
            _pendingImpulse = Vector3.zero;
            _pendingTorque = Vector3.zero;
        }
    }
}
