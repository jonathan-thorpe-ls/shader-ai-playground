using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for components that act on a host: deformers and channel effects. A component
    /// registers with an <see cref="IPathDeformerHost"/> (the geometry host) while enabled.
    /// <para>
    /// Each component declares a table of parameters (<c>procgeo.&lt;component&gt;.&lt;parameter&gt;</c>,
    /// <see cref="IGeometryParameterTarget"/>) that can be driven from outside, for example by a
    /// control graph through the bridge package <c>com.sonosthesia.procgeo.signals</c>. A set
    /// value overrides the serialized one until <see cref="ClearOverrides"/> or until the
    /// component is disabled; it never changes serialized data, so edit-mode previews leave the
    /// scene untouched.
    /// </para>
    /// </summary>
    public abstract class HostBoundComponent : MonoBehaviour, IGeometryParameterTarget
    {
        private static readonly GeometryParameter[] NoParameters = Array.Empty<GeometryParameter>();

        [SerializeField, Tooltip("Renderer implementing IPathDeformerHost. Defaults to the nearest parent.")]
        private MonoBehaviour target;

        private IPathDeformerHost _registeredHost;
        // Not kept across a domain reload: Unity's hot reload serializes private fields, and gave
        // a null array back as an empty one, which Controlled then indexed past its end (Phase 8).
        [NonSerialized] private Vector3[] _overrides;
        [NonSerialized] private bool[] _overridden;

        public IPathDeformerHost Target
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
            if (target != null && target is not IPathDeformerHost)
            {
                Debug.LogWarning(
                    $"{name}: {target.GetType().Name} is not a path deformer host.", this);
                target = null;
            }
        }

        /// <summary>A direction given in this transform's space, in host local space.</summary>
        protected Vector3 HostDirection(IPathDeformerHost host, Vector3 localDirection, Vector3 fallback)
        {
            Vector3 direction = host.transform.InverseTransformDirection(
                transform.TransformDirection(localDirection));
            return direction.sqrMagnitude > 1e-8f ? direction.normalized : fallback;
        }

        protected IPathDeformerHost ResolveTarget()
        {
            if (target is IPathDeformerHost host)
                return host;
            target = null;
            host = GetComponentInParent<IPathDeformerHost>();
            target = host as MonoBehaviour;
            return host;
        }

        protected abstract void RegisterWith(IPathDeformerHost host);
        protected abstract void UnregisterWith(IPathDeformerHost host);

        private void Register()
        {
            IPathDeformerHost host = ResolveTarget();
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

    /// <summary>
    /// Base for deformer components. A deformer converts its transform-relative settings
    /// into the host's local space each frame and records a shared plain C# operation;
    /// the same operations are used directly by tests. Its effect can be limited to a
    /// region around its transform (the spatial source).
    /// </summary>
    public abstract class SpatialDeformerComponent : HostBoundComponent
    {
        [SerializeField] private SpatialSourceParameters spatialSource = new()
        {
            enabled = false,
            localCenter = Vector3.zero,
            localForward = Vector3.forward,
            innerRadius = 0.5f,
            outerRadius = 2f,
            weight = 1f,
            falloff = SpatialFalloffMode.Smoothstep
        };
        [SerializeField] private bool drawFalloff = true;

        public SpatialSourceParameters SpatialSource
        {
            get => spatialSource;
            set => spatialSource = SpatialDeformationValidation.ValidateSource(value);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            spatialSource = SpatialDeformationValidation.ValidateSource(spatialSource);
        }

        /// <summary>
        /// The spatial source in the host's local space: the centre is this transform.
        /// </summary>
        protected SpatialSourceParameters ResolveSource(IPathDeformerHost host)
        {
            SpatialSourceParameters source =
                SpatialDeformationValidation.ValidateSource(spatialSource);
            source.localCenter = host.transform.InverseTransformPoint(transform.position);
            return source;
        }

        protected void DrawSpatialGizmos(Color color)
        {
            if (!drawFalloff || !spatialSource.enabled) return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(transform.position, spatialSource.innerRadius);
            Gizmos.color = new Color(color.r, color.g, color.b, color.a * 0.35f);
            Gizmos.DrawWireSphere(transform.position, spatialSource.outerRadius);
        }
    }

    /// <summary>A component wrapping a <see cref="PathDeformerOperation"/>.</summary>
    public abstract class PathDeformerComponent : SpatialDeformerComponent, IPathDeformer
    {
        [SerializeField] private bool deformationEnabled = true;

        public bool DeformationEnabled
        {
            get => deformationEnabled;
            set => deformationEnabled = value;
        }

        public bool Enabled => isActiveAndEnabled && deformationEnabled;
        public bool IsDynamic => Operation.IsDynamic;

        protected abstract PathDeformerOperation Operation { get; }

        /// <summary>Copies serialized settings, converted to host local space, into the operation.</summary>
        protected abstract void Configure(IPathDeformerHost host);

        public void Record(CommandBuffer command, in PathDeformerContext context)
        {
            IPathDeformerHost host = ResolveTarget();
            if (host == null) return;
            PathDeformerOperation operation = Operation;
            operation.Source = ResolveSource(host);
            Configure(host);
            operation.Record(command, context);
        }

        protected override void RegisterWith(IPathDeformerHost host) => host.RegisterPathDeformer(this);
        protected override void UnregisterWith(IPathDeformerHost host) => host.UnregisterPathDeformer(this);
    }

    /// <summary>A component wrapping a <see cref="VertexDeformerOperation"/>.</summary>
    public abstract class VertexDeformerComponent : SpatialDeformerComponent, IVertexDeformer
    {
        [SerializeField] private bool deformationEnabled = true;

        public bool DeformationEnabled
        {
            get => deformationEnabled;
            set => deformationEnabled = value;
        }

        public bool Enabled => isActiveAndEnabled && deformationEnabled;

        protected abstract VertexDeformerOperation Operation { get; }
        protected abstract void Configure(IPathDeformerHost host);

        /// <summary>
        /// Configures the operation for one update. Deformers that move on the deformation
        /// clock (a weight whose position travels) read <see cref="VertexDeformerContext.Time"/> here.
        /// </summary>
        protected virtual void Configure(IPathDeformerHost host, in VertexDeformerContext context) => Configure(host);

        public void Record(CommandBuffer command, in VertexDeformerContext context)
        {
            IPathDeformerHost host = ResolveTarget();
            if (host == null) return;
            VertexDeformerOperation operation = Operation;
            operation.Source = ResolveSource(host);
            Configure(host, context);
            operation.Record(command, context);
        }

        protected override void RegisterWith(IPathDeformerHost host) => host.RegisterVertexDeformer(this);
        protected override void UnregisterWith(IPathDeformerHost host) => host.UnregisterVertexDeformer(this);
    }
}
