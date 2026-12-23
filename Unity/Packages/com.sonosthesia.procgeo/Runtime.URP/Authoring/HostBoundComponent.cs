using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for components that act on a host: deformers and channel effects. A component
    /// registers with an <see cref="IGeometryHost"/> while enabled.
    /// <para>
    /// Each component declares a table of parameters (<c>procgeo.&lt;component&gt;.&lt;parameter&gt;</c>,
    /// <see cref="IGeometryParameterTarget"/>) that can be driven from outside, for example by a
    /// control graph through the bridge package <c>com.sonosthesia.procgeo.signals</c>. A set
    /// value overrides the serialized one until <see cref="ClearOverrides"/> or until the
    /// component is disabled; it never changes serialized data, so edit-mode previews leave the
    /// scene untouched.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    public abstract class HostBoundComponent : MonoBehaviour, IGeometryParameterTarget, IGeometryHostItem
    {
        private static readonly GeometryParameter[] NoParameters = Array.Empty<GeometryParameter>();

        [SerializeField, Tooltip("The geometry host. Defaults to the nearest parent.")]
        private MonoBehaviour target;

        private IGeometryHost _registeredHost;
        // Not kept across a domain reload: Unity's hot reload serializes private fields, and gave
        // a null array back as an empty one, which Controlled then indexed past its end (Phase 8).
        [NonSerialized] private Vector3[] _overrides;
        [NonSerialized] private bool[] _overridden;

        public IGeometryHost Target
        {
            get => ResolveTarget();
            set
            {
                Unregister();
                target = value as MonoBehaviour;
                if (isActiveAndEnabled)
                    Register();
            }
        }

        protected virtual void OnEnable() => Register();

        protected virtual void OnDisable()
        {
            Unregister();
            ClearOverrides();
        }

        /// <summary>Controllable parameters; the index in this table is the parameter's index.</summary>
        protected virtual GeometryParameter[] ParameterTable => NoParameters;

        /// <summary>The parameters this component exposes, in index order.</summary>
        public IReadOnlyList<GeometryParameter> Parameters => ParameterTable;

        protected static GeometryParameter FloatParameter(string component, string parameter) =>
            new($"procgeo.{component}.{parameter}", GeometryParameterKind.Float);

        protected static GeometryParameter Vector3Parameter(string component, string parameter) =>
            new($"procgeo.{component}.{parameter}", GeometryParameterKind.Vector3);

        protected static GeometryParameter EventParameter(string component, string parameter) =>
            new($"procgeo.{component}.{parameter}", GeometryParameterKind.Event);

        public void SetFloat(int index, float value)
        {
            CheckKind(index, GeometryParameterKind.Float);
            if (!IsFinite(value)) return;
            SetOverride(index, new Vector3(value, 0f, 0f));
        }

        public void SetVector3(int index, Vector3 value)
        {
            CheckKind(index, GeometryParameterKind.Vector3);
            if (!IsFinite(value.x) || !IsFinite(value.y) || !IsFinite(value.z)) return;
            SetOverride(index, value);
        }

        /// <summary>
        /// One event for parameter <paramref name="index"/>. Checks the kind, then calls
        /// <see cref="OnEvent"/>; a payload that is not finite is ignored.
        /// </summary>
        public void RaiseEvent(int index, float timeOffset, float payload)
        {
            CheckKind(index, GeometryParameterKind.Event);
            if (IsFinite(payload) && IsFinite(timeOffset))
                OnEvent(index, timeOffset, payload);
        }

        /// <summary>An event of a component that lists one (the surface wave's strike, Phase 8).</summary>
        protected virtual void OnEvent(int index, float timeOffset, float payload)
        {
        }

        /// <summary>Returns every controlled parameter to its serialized value.</summary>
        public void ClearOverrides()
        {
            if (_overridden != null)
                Array.Clear(_overridden, 0, _overridden.Length);
        }

        /// <summary>
        /// The value held for parameter <paramref name="index"/> since the last
        /// <see cref="ClearOverrides"/>, if any (a float parameter's value is in x). For tests and
        /// Inspectors: the components read their parameters through <c>Controlled</c>.
        /// </summary>
        public bool TryGetOverride(int index, out Vector3 value)
        {
            bool held = Held(index);
            value = held ? _overrides[index] : default;
            return held;
        }

        /// <summary>The override for parameter <paramref name="index"/>, or the serialized value.</summary>
        protected float Controlled(int index, float authored) =>
            Held(index) ? _overrides[index].x : authored;

        protected Vector3 Controlled(int index, Vector3 authored) =>
            Held(index) ? _overrides[index] : authored;

        private bool Held(int index) =>
            _overridden != null && (uint)index < (uint)_overridden.Length && _overridden[index];

        private void CheckKind(int index, GeometryParameterKind kind)
        {
            GeometryParameter[] parameters = ParameterTable;
            if ((uint)index >= (uint)parameters.Length || parameters[index].Kind != kind)
                throw GeometryParameterTargetExtensions.NoSuchParameter(this, index, kind);
        }

        private void SetOverride(int index, Vector3 value)
        {
            if (_overrides == null)
            {
                int count = ParameterTable.Length;
                _overrides = new Vector3[count];
                _overridden = new bool[count];
            }
            _overrides[index] = value;
            _overridden[index] = true;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        protected virtual void OnValidate()
        {
            if (target != null && target is not IGeometryHost)
            {
                Debug.LogWarning(
                    $"{name}: {target.GetType().Name} is not a geometry host.", this);
                target = null;
            }
        }

        /// <summary>A direction given in this transform's space, in host local space.</summary>
        protected Vector3 HostDirection(IGeometryHost host, Vector3 localDirection, Vector3 fallback)
        {
            Vector3 direction = host.transform.InverseTransformDirection(
                transform.TransformDirection(localDirection));
            return direction.sqrMagnitude > 1e-8f ? direction.normalized : fallback;
        }

        protected IGeometryHost ResolveTarget()
        {
            if (target != null && target is IGeometryHost host)
                return host;
            target = null;
            host = GetComponentInParent<IGeometryHost>();
            target = host as MonoBehaviour;
            return host;
        }

        /// <summary>What a component does with the host it found: as a rule, it registers for everything it does.</summary>
        protected virtual void RegisterWith(IGeometryHost host) => host.Register(this);

        /// <summary>Not called for a host that is gone.</summary>
        protected virtual void UnregisterWith(IGeometryHost host) => host.Unregister(this);

        private void Register()
        {
            IGeometryHost host = ResolveTarget();
            if (host == null || ReferenceEquals(host, _registeredHost)) return;
            Unregister();
            RegisterWith(host);
            _registeredHost = host;
        }

        private void Unregister()
        {
            if (_registeredHost == null) return;
            if (_registeredHost is UnityEngine.Object unityObject && unityObject != null)
                UnregisterWith(_registeredHost);
            _registeredHost = null;
        }
    }
}
