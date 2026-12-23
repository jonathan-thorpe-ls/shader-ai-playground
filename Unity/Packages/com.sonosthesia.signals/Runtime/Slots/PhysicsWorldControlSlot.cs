using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// The scene's gravity: <c>physics.gravity</c> sets it, and
    /// <c>physics.gravityScale</c> multiplies the gravity found when the
    /// component was enabled. Play Mode only; restores the gravity it found
    /// when disabled. One per scene.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Signals/Physics World Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class PhysicsWorldControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Vector3>
    {
        public const string GravitySlot = "physics.gravity";
        public const string GravityScaleSlot = "physics.gravityScale";

        private const int GravityHandle = 0, GravityScaleHandle = 1;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(GravitySlot, ControlSlotInfo.Continuous<Vector3>()),
            new(GravityScaleSlot, ControlSlotInfo.Continuous<float>())
        };

        // Kept at Play: OnDisable lets go of it, and a destroyed one compares equal to null.
        private static PhysicsWorldControlSlot _active;

        private Vector3 _found;
        private bool _owns;

        /// <summary>The gravity found when enabled, which physics.gravityScale multiplies.</summary>
        public Vector3 FoundGravity => _found;

        /// <summary>False for a second enabled instance, which does nothing.</summary>
        public bool Owns => _owns;

        private void OnEnable()
        {
            if (!ControlPhysics.Active)
                return;
            if (_active != null && _active != this)
            {
                Debug.LogWarning($"{name}: another Physics World Control Slot ('{_active.name}') already controls gravity; this one does nothing.", this);
                return;
            }
            _active = this;
            _owns = true;
            _found = Physics.gravity;
        }

        private void OnDisable()
        {
            if (!_owns)
                return;
            Physics.gravity = _found;
            _owns = false;
            if (_active == this)
                _active = null;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (handle == GravityScaleHandle && _owns && ControlPhysics.Active && float.IsFinite(value))
                Physics.gravity = _found * value;
        }

        public void Write(int handle, in Vector3 value)
        {
            if (handle == GravityHandle && _owns && ControlPhysics.Active
                && ControlFinite.Is(value))
                Physics.gravity = value;
        }
    }
}
