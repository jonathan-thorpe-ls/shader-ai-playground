using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// A cloth's constant and random external accelerations, which is how
    /// wind reaches cloth. Play Mode only; restores what it found when
    /// disabled.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Signals/Cloth Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class ClothControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<Vector3>
    {
        public const string ExternalSlot = "cloth.externalAcceleration";
        public const string RandomSlot = "cloth.randomAcceleration";

        private const int ExternalHandle = 0, RandomHandle = 1;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(ExternalSlot, ControlSlotInfo.Continuous<Vector3>()),
            new(RandomSlot, ControlSlotInfo.Continuous<Vector3>())
        };

        [SerializeField, Tooltip("The cloth. Default: the one on this GameObject.")]
        private Cloth cloth;

        private Vector3 _foundExternal, _foundRandom;
        private bool _captured;

        public Cloth Cloth => cloth != null ? cloth : cloth = GetComponent<Cloth>();

        private void OnEnable() => Capture();

        private void Capture()
        {
            Cloth target = Cloth;
            if (target == null || !ControlPhysics.Active)
                return;
            _foundExternal = target.externalAcceleration;
            _foundRandom = target.randomAcceleration;
            _captured = true;
        }

        private void OnDisable()
        {
            Cloth target = Cloth;
            if (!_captured || target == null)
                return;
            target.externalAcceleration = _foundExternal;
            target.randomAcceleration = _foundRandom;
            _captured = false;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in Vector3 value)
        {
            Cloth target = Cloth;
            if (target == null || !ControlPhysics.Active || !ControlFinite.Is(value))
                return;
            if (!_captured)
                Capture();
            if (handle == ExternalHandle)
                target.externalAcceleration = value;
            else if (handle == RandomHandle)
                target.randomAcceleration = value;
        }
    }
}
