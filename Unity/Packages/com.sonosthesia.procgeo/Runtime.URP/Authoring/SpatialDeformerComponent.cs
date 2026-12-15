using System;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for components that act on a host: deformers and channel effects. A component
    /// registers with an <see cref="IPathDeformerHost"/> (the geometry host) while enabled.
    /// <para>
    /// Each component declares a table of control slots (<c>procgeo.&lt;component&gt;.&lt;parameter&gt;</c>)
    /// so Control Signals routes can drive it. A written value overrides the serialized one
    /// until <see cref="ClearControlOverrides"/> or until the component is disabled; it never
    /// changes serialized data, so edit-mode previews leave the scene untouched.
    /// </para>
    /// </summary>
    public abstract class HostBoundComponent : MonoBehaviour,
        IControlSlotTarget, IControlSlotWriter<float>, IControlSlotWriter<Vector3>
    {
        private static readonly ControlSlotDefinition[] NoSlots = Array.Empty<ControlSlotDefinition>();

        [SerializeField, Tooltip("Renderer implementing IPathDeformerHost. Defaults to the nearest parent.")]
        private MonoBehaviour target;

        private IPathDeformerHost _registeredHost;
        private Vector3[] _overrides;
        private bool[] _overridden;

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
            ClearControlOverrides();
        }

        /// <summary>Controllable parameters; the index in this table is the slot handle.</summary>
        protected virtual ControlSlotDefinition[] ControlSlots => NoSlots;

        /// <summary>The control slots this deformer exposes, in handle order.</summary>
        public System.Collections.Generic.IReadOnlyList<ControlSlotDefinition> ControlSlotDefinitions => ControlSlots;

        protected static ControlSlotDefinition FloatSlot(string deformer, string parameter) =>
            new($"procgeo.{deformer}.{parameter}", ControlSlotInfo.Continuous<float>());

        protected static ControlSlotDefinition Vector3Slot(string deformer, string parameter) =>
            new($"procgeo.{deformer}.{parameter}", ControlSlotInfo.Continuous<Vector3>());

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(ControlSlots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (!IsFinite(value)) return;
            SetOverride(handle, ControlValueTypes.IdOf<float>(), new Vector3(value, 0f, 0f));
        }

        public void Write(int handle, in Vector3 value)
        {
            if (!IsFinite(value.x) || !IsFinite(value.y) || !IsFinite(value.z)) return;
            SetOverride(handle, ControlValueTypes.IdOf<Vector3>(), value);
        }

        /// <summary>Returns every controlled parameter to its serialized value.</summary>
        public void ClearControlOverrides()
        {
            if (_overridden != null)
                Array.Clear(_overridden, 0, _overridden.Length);
        }

        /// <summary>The control override for <paramref name="handle"/>, or the serialized value.</summary>
        protected float Controlled(int handle, float authored) =>
            _overridden != null && _overridden[handle] ? _overrides[handle].x : authored;

        protected Vector3 Controlled(int handle, Vector3 authored) =>
            _overridden != null && _overridden[handle] ? _overrides[handle] : authored;

        private void SetOverride(int handle, int valueType, Vector3 value)
        {
            ControlSlotDefinition[] slots = ControlSlots;
            if ((uint)handle >= (uint)slots.Length || slots[handle].Info.ValueType != valueType)
                throw new ArgumentOutOfRangeException(nameof(handle),
                    $"{GetType().Name} has no {ControlValueTypes.NameOf(valueType)} control slot {handle}.");
            if (_overrides == null)
            {
                _overrides = new Vector3[slots.Length];
                _overridden = new bool[slots.Length];
            }
            _overrides[handle] = value;
            _overridden[handle] = true;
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

        public void Record(CommandBuffer command, in VertexDeformerContext context)
        {
            IPathDeformerHost host = ResolveTarget();
            if (host == null) return;
            VertexDeformerOperation operation = Operation;
            operation.Source = ResolveSource(host);
            Configure(host);
            operation.Record(command, context);
        }

        protected override void RegisterWith(IPathDeformerHost host) => host.RegisterVertexDeformer(this);
        protected override void UnregisterWith(IPathDeformerHost host) => host.UnregisterVertexDeformer(this);
    }
}
