using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Signals
{
    /// <summary>
    /// Exposes the parameters of one procgeo component (an <see cref="IGeometryParameterTarget"/>:
    /// a deformer, a channel effect, the clip player, <see cref="ProceduralMeshParameters"/>) as
    /// Control Signals slots, so that a <see cref="ControlSignalTarget"/> route can drive them.
    /// One adapter per target component, on the same GameObject; routes name the adapter.
    /// <para>
    /// Each parameter becomes one slot of the same name (for example <c>procgeo.pathBend.angle</c>):
    /// a float parameter a continuous float slot, a vector one a continuous Vector3 slot, an event
    /// one an event slot with a float payload. The slot's handle is the parameter's index. Names
    /// are resolved once, when the table is built (on enable, or at the first lookup); writes are
    /// forwarded and allocate nothing. On disable the target's overrides are cleared, so a routed
    /// value never outlives its route.
    /// </para>
    /// <para>
    /// Left empty, <c>target</c> is the only parameter target on this GameObject. None, or more
    /// than one, is a problem: it is reported once, as a warning and in <see cref="Problem"/>,
    /// and the adapter exposes no slot.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Geometry Control Slots")]
    public sealed class GeometryControlSlots : MonoBehaviour,
        IControlSlotTarget, IControlSlotWriter<float>, IControlSlotWriter<Vector3>, IControlEventSlotWriter<float>
    {
        private static readonly ControlSlotDefinition[] NoSlots = Array.Empty<ControlSlotDefinition>();

        [SerializeField, Tooltip("The component whose parameters are exposed: a procgeo deformer, channel " +
                                 "effect, clip player or Procedural Mesh Parameters. Left empty, the only one " +
                                 "on this GameObject.")]
        private MonoBehaviour target;

        private IGeometryParameterTarget _resolved;
        private ControlSlotDefinition[] _slots;
        private string _problem;
        private bool _reported;

        /// <summary>The component driven, or null when there is a problem.</summary>
        public IGeometryParameterTarget Target
        {
            get
            {
                EnsureSlots();
                return _resolved;
            }
        }

        /// <summary>Why the adapter exposes no slot, or null.</summary>
        public string Problem
        {
            get
            {
                EnsureSlots();
                return _problem;
            }
        }

        /// <summary>The slots, in handle order (the target's parameter order).</summary>
        public IReadOnlyList<ControlSlotDefinition> Slots => EnsureSlots();

        /// <summary>
        /// Adds an adapter for <paramref name="component"/> on its GameObject, for builders. The
        /// component must be a <see cref="MonoBehaviour"/> implementing
        /// <see cref="IGeometryParameterTarget"/>.
        /// </summary>
        public static GeometryControlSlots AddFor(Component component)
        {
            if (component is not MonoBehaviour behaviour || component is not IGeometryParameterTarget)
                throw new ArgumentException(
                    $"{component?.GetType().Name ?? "null"} is not a geometry parameter target.", nameof(component));
            var slots = behaviour.gameObject.AddComponent<GeometryControlSlots>();
            slots.SetTarget(behaviour);
            return slots;
        }

        /// <summary>
        /// The adapter that drives <paramref name="component"/>, added by <see cref="AddFor"/> if
        /// there is none yet: one adapter per target, however many routes name it.
        /// </summary>
        public static GeometryControlSlots For(Component component)
        {
            if (component != null)
                foreach (GeometryControlSlots existing in component.GetComponents<GeometryControlSlots>())
                    if (existing.target == component)
                        return existing;
            return AddFor(component);
        }

        /// <summary>Drives <paramref name="component"/> from now on (null: the only target on this GameObject).</summary>
        public void SetTarget(MonoBehaviour component)
        {
            ClearTargetOverrides();
            target = component;
            Rebuild();
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(EnsureSlots(), id, out handle, out info);

        public void Write(int handle, in float value) => Resolved?.SetFloat(handle, value);

        public void Write(int handle, in Vector3 value) => Resolved?.SetVector3(handle, value);

        public void WriteEvent(int handle, float timeOffset, in float payload) =>
            Resolved?.RaiseEvent(handle, timeOffset, payload);

        /// <summary>The target, resolved again if the table was rebuilt since the routes bound.</summary>
        private IGeometryParameterTarget Resolved
        {
            get
            {
                if (_slots == null)
                    EnsureSlots();
                return _resolved;
            }
        }

        private void OnEnable() => Rebuild();

        private void OnDisable() => ClearTargetOverrides();

        private void OnValidate() => Rebuild();

        private void Rebuild()
        {
            _slots = null;
            _resolved = null;
            _problem = null;
            _reported = false;
        }

        private ControlSlotDefinition[] EnsureSlots()
        {
            if (_slots != null)
                return _slots;
            _resolved = Resolve(out _problem);
            if (_resolved == null)
            {
                _slots = NoSlots;
                if (!_reported)
                {
                    _reported = true;
                    Debug.LogWarning($"{name}: Geometry Control Slots: {_problem}", this);
                }
                return _slots;
            }

            IReadOnlyList<GeometryParameter> parameters = _resolved.Parameters;
            var slots = new ControlSlotDefinition[parameters.Count];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new ControlSlotDefinition(parameters[i].Name, InfoOf(parameters[i].Kind));
            _slots = slots;
            return _slots;
        }

        private IGeometryParameterTarget Resolve(out string problem)
        {
            problem = null;
            if (target != null)
            {
                if (target is IGeometryParameterTarget explicitTarget)
                    return explicitTarget;
                problem = $"{target.GetType().Name} has no controllable parameters.";
                return null;
            }

            IGeometryParameterTarget found = null;
            int count = 0;
            foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
            {
                if (behaviour is IGeometryParameterTarget candidate)
                {
                    found = candidate;
                    count++;
                }
            }
            if (count == 1)
                return found;
            problem = count == 0
                ? "no component with controllable parameters on this GameObject; set Target."
                : $"{count} components with controllable parameters on this GameObject; set Target to one of them.";
            return null;
        }

        private void ClearTargetOverrides()
        {
            if (_resolved is UnityEngine.Object unityObject && unityObject != null)
                _resolved.ClearOverrides();
        }

        private static ControlSlotInfo InfoOf(GeometryParameterKind kind) => kind switch
        {
            GeometryParameterKind.Float => ControlSlotInfo.Continuous<float>(),
            GeometryParameterKind.Vector3 => ControlSlotInfo.Continuous<Vector3>(),
            GeometryParameterKind.Event => ControlSlotInfo.Event<float>(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
